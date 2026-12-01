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
    public void Overlay_MultipliesTheVerticalSpeedByTheCutOffSeconds()
    {
        TelemetrySnapshot? result = TelemetryCalculatedAttributes.Overlay(Snapshot(-40));

        result!.TryGetValue(TelemetryCalculatedAttributes.VerticalDistanceClosePath, out TelemetryValue close).Should().BeTrue();
        result.TryGetValue(TelemetryCalculatedAttributes.VerticalDistanceFarPath, out TelemetryValue far).Should().BeTrue();
        close.Number.Should().Be(-200);
        far.Number.Should().Be(-400);
        result.TryGetValue(TelemetryCalculatedAttributes.VerticalSpeedPath, out _).Should().BeTrue();

        TelemetrySnapshot custom = TelemetryCalculatedAttributes.Overlay(Snapshot(-40), 3, 8)!;
        custom.TryGetValue(TelemetryCalculatedAttributes.VerticalDistanceClosePath, out close).Should().BeTrue();
        custom.TryGetValue(TelemetryCalculatedAttributes.VerticalDistanceFarPath, out far).Should().BeTrue();
        close.Number.Should().Be(-120);
        far.Number.Should().Be(-320);
    }

    [Fact]
    public void Overlay_KeepsTheFixedAttributesOfEarlierVersionsWorking()
    {
        TelemetrySnapshot overlaid = TelemetryCalculatedAttributes.Overlay(Snapshot(-40), 3, 8)!;

        overlaid.TryGetValue("calculated.vertical_distance_5s", out TelemetryValue close).Should().BeTrue();
        overlaid.TryGetValue("calculated.vertical_distance_10s", out TelemetryValue far).Should().BeTrue();
        close.Number.Should().Be(-120);
        far.Number.Should().Be(-320);
        TelemetryCalculatedAttributes.Find("calculated.radar_altitude_5s")!.Path
            .Should().Be(TelemetryCalculatedAttributes.RadarAltitudeClosePath);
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
                        new TelemetryCondition { FieldPath = TelemetryCalculatedAttributes.VerticalDistanceClosePath, Op = TelemetryRule.OpLessThan, Value = "-300" }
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

        overlaid.TryGetValue(TelemetryCalculatedAttributes.RadarAltitudeClosePath, out TelemetryValue close).Should().BeTrue();
        overlaid.TryGetValue(TelemetryCalculatedAttributes.RadarAltitudeFarPath, out TelemetryValue far).Should().BeTrue();
        close.Number.Should().Be(-100);
        far.Number.Should().Be(-500);

        TelemetryDisplaySettings settings = new()
        {
            Rules =
            [
                new TelemetryRule
                {
                    Conditions =
                    [
                        new TelemetryCondition { FieldPath = TelemetryCalculatedAttributes.RadarAltitudeClosePath, Op = TelemetryRule.OpLessOrEqual, Value = "0" }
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

        overlaid.TryGetValue(TelemetryCalculatedAttributes.VerticalDistanceClosePath, out _).Should().BeTrue();
        overlaid.TryGetValue(TelemetryCalculatedAttributes.RadarAltitudeClosePath, out _).Should().BeFalse();
    }

    [Fact]
    public void Overlay_ReportsTheFuelInPercentAndItsStatus()
    {
        TelemetrySnapshot Fuel(double hydrogen, double quantum) =>
            TelemetrySnapshot.Empty.WithPart("vehicle", new Dictionary<string, TelemetryValue>
            {
                [TelemetryCalculatedAttributes.HydrogenFuelPath] = new(TelemetryValueKind.Number, hydrogen),
                [TelemetryCalculatedAttributes.QuantumFuelPath] = new(TelemetryValueKind.Number, quantum)
            });

        TelemetrySnapshot overlaid = TelemetryCalculatedAttributes.Overlay(
            Fuel(0.4, 0.4), hydrogen: new FuelLevels(50, 25), quantum: new FuelLevels(30, 10))!;

        overlaid.TryGetValue(TelemetryCalculatedAttributes.HydrogenFuelPercentPath, out TelemetryValue percent).Should().BeTrue();
        percent.Number.Should().BeApproximately(40, 1e-9);
        overlaid.TryGetValue(TelemetryCalculatedAttributes.HydrogenFuelStatusPath, out TelemetryValue hydrogen).Should().BeTrue();
        hydrogen.Text.Should().Be(TelemetryCalculatedAttributes.StatusWarning);
        overlaid.TryGetValue(TelemetryCalculatedAttributes.QuantumFuelStatusPath, out TelemetryValue quantum).Should().BeTrue();
        quantum.Text.Should().Be(TelemetryCalculatedAttributes.StatusOk);

        TelemetryCalculatedAttributes.Overlay(Fuel(0.25, 0.1), hydrogen: new FuelLevels(50, 25), quantum: new FuelLevels(30, 10))!
            .TryGetValue(TelemetryCalculatedAttributes.HydrogenFuelStatusPath, out hydrogen).Should().BeTrue();
        hydrogen.Text.Should().Be(TelemetryCalculatedAttributes.StatusCritical);
    }

    [Fact]
    public void Overlay_OmitsTheFuelStatusWithoutFuelTelemetry()
    {
        TelemetrySnapshot overlaid = TelemetryCalculatedAttributes.Overlay(Snapshot(-10))!;

        overlaid.TryGetValue(TelemetryCalculatedAttributes.HydrogenFuelStatusPath, out _).Should().BeFalse();
    }

    [Fact]
    public void Schema_FindsCalculatedAttributes()
    {
        TelemetrySchema.Bundled.Find(TelemetryCalculatedAttributes.VerticalDistanceFarPath)!.Group.Should().Be("Calculated");
    }
}
