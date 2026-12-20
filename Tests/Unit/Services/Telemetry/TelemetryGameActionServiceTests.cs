using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryGameActionServiceTests
{
    [Fact]
    public void BuildRequest_OmitsHoldForTap()
    {
        Sc.Game.Telemetry.V1.TriggerGameActionRequest request =
            TelemetryGameActionService.BuildRequest(" v_toggle_lights ", null);

        request.ActionName.Should().Be("v_toggle_lights");
        request.HasHoldMs.Should().BeFalse();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(TelemetryGameActionService.MaxHoldMs)]
    public void BuildRequest_UsesRequestedHoldDuration(int holdMs)
    {
        Sc.Game.Telemetry.V1.TriggerGameActionRequest request =
            TelemetryGameActionService.BuildRequest("v_invoke_ping", holdMs);

        request.ActionName.Should().Be("v_invoke_ping");
        request.HasHoldMs.Should().BeTrue();
        request.HoldMs.Should().Be((uint)holdMs);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(TelemetryGameActionService.MaxHoldMs + 1)]
    public void BuildRequest_RejectsOutOfRangeHoldDuration(int holdMs) =>
        FluentActions.Invoking(() => TelemetryGameActionService.BuildRequest("v_invoke_ping", holdMs))
            .Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    public void BuildRequest_RejectsEmptyActionName() =>
        FluentActions.Invoking(() => TelemetryGameActionService.BuildRequest(" ", null))
            .Should().Throw<ArgumentException>();
}
