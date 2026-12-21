using System.Drawing;
using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryKeyRendererTests
{
    [Fact]
    public void Render_DrawsBackgroundColorAndText()
    {
        using TelemetryKeyRenderer renderer = new();

        using Bitmap bitmap = renderer.Render(new TelemetryRenderModel("Pressure\n12.3", null, "#FFFFFF", "#FF0000"));

        bitmap.Width.Should().Be(TelemetryKeyRenderer.Size);
        bitmap.GetPixel(2, 2).ToArgb().Should().Be(Color.FromArgb(255, 255, 0, 0).ToArgb());
        bool textDrawn = false;
        for (int y = 0; y < bitmap.Height && !textDrawn; y++)
        {
            for (int x = 0; x < bitmap.Width && !textDrawn; x++)
            {
                textDrawn = bitmap.GetPixel(x, y).G > 200;
            }
        }

        textDrawn.Should().BeTrue();
    }

    [Fact]
    public void RenderTextPanel_CentersMultilineTextAndUsesResolvedColors()
    {
        const int width = 61;
        const int height = 100;

        using Bitmap bitmap = TelemetryKeyRenderer.RenderTextPanel("LEFT\n-1 s", width, height, "#123456", "#abcdef");

        bitmap.GetPixel(0, 0).ToArgb().Should().Be(ColorTranslator.FromHtml("#abcdef").ToArgb());
        List<(int X, int Y)> textPixels = [];
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color pixel = bitmap.GetPixel(x, y);
                if (pixel.R < 100 && pixel.G < 120 && pixel.B < 140)
                {
                    textPixels.Add((x, y));
                }
            }
        }

        textPixels.Should().NotBeEmpty();
        int centerX = (textPixels.Min(pixel => pixel.X) + textPixels.Max(pixel => pixel.X)) / 2;
        int centerY = (textPixels.Min(pixel => pixel.Y) + textPixels.Max(pixel => pixel.Y)) / 2;
        Math.Abs(centerX - ((width - 1) / 2)).Should().BeInRange(0, 2);
        Math.Abs(centerY - ((height - 1) / 2)).Should().BeInRange(0, 7);
    }

    [Fact]
    public void RenderDialPanels_AddsBlackSeparatorsOnlyAtRequestedOuterEdges()
    {
        using Bitmap left = TelemetryKeyRenderer.RenderTextPanel(
            "", 61, 100, null, "#00FF00", addLeftEdgeSeparator: true);
        using TelemetryKeyRenderer renderer = new();
        using Bitmap right = renderer.RenderPanel(
            new TelemetryRenderModel("", null, null, "#00FF00"), 61, 100, addRightEdgeSeparator: true);

        left.GetPixel(0, 50).ToArgb().Should().Be(Color.Black.ToArgb());
        left.GetPixel(1, 50).ToArgb().Should().Be(Color.Lime.ToArgb());
        right.GetPixel(59, 50).ToArgb().Should().Be(Color.Lime.ToArgb());
        right.GetPixel(60, 50).ToArgb().Should().Be(Color.Black.ToArgb());
    }

    [Fact]
    public void GetCommonTextPanelFontSize_UsesSmallestFitAcrossPanelWidths()
    {
        float narrowFontSize = TelemetryKeyRenderer.GetCommonTextPanelFontSize([("MMMM", 61, 100)]);
        float wideFontSize = TelemetryKeyRenderer.GetCommonTextPanelFontSize([("MMMM", 74, 100)]);
        float commonFontSize = TelemetryKeyRenderer.GetCommonTextPanelFontSize(
            [("MMMM", 61, 100), ("MMMM", 74, 100)]);

        commonFontSize.Should().Be(narrowFontSize).And.BeLessThan(wideFontSize);

        using Bitmap narrow = TelemetryKeyRenderer.RenderTextPanel("MMMM", 61, 100, "#FFFFFF", "#000000", commonFontSize);
        using Bitmap wide = TelemetryKeyRenderer.RenderTextPanel("MMMM", 74, 100, "#FFFFFF", "#000000", commonFontSize);
        VerticalInkBounds(narrow).Should().Be(VerticalInkBounds(wide));
    }

    [Fact]
    public void Render_UsesImageAndIgnoresMissingFiles()
    {
        string path = Path.Combine(Path.GetTempPath(), $"telemetry-test-{Guid.NewGuid():N}.png");
        try
        {
            using (Bitmap source = new(10, 10))
            {
                using Graphics g = Graphics.FromImage(source);
                g.Clear(Color.Lime);
                source.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }

            using TelemetryKeyRenderer renderer = new();

            using Bitmap withImage = renderer.Render(new TelemetryRenderModel("", path, null, null));
            withImage.GetPixel(72, 72).ToArgb().Should().Be(Color.Lime.ToArgb());

            Action missing = () => renderer.Render(new TelemetryRenderModel("x", @"C:\does\not\exist.png", null, null)).Dispose();
            missing.Should().NotThrow();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void RenderPanel_UsesItsPanelDimensionsAndImageAppearance()
    {
        string path = WriteLimeImage();
        try
        {
            using TelemetryKeyRenderer renderer = new();

            using Bitmap panel = renderer.RenderPanel(new TelemetryRenderModel("", path, null, "#FF0000"), 61, 100);

            panel.Width.Should().Be(61);
            panel.Height.Should().Be(100);
            panel.GetPixel(30, 50).ToArgb().Should().Be(Color.Lime.ToArgb());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void RenderPanel_UsesSmartKeyBlackWhenBackgroundIsNotConfigured()
    {
        using TelemetryKeyRenderer renderer = new();

        using Bitmap panel = renderer.RenderPanel(new TelemetryRenderModel("", null, null, null), 74, 100);

        panel.GetPixel(0, 0).ToArgb().Should().Be(Color.Black.ToArgb());
    }

    [Fact]
    public void Render_HiddenEverything_DrawsOnlyBlack()
    {
        string path = WriteLimeImage();
        try
        {
            using TelemetryKeyRenderer renderer = new();

            using Bitmap hidden = renderer.Render(
                new TelemetryRenderModel("Text", path, "#FFFFFF", "#FF0000", true, TelemetryFlashTarget.Everything));

            AllPixels(hidden).Should().OnlyContain(c => c == Color.Black.ToArgb());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Render_HiddenBackgroundAndImage_KeepsTextOnBlack()
    {
        string path = WriteLimeImage();
        try
        {
            using TelemetryKeyRenderer renderer = new();

            using Bitmap hidden = renderer.Render(
                new TelemetryRenderModel("Text", path, "#FFFFFF", "#FF0000", true, TelemetryFlashTarget.BackgroundAndImage));

            hidden.GetPixel(2, 2).ToArgb().Should().Be(Color.Black.ToArgb());
            AllPixels(hidden).Should().NotContain(Color.Lime.ToArgb()).And.Contain(c => (c & 0xFF) > 200);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Render_HiddenText_KeepsBackgroundAndImage()
    {
        string path = WriteLimeImage();
        try
        {
            using TelemetryKeyRenderer renderer = new();

            using Bitmap hidden = renderer.Render(
                new TelemetryRenderModel("Text", path, "#FFFFFF", "#FF0000", true, TelemetryFlashTarget.Text));

            hidden.GetPixel(72, 72).ToArgb().Should().Be(Color.Lime.ToArgb());
            hidden.GetPixel(72, 130).ToArgb().Should().Be(Color.Lime.ToArgb()); // where the text would be over an image
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string WriteLimeImage()
    {
        string path = Path.Combine(Path.GetTempPath(), $"telemetry-test-{Guid.NewGuid():N}.png");
        using Bitmap source = new(10, 10);
        using Graphics g = Graphics.FromImage(source);
        g.Clear(Color.Lime);
        source.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        return path;
    }

    private static List<int> AllPixels(Bitmap bitmap)
    {
        List<int> pixels = [];
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                pixels.Add(bitmap.GetPixel(x, y).ToArgb());
            }
        }

        return pixels;
    }

    private static (int Top, int Bottom) VerticalInkBounds(Bitmap bitmap)
    {
        int top = bitmap.Height;
        int bottom = -1;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color pixel = bitmap.GetPixel(x, y);
                if (pixel.R > 200 && pixel.G > 200 && pixel.B > 200)
                {
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        return (top, bottom);
    }

    [Theory]
    [InlineData("#00FF00", true)]
    [InlineData("nonsense-color", false)]
    [InlineData(null, false)]
    public void ParseColor_AcceptsHtmlColorsOnly(string? input, bool valid) =>
        (TelemetryKeyRenderer.ParseColor(input) != null).Should().Be(valid);
}
