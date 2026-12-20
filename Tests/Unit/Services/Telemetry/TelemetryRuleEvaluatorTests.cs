using FluentAssertions;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.VJoy;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryRuleEvaluatorTests
{
    private static TelemetryValue Number(double n) => new(TelemetryValueKind.Number, n);

    private static TelemetryRule Rule(string op, string? value, string? value2 = null, string? text = null,
        string? function = null) =>
        new() { Op = op, Value = value, Value2 = value2, Text = text, Function = function };

    [Fact]
    public void AdvancedKeyWithoutRules_AsksForRulesOnlyWhenTheDefaultRuleIsBlank()
    {
        RuleKeyEvaluator evaluator = new(advanced: true);
        TelemetrySchema schema = TelemetrySchema.Bundled;

        evaluator.Evaluate(new TelemetryDisplaySettings(), null, schema, DateTime.UtcNow)
            .Text.Should().Be("Add\nrules");

        TelemetryDisplaySettings withDefault = new() { DefaultRule = new TelemetryRule { Text = "Hello" } };
        evaluator.Evaluate(withDefault, null, schema, DateTime.UtcNow).Text.Should().Be("Hello");
    }

    [Fact]
    public void ReadsTelemetry_IsFalseWithoutAttributesAndForFlagOnlyConditions()
    {
        TelemetryRuleEvaluator.ReadsTelemetry(new TelemetryDisplaySettings()).Should().BeFalse();

        TelemetryDisplaySettings flagOnly = new()
        {
            Rules = [new TelemetryRule { Conditions = [new TelemetryCondition { FieldPath = TelemetryFlagService.PathPrefix + "x" }] }]
        };
        TelemetryRuleEvaluator.ReadsTelemetry(flagOnly).Should().BeFalse();

        TelemetryDisplaySettings vjoyOnly = new()
        {
            Rules = [new TelemetryRule { Conditions = [new TelemetryCondition { FieldPath = VJoyService.AxisPath(1, "x") }] }]
        };
        TelemetryRuleEvaluator.ReadsTelemetry(vjoyOnly).Should().BeFalse();

        TelemetryRuleEvaluator.ReadsTelemetry(new TelemetryDisplaySettings { FieldPath = "ship.speed" }).Should().BeTrue();
        TelemetryDisplaySettings condition = new()
        {
            Rules = [new TelemetryRule { Conditions = [new TelemetryCondition { FieldPath = "ship.speed" }] }]
        };
        TelemetryRuleEvaluator.ReadsTelemetry(condition).Should().BeTrue();
    }

    [Fact]
    public void FirstMatchingRuleWins()
    {
        TelemetryDisplaySettings settings = new()
        {
            Rules = [Rule("lt", "25", text: "critical"), Rule("lt", "50", text: "low")],
            DefaultRule = new TelemetryRule { Text = "ok" }
        };

        TelemetryRuleEvaluator.Evaluate(settings, Number(10)).Rule.Text.Should().Be("critical");
        TelemetryRuleEvaluator.Evaluate(settings, Number(30)).Rule.Text.Should().Be("low");

        TelemetryRuleMatch fallback = TelemetryRuleEvaluator.Evaluate(settings, Number(80));
        fallback.Rule.Text.Should().Be("ok");
        fallback.Index.Should().Be(-1);
        fallback.HasData.Should().BeTrue();
    }

    [Fact]
    public void WithoutData_OnlyTheDefaultRuleApplies()
    {
        TelemetryDisplaySettings settings = new()
        {
            Rules = [Rule("lt", "25", function: "v_toggle_lights")],
            DefaultRule = new TelemetryRule { Text = "n/a" }
        };

        TelemetryRuleMatch match = TelemetryRuleEvaluator.Evaluate(settings, null);

        match.Rule.Text.Should().Be("n/a");
        match.HasData.Should().BeFalse();
    }

    [Theory]
    [InlineData("lt", "5", null, 4.9, true)]
    [InlineData("lt", "5", null, 5.0, false)]
    [InlineData("lte", "5", null, 5.0, true)]
    [InlineData("gt", "5", null, 5.1, true)]
    [InlineData("gte", "5", null, 5.0, true)]
    [InlineData("eq", "5", null, 5.0, true)]
    [InlineData("neq", "5", null, 5.0, false)]
    [InlineData("between", "10", "20", 15.0, true)]
    [InlineData("between", "20", "10", 10.0, true)]
    [InlineData("between", "10", "20", 21.0, false)]
    [InlineData("lt", "2,5", null, 2.0, true)]
    [InlineData("lt", "abc", null, 1.0, false)]
    [InlineData("between", "1", "", 1.0, false)]
    public void NumericOperators(string op, string value, string? value2, double actual, bool expected)
    {
        TelemetryRuleEvaluator.Matches(Rule(op, value, value2), Number(actual)).Should().Be(expected);
    }

    [Theory]
    [InlineData("eq", "true", true, true)]
    [InlineData("eq", "true", false, false)]
    [InlineData("neq", "true", false, true)]
    [InlineData("eq", "maybe", true, false)]
    public void BooleanOperators(string op, string value, bool actual, bool expected)
    {
        TelemetryValue value1 = new(TelemetryValueKind.Boolean, Boolean: actual);

        TelemetryRuleEvaluator.Matches(Rule(op, value), value1).Should().Be(expected);
    }

    [Fact]
    public void EnumOperators_CompareProtoNamesIgnoringCase()
    {
        TelemetryValue seated = new(TelemetryValueKind.Enum, Text: "ACTOR_LOCOMOTION_STATE_SEATED");

        TelemetryRuleEvaluator.Matches(Rule("eq", "actor_locomotion_state_seated"), seated).Should().BeTrue();
        TelemetryRuleEvaluator.Matches(Rule("neq", "ACTOR_LOCOMOTION_STATE_EVA"), seated).Should().BeTrue();
        TelemetryRuleEvaluator.Matches(Rule("lt", "1"), seated).Should().BeFalse();
    }

    [Theory]
    [InlineData("contains", "gate", true)]
    [InlineData("contains", " GATE ", true)]
    [InlineData("contains", "Port Olisar", true)]
    [InlineData("contains", "tower", false)]
    [InlineData("contains", "", false)]
    [InlineData("ncontains", "tower", true)]
    [InlineData("ncontains", "gate", false)]
    [InlineData("ncontains", "", false)]
    public void TextContains_IsACaseInsensitiveSearchOfTheValue(string op, string value, bool expected)
    {
        TelemetryValue text = new(TelemetryValueKind.Text, Text: "Port Olisar Gate 3");

        TelemetryRuleEvaluator.Matches(Rule(op, value), text).Should().Be(expected);
    }
}

