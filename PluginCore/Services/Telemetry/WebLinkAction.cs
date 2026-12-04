using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using SCStreamDeck.Logging;

namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     The "Open URL" press action: opens a web page in the default browser (a new tab when a browser window is
///     already open). The address can contain {ship} (the ship's name), {class} (its class name) and {manufacturer},
///     percent-encoded; without a ship they are empty, so the action also works outside of a ship. Only http and
///     https addresses are opened; an address without a scheme gets https.
/// </summary>
public static partial class WebLinkAction
{
    public const string NamePath = "vehicle.state.name";
    public const string ClassPath = "vehicle.state.class_name";
    public const string ManufacturerPath = "vehicle.state.manufacturer";

    /// <summary>
    ///     Opens <paramref name="template" /> with the ship tokens of <paramref name="snapshot" /> filled in (a null
    ///     snapshot gives empty tokens). Returns the address that was opened, or null for an empty or invalid one.
    /// </summary>
    public static Uri? Open(string? template, TelemetrySnapshot? snapshot, Action<Uri>? open = null)
    {
        Dictionary<string, string> tokens = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ship"] = Text(snapshot, NamePath),
            ["class"] = Text(snapshot, ClassPath),
            ["manufacturer"] = Text(snapshot, ManufacturerPath)
        };

        Uri? uri = BuildUri(template, tokens);
        if (uri != null)
        {
            (open ?? OpenInBrowser)(uri);
        }

        return uri;
    }

    /// <summary>
    ///     The address to open: the tokens of the template filled in (percent-encoded), https added when no scheme
    ///     was given. Null for an empty template or an address that is not http or https.
    /// </summary>
    public static Uri? BuildUri(string? template, IReadOnlyDictionary<string, string> tokens)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return null;
        }

        string url = TokenPattern().Replace(
            template.Trim(),
            m => tokens.TryGetValue(m.Groups[1].Value, out string? value) ? Uri.EscapeDataString(value) : m.Value);
        if (!url.Contains("://", StringComparison.Ordinal))
        {
            url = "https://" + url;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) &&
               (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri
            : null;
    }

    private static string Text(TelemetrySnapshot? snapshot, string path) =>
        snapshot != null && snapshot.TryGetValue(path, out TelemetryValue value) ? value.Text?.Trim() ?? string.Empty : string.Empty;

    private static void OpenInBrowser(Uri uri)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            Log.Warn($"[{nameof(WebLinkAction)}] Cannot open {uri.Host}: {ex.Message}");
        }
    }

    [GeneratedRegex(@"\{(ship|class|manufacturer)\}", RegexOptions.IgnoreCase)]
    private static partial Regex TokenPattern();
}
