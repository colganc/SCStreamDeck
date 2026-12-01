namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     Attributes the plugin calculates from the telemetry (they are not part of the game's protocol). They appear
///     to rules as the part <c>calculated</c>, like flags do, and only have a value while their source has one.
///     The close and far cut-offs are the number of seconds to look ahead; the player changes them with the Setting
///     keys (see <see cref="LiveSettingsService" />).
/// </summary>
public static class TelemetryCalculatedAttributes
{
    public const double DefaultCloseSeconds = 5;
    public const double DefaultFarSeconds = 10;
    public const double DefaultFuelWarning = 50;
    public const double DefaultFuelCritical = 25;

    public const string VerticalSpeedPath = "vehicle.state.flight.instruments.vertical_speed_indicator";
    public const string RadarAltitudePath = "vehicle.state.flight.instruments.radar_altitude";
    public const string HydrogenFuelPath = "vehicle.state.flight.instruments.hydrogen_fuel";
    public const string QuantumFuelPath = "vehicle.state.flight.instruments.quantum_fuel";
    public const string VerticalDistanceClosePath = "calculated.vertical_distance_close";
    public const string VerticalDistanceFarPath = "calculated.vertical_distance_far";
    public const string RadarAltitudeClosePath = "calculated.radar_altitude_close";
    public const string RadarAltitudeFarPath = "calculated.radar_altitude_far";
    public const string HydrogenFuelPercentPath = "calculated.hydrogen_fuel_percent";
    public const string HydrogenFuelStatusPath = "calculated.hydrogen_fuel_status";
    public const string QuantumFuelPercentPath = "calculated.quantum_fuel_percent";
    public const string QuantumFuelStatusPath = "calculated.quantum_fuel_status";

    public const string StatusOk = "OK";
    public const string StatusWarning = "WARNING";
    public const string StatusCritical = "CRITICAL";

    private const string Part = "calculated";
    private const string Group = "Calculated";

    private static readonly TelemetryEnumOption[] s_statusOptions =
    [
        new(StatusOk, "OK"), new(StatusWarning, "Warning"), new(StatusCritical, "Critical")
    ];

    // The fixed 5 s and 10 s attributes of earlier versions; rules that still use them follow the close and far cut-offs.
    private static readonly Dictionary<string, string> s_legacyPaths = new(StringComparer.Ordinal)
    {
        ["calculated.vertical_distance_5s"] = VerticalDistanceClosePath,
        ["calculated.vertical_distance_10s"] = VerticalDistanceFarPath,
        ["calculated.radar_altitude_5s"] = RadarAltitudeClosePath,
        ["calculated.radar_altitude_10s"] = RadarAltitudeFarPath
    };

    /// <summary>The calculated attributes, for the attribute lists of the Property Inspector.</summary>
    public static IReadOnlyList<TelemetryField> Fields { get; } =
    [
        new(VerticalDistanceClosePath, "Vertical distance at close cut-off (m)", Group, TelemetryValueKind.Number, false, null),
        new(VerticalDistanceFarPath, "Vertical distance at far cut-off (m)", Group, TelemetryValueKind.Number, false, null),
        new(RadarAltitudeClosePath, "Radar altitude at close cut-off (m)", Group, TelemetryValueKind.Number, false, null),
        new(RadarAltitudeFarPath, "Radar altitude at far cut-off (m)", Group, TelemetryValueKind.Number, false, null),
        new(HydrogenFuelPercentPath, "Hydrogen fuel (%)", Group, TelemetryValueKind.Number, false, null),
        new(HydrogenFuelStatusPath, "Hydrogen fuel status", Group, TelemetryValueKind.Enum, false, s_statusOptions),
        new(QuantumFuelPercentPath, "Quantum fuel (%)", Group, TelemetryValueKind.Number, false, null),
        new(QuantumFuelStatusPath, "Quantum fuel status", Group, TelemetryValueKind.Enum, false, s_statusOptions)
    ];

    public static TelemetryField? Find(string? path)
    {
        if (path != null && s_legacyPaths.TryGetValue(path, out string? current))
        {
            path = current;
        }

        return Fields.FirstOrDefault(f => string.Equals(f.Path, path, StringComparison.Ordinal));
    }

    /// <summary>
    ///     The snapshot with the calculated attributes added. The vertical distances are the vertical speed times the
    ///     close and far cut-off in seconds: positive when climbing, negative when descending. The radar altitudes add
    ///     that distance to the current radar altitude, so a value of 0 or less means the ground is reached by then at
    ///     the current vertical speed. The fuel attributes give each tank in percent (the game reports a fraction) and
    ///     its status: CRITICAL at or below the critical level, WARNING at or below the warning level, otherwise OK.
    ///     Attributes whose source has no value are left out; without any the snapshot is returned unchanged.
    /// </summary>
    public static TelemetrySnapshot? Overlay(
        TelemetrySnapshot? snapshot, double closeSeconds = DefaultCloseSeconds, double farSeconds = DefaultFarSeconds,
        FuelLevels? hydrogen = null, FuelLevels? quantum = null)
    {
        if (snapshot == null)
        {
            return null;
        }

        Dictionary<string, TelemetryValue> values = new(StringComparer.Ordinal);

        if (TryGetNumber(snapshot, VerticalSpeedPath, out double speed))
        {
            values[VerticalDistanceClosePath] = Number(speed * closeSeconds);
            values[VerticalDistanceFarPath] = Number(speed * farSeconds);

            if (TryGetNumber(snapshot, RadarAltitudePath, out double radar))
            {
                values[RadarAltitudeClosePath] = Number(radar + (speed * closeSeconds));
                values[RadarAltitudeFarPath] = Number(radar + (speed * farSeconds));
            }

            foreach ((string legacy, string current) in s_legacyPaths)
            {
                if (values.TryGetValue(current, out TelemetryValue value))
                {
                    values[legacy] = value;
                }
            }
        }

        AddFuel(snapshot, values, HydrogenFuelPath, HydrogenFuelPercentPath, HydrogenFuelStatusPath,
            hydrogen ?? new FuelLevels(DefaultFuelWarning, DefaultFuelCritical));
        AddFuel(snapshot, values, QuantumFuelPath, QuantumFuelPercentPath, QuantumFuelStatusPath,
            quantum ?? new FuelLevels(DefaultFuelWarning, DefaultFuelCritical));

        return values.Count == 0 ? snapshot : snapshot.WithPart(Part, values);
    }

    private static void AddFuel(
        TelemetrySnapshot snapshot, Dictionary<string, TelemetryValue> values, string sourcePath, string percentPath,
        string statusPath, FuelLevels levels)
    {
        if (!TryGetNumber(snapshot, sourcePath, out double fraction))
        {
            return;
        }

        double percent = fraction * 100;
        string status = percent <= levels.Critical ? StatusCritical : percent <= levels.Warning ? StatusWarning : StatusOk;
        values[percentPath] = Number(percent);
        values[statusPath] = new TelemetryValue(
            TelemetryValueKind.Enum, Text: status, DisplayText: s_statusOptions.First(o => o.Name == status).Label);
    }

    private static TelemetryValue Number(double value) => new(TelemetryValueKind.Number, value);

    private static bool TryGetNumber(TelemetrySnapshot snapshot, string path, out double number)
    {
        number = 0;
        if (!snapshot.TryGetValue(path, out TelemetryValue value) || value.Kind != TelemetryValueKind.Number ||
            !double.IsFinite(value.Number))
        {
            return false;
        }

        number = value.Number;
        return true;
    }
}