public sealed class TelemetryAdvancedRuleTests
{
    [Fact]
    public void PressActions_PreferTheListOverTheSingleFunction()
    {
        TelemetryRule rule = new()
        {
            Function = "v_toggle_lights",
            Actions =
            [
                new TelemetryPressAction { Function = "v_toggle_landing_system", DelayMs = 100 },
                new TelemetryPressAction { Function = "  " },
                new TelemetryPressAction { Function = "v_toggle_vtol" }
            ]
        };

        rule.GetPressActions().Select(a => a.Function).Should().Equal("v_toggle_landing_system", "v_toggle_vtol");
    }

    [Fact]
    public void PressActions_FallBackToTheSingleFunctionOrNothing()
    {
        new TelemetryRule { Function = "v_toggle_lights" }.GetPressActions()
            .Should().ContainSingle().Which.Function.Should().Be("v_toggle_lights");
        new TelemetryRule { GameAction = "v_toggle_lights", HoldMs = 500 }.GetPressActions()
            .Should().ContainSingle().Which.Should().BeEquivalentTo(new TelemetryPressAction
            {
                GameAction = "v_toggle_lights",
                HoldMs = 500
            });
        new TelemetryRule { Actions = [new TelemetryPressAction()] }.GetPressActions().Should().BeEmpty();
        new TelemetryRule().GetPressActions().Should().BeEmpty();
    }

