using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryCalculatedAttributesTests
{
    private static TelemetrySnapshot Snapshot(double verticalSpeed) =>
        TelemetrySnapshot.Empty.WithPart("vehicle", new Dictionary<string, TelemetryValue>
        {
            [TelemetryCalculatedAttributes.VerticalSpeedPath] = new(TelemetryValueKind.Number, verticalSpeed)
        });

    [Fact]
    public void Overlay_MultipliesTheVerticalSpeedByFiveAndTenSeconds()
    {
        TelemetrySnapshot? result = TelemetryCalculatedAttributes.Overlay(Snapshot(-40));

        result!.TryGetValue(TelemetryCalculatedAttributes.VerticalDistance5Path, out TelemetryValue five).Should().BeTrue();
        result.TryGetValue(TelemetryCalculatedAttributes.VerticalDistance10Path, out TelemetryValue ten).Should().BeTrue();
        five.Number.Should().Be(-200);
        ten.Number.Should().Be(-400);
        result.TryGetValue(TelemetryCalculatedAttributes.VerticalSpeedPath, out _).Should().BeTrue();
    }

    [Fact]
    public void Overlay_AddsNothingWithoutAVerticalSpeed()
    {
        TelemetryCalculatedAttributes.Overlay(null).Should().BeNull();

        TelemetrySnapshot empty = TelemetrySnapshot.Empty;
        TelemetryCalculatedAttributes.Overlay(empty).Should().BeSameAs(empty);
    }

    [Fact]
    public void Overlay_CombinesWithTheRadarAltitudeInRules()
    {
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty.WithPart("vehicle", new Dictionary<string, TelemetryValue>
        {
            [TelemetryCalculatedAttributes.VerticalSpeedPath] = new(TelemetryValueKind.Number, -80),
            ["vehicle.state.flight.instruments.radar_altitude"] = new(TelemetryValueKind.Number, 300)
        });
        TelemetrySnapshot overlaid = TelemetryCalculatedAttributes.Overlay(snapshot)!;

        TelemetryDisplaySettings settings = new()
        {
            Rules =
            [
                new TelemetryRule
                {
                    Conditions =
                    [
                        new TelemetryCondition { FieldPath = "vehicle.state.flight.instruments.radar_altitude", Op = TelemetryRule.OpLessThan, Value = "500" },
                        new TelemetryCondition { FieldPath = TelemetryCalculatedAttributes.VerticalDistance5Path, Op = TelemetryRule.OpLessThan, Value = "-300" }
                    ]
                }
            ]
        };

        TelemetryRuleMatch match = TelemetryRuleEvaluator.EvaluateWithResolver(
            settings, path => overlaid.TryGetValue(path, out TelemetryValue v) ? v : null);

        match.Index.Should().Be(0);
    }

    [Fact]
    public void Overlay_ProjectsTheRadarAltitudeAndCrashRulesNeedOneCondition()
    {
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty.WithPart("vehicle", new Dictionary<string, TelemetryValue>
        {
            [TelemetryCalculatedAttributes.VerticalSpeedPath] = new(TelemetryValueKind.Number, -80),
            [TelemetryCalculatedAttributes.RadarAltitudePath] = new(TelemetryValueKind.Number, 300)
        });
        TelemetrySnapshot overlaid = TelemetryCalculatedAttributes.Overlay(snapshot)!;

        overlaid.TryGetValue(TelemetryCalculatedAttributes.RadarAltitude5Path, out TelemetryValue five).Should().BeTrue();
        overlaid.TryGetValue(TelemetryCalculatedAttributes.RadarAltitude10Path, out TelemetryValue ten).Should().BeTrue();
        five.Number.Should().Be(-100);
        ten.Number.Should().Be(-500);

        TelemetryDisplaySettings settings = new()
        {
            Rules =
            [
                new TelemetryRule
                {
                    Conditions =
                    [
                        new TelemetryCondition { FieldPath = TelemetryCalculatedAttributes.RadarAltitude5Path, Op = TelemetryRule.OpLessOrEqual, Value = "0" }
                    ]
                }
            ]
        };

        TelemetryRuleEvaluator.EvaluateWithResolver(
            settings, path => overlaid.TryGetValue(path, out TelemetryValue v) ? v : null).Index.Should().Be(0);
    }

    [Fact]
    public void Overlay_OmitsTheRadarAltitudesWithoutARadarAltitude()
    {
        TelemetrySnapshot overlaid = TelemetryCalculatedAttributes.Overlay(Snapshot(-10))!;

        overlaid.TryGetValue(TelemetryCalculatedAttributes.VerticalDistance5Path, out _).Should().BeTrue();
        overlaid.TryGetValue(TelemetryCalculatedAttributes.RadarAltitude5Path, out _).Should().BeFalse();
    }

    [Fact]
    public void Schema_FindsCalculatedAttributes()
    {
        TelemetrySchema.Bundled.Find(TelemetryCalculatedAttributes.VerticalDistance10Path)!.Group.Should().Be("Calculated");
    }
}
