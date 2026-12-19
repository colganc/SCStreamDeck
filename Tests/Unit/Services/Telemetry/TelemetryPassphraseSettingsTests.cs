using FluentAssertions;
using Grpc.Core;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryPassphraseSettingsTests
{
    [Fact]
    public void TryNormalize_TrimsBlankAndAcceptsPrintableAscii()
    {
        TelemetryPassphraseSettings.TryNormalize("  pilot phrase \n", out string? normalized, out string? error)
            .Should().BeTrue();
        normalized.Should().Be("pilot phrase");
        error.Should().BeNull();

        TelemetryPassphraseSettings.TryNormalize(" \t ", out normalized, out error).Should().BeTrue();
        normalized.Should().BeNull();
        error.Should().BeNull();
    }

    [Fact]
    public void TryNormalize_RejectsNonAsciiControlAndExcessiveLength()
    {
        TelemetryPassphraseSettings.TryNormalize("pilot-vänguard", out _, out _).Should().BeFalse();
        TelemetryPassphraseSettings.TryNormalize("pilot\u0007x", out _, out _).Should().BeFalse();
        TelemetryPassphraseSettings.TryNormalize(new string('a', 129), out _, out _).Should().BeFalse();
        TelemetryPassphraseSettings.TryNormalize(new string('a', 128), out _, out _).Should().BeTrue();
    }

    [Fact]
    public void CreateHeaders_UsesBearerAuthorizationOnlyWhenConfigured()
    {
        Metadata headers = GrpcTelemetryStreamSource.CreateHeaders("pilot phrase");
        headers.GetValue("authorization").Should().Be("Bearer pilot phrase");
        GrpcTelemetryStreamSource.CreateHeaders(null).Should().BeEmpty();
    }

}
