namespace SCStreamDeck.Services.Telemetry;

public enum DistanceAlertState
{
    Off,
    Running,
    Alert
}

/// <summary>
///     What the Distance key shows: the state, the distance travelled since it was started, the target distance and
///     the distance the ship still needs to stop from its current speed (null without a recorded deceleration).
/// </summary>
public readonly record struct DistanceAlertReading(
    DistanceAlertState State, double Meters, double TargetMeters, double? BrakingMeters)
{
    public double RemainingMeters => Math.Max(0, TargetMeters - Meters);
}

/// <summary>
///     Tracks the distance travelled like <see cref="TravelTracker" /> (the speed integrated over time with the
///     trapezoid rule) and, from the deceleration recorded for the current ship, tells when the ship has to start
///     braking to stop at the target distance: that is when the distance travelled plus the stopping distance
///     plus the distance covered in the reaction time (<see cref="ReactionSeconds" />) reaches the target (or the
///     target itself is reached). The state then goes from <see cref="DistanceAlertState.Running" />
///     to <see cref="DistanceAlertState.Alert" />, and back to <see cref="DistanceAlertState.Off" /> as soon as the
///     speed drops below <see cref="AlertEndSpeed" /> (once it was at or above it during the alert), the target
///     distance is reached (when the alert came before it) or the alert lasted as long as asked, whichever happens
///     first. It listens to the telemetry itself while running or alerting, so it keeps counting when the keys
///     are not on the visible page. Shared by all Distance keys with the same target (see
///     <see cref="DistanceAlertTrackers" />).
/// </summary>
public sealed class DistanceAlertTracker(
    TelemetryService telemetry, DecelerationProfileService profiles, LiveSettingsService settings,
    double? targetKm = null) : IDisposable
{
    /// <summary>
    ///     Time a pilot needs to hear the alert and press the brake: the alert comes this many seconds earlier, which
    ///     is the distance covered in that time at the current speed.
    /// </summary>
    public const double ReactionSeconds = 0.5;

    /// <summary>The speed in m/s below which an alert ends: the ship has slowed down enough.</summary>
    public const double AlertEndSpeed = 100;

    private readonly object _gate = new();
    private readonly TelemetryService _telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));
    private readonly DecelerationProfileService _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
    private readonly LiveSettingsService _settings = settings ?? throw new ArgumentNullException(nameof(settings));

    private DistanceAlertState _state;
    private DateTime _alertUtc;
    private bool _alertBeforeTarget;
    private bool _wasFast;
    private double _meters;
    private double? _braking;
    private (DateTime At, double Speed)? _previous;
    private IDisposable? _subscription;

    public void Dispose()
    {
        lock (_gate)
        {
            StopListeningLocked();
        }
    }

    /// <summary>
    ///     The target distance in meters: the one given for this tracker, otherwise the DIST setting of the Setting keys.
    /// </summary>
    public double TargetMeters => (targetKm ?? _settings.Get(LiveSettingsService.DistanceId)) * 1000;

    /// <summary>
    ///     The current values. An alert that lasted <paramref name="maxAlertDuration" /> or longer ends here, which
    ///     switches the state to Off.
    /// </summary>
    public DistanceAlertReading Read(DateTime nowUtc, TimeSpan maxAlertDuration)
    {
        lock (_gate)
        {
            if (_state == DistanceAlertState.Alert && nowUtc - _alertUtc >= maxAlertDuration)
            {
                EndAlertLocked();
            }

            return ReadLocked();
        }
    }

    /// <summary>Starts a run from zero, or switches a running or alerting key off.</summary>
    public DistanceAlertReading Toggle(DateTime nowUtc)
    {
        double? speed = null;
        double density = 0;
        string shipKey = string.Empty;
        if (_telemetry.Snapshot is { } snapshot)
        {
            (speed, density, shipKey) = Read(snapshot);
        }

        return Toggle(nowUtc, speed, density, shipKey);
    }

    internal DistanceAlertReading Toggle(DateTime nowUtc, double? speed, double density, string shipKey, bool listen = true)
    {
        lock (_gate)
        {
            if (_state == DistanceAlertState.Off)
            {
                _state = DistanceAlertState.Running;
                _meters = 0;
                _braking = null;
                _previous = null;
                ObserveLocked(speed, density, shipKey, nowUtc);
                if (_state != DistanceAlertState.Off && listen)
                {
                    _subscription ??= _telemetry.Subscribe(OnTelemetryUpdated);
                }
            }
            else
            {
                _state = DistanceAlertState.Off;
                StopListeningLocked();
            }

            return ReadLocked();
        }
    }

    /// <summary>
    ///     Records the current speed (null = unknown, which ends the current stretch), adds the distance covered since
    ///     the previous sample and raises the alert when braking has to start.
    /// </summary>
    internal void Observe(double? speed, double density, string shipKey, DateTime nowUtc)
    {
        lock (_gate)
        {
            ObserveLocked(speed, density, shipKey, nowUtc);
        }
    }

    private void OnTelemetryUpdated()
    {
        if (_telemetry.Snapshot is not { } snapshot)
        {
            Observe(null, 0, string.Empty, DateTime.UtcNow);
            return;
        }

        (double? speed, double density, string shipKey) = Read(snapshot);
        Observe(speed, density, shipKey, DateTime.UtcNow);
    }

    private static (double? Speed, double Density, string ShipKey) Read(TelemetrySnapshot snapshot)
    {
        double? speed = snapshot.TryGetValue(TravelTracker.SpeedPath, out TelemetryValue read) &&
                        read.Kind == TelemetryValueKind.Number
            ? read.Number
            : null;
        double density = snapshot.TryGetValue(DecelerationProfileService.DensityPath, out TelemetryValue d) &&
                         d.Kind == TelemetryValueKind.Number
            ? d.Number
            : 0;
        return (speed, density, DecelerationProfileService.ShipKey(snapshot));
    }

    private void ObserveLocked(double? speed, double density, string shipKey, DateTime nowUtc)
    {
        if (_state == DistanceAlertState.Off)
        {
            return;
        }

        if (speed is not { } current || !double.IsFinite(current))
        {
            _previous = null;
            _braking = null;
            return;
        }

        current = Math.Max(0, current);
        if (_previous is { } previous)
        {
            // A zero or negative gap (clock moved back) adds nothing; the sample just becomes the new reference.
            TimeSpan gap = nowUtc - previous.At;
            if (gap > TimeSpan.Zero && gap <= TravelTracker.MaxSampleGap)
            {
                _meters += (previous.Speed + current) / 2 * gap.TotalSeconds;
            }
        }

        _previous = (nowUtc, current);
        double target = TargetMeters;

        if (_state == DistanceAlertState.Alert)
        {
            _wasFast |= current >= AlertEndSpeed;
            if ((_wasFast && current < AlertEndSpeed) || (_alertBeforeTarget && _meters >= target))
            {
                EndAlertLocked();
            }

            return;
        }

        _braking = _profiles.Estimate(shipKey, current, density)?.Units;
        if (_meters >= target || (_braking is { } braking && _meters + braking + (current * ReactionSeconds) >= target))
        {
            _state = DistanceAlertState.Alert;
            _alertUtc = nowUtc;
            _alertBeforeTarget = _meters < target;
            _wasFast = current >= AlertEndSpeed;
        }
    }

    private void EndAlertLocked()
    {
        _state = DistanceAlertState.Off;
        StopListeningLocked();
    }

    private DistanceAlertReading ReadLocked() => new(_state, _meters, TargetMeters, _braking);

    private void StopListeningLocked()
    {
        _subscription?.Dispose();
        _subscription = null;
        _previous = null;
    }
}

/// <summary>
///     The <see cref="DistanceAlertTracker" />s of the Distance keys: one per target distance, so keys set to
///     different targets run independently while keys with the same target (or all without one, which follow the
///     DIST setting) share their run.
/// </summary>
public sealed class DistanceAlertTrackers(
    TelemetryService telemetry, DecelerationProfileService profiles, LiveSettingsService settings) : IDisposable
{
    private readonly object _gate = new();
    // Keyed by the target in km; 0 stands for "follow the DIST setting".
    private readonly Dictionary<double, DistanceAlertTracker> _trackers = [];

    public DistanceAlertTracker Get(double? targetKm)
    {
        double key = targetKm ?? 0;
        lock (_gate)
        {
            if (!_trackers.TryGetValue(key, out DistanceAlertTracker? tracker))
            {
                tracker = new DistanceAlertTracker(telemetry, profiles, settings, targetKm);
                _trackers[key] = tracker;
            }

            return tracker;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (DistanceAlertTracker tracker in _trackers.Values)
            {
                tracker.Dispose();
            }

            _trackers.Clear();
        }
    }
}
