using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Raises the setting selected with the Setting Select key by one step (for example one second of the radar
///     altitude cut-off) and shows the new value.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.jarex985.scstreamdeck.settingincrease")]
public sealed class SettingIncreaseKey(SDConnection connection, InitialPayload payload)
    : TelemetryDisplayKeyBase(connection, payload,
        new LiveSettingEvaluator(
            ServiceLocator.GetService<LiveSettingsService>(), LiveSettingAction.Increase,
            ServiceLocator.GetService<DecelerationProfileService>(),
            ServiceLocator.GetService<TelemetryTemplateService>(),
            ServiceLocator.GetService<UecSessionTracker>()));
