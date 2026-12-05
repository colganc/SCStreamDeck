namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     The values the player changes with the Setting keys that the calculated attributes depend on (see
///     <see cref="LiveSettingsService" />). The defaults apply when no settings are given.
/// </summary>
/// <param name="CutoffSeconds">Seconds the radar altitude looks ahead.</param>
/// <param name="HydrogenLevel">Percent at or below which the hydrogen tank counts as low.</param>
/// <param name="QuantumLevel">Percent at or below which the quantum tank counts as low.</param>
/// <param name="OverSpeed">Speed (m/s) at or above which the ship is over speed.</param>
/// <param name="DriftSpeed">Upper speed (m/s) up to which a ship moving at least <see cref="TelemetryCalculatedAttributes.DriftMinSpeed" /> is drifting.</param>
public sealed record CalculatedSettings(
    double CutoffSeconds = TelemetryCalculatedAttributes.DefaultCutoffSeconds,
    double HydrogenLevel = TelemetryCalculatedAttributes.DefaultFuelLevel,
    double QuantumLevel = TelemetryCalculatedAttributes.DefaultFuelLevel,
    double OverSpeed = TelemetryCalculatedAttributes.DefaultOverSpeed,
    double DriftSpeed = TelemetryCalculatedAttributes.DefaultDriftSpeed);

/// <summary>
///     Attributes the plugin calculates from the telemetry (they are not part of the game's protocol). They appear
///     to rules as the part <c>calculated</c>, like flags do.
///     The numbers (vertical distance, radar altitude, fuel percent) only have a value while their source has one.
///     The cut-offs (radar, low fuel, over speed, drift) are always present with three values: <c>ON</c>, <c>OFF</c>
///     and <c>UNAVAILABLE</c>, the last when the game does not send what they are calculated from (for example no
///     speed when not in a ship or when the ship is off).
/// </summary>
public static class TelemetryCalculatedAttributes
{
    public const double DefaultCutoffSeconds = 10;
    public const double DefaultFuelLevel = 25;
    public const double DefaultOverSpeed = 200;
    public const double DefaultDriftSpeed = 3;

    /// <summary>The ship counts as drifting from this speed (m/s); below it, it is standing still.</summary>
    public const double DriftMinSpeed = 0.1;

    public const string SpeedPath = "vehicle.state.flight.instruments.speed";
    public const string VerticalSpeedPath = "vehicle.state.flight.instruments.vertical_speed_indicator";
    public const string RadarAltitudePath = "vehicle.state.flight.instruments.radar_altitude";
    public const string HydrogenFuelPath = "vehicle.state.flight.instruments.hydrogen_fuel";
    public const string QuantumFuelPath = "vehicle.state.flight.instruments.quantum_fuel";
    public const string VerticalDistancePath = "calculated.vertical_distance_cutoff";
    public const string RadarAltitudeCutoffPath = "calculated.radar_altitude_cutoff";
    public const string HydrogenFuelPercentPath = "calculated.hydrogen_fuel_percent";
    public const string QuantumFuelPercentPath = "calculated.quantum_fuel_percent";
    public const string RadarCutoffPath = "calculated.radar_cutoff";
    public const string HydrogenFuelLowPath = "calculated.hydrogen_fuel_low";
    public const string QuantumFuelLowPath = "calculated.quantum_fuel_low";
    public const string OverSpeedPath = "calculated.over_speed";
    public const string DriftPath = "calculated.drift";

    /// <summary>UEC earned (positive) or lost (negative) since the UEC session started or was reset.</summary>
    public const string UecChangePath = "calculated.uec_change";

    public const string On = "ON";
    public const string Off = "OFF";
    public const string Unavailable = "UNAVAILABLE";

    private const string Part = "calculated";
    private const string Group = "Calculated";

    private static readonly TelemetryEnumOption[] s_cutoffOptions =
        [new(On, "On"), new(Off, "Off"), new(Unavailable, "Unavailable")];

    // Attributes of earlier versions (fixed 5 s / 10 s, then close / far cut-offs); rules that still use them follow the single cut-off.
    private static readonly Dictionary<string, string> s_legacyPaths = new(StringComparer.Ordinal)
    {
        ["calculated.vertical_distance_5s"] = VerticalDistancePath,
        ["calculated.vertical_distance_10s"] = VerticalDistancePath,
        ["calculated.vertical_distance_close"] = VerticalDistancePath,
        ["calculated.vertical_distance_far"] = VerticalDistancePath,
        ["calculated.radar_altitude_5s"] = RadarAltitudeCutoffPath,
        ["calculated.radar_altitude_10s"] = RadarAltitudeCutoffPath,
        ["calculated.radar_altitude_close"] = RadarAltitudeCutoffPath,
        ["calculated.radar_altitude_far"] = RadarAltitudeCutoffPath
    };

    /// <summary>The calculated attributes, for the attribute lists of the Property Inspector.</summary>
    public static IReadOnlyList<TelemetryField> Fields { get; } =
    [
        new(VerticalDistancePath, "Vertical distance at cut-off (m)", Group, TelemetryValueKind.Number, false, null),
        new(RadarAltitudeCutoffPath, "Radar altitude at cut-off (m)", Group, TelemetryValueKind.Number, false, null),
        new(HydrogenFuelPercentPath, "Hydrogen fuel (%)", Group, TelemetryValueKind.Number, false, null),
        new(QuantumFuelPercentPath, "Quantum fuel (%)", Group, TelemetryValueKind.Number, false, null),
        new(RadarCutoffPath, "Radar cut-off", Group, TelemetryValueKind.Enum, false, s_cutoffOptions),
        new(HydrogenFuelLowPath, "Hydrogen fuel low", Group, TelemetryValueKind.Enum, false, s_cutoffOptions),
        new(QuantumFuelLowPath, "Quantum fuel low", Group, TelemetryValueKind.Enum, false, s_cutoffOptions),
        new(OverSpeedPath, "Over speed", Group, TelemetryValueKind.Enum, false, s_cutoffOptions),
        new(DriftPath, "Drift", Group, TelemetryValueKind.Enum, false, s_cutoffOptions),
        new(UecChangePath, "UEC change this session", Group, TelemetryValueKind.Number, true, null)
    ];

    public static TelemetryField? Find(string? path)
    {
        if (path != null && s_legacyPaths.TryGetValue(path, out string? current))
        {
            path = current;
        }

        return Fields.FirstOrDefault(f => string.Equals(f.Path, path, StringComparison.Ordinal));
    }

    /// <summary>True for a cut-off value that says its source is not being sent, which is no real telemetry.</summary>
    public static bool IsUnavailable(TelemetryValue value) =>
        value.Kind == TelemetryValueKind.Enum && string.Equals(value.Text, Unavailable, StringComparison.Ordinal);

    /// <summary>
    ///     The snapshot with the calculated attributes added.
    ///     <list type="bullet">
    ///         <item>
    ///             Vertical distance: the vertical speed times the cut-off in seconds (positive when climbing,
    ///             negative when descending). Radar altitude: the current radar altitude plus that distance; 0 or less
    ///             means the ground is reached by then at the current vertical speed. Fuel percent: the tank in percent
    ///             (the game reports a fraction). These are left out while their source has no value.
    ///         </item>
    ///         <item>Radar cut-off: ON while descending and the ground is reached within the cut-off seconds.</item>
    ///         <item>Hydrogen / quantum fuel low: ON when the tank is at or below its level.</item>
    ///         <item>Over speed: ON when the speed is at or above the over speed cut-off.</item>
    ///         <item>
    ///             Drift: ON when the speed is at least <see cref="DriftMinSpeed" /> and at most the drift speed.
    ///         </item>
    ///     </list>
    ///     The cut-offs are OFF when not reached and UNAVAILABLE when the telemetry they need is missing; they are
    ///     present even without any telemetry. The UEC change is only added when <paramref name="uecChange" /> is
    ///     given (see <see cref="UecSessionTracker" />).
    /// </summary>
    public static TelemetrySnapshot Overlay(
        TelemetrySnapshot? snapshot, CalculatedSettings? settings = null, long? uecChange = null)
    {
        settings ??= new CalculatedSettings();
        snapshot ??= TelemetrySnapshot.Empty;

        Dictionary<string, TelemetryValue> values = new(StringComparer.Ordinal);

        bool hasVerticalSpeed = TryGetNumber(snapshot, VerticalSpeedPath, out double verticalSpeed);
        bool hasRadar = TryGetNumber(snapshot, RadarAltitudePath, out double radar);

        if (hasVerticalSpeed)
        {
            values[VerticalDistancePath] = Number(verticalSpeed * settings.CutoffSeconds);
            if (hasRadar)
            {
                values[RadarAltitudeCutoffPath] = Number(radar + (verticalSpeed * settings.CutoffSeconds));
            }

            foreach ((string legacy, string current) in s_legacyPaths)
            {
                if (values.TryGetValue(current, out TelemetryValue value))
                {
                    values[legacy] = value;
                }
            }
        }

        values[RadarCutoffPath] = hasVerticalSpeed && hasRadar
            ? Switch(verticalSpeed < 0 && radar + (verticalSpeed * settings.CutoffSeconds) <= 0)
            : Cutoff(Unavailable);

        AddFuel(snapshot, values, HydrogenFuelPath, HydrogenFuelPercentPath, HydrogenFuelLowPath, settings.HydrogenLevel);
        AddFuel(snapshot, values, QuantumFuelPath, QuantumFuelPercentPath, QuantumFuelLowPath, settings.QuantumLevel);

        if (TryGetNumber(snapshot, SpeedPath, out double speed))
        {
            values[OverSpeedPath] = Switch(speed >= settings.OverSpeed);
            values[DriftPath] = Switch(speed >= DriftMinSpeed && speed <= settings.DriftSpeed);
        }
        else
        {
            values[OverSpeedPath] = Cutoff(Unavailable);
            values[DriftPath] = Cutoff(Unavailable);
        }

        if (uecChange is { } change)
        {
            values[UecChangePath] = new TelemetryValue(TelemetryValueKind.Number, change, IsInteger: true);
        }

        return snapshot.WithPart(Part, values);
    }

    private static void AddFuel(
        TelemetrySnapshot snapshot, Dictionary<string, TelemetryValue> values, string sourcePath, string percentPath,
        string lowPath, double level)
    {
        if (!TryGetNumber(snapshot, sourcePath, out double fraction))
        {
            values[lowPath] = Cutoff(Unavailable);
            return;
        }

        double percent = fraction * 100;
        values[percentPath] = Number(percent);
        values[lowPath] = Switch(percent <= level);
    }

    private static TelemetryValue Switch(bool on) => Cutoff(on ? On : Off);

    private static TelemetryValue Cutoff(string state) => new(
        TelemetryValueKind.Enum, Text: state, DisplayText: s_cutoffOptions.First(o => o.Name == state).Label);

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
