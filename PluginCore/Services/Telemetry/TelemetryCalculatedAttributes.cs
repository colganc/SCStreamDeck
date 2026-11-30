namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     Attributes the plugin calculates from the telemetry (they are not part of the game's protocol). They appear
///     to rules as the part <c>calculated</c>, like flags do, and only have a value while their source has one.
/// </summary>
public static class TelemetryCalculatedAttributes
{
    public const string VerticalSpeedPath = "vehicle.state.flight.instruments.vertical_speed_indicator";
    public const string RadarAltitudePath = "vehicle.state.flight.instruments.radar_altitude";
    public const string VerticalDistance5Path = "calculated.vertical_distance_5s";
    public const string VerticalDistance10Path = "calculated.vertical_distance_10s";
    public const string RadarAltitude5Path = "calculated.radar_altitude_5s";
    public const string RadarAltitude10Path = "calculated.radar_altitude_10s";

    private const string Part = "calculated";
    private const string Group = "Calculated";

    /// <summary>The calculated attributes, for the attribute lists of the Property Inspector.</summary>
    public static IReadOnlyList<TelemetryField> Fields { get; } =
    [
        new(VerticalDistance5Path, "Vertical distance in 5 s (m)", Group, TelemetryValueKind.Number, false, null),
        new(VerticalDistance10Path, "Vertical distance in 10 s (m)", Group, TelemetryValueKind.Number, false, null),
        new(RadarAltitude5Path, "Radar altitude in 5 s (m)", Group, TelemetryValueKind.Number, false, null),
        new(RadarAltitude10Path, "Radar altitude in 10 s (m)", Group, TelemetryValueKind.Number, false, null)
    ];

    public static TelemetryField? Find(string? path) =>
        Fields.FirstOrDefault(f => string.Equals(f.Path, path, StringComparison.Ordinal));

    /// <summary>
    ///     The snapshot with the calculated attributes added. The vertical distances are the vertical speed times 5
    ///     and 10 seconds: positive when climbing, negative when descending. The radar altitudes add that distance to
    ///     the current radar altitude, so a value of 0 or less means the ground is reached by then at the current
    ///     vertical speed. Attributes whose source has no value are left out; without any the snapshot is returned
    ///     unchanged.
    /// </summary>
    public static TelemetrySnapshot? Overlay(TelemetrySnapshot? snapshot)
    {
        if (snapshot == null || !TryGetNumber(snapshot, VerticalSpeedPath, out double speed))
        {
            return snapshot;
        }

        Dictionary<string, TelemetryValue> values = new(StringComparer.Ordinal)
        {
            [VerticalDistance5Path] = Number(speed * 5),
            [VerticalDistance10Path] = Number(speed * 10)
        };

        if (TryGetNumber(snapshot, RadarAltitudePath, out double radar))
        {
            values[RadarAltitude5Path] = Number(radar + (speed * 5));
            values[RadarAltitude10Path] = Number(radar + (speed * 10));
        }

        return snapshot.WithPart(Part, values);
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
