using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     One rule of the Config key that activates a template group: conditions on any attributes (all or any of
///     them; none at all means always) and the group to activate, or
///     <see cref="TelemetryTemplateService.DefaultGroupId" /> for the main templates.
/// </summary>
public sealed class TemplateGroupRule
{
    [JsonProperty("id")] public string Id { get; set; } = string.Empty;

    [JsonProperty("match")] public string? Match { get; set; }

    [JsonProperty("conditions")] public List<TelemetryCondition>? Conditions { get; set; }

    [JsonProperty("group")] public string? Group { get; set; }
}

/// <summary>
///     Activates template groups from rules edited on the Config key. The rules live in the plugin's global settings
///     and are checked here, not on a key, so they work whether or not the Config key is on a visible page. The first
///     rule whose conditions hold wins; its group becomes active when that rule becomes the matching one (so the
///     GROUP setting key can still switch groups by hand in between). While no rule matches nothing changes.
/// </summary>
public sealed class TemplateGroupRuleService : IDisposable
{
    public const string GlobalSettingsKey = "templateGroupRules";
    public const string BackupFileName = "telemetry-template-group-rules.json";

    private const int NotEvaluated = -2;
    private const int NoMatch = -1;
    private const long MinEvaluateIntervalMs = 200;

    private readonly object _gate = new();
    private readonly TelemetryService _telemetry;
    private readonly TelemetryTemplateService _templates;
    private readonly TelemetryFlagService _flags;
    private readonly LiveSettingsService _liveSettings;
    private readonly GlobalSettingsListBackup _backup;

    private List<(TemplateGroupRule Rule, TelemetryRule Probe)> _rules = [];
    private string _signature = "[]";
    private IDisposable? _subscription;
    private int _lastIndex = NotEvaluated;
    private long _lastEvaluateTick;
    private bool _disposed;

    public TemplateGroupRuleService(
        TelemetryService telemetry, TelemetryTemplateService templates, TelemetryFlagService flags, LiveSettingsService liveSettings)
        : this(telemetry, templates, flags, liveSettings, DefaultBackupPath)
    {
    }

    internal TemplateGroupRuleService(
        TelemetryService telemetry, TelemetryTemplateService templates, TelemetryFlagService flags,
        LiveSettingsService liveSettings, Func<string> backupPath)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        ArgumentNullException.ThrowIfNull(templates);
        ArgumentNullException.ThrowIfNull(flags);
        ArgumentNullException.ThrowIfNull(liveSettings);
        ArgumentNullException.ThrowIfNull(backupPath);

        _telemetry = telemetry;
        _templates = templates;
        _flags = flags;
        _liveSettings = liveSettings;
        _backup = new GlobalSettingsListBackup(GlobalSettingsKey, "template group rule(s)", backupPath);

        _flags.Changed += OnInputChanged;
        _liveSettings.Changed += OnInputChanged;
    }

    public static string DefaultBackupPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCStreamDeck", BackupFileName);

    /// <summary>Whether the global settings have been received and applied at least once.</summary>
    public bool GlobalSettingsLoaded => _backup.HasApplied;

    /// <summary>
    ///     Applies the plugin's global settings, keeping a copy outside the plugin folder and restoring it when Stream
    ///     Deck lost the list. Returns the global settings to write back after a restore, otherwise null.
    /// </summary>
    public JObject? ApplyGlobalSettings(JObject? globalSettings) =>
        _backup.Apply(globalSettings, settings => Update(Parse(settings)));

    public static IReadOnlyList<TemplateGroupRule> Parse(JObject? globalSettings)
    {
        if (globalSettings?[GlobalSettingsKey] is not JArray array)
        {
            return [];
        }

        List<TemplateGroupRule> result = [];
        foreach (JToken token in array)
        {
            try
            {
                if (token.ToObject<TemplateGroupRule>() is { } rule)
                {
                    result.Add(rule);
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidCastException or FormatException)
            {
                // Skip a malformed entry rather than losing all rules.
            }
        }

        return result;
    }

    /// <summary>
    ///     Replaces the rules. Changed rules are applied right away, even if one of them already matched before.
    /// </summary>
    public void Update(IEnumerable<TemplateGroupRule>? rules)
    {
        List<TemplateGroupRule> next = (rules ?? []).Where(r => r != null && !string.IsNullOrWhiteSpace(r.Group)).ToList();
        string signature = JsonConvert.SerializeObject(next);

        lock (_gate)
        {
            if (_disposed || signature == _signature)
            {
                return;
            }

            _signature = signature;
            _rules = next
                .Select(r => (r, new TelemetryRule { Conditions = r.Conditions ?? [], Match = r.Match }))
                .ToList();
            _lastIndex = NotEvaluated;

            // Telemetry is only streamed while there are rules to check.
            if (_rules.Count > 0 && _subscription == null)
            {
                _subscription = _telemetry.Subscribe(OnTelemetryUpdated);
            }
            else if (_rules.Count == 0)
            {
                _subscription?.Dispose();
                _subscription = null;
            }
        }

        Evaluate();
    }

    /// <summary>
    ///     Checks the rules against the current values and activates the group of the first matching rule when it is
    ///     another rule than the last time. Returns whether another group became active.
    /// </summary>
    public bool Evaluate()
    {
        lock (_gate)
        {
            if (_disposed || _rules.Count == 0)
            {
                return false;
            }

            TelemetrySnapshot snapshot = TelemetryCalculatedAttributes.Overlay(
                _flags.Overlay(_telemetry.Snapshot), _liveSettings.Calculated);

            TelemetryValue? Get(string? path) =>
                !string.IsNullOrWhiteSpace(path) && snapshot.TryGetValue(path, out TelemetryValue value) ? value : null;

            int matched = NoMatch;
            for (int i = 0; i < _rules.Count; i++)
            {
                (TemplateGroupRule rule, TelemetryRule probe) = _rules[i];
                if (rule.Conditions is not { Count: > 0 } || TelemetryRuleEvaluator.MatchesConditions(probe, Get))
                {
                    matched = i;
                    break;
                }
            }

            if (matched == _lastIndex)
            {
                return false;
            }

            _lastIndex = matched;
            return matched >= 0 && _templates.SetActiveGroup(_rules[matched].Rule.Group);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _subscription?.Dispose();
            _subscription = null;
        }

        _flags.Changed -= OnInputChanged;
        _liveSettings.Changed -= OnInputChanged;
    }

    private void OnInputChanged() => Evaluate();

    // Telemetry arrives many times per second; the rules do not need to be checked that often.
    private void OnTelemetryUpdated()
    {
        long now = Environment.TickCount64;
        lock (_gate)
        {
            if (now - _lastEvaluateTick < MinEvaluateIntervalMs)
            {
                return;
            }

            _lastEvaluateTick = now;
        }

        Evaluate();
    }
}
