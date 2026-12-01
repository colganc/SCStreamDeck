using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Opens a web page in the browser when pressed, for example the wiki page of the ship you are flying: the
///     address can contain the ship's name, class and manufacturer. Rules, images, colors, flash and sounds work as
///     on the other telemetry keys.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.jarex985.scstreamdeck.weblink")]
public sealed class WebLinkKey(SDConnection connection, InitialPayload payload)
    : TelemetryDisplayKeyBase(connection, payload, new WebLinkEvaluator());
