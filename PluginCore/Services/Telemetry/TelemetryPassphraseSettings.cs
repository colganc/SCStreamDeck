using Newtonsoft.Json.Linq;
using SCStreamDeck.Logging;

namespace SCStreamDeck.Services.Telemetry;

public sealed class TelemetryPassphraseSettings
{
    public const string GlobalSettingsKey = "telemetryPassphrase";
    public const int MaxLength = 128;

    private string? _passphrase;

    public string? Passphrase => Volatile.Read(ref _passphrase);

    public bool IsConfigured => Passphrase != null;

    public event Action? Changed;

    public static bool TryNormalize(string? value, out string? normalized, out string? error)
    {
        string trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (trimmed.Any(character => character < 0x20 || character > 0x7e))
        {
            normalized = null;
            error = "The passphrase must contain only printable ASCII characters.";
            return false;
        }

        if (trimmed.Length > MaxLength)
        {
            normalized = null;
            error = $"The passphrase must be no more than {MaxLength} characters.";
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    public bool TrySet(string? value, out string? error)
    {
        if (!TryNormalize(value, out string? normalized, out error))
        {
            return false;
        }

        string? previous = Interlocked.Exchange(ref _passphrase, normalized);
        if (!string.Equals(previous, normalized, StringComparison.Ordinal))
        {
            Changed?.Invoke();
        }

        return true;
    }

    public void ApplyGlobalSettings(JObject? settings)
    {
        JToken? token = settings?[GlobalSettingsKey];
        if (token != null && token.Type != JTokenType.String)
        {
            Log.Warn($"[{nameof(TelemetryPassphraseSettings)}] Ignoring invalid saved passphrase setting.");
            TrySet(null, out _);
            return;
        }

        if (!TrySet(token?.Value<string>(), out string? error))
        {
            Log.Warn($"[{nameof(TelemetryPassphraseSettings)}] Ignoring invalid saved passphrase: {error}");
            TrySet(null, out _);
        }
    }
}
