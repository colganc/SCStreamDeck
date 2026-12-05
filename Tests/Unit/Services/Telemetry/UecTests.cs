using System.Globalization;
using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class UecTests
{
    private static readonly DateTime s_t0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static TelemetrySnapshot Balance(double value) => new(new Dictionary<string, IReadOnlyDictionary<string, TelemetryValue>>
    {
        ["actor"] = new Dictionary<string, TelemetryValue>
        {
            [UecSessionTracker.BalancePath] = new(TelemetryValueKind.Number, value, IsInteger: true)
        }
    });

    private static TelemetryEvaluation Evaluate(
        RuleKeyEvaluator evaluator, UecSessionTracker tracker, double? balance, TimeSpan at,
        TelemetryDisplaySettings? settings = null)
    {
        // The same steps the key performs before evaluating.
        TelemetrySnapshot? telemetry = balance is { } b ? Balance(b) : null;
        TelemetrySnapshot snapshot = TelemetryCalculatedAttributes.Overlay(
            telemetry, null, tracker.Observe(telemetry, s_t0 + at)?.Change);
        return evaluator.Evaluate(settings ?? new TelemetryDisplaySettings(), snapshot, TelemetrySchema.Bundled, s_t0 + at);
    }

    private static TelemetryDisplaySettings Settings(string text, params TelemetryRule[] rules) => new()
    {
        DefaultRule = new TelemetryRule { Text = text },
        Rules = [.. rules]
    };

    [Theory]
    [InlineData(0, "0")]
    [InlineData(999, "999")]
    [InlineData(1000, "1k")]
    [InlineData(1234, "1.2k")]
    [InlineData(12_500, "12.5k")]
    [InlineData(999_949, "999.9k")]
    [InlineData(999_950, "1m")]
    [InlineData(1_000_000, "1m")]
    [InlineData(1_500_000, "1.5m")]
    [InlineData(1_234_567, "1.23m")]
    [InlineData(1_250_000_000, "1.25b")]
    [InlineData(-5, "(5)")]
    [InlineData(-1234, "(1.2k)")]
    [InlineData(-1_250_000, "(1.25m)")]
    public void FormatAccounting_AbbreviatesBigAmountsAndBracketsNegatives(long amount, string expected)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            TelemetryTextFormatter.FormatAccounting(amount).Should().Be(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Tracker_CountsFromTheFirstBalanceAndRestartsOnReset()
    {
        UecSessionTracker tracker = new();

        tracker.Observe(1000, s_t0)!.Value.Change.Should().Be(0);
        tracker.Observe(1500, s_t0.AddSeconds(1))!.Value.Should().Be(new UecReading(1500, 500));
        tracker.Observe(900, s_t0.AddSeconds(2))!.Value.Change.Should().Be(-100);

        tracker.Reset();

        tracker.Observe(900, s_t0.AddSeconds(3))!.Value.Change.Should().Be(0);
        tracker.Observe(950, s_t0.AddSeconds(4))!.Value.Change.Should().Be(50);
    }

    [Fact]
    public void Tracker_ResetBeforeAnyBalanceStartsAtTheNextOne()
    {
        UecSessionTracker tracker = new();

        tracker.Reset();

        tracker.Observe((long?)null, s_t0).Should().BeNull();
        tracker.Observe(700, s_t0.AddSeconds(1))!.Value.Change.Should().Be(0);
    }

    [Fact]
    public void Tracker_StartsANewSessionAfterALongGapButNotAfterABriefOne()
    {
        UecSessionTracker tracker = new();
        tracker.Observe(1000, s_t0);

        tracker.Observe(1100, s_t0.AddSeconds(30))!.Value.Change.Should().Be(100);
        tracker.Observe(5000, s_t0.AddSeconds(30) + UecSessionTracker.SessionGap + TimeSpan.FromSeconds(1))!.Value.Change
            .Should().Be(0);
    }

    [Fact]
    public void AdvancedKey_ShowsBalanceAndColoredChangeLine()
    {
        RuleKeyEvaluator evaluator = new(true);
        UecSessionTracker tracker = new();
        TelemetryDisplaySettings settings = Settings("{uec_balance}\\n{uec_change}");

        TelemetryEvaluation start = Evaluate(evaluator, tracker, 10_000, TimeSpan.Zero, settings);
        TelemetryEvaluation gain = Evaluate(evaluator, tracker, 12_000, TimeSpan.FromSeconds(1), settings);
        TelemetryEvaluation loss = Evaluate(evaluator, tracker, 9_000, TimeSpan.FromSeconds(2), settings);

        start.Text.Split('\n').Should().Equal("10k", "0");
        start.LineColors.Should().BeNull();

        gain.Text.Split('\n')[1].Should().Be("2k");
        gain.LineColors.Should().Equal(null, RuleKeyEvaluator.GainColor);

        loss.Text.Split('\n')[1].Should().Be("(1k)");
        loss.LineColors.Should().Equal(null, RuleKeyEvaluator.LossColor);
    }

    [Fact]
    public void AdvancedKey_ResetRestartsTheChange()
    {
        RuleKeyEvaluator evaluator = new(true);
        UecSessionTracker tracker = new();
        TelemetryDisplaySettings settings = Settings("{uec_change}");
        Evaluate(evaluator, tracker, 1_000, TimeSpan.Zero, settings);
        Evaluate(evaluator, tracker, 3_000, TimeSpan.FromSeconds(1), settings).LineColors.Should().NotBeNull();

        tracker.Reset();

        TelemetryEvaluation after = Evaluate(evaluator, tracker, 3_000, TimeSpan.FromSeconds(2), settings);
        after.Text.Should().Be("0");
        after.LineColors.Should().BeNull();
    }

    [Fact]
    public void AdvancedKey_WithoutDataShowsPlaceholders()
    {
        TelemetryEvaluation result = Evaluate(
            new RuleKeyEvaluator(true), new UecSessionTracker(), null, TimeSpan.Zero, Settings("{uec_balance}\\n{uec_change}"));

        result.Text.Should().Be("—\n—");
        result.LineColors.Should().BeNull();
    }

    [Fact]
    public void AdvancedKey_RulesCanTestTheChangeAndPrintItAsAField()
    {
        RuleKeyEvaluator evaluator = new(true);
        UecSessionTracker tracker = new();
        TelemetryDisplaySettings settings = Settings(
            "{value:actor.state.uec_balance}",
            new TelemetryRule
            {
                Conditions = [new TelemetryCondition
                {
                    FieldPath = TelemetryCalculatedAttributes.UecChangePath, Op = TelemetryRule.OpLessThan, Value = "0"
                }],
                Text = "LOST\\n{value:calculated.uec_change}"
            });

        Evaluate(evaluator, tracker, 1_000, TimeSpan.Zero, settings).Match.Index.Should().Be(-1);

        TelemetryEvaluation lost = Evaluate(evaluator, tracker, 950, TimeSpan.FromSeconds(1), settings);
        lost.Match.Index.Should().Be(0);
        lost.Text.Should().Be("LOST\n(50)");
        lost.LineColors.Should().Equal(null, RuleKeyEvaluator.LossColor);
    }

    [Fact]
    public void PressAction_UecResetIsALocalActionAndSurvivesNullFromTheInspector()
    {
        TelemetryRule rule = Newtonsoft.Json.JsonConvert.DeserializeObject<TelemetryRule>(
            """{"actions":[{"uecReset":true},{"function":null,"uecReset":null}]}""")!;

        IReadOnlyList<TelemetryPressAction> actions = rule.GetPressActions();

        actions.Should().ContainSingle().Which.IsUecResetAction.Should().BeTrue();
        actions[0].IsLocalAction.Should().BeTrue();
    }
}
