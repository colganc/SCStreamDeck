using System.Globalization;
using Newtonsoft.Json;
using SCStreamDeck.Logging;

namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     A number the player can change while flying with the Setting keys, for example a radar altitude cut-off.
///     A toggle is a setting with the values 0 (<paramref name="OffLabel" />) and 1 (<paramref name="OnLabel" />):
///     Decrease switches it off, Increase on. An action holds no value: Decrease does one thing (labelled
///     <paramref name="OffLabel" />) and Increase another (<paramref name="OnLabel" />), each time it is pressed.
/// </summary>
public sealed record LiveSettingDefinition(
    string Id, string Name, string Unit, double Default, double Min, double Max, double Step, bool IsToggle = false,
    string OffLabel = "OFF", string OnLabel = "ON", bool IsAction = false)
{
    public double Clamp(double value) => double.IsFinite(value) ? Math.Clamp(value, Min, Max) : Default;

    public string Format(double value) =>
        IsAction ? string.Empty
        : IsToggle ? (value >= 0.5 ? OnLabel : OffLabel) : FormatAmount(value, Unit);

    /// <summary>What pressing Decrease or Increase does, for example "-1 s", "+5%" or "ON".</summary>
    public string Change(bool increase) =>
        IsAction || IsToggle ? (increase ? OnLabel : OffLabel) : (increase ? "+" : "-") + FormatAmount(Step, Unit);

    /// <summary>The number without trailing zeros, followed by the unit, for example "5 s" or "50%".</summary>
    public static string FormatAmount(double value, string unit)
    {
        string number = value.ToString("0.##", CultureInfo.CurrentCulture);
        if (string.IsNullOrWhiteSpace(unit))
        {
            return number;
        }

        return unit == "%" ? number + unit : $"{number} {unit}";
    }
}

/// <summary>
///     Holds the settings that can be changed in real time: the radar altitude cut-off (the number of seconds the
///     calculated radar altitude looks ahead), the hydrogen and quantum fuel levels (percent at which a tank counts
///     as low), whether rule sounds play, and which of them each set of Setting keys currently changes (the keys of
///     a set share a name; the default set has none). Names are at most
///     6 characters so they fit on a key. DECEL is an action: Decrease clears the recorded deceleration runs of the
///     current ship, Increase starts recording a run. UEC is an action too: Decrease and Increase both restart the
///     UEC session count.
///     The values and the setting each set has selected are global and kept in a file outside the plugin folder,
///     which Stream Deck replaces when the plugin is installed again; every set is back at its selected setting
///     when the plugin starts.
/// </summary>
public sealed class LiveSettingsService
{
    public const string RadarId = "radar";
    public const string HydrogenId = "hydrogen_fuel";
    public const string QuantumId = "quantum_fuel";
    public const string OverSpeedId = "over_speed";
    public const string DriftSpeedId = "drift_speed";
    public const string DistanceId = "distance";
    public const string DecelId = "decel";
    public const string SoundsId = "sounds";
    public const string TemplateGroupId = "template_group";
    public const string UecId = "uec";
    public const string BackupFileName = "live-settings.json";

    /// <summary>Prefix of the pseudo attributes rules can test (<c>setting.radar</c>, ...).</summary>
    public const string PathPrefix = "setting.";

    /// <summary>Pseudo attribute with the value of the selected setting.</summary>
    public const string SelectedPath = PathPrefix + "selected";

    private const int FormatVersion = 1;
    private const double DefaultDistanceKm = 10;