    [Fact]
    public void PressActions_KeepTelemetryActionsAndRejectEmptyOnes()
    {
        TelemetryRule rule = new()
        {
            Actions =
            [
                new TelemetryPressAction { GameAction = "v_toggle_lights", HoldMs = 250 },
                new TelemetryPressAction { GameAction = " " }
            ]
        };

        rule.GetPressActions().Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new TelemetryPressAction
            {
                GameAction = "v_toggle_lights",
                HoldMs = 250
            });
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData(-5, 0)]
    [InlineData(250, 250)]
    [InlineData(10_000_000, TelemetryPressAction.MaxDelayMs)]
    public void PressActionDelay_IsClamped(int? delay, int expected) =>
        new TelemetryPressAction { DelayMs = delay }.EffectiveDelayMs.Should().Be(expected);

    private static TelemetryCondition Cond(string path, string op, string? value, string? value2 = null) =>
        new() { FieldPath = path, Op = op, Value = value, Value2 = value2 };

    private static Func<string, TelemetryValue?> Values(bool? landed, double? fuel) => path => path switch
    {
        "landed" when landed is { } l => new TelemetryValue(TelemetryValueKind.Boolean, Boolean: l),
        "fuel" when fuel is { } f => new TelemetryValue(TelemetryValueKind.Number, f),
        _ => null
    };

    private static TelemetryDisplaySettings LandedAndLowFuel(string? match = null) => new()
    {
        Rules =
        [
            new TelemetryRule
            {
                Text = "REFUEL",
                Match = match,
                Conditions = [Cond("landed", "eq", "true"), Cond("fuel", "lt", "20")]
            }
        ],
        DefaultRule = new TelemetryRule { Text = "ok" }
    };

    [Theory]
    [InlineData(true, 10.0, true)]
    [InlineData(true, 50.0, false)]
    [InlineData(false, 10.0, false)]
    public void AllConditionsMustHold(bool landed, double fuel, bool expected)
    {
        TelemetryRuleMatch match = TelemetryRuleEvaluator.EvaluateWithResolver(LandedAndLowFuel(), Values(landed, fuel));

        (match.Index == 0).Should().Be(expected);
        match.HasData.Should().BeTrue();
    }

    [Theory]
    [InlineData(true, 50.0, true)]
    [InlineData(false, 10.0, true)]
    [InlineData(false, 50.0, false)]
    public void AnyModeNeedsOneCondition(bool landed, double fuel, bool expected)
    {
        TelemetryRuleMatch match = TelemetryRuleEvaluator.EvaluateWithResolver(LandedAndLowFuel("any"), Values(landed, fuel));

        (match.Index == 0).Should().Be(expected);
    }

    [Fact]
    public void ConditionOnAttributeWithoutDataIsFalse()
    {
        TelemetryRuleMatch ship = TelemetryRuleEvaluator.EvaluateWithResolver(LandedAndLowFuel(), Values(null, null));
        TelemetryRuleMatch partial = TelemetryRuleEvaluator.EvaluateWithResolver(LandedAndLowFuel(), Values(true, null));

        ship.Index.Should().Be(-1);
        ship.HasData.Should().BeFalse();
        partial.Index.Should().Be(-1);
        partial.HasData.Should().BeTrue();
    }

    [Fact]
    public void SimpleAndAdvancedRulesCanBeMixed()
    {
        TelemetryDisplaySettings settings = new()
        {
            FieldPath = "fuel",
            Rules =
            [
                new TelemetryRule { Op = "lt", Value = "5", Text = "empty" },
                new TelemetryRule { Text = "landed", Conditions = [Cond("landed", "eq", "true")] }
            ]
        };

        TelemetryRuleEvaluator.EvaluateWithResolver(settings, Values(true, 2)).Rule.Text.Should().Be("empty");
        TelemetryRuleEvaluator.EvaluateWithResolver(settings, Values(true, 80)).Rule.Text.Should().Be("landed");
    }

    [Fact]
    public void Apply_ReplacesFieldTokens()
    {
        string text = TelemetryTextFormatter.Apply("Fuel {value:fuel} / {VALUE:speed}", "x", "y", path => $"<{path}>");

        text.Should().Be("Fuel <fuel> / <speed>");
        TelemetryTextFormatter.Apply("{value:fuel}", "x", "y").Should().Be("{value:fuel}");
    }
}

