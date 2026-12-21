using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using SCStreamDeck.Logging;

namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     Everything needed to draw one key frame.
/// </summary>
public sealed record TelemetryRenderModel(
    string Text,
    string? ImagePath,
    string? TextColor,
    string? BackgroundColor,
    bool Hidden = false,
    TelemetryFlashTarget FlashTarget = TelemetryFlashTarget.Text,
    IReadOnlyList<string?>? LineColors = null);

/// <summary>
///     Draws a telemetry key: optional background image (cover-fit) with outlined, auto-fitted text on top.
///     Not thread-safe: use one instance per key and serialize calls.
/// </summary>
public sealed class TelemetryKeyRenderer : IDisposable
{
    public const int Size = 144;

    private const string FontName = "Segoe UI";
    private const float MaxFontSize = 34f;
    private const float MinFontSize = 9f;
    // Text of 1-2 characters (e.g. +, -, <, >) scales up to this size, never below MaxFontSize.
    private const float ShortTextMaxFontSize = 110f;
    private const int ShortTextMaxLength = 2;
    private const int Margin = 6;
    private const int MaxCachedImages = 16;

    private static readonly Color s_defaultBackground = Color.Black;

    private readonly object _cacheGate = new();
    private readonly Dictionary<string, (DateTime Stamp, Bitmap Image)> _imageCache = new(StringComparer.OrdinalIgnoreCase);

    public Bitmap Render(TelemetryRenderModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        Bitmap canvas = new(Size, Size);
        using Graphics g = Graphics.FromImage(canvas);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        bool hideText = model.Hidden && model.FlashTarget is TelemetryFlashTarget.Text or TelemetryFlashTarget.Everything;
        bool hideBackground = model.Hidden &&
                              model.FlashTarget is TelemetryFlashTarget.BackgroundAndImage
                                  or TelemetryFlashTarget.Everything;

        g.Clear(hideBackground ? s_defaultBackground : ParseColor(model.BackgroundColor) ?? s_defaultBackground);

        Bitmap? image = LoadImage(model.ImagePath);
        if (image != null && !hideBackground)
        {
            DrawCover(g, image);
        }

        if (!hideText)
        {
            // Text keeps its position over an image even while that image is blinked off.
            DrawText(g, model.Text, ParseColor(model.TextColor) ?? Color.White, image != null, model.LineColors, Size,
                Size);
        }

        return canvas;
    }

    public static Bitmap RenderTextPanel(string text, int width, int height, string? textColor, string? backgroundColor,
        float? fontSize = null, bool addLeftEdgeSeparator = false, bool addRightEdgeSeparator = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (fontSize is <= 0 or > ShortTextMaxFontSize)
        {
            throw new ArgumentOutOfRangeException(nameof(fontSize));
        }

        Bitmap canvas = new(width, height);
        using Graphics g = Graphics.FromImage(canvas);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(ParseColor(backgroundColor) ?? s_defaultBackground);

        string normalizedText = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        DrawText(g, normalizedText, ParseColor(textColor) ?? Color.White, false, null, width, height, fontSize);
        DrawEdgeSeparators(g, width, height, addLeftEdgeSeparator, addRightEdgeSeparator);
        return canvas;
    }

    public Bitmap RenderPanel(
        TelemetryRenderModel model, int width, int height, float? fontSize = null,
        bool addLeftEdgeSeparator = false, bool addRightEdgeSeparator = false)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        Bitmap canvas = new(width, height);
        using Graphics g = Graphics.FromImage(canvas);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        bool hideText = model.Hidden && model.FlashTarget is TelemetryFlashTarget.Text or TelemetryFlashTarget.Everything;
        bool hideBackground = model.Hidden &&
                              model.FlashTarget is TelemetryFlashTarget.BackgroundAndImage
                                  or TelemetryFlashTarget.Everything;

        g.Clear(hideBackground ? s_defaultBackground : ParseColor(model.BackgroundColor) ?? s_defaultBackground);

        Bitmap? image = LoadImage(model.ImagePath);
        if (image != null && !hideBackground)
        {
            DrawCover(g, image, width, height);
        }

        if (!hideText)
        {
            string normalizedText = model.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            DrawText(g, normalizedText, ParseColor(model.TextColor) ?? Color.White, image != null, model.LineColors,
                width, height, fontSize);
        }

