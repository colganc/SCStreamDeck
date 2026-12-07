using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Alerts when the ship has to start braking to stop at a target distance. Pressing it starts counting the
///     distance travelled, using the recorded deceleration of the ship; it then shows an alert for a set time and
///     switches off. Rules, images, flash and sounds work as on the other telemetry keys.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.jarex985.scstreamdeck.distancealert")]
public sealed class DistanceAlertKey(SDConnection connection, InitialPayload payload)
    : TelemetryDisplayKeyBase(connection, payload, new DistanceAlertEvaluator(ServiceLocator.GetService<DistanceAlertTrackers>()));
