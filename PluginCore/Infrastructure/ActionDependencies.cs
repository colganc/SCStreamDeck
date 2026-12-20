using SCStreamDeck.Services.Audio;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Keybinding;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.UI;
using SCStreamDeck.Services.VJoy;

namespace SCStreamDeck.Infrastructure;

/// <summary>
///     Central place for resolving StreamDeck action dependencies.
///     StreamDeck-Tools actions are reflection-constructed, so constructor injection is not available.
///     Keep ServiceLocator usage contained here.
/// </summary>
internal static class ActionDependencies
{
    public static SCActionBaseDependencies ForSCActionBase() => new(
        ServiceLocator.GetService<InitializationService>(),
        ServiceLocator.GetService<KeybindingService>(),
        ServiceLocator.GetService<AudioPlayerService>());

    public static ControlPanelKeyDependencies ForControlPanelKey() => new(
        ServiceLocator.GetService<InitializationService>(),
        ServiceLocator.GetService<StateService>(),
        ServiceLocator.GetService<ThemeService>(),
        ServiceLocator.GetService<IKeybindingsJsonCache>(),
        ServiceLocator.GetService<TelemetryPassphraseSettings>());

    public static TelemetryKeyDependencies ForTelemetryDisplayKey() => new(
        ServiceLocator.GetService<TelemetryService>(),
        ServiceLocator.GetService<ITelemetrySchemaProvider>(),
        ServiceLocator.GetService<TelemetryTemplateService>(),
        ServiceLocator.GetService<TelemetryFlagService>(),
        ServiceLocator.GetService<LiveSettingsService>(),
        ServiceLocator.GetService<VJoyService>(),
        ServiceLocator.GetService<TemplateGroupRuleService>(),
        ServiceLocator.GetService<UecSessionTracker>(),
        ServiceLocator.GetService<TelemetryPassphraseSettings>(),
        ServiceLocator.GetService<TelemetryGameActionService>());

    public static ConfigKeyDependencies ForConfigKey() => new(
        ServiceLocator.GetService<TelemetryTemplateService>(),
        ServiceLocator.GetService<TelemetryFlagService>(),
        ServiceLocator.GetService<TemplateGroupRuleService>(),
        ServiceLocator.GetService<ITelemetrySchemaProvider>(),
        ServiceLocator.GetService<VJoyService>());

    public static TelemetryDebugKeyDependencies ForTelemetryDebugKey() => new(
        ServiceLocator.GetService<TelemetryService>(),
        ServiceLocator.GetService<TelemetryDebugRecorder>());
}

internal sealed record TelemetryDebugKeyDependencies(TelemetryService Telemetry, TelemetryDebugRecorder Recorder);

internal sealed record ConfigKeyDependencies(
    TelemetryTemplateService Templates,
    TelemetryFlagService Flags,
    TemplateGroupRuleService GroupRules,
    ITelemetrySchemaProvider Schemas,
    VJoyService VJoy);

internal sealed record TelemetryKeyDependencies(
    TelemetryService Telemetry,
    ITelemetrySchemaProvider Schemas,
    TelemetryTemplateService Templates,
    TelemetryFlagService Flags,
    LiveSettingsService LiveSettings,
    VJoyService VJoy,
    TemplateGroupRuleService GroupRules,
    UecSessionTracker Uec,
    TelemetryPassphraseSettings Passphrases,
    TelemetryGameActionService GameActions);

internal sealed record SCActionBaseDependencies(
    InitializationService InitializationService,
    KeybindingService KeybindingService,
    AudioPlayerService AudioPlayerService);

internal sealed class ControlPanelKeyDependencies
{
    public ControlPanelKeyDependencies(
        InitializationService initializationService,
        StateService stateService,
        ThemeService themeService,
        IKeybindingsJsonCache keybindingsJsonCache,
        TelemetryPassphraseSettings passphrases)
    {
        ArgumentNullException.ThrowIfNull(initializationService);
        ArgumentNullException.ThrowIfNull(stateService);
        ArgumentNullException.ThrowIfNull(themeService);
        ArgumentNullException.ThrowIfNull(keybindingsJsonCache);
        ArgumentNullException.ThrowIfNull(passphrases);

        InitializationService = initializationService;
        StateService = stateService;
        ThemeService = themeService;
        KeybindingsJsonCache = keybindingsJsonCache;
        Passphrases = passphrases;
    }

    public InitializationService InitializationService { get; }
    public StateService StateService { get; }
    public ThemeService ThemeService { get; }
    public IKeybindingsJsonCache KeybindingsJsonCache { get; }
    public TelemetryPassphraseSettings Passphrases { get; }
}
