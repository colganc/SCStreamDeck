using FluentAssertions;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class SmartDialEvaluatorTests
{
    [Fact]
    public void EvaluatesEachPanelAgainstItsOwnRulesAndReturnsTheCenterForTheKeyFace()
    {
        const string speedPath = "vehicle.state.flight.instruments.speed";
        TelemetryDisplaySettings left = new()
        {
            FieldPath = speedPath,
            Rules =
            [
                new TelemetryRule
                {
                    Conditions = [new TelemetryCondition { FieldPath = speedPath, Op = TelemetryRule.OpGreaterThan, Value = "100" }],
                    Text = "LEFT ACTIVE"
                }
            ],
            DefaultRule = new TelemetryRule { Text = "LEFT DEFAULT" }
        };
        TelemetryDisplaySettings center = new()
        {
            FieldPath = speedPath,
            Rules =
            [
                new TelemetryRule
                {
                    Conditions = [new TelemetryCondition { FieldPath = speedPath, Op = TelemetryRule.OpLessThan, Value = "200" }],
                    Text = "CENTER ACTIVE"
                }
            ],
            DefaultRule = new TelemetryRule { Text = "CENTER DEFAULT" }
        };
        TelemetryDisplaySettings right = new()
        {
            FieldPath = speedPath,
            Rules =
            [
                new TelemetryRule
                {
                    Conditions = [new TelemetryCondition { FieldPath = speedPath, Op = TelemetryRule.OpGreaterThan, Value = "200" }],
                    Text = "RIGHT ACTIVE"
                }
            ],
            DefaultRule = new TelemetryRule { Text = "RIGHT DEFAULT" }
        };
        SmartDialEvaluator evaluator = new();
        TelemetrySnapshot snapshot = new(new Dictionary<string, IReadOnlyDictionary<string, TelemetryValue>>
        {
            ["vehicle"] = new Dictionary<string, TelemetryValue>
            {
                [speedPath] = new(TelemetryValueKind.Number, 150)
            }
        });

        TelemetryEvaluation keyFace = evaluator.Evaluate(
            new TelemetryDisplaySettings { SmartDialPanels = new SmartDialPanels { Left = left, Center = center, Right = right } },
            snapshot, TelemetrySchema.Bundled, DateTime.UtcNow);

        keyFace.Text.Should().Be("CENTER ACTIVE");
        evaluator.GetPanel(0).Evaluation.Text.Should().Be("LEFT ACTIVE");
        evaluator.GetPanel(1).Evaluation.Text.Should().Be("CENTER ACTIVE");
        evaluator.GetPanel(2).Evaluation.Text.Should().Be("RIGHT DEFAULT");
        evaluator.GetPanel(0).Evaluation.Match.Index.Should().Be(0);
        evaluator.GetPanel(1).Evaluation.Match.Index.Should().Be(0);
        evaluator.GetPanel(2).Evaluation.Match.Index.Should().Be(-1);
    }

    [Fact]
    public void SmartDialPanels_RoundTripAsThreeIndependentSettingsObjects()
    {
        TelemetryDisplaySettings settings = new()
        {
            SmartDialPanels = new SmartDialPanels
            {
                Left = new TelemetryDisplaySettings { FieldPath = "left.path", DefaultRule = new TelemetryRule { Text = "Left" } },
                Center = new TelemetryDisplaySettings { FieldPath = "center.path", DefaultRule = new TelemetryRule { Text = "Center" } },
                Right = new TelemetryDisplaySettings { FieldPath = "right.path", DefaultRule = new TelemetryRule { Text = "Right" } }
            }
        };

        TelemetryDisplaySettings restored = JObject.FromObject(settings).ToObject<TelemetryDisplaySettings>()!;

        restored.SmartDialPanels!.Left.FieldPath.Should().Be("left.path");
        restored.SmartDialPanels.Center.FieldPath.Should().Be("center.path");
        restored.SmartDialPanels.Right.DefaultRule.Text.Should().Be("Right");
    }
}
