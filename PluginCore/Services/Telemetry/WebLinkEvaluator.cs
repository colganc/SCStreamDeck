using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using SCStreamDeck.Logging;

namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     Web Link key: opens a web page in the default browser (a new tab when a browser window is already open) when
///     pressed. The key has two looks: <b>Available</b> while the telemetry reports a ship and <b>Default</b>
///     otherwise. The URL and the texts can contain {ship} (the ship's name), {class} (its class name) and
///     {manufacturer}; in the URL they are percent-encoded. Only http and https addresses are opened; an address
///     without a scheme gets https. Pressing the key without a ship does nothing.
/// </summary>
public sealed partial class WebLinkEvaluator(Action<Uri>? open = null) : ITelemetryKeyEvaluator, ITelemetryKeyPressHandler
{
    public const string NamePath = "vehicle.state.name";
    public const string ClassPath = "vehicle.state.class_name";
    public const string ManufacturerPath = "vehicle.state.manufacturer";

    private const string DefaultLabel = "Web";

    private readonly Action<Uri> _open = open ?? OpenInBrowser;
    private volatile Uri? _uri;

    public void OnKeyPressed()
    {
        if (_uri is { } uri)
        {
            _open(uri);
        }
    }

    public TelemetryEvaluation Evaluate(
        TelemetryDisplaySettings display, TelemetrySnapshot? snapshot, TelemetrySchema schema, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(display);

        string ship = Text(snapshot, NamePath);
        string className = Text(snapshot, ClassPath);
        string manufacturer = Text(snapshot, ManufacturerPath);
        bool available = ship.Length > 0 || className.Length > 0;

        Dictionary<string, string> tokens = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ship"] = ship, ["class"] = className, ["manufacturer"] = manufacturer
        };

        _uri = available ? BuildUri(display.Url, tokens) : null;

        // The offset of a look's index behind the (unused) rules makes the sound of a look play once when it
        // becomes the active one.
        (TelemetryRule rule, int offset, string defaultText) = available
            ? (display.AvailableRule, 1, "{label}\n{ship}")
            : (display.DefaultRule, 0, "{label}");
        TelemetryRuleMatch match = new(rule ?? new TelemetryRule(), display.Rules.Count + offset, true);

        string label = string.IsNullOrWhiteSpace(display.Label) ? DefaultLabel : display.Label;
        string template = string.IsNullOrEmpty(match.Rule.Text) ? defaultText : match.Rule.Text;
        string text = TelemetryTextFormatter.Apply(
            template, label, ship,
            path => TelemetryTextFormatter.FormatValue(
                snapshot != null && snapshot.TryGetValue(path, out TelemetryValue read) ? read : null, display.Decimals),
            tokens);

        return new TelemetryEvaluation(match, text);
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
            Log.Warn($"[{nameof(WebLinkEvaluator)}] Cannot open {uri.Host}: {ex.Message}");
        }
    }

    [GeneratedRegex(@"\{(ship|class|manufacturer)\}", RegexOptions.IgnoreCase)]
    private static partial Regex TokenPattern();
}
