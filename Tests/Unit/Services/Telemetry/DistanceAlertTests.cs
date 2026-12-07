using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class DistanceAlertTests : IDisposable
{
    private static readonly DateTime s_t0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private const string Ship = "ESPR_Talon|SCM";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "sc-distance-" + Guid.NewGuid().ToString("N"));
    private readonly DecelerationProfileService _profiles;
    private readonly LiveSettingsService _settings;
    private readonly DistanceAlertTrackers _trackers;
    private readonly DistanceAlertTracker _tracker;

    public DistanceAlertTests()
    {
        TelemetryService telemetry = new(new IdleSource());
        _profiles = new DecelerationProfileService(telemetry, () => Path.Combine(_directory, "profiles.json"));
        _settings = new LiveSettingsService(() => Path.Combine(_directory, "live-settings.json"));
        _trackers = new DistanceAlertTrackers(telemetry, _profiles, _settings);
        _tracker = _trackers.Get(null);
    }

    public void Dispose()
    {
        _trackers.Dispose();
        _profiles.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    private sealed class IdleSource : ITelemetryStreamSource
    {
        public async IAsyncEnumerable<TelemetrySnapshot> StreamAsync(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            yield break;
        }
    }

    // A recorded run with a constant deceleration of 10 m/sÂ²: stopping from 100 m/s takes 500 m.
    private void RecordRun()
    {
        List<DecelerationSample> samples = [];
        for (double t = 0; t <= 20; t += 0.5)
        {
            samples.Add(new DecelerationSample(s_t0.AddSeconds(t), 200 - (10 * t), 0));
        }

        _profiles.AddRun(Ship, samples);
    }

    private static readonly TimeSpan s_alert = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_long = TimeSpan.FromSeconds(60);

    [Fact]
    public void TheTargetIsTheDistSettingWithADefaultOfTenKilometers()
    {
        _tracker.TargetMeters.Should().Be(10_000);
        LiveSettingsService.Definitions.Single(d => d.Id == LiveSettingsService.DistanceId)
            .Should().Match<LiveSettingDefinition>(d => d.Name == "DIST" && d.Min == 5 && d.Max == 100 && d.Step == 5);
    }

    [Fact]
    public void ItAlertsWhenTheDistanceTravelledPlusTheStoppingDistanceReachesTheTarget()
    {
        RecordRun();
        _tracker.Toggle(s_t0, 100, 0, Ship, false).State.Should().Be(DistanceAlertState.Running);

        _tracker.Observe(100, 0, Ship, s_t0.AddSeconds(4));
        _tracker.Observe(100, 0, Ship, s_t0.AddSeconds(4.9));
        DistanceAlertReading running = _tracker.Read(s_t0.AddSeconds(4.9), s_alert);

        // 100 m/s for 4.9 s: 490 m travelled, still far from the target
        running.State.Should().Be(DistanceAlertState.Running);
        running.BrakingMeters.Should().BeApproximately(500, 10);

        for (int second = 5; second <= 90; second += 5)
        {
            _tracker.Observe(100, 0, Ship, s_t0.AddSeconds(second));
        }

        _tracker.Observe(100, 0, Ship, s_t0.AddSeconds(94)); // 9,400 + 500 m is still short of the 10,000 m target
        _tracker.Read(s_t0.AddSeconds(94), s_alert).State.Should().Be(DistanceAlertState.Running);

        _tracker.Observe(100, 0, Ship, s_t0.AddSeconds(96)); // 9,600 + 500 m
        DistanceAlertReading alert = _tracker.Read(s_t0.AddSeconds(96), s_alert);
        alert.State.Should().Be(DistanceAlertState.Alert);
        alert.Meters.Should().BeApproximately(9_600, 1);
    }

    [Fact]
    public void ItAlertsHalfASecondEarlierToLeaveTimeToReact()
    {
        RecordRun();
        _tracker.Toggle(s_t0, 100, 0, Ship, false);
        for (int second = 5; second <= 90; second += 5)
        {
            _tracker.Observe(100, 0, Ship, s_t0.AddSeconds(second));
        }

        // Without the reaction time the alert would come at 9,500 m (95 s); 0.5 s at 100 m/s is 50 m earlier.
        _tracker.Observe(100, 0, Ship, s_t0.AddSeconds(94.4));
        _tracker.Read(s_t0.AddSeconds(94.4), s_alert).State.Should().Be(DistanceAlertState.Running);

        _tracker.Observe(100, 0, Ship, s_t0.AddSeconds(94.6));
        _tracker.Read(s_t0.AddSeconds(94.6), s_alert).State.Should().Be(DistanceAlertState.Alert);
    }

    [Fact]
    public void WithoutARecordedRunItOnlyAlertsAtTheTarget()
    {
        _tracker.Toggle(s_t0, 1_000, 0, Ship, false);

        _tracker.Observe(1_000, 0, Ship, s_t0.AddSeconds(4));
        _tracker.Observe(1_000, 0, Ship, s_t0.AddSeconds(8));
        _tracker.Read(s_t0.AddSeconds(8), s_alert).Should().Match<DistanceAlertReading>(
            r => r.State == DistanceAlertState.Running && r.BrakingMeters == null);

        _tracker.Observe(1_000, 0, Ship, s_t0.AddSeconds(10)); // 10,000 m
        _tracker.Read(s_t0.AddSeconds(10), s_alert).State.Should().Be(DistanceAlertState.Alert);
    }

    [Fact]
    public void TheAlertEndsAfterTheConfiguredTimeAndTheKeyIsOffAgain()
    {
        _tracker.Toggle(s_t0, 1_000, 0, Ship, false);
        _tracker.Observe(1_000, 0, Ship, s_t0.AddSeconds(4));
        _tracker.Observe(1_000, 0, Ship, s_t0.AddSeconds(8));
        _tracker.Observe(1_000, 0, Ship, s_t0.AddSeconds(10));
        DateTime alertAt = s_t0.AddSeconds(10);

        _tracker.Read(alertAt.AddSeconds(4.9), s_alert).State.Should().Be(DistanceAlertState.Alert);
        _tracker.Read(alertAt.AddSeconds(5), s_alert).State.Should().Be(DistanceAlertState.Off);
        _tracker.Read(alertAt.AddSeconds(6), TimeSpan.FromSeconds(60)).State.Should().Be(DistanceAlertState.Off);
    }

    [Fact]
    public void TheAlertEndsWhenTheSpeedDropsBelowOneHundredMetersPerSecond()
    {
        RecordRun();
        _tracker.Toggle(s_t0, 200, 0, Ship, false);
        for (int second = 4; second <= 40; second += 4)
        {
            _tracker.Observe(200, 0, Ship, s_t0.AddSeconds(second));
        }

        // 200 m/s: the stopping distance is 2,000 m, so the alert comes at about 7,900 m (39.5 s)
        _tracker.Read(s_t0.AddSeconds(40), s_long).State.Should().Be(DistanceAlertState.Alert);

        _tracker.Observe(150, 0, Ship, s_t0.AddSeconds(41));
        _tracker.Read(s_t0.AddSeconds(41), s_long).State.Should().Be(DistanceAlertState.Alert);
        _tracker.Observe(90, 0, Ship, s_t0.AddSeconds(42));
        _tracker.Read(s_t0.AddSeconds(42), s_long).State.Should().Be(DistanceAlertState.Off);
    }

    [Fact]
    public void TheAlertEndsWhenTheTargetDistanceIsReached()
    {
        RecordRun();
        _tracker.Toggle(s_t0, 200, 0, Ship, false);
        for (int second = 4; second <= 40; second += 4)
        {
            _tracker.Observe(200, 0, Ship, s_t0.AddSeconds(second));
        }

        _tracker.Observe(200, 0, Ship, s_t0.AddSeconds(44)); // 8,800 m
        _tracker.Read(s_t0.AddSeconds(44), s_long).State.Should().Be(DistanceAlertState.Alert);
        _tracker.Observe(200, 0, Ship, s_t0.AddSeconds(49)); // 9,800 m
        _tracker.Read(s_t0.AddSeconds(49), s_long).State.Should().Be(DistanceAlertState.Alert);
        _tracker.Observe(200, 0, Ship, s_t0.AddSeconds(50)); // 10,000 m
        _tracker.Read(s_t0.AddSeconds(50), s_long).State.Should().Be(DistanceAlertState.Off);
    }

    [Fact]
    public void ASlowShipKeepsTheAlertUntilTheTimeIsUp()
    {
        _tracker.Toggle(s_t0, 90, 0, Ship, false);
        for (int second = 5; second <= 115; second += 5)
        {
            _tracker.Observe(90, 0, Ship, s_t0.AddSeconds(second));
        }

        _tracker.Read(s_t0.AddSeconds(115), s_long).State.Should().Be(DistanceAlertState.Alert);
        _tracker.Observe(50, 0, Ship, s_t0.AddSeconds(120));
        _tracker.Read(s_t0.AddSeconds(120), s_long).State.Should().Be(DistanceAlertState.Alert);
        _tracker.Read(s_t0.AddSeconds(120), TimeSpan.FromSeconds(5)).State.Should().Be(DistanceAlertState.Off);
    }

    [Fact]
    public void PressingSwitchesItOffAndTheNextPressStartsFromZero()
    {
        _tracker.Toggle(s_t0, 100, 0, Ship, false);
        _tracker.Observe(100, 0, Ship, s_t0.AddSeconds(4));

        _tracker.Toggle(s_t0.AddSeconds(5), 100, 0, Ship, false).State.Should().Be(DistanceAlertState.Off);
        _tracker.Observe(100, 0, Ship, s_t0.AddSeconds(8)); // ignored while off

        DistanceAlertReading restarted = _tracker.Toggle(s_t0.AddSeconds(20), 100, 0, Ship, false);
        restarted.State.Should().Be(DistanceAlertState.Running);
        restarted.Meters.Should().Be(0);
    }

    [Fact]
    public void ATargetOfTheKeyOverridesTheDistSettingAndRunsIndependently()
    {
        DistanceAlertTracker twenty = _trackers.Get(20);
        _trackers.Get(20).Should().BeSameAs(twenty);
        _trackers.Get(null).Should().BeSameAs(_tracker);
        twenty.TargetMeters.Should().Be(20_000);
        _tracker.TargetMeters.Should().Be(10_000);

        twenty.Toggle(s_t0, 100, 0, Ship, false);
        twenty.Read(s_t0, s_alert).State.Should().Be(DistanceAlertState.Running);
        _tracker.Read(s_t0, s_alert).State.Should().Be(DistanceAlertState.Off);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0.0, null)]
    [InlineData(-5.0, null)]
    [InlineData(25.5, 25.5)]
    [InlineData(1e9, TelemetryDisplaySettings.MaxDistanceKm)]
    public void TheTargetOfAKeyMustBePositive(double? configured, double? expected)
    {
        new TelemetryDisplaySettings { DistanceKm = configured }.TargetKm.Should().Be(expected);
    }

    [Fact]
    public void TheEvaluatorShowsTheLooksOfEachState()
    {
        System.Globalization.CultureInfo previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            AssertLooks();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    private void AssertLooks()
    {
        DistanceAlertEvaluator evaluator = new(_trackers);
        TelemetryDisplaySettings display = new()
        {
            AlertSeconds = 5, AlertRule = new TelemetryRule { Text = "Brake {remaining}" }
        };

        TelemetryEvaluation off = evaluator.Evaluate(display, null, TelemetrySchema.Bundled, s_t0);
        off.Text.Should().Be("Distance\n10.0 km");
        off.Disabled.Should().BeFalse();

        _tracker.Toggle(s_t0, 1_000, 0, Ship, false);
        evaluator.Evaluate(display, null, TelemetrySchema.Bundled, s_t0).Text.Should().Be("Running\n10.0 km");

        _tracker.Observe(1_000, 0, Ship, s_t0.AddSeconds(4));
        _tracker.Observe(1_000, 0, Ship, s_t0.AddSeconds(8));
        _tracker.Observe(1_000, 0, Ship, s_t0.AddSeconds(10));
        TelemetryEvaluation alert = evaluator.Evaluate(display, null, TelemetrySchema.Bundled, s_t0.AddSeconds(11));
        alert.Text.Should().Be("Brake 0 m");

        evaluator.Evaluate(display, null, TelemetrySchema.Bundled, s_t0.AddSeconds(16)).Text.Should().Be("Distance\n10.0 km");
    }
}