    public static IReadOnlyList<LiveSettingDefinition> Definitions { get; } =
    [
        new(RadarId, "RADAR", "s", TelemetryCalculatedAttributes.DefaultCutoffSeconds, 1, 20, 1),
        new(HydrogenId, "H-FUEL", "%", TelemetryCalculatedAttributes.DefaultFuelLevel, 0, 100, 5),
        new(QuantumId, "Q-FUEL", "%", TelemetryCalculatedAttributes.DefaultFuelLevel, 0, 100, 5),
        new(OverSpeedId, "O-SPD", "m/s", TelemetryCalculatedAttributes.DefaultOverSpeed, 50, 1000, 50),
        new(DriftSpeedId, "D-SPD", "m/s", TelemetryCalculatedAttributes.DefaultDriftSpeed, 0.5, 10, 0.5),
        new(DistanceId, "DIST", "km", DefaultDistanceKm, 5, 100, 5),
        new(DecelId, "DECEL", string.Empty, 0, 0, 0, 1, OffLabel: "CLEAR", OnLabel: "REC", IsAction: true),
        new(SoundsId, "SOUNDS", string.Empty, 1, 0, 1, 1, IsToggle: true),
        new(TemplateGroupId, "GROUP", string.Empty, 0, 0, 0, 1, OffLabel: "PREV", OnLabel: "NEXT", IsAction: true),
        new(UecId, "UEC", string.Empty, 0, 0, 0, 1, OffLabel: "RESET", OnLabel: "RESET", IsAction: true)
    ];

    private readonly object _gate = new();
    private readonly Func<string> _path;
    private readonly Dictionary<string, SetState> _sets = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, double>? _values;

    public LiveSettingsService() : this(DefaultPath)
    {
    }

    internal LiveSettingsService(Func<string> path) =>
        _path = path ?? throw new ArgumentNullException(nameof(path));

    /// <summary>Raised when a value changed or another setting was selected.</summary>
    public event Action? Changed;

    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCStreamDeck", BackupFileName);

    public static string PathFor(string id) => PathPrefix + id;

    public double CutoffSeconds => Get(RadarId);

    public double HydrogenLevel => Get(HydrogenId);

    public double QuantumLevel => Get(QuantumId);

    public double OverSpeed => Get(OverSpeedId);

    public double DriftSpeed => Get(DriftSpeedId);

    /// <summary>The values the calculated attributes are based on.</summary>
    public CalculatedSettings Calculated =>
        new(CutoffSeconds, HydrogenLevel, QuantumLevel, OverSpeed, DriftSpeed);

    /// <summary>Whether the sounds of rules are played.</summary>
    public bool SoundsEnabled => Get(SoundsId) >= 0.5;

    /// <summary>The setting selected in the default set (the keys without a set name).</summary>
    public LiveSettingDefinition Selected => SelectedFor(string.Empty);

    /// <summary>The setting that is selected in a set of Setting keys.</summary>
    public LiveSettingDefinition SelectedFor(string? set)
    {
        lock (_gate)
        {
            return EffectiveLocked(StateLocked(set));
        }
    }

    /// <summary>
    ///     Limits the settings a set cycles through to <paramref name="ids" /> (null, empty or only unknown ids: all
    ///     of them). Called by the Select key of the set; the selection moves to the first allowed setting when the
    ///     selected one is no longer allowed. Does not raise <see cref="Changed" />.
    /// </summary>
    public void ConfigureSet(string? set, IReadOnlyCollection<string>? ids)
    {
        List<string>? allowed = ids?.Where(id => Find(id) != null).Distinct(StringComparer.Ordinal).ToList();
        if (allowed is { Count: 0 })
        {
            allowed = null;
        }

        lock (_gate)
        {
            SetState state = StateLocked(set);
            state.Allowed = allowed;
            string? previous = state.SelectedId;
            state.SelectedId = EffectiveLocked(state).Id;
            if (previous != null && previous != state.SelectedId)
            {
                SaveLocked();
            }
        }
    }

    public double Get(string id)
    {
        LiveSettingDefinition? definition = Find(id);
        if (definition == null)
        {
            return 0;
        }

        lock (_gate)
        {
            return ValuesLocked().TryGetValue(definition.Id, out double value) ? value : definition.Default;
        }
    }

