using System.Globalization;
using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class LiveSettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "sc-live-settings-" + Guid.NewGuid().ToString("N"));
    private readonly CultureInfo _previousCulture = CultureInfo.CurrentCulture;

    public LiveSettingsTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _previousCulture;
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    private LiveSettingsService NewService() => new(() => Path.Combine(_directory, "live-settings.json"));

    [Fact]
    public void Defaults_ReplaceTheFixedFiveAndTenSeconds()
    {
        LiveSettingsService service = NewService();

        service.CloseSeconds.Should().Be(5);
        service.FarSeconds.Should().Be(10);
        service.Selected.Id.Should().Be(LiveSettingsService.RadarCloseId);
    }

    [Fact]
    public void Adjust_ChangesTheSelectedSettingByOneStepWithinItsLimits()
    {
        LiveSettingsService service = NewService();

        service.Adjust(1).Should().BeTrue();
        service.CloseSeconds.Should().Be(6);
        service.FarSeconds.Should().Be(10);

        service.SelectNext();
        service.Selected.Id.Should().Be(LiveSettingsService.RadarFarId);
        service.Adjust(-1).Should().BeTrue();
        service.FarSeconds.Should().Be(9);

        for (int i = 0; i < 20; i++)
        {
            service.Adjust(-1);
        }

        service.FarSeconds.Should().Be(1);
        service.Adjust(-1).Should().BeFalse();
    }

    [Fact]
    public void SelectNext_WrapsAroundAndRaisesChanged()
    {
        LiveSettingsService service = NewService();
        int raised = 0;
        service.Changed += () => raised++;

        service.SelectNext();
        service.SelectNext();
        service.Selected.Id.Should().Be(LiveSettingsService.HydrogenWarningId);
        raised.Should().Be(2);

        for (int i = 2; i < LiveSettingsService.Definitions.Count; i++)
        {
            service.SelectNext();
        }

        service.Selected.Id.Should().Be(LiveSettingsService.RadarCloseId);
    }

    [Fact]
    public void FuelLevels_AreInPercentWithStepsOfFive()
    {
        LiveSettingsService service = NewService();

        service.HydrogenFuel.Should().Be(new FuelLevels(50, 25));
        service.QuantumFuel.Should().Be(new FuelLevels(50, 25));

        service.SelectNext();
        service.SelectNext();
        service.Adjust(-1);

        service.HydrogenFuel.Should().Be(new FuelLevels(45, 25));
        new LiveSettingEvaluator(service, LiveSettingAction.Select).Evaluate(
            new TelemetryDisplaySettings(), null, TelemetrySchema.Bundled, DateTime.UtcNow).Text.Should().Be("Hydrogen warn\n45%");
    }

    [Fact]
    public void Sounds_AreAToggleThatDecreaseSwitchesOffAndIncreaseOn()
    {
        LiveSettingsService service = NewService();
        service.SoundsEnabled.Should().BeTrue();
        for (int i = 0; i < 6; i++)
        {
            service.SelectNext();
        }

        LiveSettingEvaluator decrease = new(service, LiveSettingAction.Decrease);
        LiveSettingEvaluator increase = new(service, LiveSettingAction.Increase);

        Evaluate(decrease).Text.Should().Be("Off\nOn");
        decrease.OnKeyPressed();
        service.SoundsEnabled.Should().BeFalse();
        Evaluate(increase).Text.Should().Be("On\nOff");

        service.Adjust(-1).Should().BeFalse();
        increase.OnKeyPressed();
        service.SoundsEnabled.Should().BeTrue();
    }

    [Fact]
    public void Values_SurviveARestart()
    {
        LiveSettingsService first = NewService();
        first.Adjust(1);
        first.Adjust(1);
        first.SelectNext();
        first.Adjust(-1);

        LiveSettingsService second = NewService();

        second.CloseSeconds.Should().Be(7);
        second.FarSeconds.Should().Be(9);
        second.Selected.Id.Should().Be(LiveSettingsService.RadarCloseId);
    }

    [Fact]
    public void Evaluator_SelectShowsTheSettingAndPressingSelectsTheNext()
    {
        LiveSettingsService service = NewService();
        LiveSettingEvaluator evaluator = new(service, LiveSettingAction.Select);

        Evaluate(evaluator).Text.Should().Be("Radar close\n5 s");

        evaluator.OnKeyPressed();

        Evaluate(evaluator).Text.Should().Be("Radar far\n10 s");
    }

    [Fact]
    public void Evaluator_DecreaseAndIncreaseChangeTheSelectedSetting()
    {
        LiveSettingsService service = NewService();
        LiveSettingEvaluator decrease = new(service, LiveSettingAction.Decrease);
        LiveSettingEvaluator increase = new(service, LiveSettingAction.Increase);

        decrease.OnKeyPressed();
        decrease.OnKeyPressed();
        increase.OnKeyPressed();

        service.CloseSeconds.Should().Be(4);
        Evaluate(decrease).Text.Should().Be("-1 s\n4 s");
        Evaluate(increase).Text.Should().Be("+1 s\n4 s");
    }

    [Fact]
    public void Evaluator_RulesCanTestTheSettings()
    {
        LiveSettingsService service = NewService();
        LiveSettingEvaluator evaluator = new(service, LiveSettingAction.Select);
        TelemetryDisplaySettings display = new()
        {
            Rules =
            [
                new TelemetryRule
                {
                    Text = "{name} min",
                    Conditions = [new TelemetryCondition { FieldPath = "setting.radar_far", Op = TelemetryRule.OpLessOrEqual, Value = "1" }]
                }
            ]
        };

        Evaluate(evaluator, display).Match.Index.Should().Be(-1);

        service.SelectNext();
        for (int i = 0; i < 9; i++)
        {
            service.Adjust(-1);
        }

        TelemetryEvaluation result = Evaluate(evaluator, display);
        result.Match.Index.Should().Be(0);
        result.Text.Should().Be("Radar far min");
    }

    private static TelemetryEvaluation Evaluate(LiveSettingEvaluator evaluator, TelemetryDisplaySettings? display = null) =>
        evaluator.Evaluate(display ?? new TelemetryDisplaySettings(), null, TelemetrySchema.Bundled, DateTime.UtcNow);
}
