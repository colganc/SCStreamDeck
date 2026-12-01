using System.Globalization;
using Newtonsoft.Json;
using SCStreamDeck.Logging;

namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     A number the player can change while flying with the Setting keys, for example a radar altitude cut-off.
///     A toggle is a setting with the values 0 (Off) and 1 (On): Decrease switches it off, Increase on.
/// </summary>
public sealed record LiveSettingDefinition(
    string Id, string Name, string Unit, double Default, double Min, double Max, double Step, bool IsToggle = false)
{
    public double Clamp(double value) => double.IsFinite(value) ? Math.Clamp(value, Min, Max) : Default;

    public string Format(double value) =>
        IsToggle ? (value >= 0.5 ? "On" : "Off") : FormatAmount(value, Unit);

    /// <summary>What pressing Decrease or Increase does, for example "-1 s", "+5%" or "On".</summary>
    public string Change(bool increase) =>
        IsToggle ? (increase ? "On" : "Off") : (increase ? "+" : "-") + FormatAmount(Step, Unit);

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

/// <summary>The fuel percentages at which a tank counts as low (warning) and critically low.</summary>
public readonly record struct FuelLevels(double Warning, double Critical);

/// <summary>
///     Holds the settings that can be changed in real time: the radar altitude cut-offs (the number of seconds the
///     calculated close and far radar altitudes look ahead), the hydrogen and quantum fuel warning and critical
///     levels (percent), whether rule sounds play, and which of them the Setting keys currently change.
///     The values are kept in a file outside the plugin folder, which Stream Deck replaces when the plugin is
///     installed again; the selection starts at the first setting every time the plugin starts.
/// </summary>
public sealed class LiveSettingsService
{
    public const string RadarCloseId = "radar_close";
    public const string RadarFarId = "radar_far";
    public const string HydrogenWarningId = "hydrogen_warning";
    public const string HydrogenCriticalId = "hydrogen_critical";
    public const string QuantumWarningId = "quantum_warning";
    public const string QuantumCriticalId = "quantum_critical";
    public const string SoundsId = "sounds";
    public const string BackupFileName = "live-settings.json";

    /// <summary>Prefix of the pseudo attributes rules can test (<c>setting.radar_close</c>, ...).</summary>
    public const string PathPrefix = "setting.";

    /// <summary>Pseudo attribute with the value of the selected setting.</summary>
    public const string SelectedPath = PathPrefix + "selected";

    private const int FormatVersion = 1;

    public static IReadOnlyList<LiveSettingDefinition> Definitions { get; } =
    [
        new(RadarCloseId, "Radar close", "s", TelemetryCalculatedAttributes.DefaultCloseSeconds, 1, 120, 1),
        new(RadarFarId, "Radar far", "s", TelemetryCalculatedAttributes.DefaultFarSeconds, 1, 120, 1),
        new(HydrogenWarningId, "Hydrogen warn", "%", TelemetryCalculatedAttributes.DefaultFuelWarning, 0, 100, 5),
        new(HydrogenCriticalId, "Hydrogen crit", "%", TelemetryCalculatedAttributes.DefaultFuelCritical, 0, 100, 5),
        new(QuantumWarningId, "Quantum warn", "%", TelemetryCalculatedAttributes.DefaultFuelWarning, 0, 100, 5),
        new(QuantumCriticalId, "Quantum crit", "%", TelemetryCalculatedAttributes.DefaultFuelCritical, 0, 100, 5),
        new(SoundsId, "Sounds", string.Empty, 1, 0, 1, 1, IsToggle: true)
    ];

    private readonly object _gate = new();
    private readonly Func<string> _path;
    private Dictionary<string, double>? _values;
    private int _selected;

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

    public double CloseSeconds => Get(RadarCloseId);

    public double FarSeconds => Get(RadarFarId);

    public FuelLevels HydrogenFuel => new(Get(HydrogenWarningId), Get(HydrogenCriticalId));

    public FuelLevels QuantumFuel => new(Get(QuantumWarningId), Get(QuantumCriticalId));

    /// <summary>Whether the sounds of rules are played.</summary>
    public bool SoundsEnabled => Get(SoundsId) >= 0.5;

    public LiveSettingDefinition Selected
    {
        get
        {
            lock (_gate)
            {
                return Definitions[_selected];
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

    /// <summary>Selects the next setting; after the last one it starts again at the first.</summary>
    public void SelectNext()
    {
        lock (_gate)
        {
            _selected = (_selected + 1) % Definitions.Count;
        }

        Changed?.Invoke();
    }

    /// <summary>
    ///     Changes the selected setting by one step, up (<paramref name="direction" /> above 0) or down, within its
    ///     limits. Returns whether the value changed.
    /// </summary>
    public bool Adjust(int direction)
    {
        if (direction == 0)
        {
            return false;
        }

        lock (_gate)
        {
            LiveSettingDefinition definition = Definitions[_selected];
            Dictionary<string, double> values = ValuesLocked();
            double current = values.TryGetValue(definition.Id, out double read) ? read : definition.Default;
            double next = definition.Clamp(Math.Round(current + (Math.Sign(direction) * definition.Step), 4));
            if (next.Equals(current))
            {
                return false;
            }

            values[definition.Id] = next;
            Save(values);
        }

        Changed?.Invoke();
        return true;
    }

    private Dictionary<string, double> ValuesLocked() => _values ??= Load();

    private Dictionary<string, double> Load()
    {
        Dictionary<string, double> values = new(StringComparer.Ordinal);
        try
        {
            string path = _path();
            if (File.Exists(path) &&
                JsonConvert.DeserializeObject<SettingsFile>(File.ReadAllText(path)) is { Values: { } stored })
            {
                foreach ((string id, double value) in stored)
                {
                    if (Find(id) is { } definition && double.IsFinite(value))
                    {
                        values[id] = definition.Clamp(value);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warn($"[{nameof(LiveSettingsService)}] Cannot read the live settings: {ex.Message}");
        }

        return values;
    }

    private void Save(Dictionary<string, double> values)
    {
        try
        {
            string json = JsonConvert.SerializeObject(new SettingsFile { Values = values }, Formatting.Indented);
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
    }
}
