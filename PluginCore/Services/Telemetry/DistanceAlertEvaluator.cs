namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     Distance key: pressing it starts counting the distance travelled (like the Travel key) and the key shows the
///     <b>Running</b> look. When the ship has to start braking to stop at the target distance (the key's own target,
///     or else the DIST setting of the Setting keys), taking the recorded deceleration of the ship into account, it shows the <b>Alert</b> look until
///     the speed drops below 100 m/s, the target distance is reached or the configured maximum time has passed,
///     and then goes back to the <b>Off</b> look, which is the default. Pressing the key while it
///     runs or alerts switches it off. The <b>Unavailable</b> rules replace the looks while one of them matches; an
///     unavailable key does nothing when pressed. Texts can use {state}, {distance} (travelled), {remaining},
///     {target} and {brake} (the distance the ship needs to stop now); rules can test the pseudo attributes
///     <see cref="StatePath" />, <see cref="MetersPath" />, <see cref="RemainingPath" /> and
///     <see cref="TargetPath" /> besides any telemetry attribute.
/// </summary>
public sealed class DistanceAlertEvaluator(DistanceAlertTrackers trackers)
    : ITelemetryKeyEvaluator, ITelemetryKeyTimeDriven, ITelemetryKeyPressHandler
{
    public const string StatePath = "distance.state";
    public const string MetersPath = "distance.meters";
    public const string RemainingPath = "distance.remaining";
    public const string TargetPath = "distance.target";

    public const string StateOff = "OFF";
    public const string StateRunning = "RUNNING";
    public const string StateAlert = "ALERT";

    public const string UnavailableText = "Unavailable";

    private const string DefaultLabel = "Distance";

    private readonly DistanceAlertTrackers _trackers = trackers ?? throw new ArgumentNullException(nameof(trackers));

    // The tracker for the target of the latest settings; a key is always evaluated before it is pressed.
    private DistanceAlertTracker? _tracker;

    private DistanceAlertTracker Tracker => _tracker ??= _trackers.Get(null);

    public void OnKeyPressed() => Tracker.Toggle(DateTime.UtcNow);

    public TelemetryEvaluation Evaluate(
        TelemetryDisplaySettings display, TelemetrySnapshot? snapshot, TelemetrySchema schema, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(display);

        _tracker = _trackers.Get(display.TargetKm);
        DistanceAlertReading reading = Tracker.Read(nowUtc, display.AlertDuration);
        bool active = reading.State != DistanceAlertState.Off;

        TelemetryValue stateValue = new(
            TelemetryValueKind.Enum, Text: StateName(reading.State), DisplayText: reading.State.ToString());
        TelemetryValue targetValue = new(TelemetryValueKind.Number, reading.TargetMeters);
        TelemetryValue? metersValue = active ? new TelemetryValue(TelemetryValueKind.Number, reading.Meters) : null;
        TelemetryValue? remainingValue = active
            ? new TelemetryValue(TelemetryValueKind.Number, reading.RemainingMeters)
            : null;

        TelemetryValue? Resolve(string path) => path switch
        {
            StatePath => stateValue,
            MetersPath => metersValue,
            RemainingPath => remainingValue,
            TargetPath => targetValue,
            _ => snapshot != null && snapshot.TryGetValue(path, out TelemetryValue other) ? other : null
        };

        // The rules say when the key is unavailable: the first matching one gives its look.
        TelemetryRuleMatch unavailable = TelemetryRuleEvaluator.EvaluateWithPrimary(display, null, Resolve);
        bool disabled = unavailable.Index >= 0;
        TelemetryRuleMatch match;
        string defaultText;
        if (disabled)
        {
            match = unavailable;
            defaultText = UnavailableText;
        }
        else
        {
            // The offset of a look's index behind the unavailable rules makes the sound of a look play once when it
            // becomes the active one.
            (TelemetryRule rule, int offset, defaultText) = reading.State switch
            {
                DistanceAlertState.Running => (display.RunningRule, 1, "Running\n{remaining}"),
                DistanceAlertState.Alert => (display.AlertRule, 2, "BRAKE\n{remaining}"),
                _ => (display.OffRule, 0, "{label}\n{target}")
            };
            match = new TelemetryRuleMatch(rule ?? new TelemetryRule(), display.Rules.Count + offset, true);
        }

        string noData = TelemetryTextFormatter.NoDataText;
        string distance = active ? Format(reading.Meters) : noData;
        string remaining = active ? Format(reading.RemainingMeters) : noData;
        string target = Format(reading.TargetMeters);
        string brake = reading.State == DistanceAlertState.Running && reading.BrakingMeters is { } braking
            ? Format(braking)
            : noData;
        string label = string.IsNullOrWhiteSpace(display.Label) ? DefaultLabel : display.Label;
        string template = string.IsNullOrEmpty(match.Rule.Text) ? defaultText : match.Rule.Text;

        Dictionary<string, string> tokens = new(StringComparer.OrdinalIgnoreCase)
        {
            ["distance"] = distance, ["remaining"] = remaining, ["target"] = target, ["brake"] = brake,
            ["state"] = reading.State.ToString()
        };
        string text = TelemetryTextFormatter.Apply(
            template, label, remaining,
            path => TelemetryTextFormatter.FormatValue(Resolve(path), display.Decimals, display.Abbreviate),
            tokens);

        return new TelemetryEvaluation(match, text, Disabled: disabled);
    }

    private static string Format(double meters) => TelemetryTextFormatter.FormatDistance(meters, 1);

    private static string StateName(DistanceAlertState state) => state switch
    {
        DistanceAlertState.Running => StateRunning,
        DistanceAlertState.Alert => StateAlert,
        _ => StateOff
    };
}