public sealed class TelemetryTextFormatterTests
{
    [Theory]
    [InlineData(false, null, 12.345, "12.3")]
    [InlineData(true, null, 12345, "12,345")]
    [InlineData(false, 0, 12.6, "13")]
    [InlineData(false, 2, 12.345, "12.35")]
    public void FormatValue_AppliesDecimals(bool integer, int? decimals, double number, string expected)
    {
        TelemetryValue value = new(TelemetryValueKind.Number, number, IsInteger: integer);

        string text = TelemetryTextFormatter.FormatValue(value, decimals);

        text.Should().Be(expected);
    }

    [Theory]
    [InlineData(100_000, null, "100k")]
    [InlineData(100_000_000, null, "100m")]
    [InlineData(1_500_000, null, "1.5m")]
    [InlineData(1_234_567, 1, "1.2m")]
    [InlineData(1_234_567_890, null, "1.23b")]
    [InlineData(999_999, null, "1m")]
    [InlineData(-250_000, null, "-250k")]
    [InlineData(999, null, "999")]
    public void FormatValue_AbbreviatesWithOrderOfMagnitudeSuffix(double number, int? decimals, string expected)
    {
        TelemetryValue value = new(TelemetryValueKind.Number, number, IsInteger: true);

        TelemetryTextFormatter.FormatValue(value, decimals, abbreviate: true).Should().Be(expected);
    }

    [Fact]
    public void FormatValue_WithoutData_ShowsPlaceholder() =>
        TelemetryTextFormatter.FormatValue(null, null).Should().Be(TelemetryTextFormatter.NoDataText);

    [Fact]
    public void Abbreviate_ChangesTheTextButRulesTestTheOriginalNumber()
    {
        const string path = "vehicle.state.flight.instruments.speed";
        TelemetrySnapshot snapshot = new(new Dictionary<string, IReadOnlyDictionary<string, TelemetryValue>>
        {
            ["vehicle"] = new Dictionary<string, TelemetryValue> { [path] = new(TelemetryValueKind.Number, 250_000) }
        });
        TelemetryDisplaySettings settings = new()
        {
            FieldPath = path,
            Abbreviate = true,
            Rules =
            [
                new TelemetryRule { Op = "gt", Value = "200000", Text = "{value}" },
                new TelemetryRule { Op = "lt", Value = "1000", Text = "small" }
            ]
        };

        TelemetryEvaluation result = new RuleKeyEvaluator(advanced: false)
            .Evaluate(settings, snapshot, TelemetrySchema.Bundled, DateTime.UtcNow);

        result.Text.Should().Be("250k");
        result.Match.Index.Should().Be(0);
    }

    [Fact]
    public void Apply_ReplacesTokensAndLiteralNewlines()
    {
        TelemetryTextFormatter.Apply("{label}\\n{value} kPa", "Pressure", "12.3").Should().Be("Pressure\n12.3 kPa");
        TelemetryTextFormatter.Apply(null, "Pressure", "12.3").Should().Be("Pressure\n12.3");
    }
}
