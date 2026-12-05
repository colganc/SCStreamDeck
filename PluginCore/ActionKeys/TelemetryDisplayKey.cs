using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Shows one telemetry attribute; rules compare that attribute.
///     Deprecated: the Smart Key does the same and more.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.jarex985.scstreamdeck.telemetrydisplay")]
public sealed class TelemetryDisplayKey : TelemetryDisplayKeyBase
{
    [ExcludeFromCodeCoverage]
    public TelemetryDisplayKey(SDConnection connection, InitialPayload payload)
        : base(connection, payload, new RuleKeyEvaluator(false)) =>
        MarkAsDeprecated("Telemetry Display", payload);
}