    public static LiveSettingDefinition? Find(string? id) =>
        Definitions.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.Ordinal));

    /// <summary>Selects the next setting of a set; after the last one it starts again at the first.</summary>
    public void SelectNext(string? set = null)
    {
        lock (_gate)
        {
            SetState state = StateLocked(set);
            List<LiveSettingDefinition> candidates = CandidatesLocked(state);
            int index = candidates.FindIndex(d => d.Id == EffectiveLocked(state).Id);
            state.SelectedId = candidates[(index + 1) % candidates.Count].Id;
            SaveLocked();
        }

        Changed?.Invoke();
    }

    /// <summary>
    ///     Changes the setting selected in a set by one step, up (<paramref name="direction" /> above 0) or down,
    ///     within its limits. Returns whether the value changed.
    /// </summary>
    public bool Adjust(int direction, string? set = null)
    {
        if (direction == 0)
        {
            return false;
        }

        lock (_gate)
        {
            LiveSettingDefinition definition = EffectiveLocked(StateLocked(set));
            Dictionary<string, double> values = ValuesLocked();
            double current = values.TryGetValue(definition.Id, out double read) ? read : definition.Default;
            double next = definition.Clamp(Math.Round(current + (Math.Sign(direction) * definition.Step), 4));
            if (next.Equals(current))
            {
                return false;
            }

            values[definition.Id] = next;
            SaveLocked();
        }

        Changed?.Invoke();
        return true;
    }

    private Dictionary<string, double> ValuesLocked()
    {
        EnsureLoadedLocked();
        return _values!;
    }

    private SetState StateLocked(string? set)
    {
        EnsureLoadedLocked();
        string name = set?.Trim() ?? string.Empty;
        if (!_sets.TryGetValue(name, out SetState? state))
        {
            _sets[name] = state = new SetState();
        }

        return state;
    }

    private static List<LiveSettingDefinition> CandidatesLocked(SetState state) =>
        state.Allowed == null
            ? [.. Definitions]
            : [.. Definitions.Where(d => state.Allowed.Contains(d.Id))];

    private static LiveSettingDefinition EffectiveLocked(SetState state)
    {
        List<LiveSettingDefinition> candidates = CandidatesLocked(state);
        return candidates.FirstOrDefault(d => d.Id == state.SelectedId) ?? candidates[0];
    }

    private sealed class SetState
    {
        public List<string>? Allowed { get; set; }

        public string? SelectedId { get; set; }
    }

    // Reads the values and the setting each set had selected when the plugin last ran.
    private void EnsureLoadedLocked()
    {
        if (_values != null)
        {
            return;
        }

        Dictionary<string, double> values = new(StringComparer.Ordinal);
        try
        {
            string path = _path();
            if (File.Exists(path) && JsonConvert.DeserializeObject<SettingsFile>(File.ReadAllText(path)) is { } file)
            {
                foreach ((string id, double value) in file.Values ?? [])
                {
                    if (Find(id) is { } definition && double.IsFinite(value))
                    {
                        values[id] = definition.Clamp(value);
                    }
                }

                foreach ((string set, string id) in file.Selected ?? [])
                {
                    if (set != null && Find(id) != null)
                    {
                        _sets[set.Trim()] = new SetState { SelectedId = id };
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warn($"[{nameof(LiveSettingsService)}] Cannot read the live settings: {ex.Message}");
        }

        _values = values;
    }

    private void SaveLocked()
    {
        try
        {
            SettingsFile file = new()
            {
                Values = _values ?? [],
                Selected = _sets.Where(s => s.Value.SelectedId != null).ToDictionary(s => s.Key, s => s.Value.SelectedId!)
            };
            string json = JsonConvert.SerializeObject(file, Formatting.Indented);
            string path = _path();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Log.Warn($"[{nameof(LiveSettingsService)}] Cannot save the live settings: {ex.Message}");
        }
    }

    private sealed class SettingsFile
    {
        [JsonProperty("version")] public int Version { get; set; } = FormatVersion;

        [JsonProperty("values")] public Dictionary<string, double>? Values { get; set; }

        /// <summary>The setting each set of Setting keys had selected.</summary>
        [JsonProperty("selected")] public Dictionary<string, string>? Selected { get; set; }
    }
}
