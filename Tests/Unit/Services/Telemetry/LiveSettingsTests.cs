using System.Globalization;
using System.Drawing;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using SCStreamDeck.ActionKeys;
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
    public void Defaults_AreTenSecondsAndQuarterFuel()
    {
        LiveSettingsService service = NewService();

        service.CutoffSeconds.Should().Be(10);
        service.HydrogenLevel.Should().Be(25);
        service.QuantumLevel.Should().Be(25);
        service.SoundsEnabled.Should().BeTrue();
        service.Selected.Id.Should().Be(LiveSettingsService.RadarId);
    }

    [Fact]
    public void Names_FitOnAKey()
    {
        LiveSettingsService.Definitions.Select(d => d.Name).Should()
            .Equal("RADAR", "H-FUEL", "Q-FUEL", "O-SPD", "D-SPD", "DIST", "DECEL", "SOUNDS", "GROUP", "UEC").And.OnlyContain(n => n.Length <= 6);
    }

    [Fact]
    public void SpeedSettings_ChangeTheCalculatedCutOffs()
    {
        LiveSettingsService service = NewService();
        service.OverSpeed.Should().Be(200);
        service.DriftSpeed.Should().Be(3);

        while (service.Selected.Id != LiveSettingsService.OverSpeedId)
        {
            service.SelectNext();
        }

        service.Adjust(1);
        service.SelectNext();
        service.Adjust(-1);

        service.Calculated.Should().Be(new CalculatedSettings(10, 25, 25, 250, 2.5));
        Evaluate(new LiveSettingEvaluator(service, LiveSettingAction.Select)).Text.Should().Be("D-SPD\n2.5 m/s");
        Evaluate(new LiveSettingEvaluator(service, LiveSettingAction.Increase)).Text.Should().Be("+0.5 m/s");

        for (int i = 0; i < 40; i++)
        {
            service.Adjust(-1);
        }

        service.DriftSpeed.Should().Be(0.5);
    }

    [Fact]
    public void Adjust_ChangesTheSelectedSettingByOneStepWithinItsLimits()
    {
        LiveSettingsService service = NewService();

        service.Adjust(1).Should().BeTrue();
        service.CutoffSeconds.Should().Be(11);
        service.HydrogenLevel.Should().Be(25);

        for (int i = 0; i < 200; i++)
        {
            service.Adjust(-1);
        }

        service.CutoffSeconds.Should().Be(1);
        service.Adjust(-1).Should().BeFalse();

        for (int i = 0; i < 200; i++)
        {
            service.Adjust(1);
        }

        service.CutoffSeconds.Should().Be(20);
        service.Adjust(1).Should().BeFalse();
    }

    [Fact]
    public void SelectNext_WrapsAroundAndRaisesChanged()
    {
        LiveSettingsService service = NewService();
        int raised = 0;
        service.Changed += () => raised++;

        service.SelectNext();
        service.Selected.Id.Should().Be(LiveSettingsService.HydrogenId);
        raised.Should().Be(1);

        for (int i = 1; i < LiveSettingsService.Definitions.Count; i++)
        {
            service.SelectNext();
        }

        service.Selected.Id.Should().Be(LiveSettingsService.RadarId);
    }

    [Fact]
    public void Sets_HaveTheirOwnSelectionAndShareTheValues()
    {
        LiveSettingsService service = NewService();

        service.SelectNext("flight");
        service.SelectedFor("flight").Id.Should().Be(LiveSettingsService.HydrogenId);
        service.SelectedFor("FLIGHT ").Id.Should().Be(LiveSettingsService.HydrogenId); // name is trimmed, not case sensitive
        service.SelectedFor("ground").Id.Should().Be(LiveSettingsService.RadarId);
        service.Selected.Id.Should().Be(LiveSettingsService.RadarId);

        service.Adjust(1, "flight").Should().BeTrue();
        service.HydrogenLevel.Should().Be(30);
    }

    [Fact]
    public void ConfigureSet_LimitsTheSettingsTheSetCyclesThrough()
    {
        LiveSettingsService service = NewService();
        service.ConfigureSet("flight", [LiveSettingsService.OverSpeedId, LiveSettingsService.SoundsId, "unknown"]);

        service.SelectedFor("flight").Id.Should().Be(LiveSettingsService.OverSpeedId);
        service.SelectNext("flight");
        service.SelectedFor("flight").Id.Should().Be(LiveSettingsService.SoundsId);
        service.SelectNext("flight");
        service.SelectedFor("flight").Id.Should().Be(LiveSettingsService.OverSpeedId);

        service.ConfigureSet("flight", ["unknown"]);
        service.SelectedFor("flight").Id.Should().Be(LiveSettingsService.OverSpeedId);
        service.SelectNext("flight");
        service.SelectedFor("flight").Id.Should().Be(LiveSettingsService.DriftSpeedId);
    }

    [Fact]
    public void FuelLevels_AreInPercentWithStepsOfFive()
    {
        LiveSettingsService service = NewService();
        service.SelectNext();
        service.Adjust(1);
        service.SelectNext();
        service.Adjust(-1);

        service.HydrogenLevel.Should().Be(30);
        service.QuantumLevel.Should().Be(20);

        while (service.Selected.Id != LiveSettingsService.RadarId)
        {
            service.SelectNext();
        }

        Evaluate(new LiveSettingEvaluator(service, LiveSettingAction.Select)).Text.Should().Be("RADAR\n10 s");
        service.SelectNext();
        Evaluate(new LiveSettingEvaluator(service, LiveSettingAction.Select)).Text.Should().Be("H-FUEL\n30%");
    }

    [Fact]
    public void Decel_ShowsItsNameAndRunCountOnTheSelectKeyAndTheActionOnTheOthers()
    {
        LiveSettingsService service = NewService();
        while (service.Selected.Id != LiveSettingsService.DecelId)
        {
            service.SelectNext();
        }

        Evaluate(new LiveSettingEvaluator(service, LiveSettingAction.Select)).Text.Should().Be("DECEL\n0 RUNS");
        Evaluate(new LiveSettingEvaluator(service, LiveSettingAction.Decrease)).Text.Should().Be("CLEAR");
        Evaluate(new LiveSettingEvaluator(service, LiveSettingAction.Increase)).Text.Should().Be("REC");
    }

    [Fact]
    public void Uec_SelectShowsTheSessionChangeAndDecreaseAndIncreaseResetTheCount()
    {
        LiveSettingsService service = NewService();
        UecSessionTracker tracker = new();
        DateTime now = DateTime.UtcNow;
        while (service.Selected.Id != LiveSettingsService.UecId)
        {
            service.SelectNext();
        }

        LiveSettingEvaluator select = new(service, LiveSettingAction.Select, uec: tracker);
        LiveSettingEvaluator decrease = new(service, LiveSettingAction.Decrease, uec: tracker);
        LiveSettingEvaluator increase = new(service, LiveSettingAction.Increase, uec: tracker);

        TelemetryEvaluation Shown(long balance, int seconds)
        {
            TelemetrySnapshot telemetry = new(new Dictionary<string, IReadOnlyDictionary<string, TelemetryValue>>
            {
                ["actor"] = new Dictionary<string, TelemetryValue>
                {
                    [UecSessionTracker.BalancePath] = new(TelemetryValueKind.Number, balance, IsInteger: true)
                }
            });
            TelemetrySnapshot snapshot = TelemetryCalculatedAttributes.Overlay(
                telemetry, null, tracker.Observe(telemetry, now.AddSeconds(seconds))?.Change);
            return select.Evaluate(new TelemetryDisplaySettings(), snapshot, TelemetrySchema.Bundled, now.AddSeconds(seconds));
        }

        Shown(1_000, 0).Text.Should().Be("UEC\n0");
        Shown(3_500, 1).Text.Should().Be("UEC\n2.5k");
        Evaluate(decrease).Text.Should().Be("RESET");
        Evaluate(increase).Text.Should().Be("RESET");
        Evaluate(select).Text.Should().Be("UEC\n—");

        decrease.OnKeyPressed();
        Shown(3_500, 2).Text.Should().Be("UEC\n0");
        Shown(3_000, 3).Text.Should().Be("UEC\n(500)");

        increase.OnKeyPressed();
        Shown(3_000, 4).Text.Should().Be("UEC\n0");
    }

    [Fact]
    public void Group_SelectShowsTheActiveGroupAndDecreaseAndIncreaseSwitchGroups()
    {
        string path = Path.Combine(_directory, "templates", TelemetryTemplateService.BackupFileName);
        LiveSettingsService service = NewService();
        TelemetryTemplateService templates = new(() => path);
        templates.UpdateGroups([new TelemetryTemplateGroup { Id = "g1", Name = "Combat" }, new TelemetryTemplateGroup { Id = "g2", Name = "Mining" }]);
        while (service.Selected.Id != LiveSettingsService.TemplateGroupId)
        {
            service.SelectNext();
        }

        LiveSettingEvaluator select = new(service, LiveSettingAction.Select, templates: templates);
        LiveSettingEvaluator decrease = new(service, LiveSettingAction.Decrease, templates: templates);
        LiveSettingEvaluator increase = new(service, LiveSettingAction.Increase, templates: templates);

        Evaluate(select).Text.Should().Be("GROUP\nDefault");
        Evaluate(increase).Text.Should().Be("NEXT");
        Evaluate(decrease).Text.Should().Be("PREV");

        increase.OnKeyPressed();
        Evaluate(select).Text.Should().Be("GROUP\nCombat");
        decrease.OnKeyPressed();
        decrease.OnKeyPressed();
        Evaluate(select).Text.Should().Be("GROUP\nMining");
    }

    [Fact]
    public void Sounds_AreAToggleThatDecreaseSwitchesOffAndIncreaseOn()
    {
        LiveSettingsService service = NewService();
        while (service.Selected.Id != LiveSettingsService.SoundsId)
        {
            service.SelectNext();
        }

        LiveSettingEvaluator select = new(service, LiveSettingAction.Select);
        LiveSettingEvaluator decrease = new(service, LiveSettingAction.Decrease);
        LiveSettingEvaluator increase = new(service, LiveSettingAction.Increase);

        Evaluate(select).Text.Should().Be("SOUNDS\nON");
        Evaluate(decrease).Text.Should().Be("OFF");
        decrease.OnKeyPressed();
        service.SoundsEnabled.Should().BeFalse();
        Evaluate(select).Text.Should().Be("SOUNDS\nOFF");
        Evaluate(increase).Text.Should().Be("ON");

        service.Adjust(-1).Should().BeFalse();
        increase.OnKeyPressed();
        service.SoundsEnabled.Should().BeTrue();
    }

    [Fact]
    public void ValuesAndTheSelectionOfEverySet_SurviveARestart()
    {
        LiveSettingsService first = NewService();
        first.Adjust(1);
        first.Adjust(1);
        first.SelectNext();
        first.Adjust(-1);
        first.SelectNext("flight");
        first.SelectNext("flight");

        LiveSettingsService second = NewService();

        second.CutoffSeconds.Should().Be(12);
        second.HydrogenLevel.Should().Be(20);
        second.Selected.Id.Should().Be(LiveSettingsService.HydrogenId);
        second.SelectedFor("flight").Id.Should().Be(LiveSettingsService.QuantumId);
        second.SelectedFor("ground").Id.Should().Be(LiveSettingsService.RadarId);
    }

    [Fact]
    public void SavedSelection_FallsBackToTheFirstAllowedSettingAndIgnoresUnknownIds()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(
            Path.Combine(_directory, "live-settings.json"),
            """{"version":1,"values":{},"selected":{"":"gone","flight":"sounds"}}""");
        LiveSettingsService service = NewService();

        service.Selected.Id.Should().Be(LiveSettingsService.RadarId);
        service.ConfigureSet("flight", [LiveSettingsService.OverSpeedId, LiveSettingsService.DriftSpeedId]);
        service.SelectedFor("flight").Id.Should().Be(LiveSettingsService.OverSpeedId);
    }

    [Fact]
    public void Evaluator_SelectShowsTheSettingAndPressingSelectsTheNext()
    {
        LiveSettingsService service = NewService();
        LiveSettingEvaluator evaluator = new(service, LiveSettingAction.Select);

        Evaluate(evaluator).Text.Should().Be("RADAR\n10 s");

        evaluator.OnKeyPressed();

        Evaluate(evaluator).Text.Should().Be("H-FUEL\n25%");
    }

    [Fact]
    public void DialRotationAdjustsByItsTicksAndPressSelectsWithinItsConfiguredSet()
    {
        LiveSettingsService service = NewService();
        LiveSettingEvaluator evaluator = new(service, LiveSettingAction.Select);
        TelemetryDisplaySettings display = new()
        {
            SetName = "flight",
            SettingIds = [LiveSettingsService.RadarId, LiveSettingsService.HydrogenId]
        };

        Evaluate(evaluator, display);
        evaluator.DialFeedback.Should().Be(new LiveSettingDialFeedback("LEFT\n-1 s", "RADAR\n10 s", "RIGHT\n+1 s"));
        evaluator.OnDialRotated(2);
        service.CutoffSeconds.Should().Be(12);
        evaluator.OnDialRotated(-1);
        service.CutoffSeconds.Should().Be(11);
        Evaluate(evaluator, display);
        evaluator.DialFeedback.Center.Should().Be("RADAR\n11 s");

        evaluator.OnKeyPressed();
        service.SelectedFor("flight").Id.Should().Be(LiveSettingsService.HydrogenId);
        Evaluate(evaluator, display);
        evaluator.DialFeedback.Should().Be(new LiveSettingDialFeedback("LEFT\n-5%", "H-FUEL\n25%", "RIGHT\n+5%"));
        evaluator.OnDialRotated(-2);
        service.HydrogenLevel.Should().Be(15);
        service.SelectedFor("flight").Id.Should().Be(LiveSettingsService.HydrogenId);
    }

    [Fact]
    public void DialFeedback_UsesConfiguredBoxTemplatesAndSettingTokens()
    {
        LiveSettingsService service = NewService();
        LiveSettingEvaluator evaluator = new(service, LiveSettingAction.Select);
        TelemetryDisplaySettings display = new()
        {
            Label = "Fuel",
            DialLeftTemplate = "Down {decrease}",
            DialCenterTemplate = "{label}\\n{name}: {value}",
            DialRightTemplate = "{increase} up"
        };

        Evaluate(evaluator, display);

        evaluator.DialFeedback.Should().Be(new LiveSettingDialFeedback(
            "Down -1 s", "Fuel\nRADAR: 10 s", "+1 s up"));
    }

    [Fact]
    public void DialFeedback_FontSamplesUseCurrentValuesAcrossEverySetting()
    {
        LiveSettingEvaluator evaluator = new(
            NewService(), LiveSettingAction.Select, includeDialFontSamples: true);
        TelemetryDisplaySettings display = new()
        {
            DialCenterTemplate = "{name}\\n{value}"
        };

        Evaluate(evaluator, display);

        LiveSettingDialFontSample[] samples = evaluator.DialFeedback.FontSizeSamples!.ToArray();
        samples.Should().HaveCount(LiveSettingsService.Definitions.Count);
        samples.Should().Contain(sample => sample.Center == "O-SPD\n200 m/s");
        samples.Should().Contain(sample => sample.Center == "H-FUEL\n25%");
        samples.Should().NotContain(sample => sample.Center == "O-SPD\n1000 m/s");
    }

    [Fact]
    public void SettingDialPanelFormatTemplateIds_AreSerializedIndependently()
    {
        JObject json = JObject.FromObject(new TelemetryDisplaySettings
        {
            DialLeftFormatTemplateId = "left-style",
            DialCenterFormatTemplateId = "center-style",
            DialRightFormatTemplateId = "right-style"
        });

        json["dialLeftFormatTemplateId"]!.Value<string>().Should().Be("left-style");
        json["dialCenterFormatTemplateId"]!.Value<string>().Should().Be("center-style");
        json["dialRightFormatTemplateId"]!.Value<string>().Should().Be("right-style");
    }

    [Fact]
    public void SettingDialFeedback_RendersExactlyThreeStyledPanelImages()
    {
        JObject payload = SettingDialKey.BuildFeedbackPayload(
            new LiveSettingDialFeedback("LEFT\n-1 s", "RADAR\n10 s", "RIGHT\n+1 s"),
            "#123456", "#abcdef");

        payload.Properties().Select(property => property.Name).Should().BeEquivalentTo("left", "center", "right");
        (string Key, int Width)[] panels = [("left", 61), ("center", 74), ("right", 61)];
        foreach ((string key, int width) in panels)
        {
            string imageData = payload[key]!.Value<string>()!;
            string base64 = imageData[(imageData.IndexOf(',') + 1)..];
            using MemoryStream stream = new(Convert.FromBase64String(base64));
            using Bitmap bitmap = new(stream);

            bitmap.Width.Should().Be(width);
            bitmap.Height.Should().Be(100);
            bitmap.GetPixel(0, 0).ToArgb().Should().Be(ColorTranslator.FromHtml("#abcdef").ToArgb());
        }
    }

    [Fact]
    public void SettingDialFeedback_AppliesEachPanelFormatStyleIndependently()
    {
        JObject payload = SettingDialKey.BuildFeedbackPayload(
            new LiveSettingDialFeedback("LEFT", "CENTER", "RIGHT"),
            new SettingDialPanelStyle("#ff0000", "#101010"),
            new SettingDialPanelStyle("#00ff00", "#202020"),
            new SettingDialPanelStyle("#0000ff", "#303030"));
        (string Key, string Text, string Background)[] panels =
        [
            ("left", "#ff0000", "#101010"),
            ("center", "#00ff00", "#202020"),
            ("right", "#0000ff", "#303030")
        ];

        foreach ((string key, string textColor, string backgroundColor) in panels)
        {
            string imageData = payload[key]!.Value<string>()!;
            string base64 = imageData[(imageData.IndexOf(',') + 1)..];
            using MemoryStream stream = new(Convert.FromBase64String(base64));
            using Bitmap bitmap = new(stream);
            Color expectedText = ColorTranslator.FromHtml(textColor);

            bitmap.GetPixel(0, 0).ToArgb().Should().Be(ColorTranslator.FromHtml(backgroundColor).ToArgb());
            bool containsText = false;
            for (int y = 0; y < bitmap.Height && !containsText; y++)
            {
                for (int x = 0; x < bitmap.Width && !containsText; x++)
                {
                    containsText = bitmap.GetPixel(x, y).ToArgb() == expectedText.ToArgb();
                }
            }

            containsText.Should().BeTrue();
        }
    }

    [Fact]
    public void SettingDialFeedback_UsesPanelDefaultBackgroundsWithoutRuleColors()
    {
        JObject payload = SettingDialKey.BuildFeedbackPayload(
            new LiveSettingDialFeedback("LEFT", "CENTER", "RIGHT"), null, null);
        (string Key, string Background)[] panels =
        [
            ("left", "#000000"),
            ("center", "#303741"),
            ("right", "#000000")
        ];

        foreach ((string key, string background) in panels)
        {
            string imageData = payload[key]!.Value<string>()!;
            string base64 = imageData[(imageData.IndexOf(',') + 1)..];
            using MemoryStream stream = new(Convert.FromBase64String(base64));
            using Bitmap bitmap = new(stream);

            bitmap.GetPixel(0, 0).ToArgb().Should().Be(ColorTranslator.FromHtml(background).ToArgb());
        }
    }

    [Fact]
    public void Evaluator_DecreaseAndIncreaseChangeTheSelectedSettingAndOnlyShowTheChange()
    {
        LiveSettingsService service = NewService();
        LiveSettingEvaluator decrease = new(service, LiveSettingAction.Decrease);
        LiveSettingEvaluator increase = new(service, LiveSettingAction.Increase);

        decrease.OnKeyPressed();
        decrease.OnKeyPressed();
        increase.OnKeyPressed();

        service.CutoffSeconds.Should().Be(9);
        Evaluate(decrease).Text.Should().Be("-1 s");
        Evaluate(increase).Text.Should().Be("+1 s");

        service.SelectNext();
        Evaluate(increase).Text.Should().Be("+5%");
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
                    Conditions = [new TelemetryCondition { FieldPath = "setting.radar", Op = TelemetryRule.OpLessOrEqual, Value = "1" }]
                }
            ]
        };

        Evaluate(evaluator, display).Match.Index.Should().Be(-1);

        for (int i = 0; i < 9; i++)
        {
            service.Adjust(-1);
        }

        TelemetryEvaluation result = Evaluate(evaluator, display);
        result.Match.Index.Should().Be(0);
        result.Text.Should().Be("RADAR min");
    }

    private static TelemetryEvaluation Evaluate(LiveSettingEvaluator evaluator, TelemetryDisplaySettings? display = null) =>
        evaluator.Evaluate(display ?? new TelemetryDisplaySettings(), null, TelemetrySchema.Bundled, DateTime.UtcNow);
}