        DrawEdgeSeparators(g, width, height, addLeftEdgeSeparator, addRightEdgeSeparator);
        return canvas;
    }

    private static void DrawEdgeSeparators(
        Graphics g, int width, int height, bool addLeftEdgeSeparator, bool addRightEdgeSeparator)
    {
        if (addLeftEdgeSeparator)
        {
            g.FillRectangle(Brushes.Black, 0, 0, 1, height);
        }

        if (addRightEdgeSeparator)
        {
            g.FillRectangle(Brushes.Black, width - 1, 0, 1, height);
        }
    }

    public static float GetCommonTextPanelFontSize(IEnumerable<(string Text, int Width, int Height)> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);

        using Bitmap surface = new(1, 1);
        using Graphics g = Graphics.FromImage(surface);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        float commonFontSize = MaxFontSize;
        bool hasText = false;
        foreach ((string text, int width, int height) in samples)
        {
            ArgumentNullException.ThrowIfNull(text);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

            string normalizedText = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            string[] lines = normalizedText.Split('\n', StringSplitOptions.None);
            if (lines.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            float fontSize = FitFontSize(g, lines, width - (Margin * 2), height - (Margin * 2), MaxFontSize,
                MinFontSize);
            commonFontSize = Math.Min(commonFontSize, fontSize);
            hasText = true;
        }

        return hasText ? commonFontSize : MaxFontSize;
    }

    public void Dispose()
    {
        lock (_cacheGate)
        {
            foreach ((DateTime _, Bitmap Image) entry in _imageCache.Values)
            {
                entry.Image.Dispose();
            }

            _imageCache.Clear();
        }
    }

    public static Color? ParseColor(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            return ColorTranslator.FromHtml(value.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            return null;
        }
    }

    private Bitmap? LoadImage(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            DateTime stamp = File.GetLastWriteTimeUtc(path);
            lock (_cacheGate)
            {
                if (_imageCache.TryGetValue(path, out (DateTime Stamp, Bitmap Image) cached) && cached.Stamp == stamp)
                {
                    return cached.Image;
                }

                if (_imageCache.Count >= MaxCachedImages)
                {
                    foreach ((DateTime _, Bitmap Image) entry in _imageCache.Values)
                    {
                        entry.Image.Dispose();
                    }

                    _imageCache.Clear();
                }

                // Copy so the file is not locked while the Stream Deck profile references it.
                using Image source = Image.FromFile(path);
                Bitmap copy = CopyScaledToCover(source);
                _imageCache[path] = (stamp, copy);
                return copy;
            }
        }
        catch (Exception ex) when (ex is IOException or OutOfMemoryException or UnauthorizedAccessException
                                       or ArgumentException or ExternalException)
        {
            Log.Warn($"[{nameof(TelemetryKeyRenderer)}] Cannot load image '{path}': {ex.Message}");
            return null;
        }
    }

    // Large source images are cached at the size they are drawn at, not at full resolution.
    private static Bitmap CopyScaledToCover(Image source)
    {
        float scale = Math.Max((float)Size / source.Width, (float)Size / source.Height);
        if (scale >= 1f)
        {
            return new Bitmap(source);
        }

        int width = Math.Max(Size, (int)Math.Round(source.Width * scale));
        int height = Math.Max(Size, (int)Math.Round(source.Height * scale));
        Bitmap scaled = new(width, height);
        using Graphics g = Graphics.FromImage(scaled);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(source, 0, 0, width, height);
        return scaled;
    }

    private static void DrawCover(Graphics g, Image image)
    {
        DrawCover(g, image, Size, Size);
    }

    private static void DrawCover(Graphics g, Image image, int width, int height)
    {
        float scale = Math.Max((float)width / image.Width, (float)height / image.Height);
        float scaledWidth = image.Width * scale;
        float scaledHeight = image.Height * scale;
        g.DrawImage(image, (width - scaledWidth) / 2f, (height - scaledHeight) / 2f, scaledWidth, scaledHeight);
    }

    private static void DrawText(Graphics g, string text, Color color, bool overImage,
        IReadOnlyList<string?>? lineColors, int width, int height, float? fixedFontSize = null)
    {
        string[] lines = text.Split('\n', StringSplitOptions.None);
        if (lines.All(string.IsNullOrWhiteSpace))
        {
            return;
        }

        float availableWidth = width - (Margin * 2);
        float availableHeight = height - (Margin * 2);
        float fontSize = fixedFontSize ?? (lines.Length == 1 && lines[0].Trim().Length <= ShortTextMaxLength
            ? FitFontSize(g, lines, availableWidth, availableHeight, ShortTextMaxFontSize, MaxFontSize)
            : FitFontSize(g, lines, availableWidth, availableHeight, MaxFontSize, MinFontSize));
        using Font font = new(FontName, fontSize, FontStyle.Bold, GraphicsUnit.Pixel);

        float lineHeight = font.GetHeight(g);
        float blockHeight = lineHeight * lines.Length;
        float top = overImage ? height - Margin - blockHeight : (height - blockHeight) / 2f;

        using StringFormat format = new(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near, Trimming = StringTrimming.None
        };
        using Pen outline = new(Color.FromArgb(220, 0, 0, 0), Math.Max(2f, fontSize / 6f)) { LineJoin = LineJoin.Round };

        for (int i = 0; i < lines.Length; i++)
        {
            Color lineColor = lineColors != null && i < lineColors.Count ? ParseColor(lineColors[i]) ?? color : color;
            using SolidBrush brush = new(lineColor);
            RectangleF box = new(Margin, top + (lineHeight * i), availableWidth, lineHeight);
            using GraphicsPath path = new();
            path.AddString(lines[i], font.FontFamily, (int)font.Style, fontSize, box, format);

            if (overImage)
            {
                g.DrawPath(outline, path);
            }

            g.FillPath(brush, path);
        }
    }

    private static float FitFontSize(Graphics g, string[] lines, float maxWidth, float maxHeight, float startSize,
        float floorSize)
    {
        float size = startSize;
        while (size > floorSize)
        {
            using Font font = new(FontName, size, FontStyle.Bold, GraphicsUnit.Pixel);
            float widest = lines.Max(l => g.MeasureString(l, font, int.MaxValue, StringFormat.GenericTypographic).Width);
            if (widest <= maxWidth && font.GetHeight(g) * lines.Length <= maxHeight)
            {
                break;
            }

            size -= 1f;
        }

        return size;
    }
}
