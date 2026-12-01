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

        result!.TryGetValue(TelemetryCalculatedAttributes.VerticalDistancePath, out TelemetryValue distance).Should().BeTrue();
        distance.Number.Should().Be(-400);
        result.TryGetValue(TelemetryCalculatedAttributes.VerticalSpeedPath, out _).Should().BeTrue();

        TelemetrySnapshot custom = TelemetryCalculatedAttributes.Overlay(Snapshot(-40), new CalculatedSettings(CutoffSeconds: 3));
        custom.TryGetValue(TelemetryCalculatedAttributes.VerticalDistancePath, out distance).Should().BeTrue();
        distance.Number.Should().Be(-120);
    }

    [Fact]
    public void Overlay_KeepsTheAttributesOfEarlierVersionsWorking()
    {
        TelemetrySnapshot overlaid = TelemetryCalculatedAttributes.Overlay(Snapshot(-40), new CalculatedSettings(CutoffSeconds: 3));

        foreach (string legacy in new[]
                 {
                     "calculated.vertical_distance_5s", "calculated.vertical_distance_10s",
                     "calculated.vertical_distance_close", "calculated.vertical_distance_far"
                 })
        {
            overlaid.TryGetValue(legacy, out TelemetryValue value).Should().BeTrue();
            value.Number.Should().Be(-120);
        }

        TelemetryCalculatedAttributes.Find("calculated.radar_altitude_5s")!.Path
            .Should().Be(TelemetryCalculatedAttributes.RadarAltitudeCutoffPath);
        TelemetryCalculatedAttributes.Find("calculated.radar_altitude_far")!.Path
            .Should().Be(TelemetryCalculatedAttributes.RadarAltitudeCutoffPath);
    }

    [Fact]
    public void Overlay_HasNoNumbersWithoutTelemetryButTheCutOffsAreUnavailable()
    {
        foreach (TelemetrySnapshot? snapshot in new[] { null, TelemetrySnapshot.Empty })
        {
            TelemetrySnapshot result = TelemetryCalculatedAttributes.Overlay(snapshot);

            result.TryGetValue(TelemetryCalculatedAttributes.VerticalDistancePath, out _).Should().BeFalse();
            result.TryGetValue(TelemetryCalculatedAttributes.HydrogenFuelPercentPath, out _).Should().BeFalse();
            foreach (string path in new[]
                     {
                         TelemetryCalculatedAttributes.RadarCutoffPath, TelemetryCalculatedAttributes.HydrogenFuelLowPath,
                         TelemetryCalculatedAttributes.QuantumFuelLowPath, TelemetryCalculatedAttributes.OverSpeedPath,
                         TelemetryCalculatedAttributes.DriftPath
                     })
            {
                result.TryGetValue(path, out TelemetryValue value).Should().BeTrue();
                value.Text.Should().Be(TelemetryCalculatedAttributes.Unavailable);
                TelemetryCalculatedAttributes.IsUnavailable(value).Should().BeTrue();
            }
        }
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
                        new TelemetryCondition { FieldPath = TelemetryCalculatedAttributes.VerticalDistancePath, Op = TelemetryRule.OpLessThan, Value = "-300" }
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

        overlaid.TryGetValue(TelemetryCalculatedAttributes.RadarAltitudeCutoffPath, out TelemetryValue radar).Should().BeTrue();
        radar.Number.Should().Be(-500);

        TelemetryDisplaySettings settings = new()
        {
            Rules =
            [
                new TelemetryRule
                {
                    Conditions =
                    [
                        new TelemetryCondition { FieldPath = TelemetryCalculatedAttributes.RadarAltitudeCutoffPath, Op = TelemetryRule.OpLessOrEqual, Value = "0" }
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

        overlaid.TryGetValue(TelemetryCalculatedAttributes.VerticalDistancePath, out _).Should().BeTrue();
        overlaid.TryGetValue(TelemetryCalculatedAttributes.RadarAltitudeCutoffPath, out _).Should().BeFalse();
    }

    [Fact]
    public void Overlay_ReportsTheFuelInPercentAndWhetherItIsLow()
    {
        TelemetrySnapshot Fuel(double hydrogen, double quantum) =>
            TelemetrySnapshot.Empty.WithPart("vehicle", new Dictionary<string, TelemetryValue>
            {
                [TelemetryCalculatedAttributes.HydrogenFuelPath] = new(TelemetryValueKind.Number, hydrogen),
                [TelemetryCalculatedAttributes.QuantumFuelPath] = new(TelemetryValueKind.Number, quantum)
            });

        TelemetrySnapshot overlaid = TelemetryCalculatedAttributes.Overlay(
            Fuel(0.4, 0.2), new CalculatedSettings(HydrogenLevel: 30, QuantumLevel: 25));

        overlaid.TryGetValue(TelemetryCalculatedAttributes.HydrogenFuelPercentPath, out TelemetryValue percent).Should().BeTrue();
        percent.Number.Should().BeApproximately(40, 1e-9);
        overlaid.TryGetValue(TelemetryCalculatedAttributes.HydrogenFuelLowPath, out TelemetryValue hydrogen).Should().BeTrue();
        hydrogen.Text.Should().Be(TelemetryCalculatedAttributes.Off);
        overlaid.TryGetValue(TelemetryCalculatedAttributes.QuantumFuelLowPath, out TelemetryValue quantum).Should().BeTrue();
        quantum.Text.Should().Be(TelemetryCalculatedAttributes.On);

        TelemetryCalculatedAttributes.Overlay(Fuel(0.3, 0.2), new CalculatedSettings(HydrogenLevel: 30))
            .TryGetValue(TelemetryCalculatedAttributes.HydrogenFuelLowPath, out hydrogen).Should().BeTrue();
        hydrogen.Text.Should().Be(TelemetryCalculatedAttributes.On);
    }

    [Fact]
    public void Overlay_FuelLowIsUnavailableWithoutFuelTelemetry()
    {
        TelemetrySnapshot overlaid = TelemetryCalculatedAttributes.Overlay(Snapshot(-10));

        overlaid.TryGetValue(TelemetryCalculatedAttributes.HydrogenFuelLowPath, out TelemetryValue low).Should().BeTrue();
        low.Text.Should().Be(TelemetryCalculatedAttributes.Unavailable);
    }

    private static TelemetrySnapshot Speed(double speed) =>
        TelemetrySnapshot.Empty.WithPart("vehicle", new Dictionary<string, TelemetryValue>
        {
            [TelemetryCalculatedAttributes.SpeedPath] = new(TelemetryValueKind.Number, speed)
        });

    private static string State(TelemetrySnapshot snapshot, string path, CalculatedSettings? settings = null)
    {
        TelemetryCalculatedAttributes.Overlay(snapshot, settings).TryGetValue(path, out TelemetryValue value).Should().BeTrue();
        return value.Text;
    }

    [Theory]
    [InlineData(199.9, "OFF")]
    [InlineData(200, "ON")]
    [InlineData(350, "ON")]
    public void Overlay_OverSpeedIsOnFromTheCutOffSpeed(double speed, string expected) =>
        State(Speed(speed), TelemetryCalculatedAttributes.OverSpeedPath).Should().Be(expected);

    [Fact]
    public void Overlay_OverSpeedFollowsTheSetting()
    {
        State(Speed(150), TelemetryCalculatedAttributes.OverSpeedPath, new CalculatedSettings(OverSpeed: 150)).Should().Be("ON");
        State(Speed(150), TelemetryCalculatedAttributes.OverSpeedPath, new CalculatedSettings(OverSpeed: 160)).Should().Be("OFF");
    }

    [Theory]
    [InlineData(0, "OFF")]
    [InlineData(0.09, "OFF")]
    [InlineData(0.1, "ON")]
    [InlineData(3, "ON")]
    [InlineData(3.01, "OFF")]
    public void Overlay_DriftIsOnBetweenTheMinimumAndTheDriftSpeed(double speed, string expected) =>
        State(Speed(speed), TelemetryCalculatedAttributes.DriftPath).Should().Be(expected);

    [Fact]
    public void Overlay_DriftUpperBoundFollowsTheSetting() =>
        State(Speed(4.5), TelemetryCalculatedAttributes.DriftPath, new CalculatedSettings(DriftSpeed: 5)).Should().Be("ON");

    [Fact]
    public void Overlay_OverSpeedAndDriftAreUnavailableWithoutASpeed()
    {
        State(Snapshot(-10), TelemetryCalculatedAttributes.OverSpeedPath).Should().Be("UNAVAILABLE");
        State(Snapshot(-10), TelemetryCalculatedAttributes.DriftPath).Should().Be("UNAVAILABLE");
    }

    [Fact]
    public void Overlay_RadarCutOffIsOnWhenTheGroundIsReachedWithinTheCutOff()
    {
        TelemetrySnapshot Flight(double radar, double verticalSpeed) =>
            TelemetrySnapshot.Empty.WithPart("vehicle", new Dictionary<string, TelemetryValue>
            {
                [TelemetryCalculatedAttributes.RadarAltitudePath] = new(TelemetryValueKind.Number, radar),
                [TelemetryCalculatedAttributes.VerticalSpeedPath] = new(TelemetryValueKind.Number, verticalSpeed)
            });

        State(Flight(300, -30), TelemetryCalculatedAttributes.RadarCutoffPath).Should().Be("ON");
        State(Flight(301, -30), TelemetryCalculatedAttributes.RadarCutoffPath).Should().Be("OFF");
        State(Flight(0, 0), TelemetryCalculatedAttributes.RadarCutoffPath).Should().Be("OFF");
        State(Snapshot(-30), TelemetryCalculatedAttributes.RadarCutoffPath).Should().Be("UNAVAILABLE");
    }

    [Fact]
    public void Rules_CanTestForUnavailableAndItDoesNotCountAsTelemetry()
    {
        TelemetryDisplaySettings settings = new()
        {
            Rules =
            [
                new TelemetryRule
                {
                    Conditions =
                    [
                        new TelemetryCondition { FieldPath = TelemetryCalculatedAttributes.OverSpeedPath, Op = TelemetryRule.OpEquals, Value = "UNAVAILABLE" }
                    ]
                }
            ]
        };
        TelemetryDisplaySettings other = new()
        {
            Rules =
            [
                new TelemetryRule
                {
                    Conditions =
                    [
                        new TelemetryCondition { FieldPath = TelemetryCalculatedAttributes.OverSpeedPath, Op = TelemetryRule.OpEquals, Value = "ON" }
                    ]
                }
            ]
        };
        TelemetrySnapshot overlaid = TelemetryCalculatedAttributes.Overlay(null);
        Func<string, TelemetryValue?> resolve = path => overlaid.TryGetValue(path, out TelemetryValue v) ? v : null;

        TelemetryRuleEvaluator.EvaluateWithResolver(settings, resolve).Index.Should().Be(0);
        TelemetryRuleMatch noMatch = TelemetryRuleEvaluator.EvaluateWithResolver(other, resolve);
        noMatch.Index.Should().Be(-1);
        noMatch.HasData.Should().BeFalse();
    }

    [Fact]
    public void Schema_FindsCalculatedAttributes()
    {
        TelemetrySchema.Bundled.Find(TelemetryCalculatedAttributes.VerticalDistancePath)!.Group.Should().Be("Calculated");
    }
}
