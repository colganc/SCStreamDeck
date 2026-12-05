using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Shows the setting that can currently be changed in real time (for example the close radar altitude cut-off)
///     and its value; pressing it selects the next setting. The Setting Decrease and Setting Increase keys change
///     the selected setting.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.jarex985.scstreamdeck.settingselect")]
public sealed class SettingSelectKey(SDConnection connection, InitialPayload payload)
    : TelemetryDisplayKeyBase(connection, payload,
        new LiveSettingEvaluator(
            ServiceLocator.GetService<LiveSettingsService>(), LiveSettingAction.Select,
            ServiceLocator.GetService<DecelerationProfileService>(),
            ServiceLocator.GetService<TelemetryTemplateService>(),
            ServiceLocator.GetService<UecSessionTracker>()));
