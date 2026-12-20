using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Common;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.VJoy;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Shared behavior of the telemetry display keys. Ordered rules map telemetry values to text, image and colors,
///     and each rule can optionally run a keybinding action when the key is pressed while that rule is active.
///     The simple key tests one attribute; the Smart Key lets each rule combine conditions on several attributes.
/// </summary>
public abstract class TelemetryDisplayKeyBase : SCActionBase
{
    private static readonly TimeSpan s_minRenderInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan s_tapDuration = TimeSpan.FromMilliseconds(50);

    private readonly object _gate = new();
    private readonly CancellationTokenSource _lifetime = new();
    private int _sequenceRunning;
    private readonly ITelemetryKeyEvaluator _evaluator;
    private readonly TelemetryKeyRenderer _renderer = new();
    private readonly TelemetryService _telemetry;
    private readonly ITelemetrySchemaProvider _schemas;
    private readonly TelemetryTemplateService _templates;
    private readonly TelemetryFlagService _flags;
    private readonly LiveSettingsService _liveSettings;
    private readonly VJoyService _vjoy;
    private readonly TemplateGroupRuleService _groupRules;
    private readonly UecSessionTracker _uec;
    private readonly TelemetryPassphraseSettings _passphrases;
    private readonly TelemetryGameActionService _gameActions;
    private readonly IDisposable _subscription;

    private TelemetryDisplaySettings _display;
    private string? _renderedKey;
    private bool _renderedHidden;
    private DateTime _lastRenderUtc = DateTime.MinValue;
    private bool _dirty;
    private bool _disposed;
    private string[]? _pressedFunctions;
    private VJoyAction? _pressedVJoy;
    private TelemetryRule? _flashRule;
    private int _flashMs;
    private DateTime _flashStartUtc;
    private readonly Timer _flashTimer;
    private readonly TelemetryRuleTransitionTracker _transitions = new();

    protected ITelemetryKeyEvaluator KeyEvaluator => _evaluator;

    protected TelemetryDisplaySettings DisplaySettings => _display;

    protected virtual string? KeyFaceTextOverride => null;

    protected TelemetryRuleAppearance ResolveFormatTemplateAppearance(string? templateId) =>
        _templates.Resolve(new TelemetryRule { TemplateId = templateId });

    [ExcludeFromCodeCoverage]
    protected TelemetryDisplayKeyBase(SDConnection connection, InitialPayload payload, ITelemetryKeyEvaluator evaluator)
        : base(connection, payload)
    {
        _evaluator = evaluator ?? throw new ArgumentNullException(nameof(evaluator));
        TelemetryKeyDependencies deps = ActionDependencies.ForTelemetryDisplayKey();
        _telemetry = deps.Telemetry;
        _schemas = deps.Schemas;
        _templates = deps.Templates;
        _flags = deps.Flags;
        _liveSettings = deps.LiveSettings;
        _vjoy = deps.VJoy;
        _groupRules = deps.GroupRules;
        _uec = deps.Uec;
        _passphrases = deps.Passphrases;
        _gameActions = deps.GameActions;
        _display = ParseSettings(payload.Settings);
        _flashTimer = new Timer(_ => Refresh(false), null, Timeout.Infinite, Timeout.Infinite);

        Connection.OnPropertyInspectorDidAppear += OnPropertyInspectorDidAppear;
        Connection.OnSendToPlugin += OnSendToPlugin;
        _schemas.Changed += OnSchemaChanged;
        _templates.Changed += OnTemplatesChanged;
        _flags.Changed += OnFlagsChanged;
        _vjoy.Changed += OnFlagsChanged;
        _liveSettings.Changed += OnLiveSettingsChanged;
        _schemas.EnsureRefreshStarted();
        RequestGlobalSettings();

        Refresh(true);
        _subscription = _telemetry.Subscribe(OnTelemetryUpdated);
    }

    [ExcludeFromCodeCoverage]
    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
        base.ReceivedSettings(payload);

        lock (_gate)
        {
            _display = ParseSettings(payload.Settings);
        }

        _transitions.Reset();
        Refresh(true);
    }

    public override void OnTick()
    {
        if (_dirty || _evaluator is ITelemetryKeyTimeDriven)
        {
            Refresh(false);
        }
    }

    public override async void KeyPressed(KeyPayload payload)
    {
        await HandlePressAsync("key").ConfigureAwait(false);
    }

    protected Task HandlePressAsync(string controlName) =>
        HandlePressCoreAsync(controlName, null, null, false);

    protected Task HandlePanelPressAsync(
        string controlName, SmartDialPanelEvaluation panel, bool tap)
    {
        ArgumentNullException.ThrowIfNull(panel);
        return HandlePressCoreAsync(controlName, panel, panel.Settings, tap);
    }

    private async Task HandlePressCoreAsync(
        string controlName, SmartDialPanelEvaluation? panel, TelemetryDisplaySettings? panelSettings, bool tap)
    {
        try
        {
            TelemetryRuleMatch match;
            bool disabled;
            TelemetryRule? pressRule;
            if (panel is { } selectedPanel)
            {
                match = selectedPanel.Evaluation.Match;
                disabled = selectedPanel.Evaluation.Disabled;
                pressRule = selectedPanel.Evaluation.PressRule;
            }
            else
            {
                // The rule that was active when the control was pressed decides what runs, even if the press changes it.
                (match, _, disabled, pressRule) = EvaluateCurrent();
            }

            if (disabled)
            {
                Log.Info($"{GetType().Name}: {controlName} pressed but the action is disabled, nothing runs");
                return;
            }

            bool handled = false;
            if (panel == null && _evaluator is ITelemetryKeyPressHandler pressHandler)
            {
                pressHandler.OnKeyPressed();
                PlayClickSoundIfConfigured();
                handled = true;
                Refresh(true);
                if (pressHandler.ConsumesPress)
                {
                    return;
                }
            }

            IReadOnlyList<TelemetryPressAction> actions = (pressRule ?? match.Rule).GetPressActions();
            TelemetryDisplaySettings display;
            if (panelSettings != null)
            {
                display = panelSettings;
            }
            else
            {
                lock (_gate)
                {
                    display = _display;
                }
            }

            // A Smart Key that reads no attribute does not wait for telemetry.
            bool needsData = panel != null
                ? TelemetryRuleEvaluator.ReadsTelemetry(display)
                : _evaluator is not RuleKeyEvaluator || TelemetryRuleEvaluator.ReadsTelemetry(display);
            if (!match.HasData && needsData)
            {
                // Without telemetry local actions and the standalone game-action RPC still work.
                actions = actions.Where(a => a.IsLocalAction || a.IsGameAction).ToList();
            }

            Log.Info($"{GetType().Name}: {controlName} pressed, {actions.Count} press action(s) to run (telemetry data: {match.HasData})");
            if (actions.Count == 0)
            {
                return;
            }

            if (!handled)
            {
                PlayClickSoundIfConfigured();
            }

            if (tap)
            {
                await RunSequenceAsync(actions).ConfigureAwait(false);
                return;
            }

            if (actions.All(a => a is { DelayMs: null or <= 0, IsLocalAction: false, IsGameAction: false }))
            {
                // Immediate actions behave like a normal key: all keys down now, all keys up when released (holds work).
                string[] functions = actions.Select(a => a.Function!).ToArray();
                Interlocked.Exchange(ref _pressedFunctions, functions);
                foreach (string function in functions)
                {
                    await ExecuteAsync(function, true).ConfigureAwait(false);
                }

                return;
            }

            if (actions is [{ DelayMs: null or <= 0, IsVJoyAction: true, VJoy.IsHold: true } hold])
            {
                // A vJoy hold button stays pressed as long as the key is held.
                Interlocked.Exchange(ref _pressedVJoy, hold.VJoy);
                _vjoy.SetButton(hold.VJoy!, true);
                return;
            }

            _ = RunSequenceAsync(actions);
        }
        catch (Exception ex)
        {
            Log.Err($"{GetType().Name}: {ex.Message}", ex);
        }
    }

    public override async void KeyReleased(KeyPayload payload)
    {
        await HandleReleaseAsync().ConfigureAwait(false);
    }

    protected async Task HandleReleaseAsync()
    {
        try
        {
            // Release the action that was pressed, even if the active rule changed in between.
            string[]? functions = Interlocked.Exchange(ref _pressedFunctions, null);
            if (functions != null)
            {
                foreach (string function in functions.Reverse())
                {
                    if (!string.IsNullOrWhiteSpace(function))
                    {
                        await ExecuteAsync(function, false).ConfigureAwait(false);
                    }
                }
            }

            if (Interlocked.Exchange(ref _pressedVJoy, null) is { } vjoy)
            {
                _vjoy.SetButton(vjoy, false);
            }
        }
        catch (Exception ex)
        {
            Log.Err($"{GetType().Name}: {ex.Message}", ex);
        }
    }

    // The sequence was chosen when the key was pressed: actions change telemetry, which may switch the active rule
    // mid-way. Presses during a running sequence are ignored so toggles cannot interleave.
    protected async Task RunSequenceAsync(IReadOnlyList<TelemetryPressAction> actions)
    {
        if (Interlocked.CompareExchange(ref _sequenceRunning, 1, 0) != 0)
        {
            Log.Info($"{GetType().Name}: press ignored, the previous action sequence is still running");
            return;
        }

        try
        {
            await RunActionsAsync(actions).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Exchange(ref _sequenceRunning, 0);
        }
    }

    protected async Task RunActionsAsync(IReadOnlyList<TelemetryPressAction> actions)
    {
        try
        {
            CancellationToken token = _lifetime.Token;
            foreach (TelemetryPressAction action in actions)
            {
                if (action.EffectiveDelayMs > 0)
                {
                    await Task.Delay(action.EffectiveDelayMs, token).ConfigureAwait(false);
                }

                if (action.IsUecResetAction)
                {
                    _uec.Reset();
                    Refresh(true);
                    continue;
                }

                if (action.IsFlagAction)
                {
                    _flags.Apply(action);
                    continue;
                }

                if (action.IsVJoyAction)
                {
                    await _vjoy.RunAsync(action.VJoy!, token).ConfigureAwait(false);
                    continue;
                }

                if (action.IsUrlAction)
                {
                    WebLinkAction.Open(action.Url, _telemetry.Snapshot);
                    continue;
                }

                if (action.IsGameAction)
                {
                    await _gameActions.TriggerGameActionAsync(
                        action.GameAction!,
                        action.HoldMs is > 0 ? Math.Min(action.HoldMs.Value, TelemetryGameActionService.MaxHoldMs) : null,
                        token).ConfigureAwait(false);
                    continue;
                }

                // Each step is a short tap so activation modes that need a release (tap, release-triggered) fire.
                await ExecuteAsync(action.Function!, true).ConfigureAwait(false);
                await Task.Delay(s_tapDuration, token).ConfigureAwait(false);
                await ExecuteAsync(action.Function!, false).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Key disposed while the sequence was running.
        }
        catch (Exception ex)
        {
            Log.Err($"{GetType().Name}: action sequence failed: {ex.Message}", ex);
        }
    }

    public override void Dispose()
    {
        _lifetime.Cancel();
        if (Interlocked.Exchange(ref _pressedVJoy, null) is { } heldVJoy)
        {
            _vjoy.SetButton(heldVJoy, false);
        }

        _subscription.Dispose();
        _schemas.Changed -= OnSchemaChanged;
        _templates.Changed -= OnTemplatesChanged;
        _flags.Changed -= OnFlagsChanged;
        _vjoy.Changed -= OnFlagsChanged;
        _liveSettings.Changed -= OnLiveSettingsChanged;
        Connection.OnPropertyInspectorDidAppear -= OnPropertyInspectorDidAppear;
        Connection.OnSendToPlugin -= OnSendToPlugin;

        lock (_gate)
        {
            _disposed = true;
            _flashTimer.Dispose();
            _renderer.Dispose();
        }

        _lifetime.Dispose();
        base.Dispose();
        GC.SuppressFinalize(this);
    }

    private static TelemetryDisplaySettings ParseSettings(JObject? json)
    {
        if (json == null || json.Count == 0)
        {
            return new TelemetryDisplaySettings();
        }

        try
        {
            TelemetryDisplaySettings settings = json.ToObject<TelemetryDisplaySettings>() ?? new TelemetryDisplaySettings();
            settings.Rules ??= [];
            settings.DefaultRule ??= new TelemetryRule();
            settings.StartRule ??= new TelemetryRule();
            settings.RunningRule ??= new TelemetryRule();
            settings.StoppedRule ??= new TelemetryRule();
            settings.ArmedRule ??= new TelemetryRule();
            settings.RecordingRule ??= new TelemetryRule();
            settings.SavedRule ??= new TelemetryRule();
            settings.DiscardedRule ??= new TelemetryRule();
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or InvalidCastException or FormatException)
        {
            Log.Warn($"[{nameof(TelemetryDisplayKeyBase)}] Invalid settings, using defaults: {ex.Message}");
            return new TelemetryDisplaySettings();
        }
    }

    private void RequestGlobalSettings()
    {
        // Templates and flags are shared by all keys and stay loaded while the plugin runs (later changes arrive in
        // ReceivedGlobalSettings), so only the first keys of a run need to ask for them.
        if (_templates.GlobalSettingsLoaded && _flags.GlobalSettingsLoaded && _groupRules.GlobalSettingsLoaded)
        {
            return;
        }

        try
        {
            // The answer arrives in ReceivedGlobalSettings.
            _ = Connection.GetGlobalSettingsAsync();
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(TelemetryDisplayKeyBase)}] Failed to request global settings: {ex.Message}", ex);
        }
    }

    private void OnTelemetryUpdated() => Refresh(false);

    // A newer protocol definition was read from the game: refresh the attribute list and the key.
    private void OnSchemaChanged()
    {
        SendFieldsToPropertyInspector();
        Refresh(false);
    }

    private void OnTemplatesChanged() => Refresh(false);

    // A flag or a vJoy value changed: rules that test them can match another look.
    private void OnFlagsChanged() => Refresh(false);

    // A cut-off or the selected setting changed: calculated attributes and the Setting keys show it right away.
    private void OnLiveSettingsChanged() => Refresh(false);

    // Format templates and flags live in the plugin's global settings, shared by all telemetry keys.
    [ExcludeFromCodeCoverage]
    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        _passphrases.ApplyGlobalSettings(payload.Settings);
        JObject? restored = TelemetryGlobalSettings.Apply(_templates, _flags, payload.Settings, _groupRules);
        if (restored != null)
        {
            // Stream Deck lost the lists (for example after reinstalling the plugin); give them back.
            try
            {
                _ = Connection.SetGlobalSettingsAsync(restored);
            }
            catch (Exception ex)
            {
                Log.Err($"[{nameof(TelemetryDisplayKeyBase)}] Failed to restore the format templates and flags: {ex.Message}", ex);
            }
        }
    }

    private (TelemetryRuleMatch Match, TelemetryRenderModel Model, bool Disabled, TelemetryRule? PressRule) EvaluateCurrent()
    {
        TelemetryDisplaySettings display;
        lock (_gate)
        {
            display = _display;
        }

        DateTime now = DateTime.UtcNow;
        TelemetrySnapshot? telemetry = _vjoy.Overlay(_flags.Overlay(_telemetry.Snapshot));
        TelemetryEvaluation evaluation = _evaluator.Evaluate(
            display,
            TelemetryCalculatedAttributes.Overlay(telemetry, _liveSettings.Calculated, _uec.Observe(telemetry, now)?.Change),
            _schemas.Current, now);
        TelemetryRuleMatch match = evaluation.Match;

        TelemetryRuleAppearance appearance = _templates.Resolve(match.Rule);

        return (match, new TelemetryRenderModel(
            KeyFaceTextOverride ?? evaluation.Text, appearance.ImagePath, appearance.TextColor, appearance.BackgroundColor,
            LineColors: evaluation.LineColors), evaluation.Disabled, evaluation.PressRule);
    }

    protected void Refresh(bool force)
    {
        try
        {
            (TelemetryRuleMatch match, TelemetryRenderModel model, bool disabled, _) = EvaluateCurrent();
            OnAdditionalEvaluation();

            string? sound = _transitions.OnEvaluated(match, out bool entered);
            if (sound != null && _liveSettings.SoundsEnabled)
            {
                _ = Task.Run(() => PlaySoundFile(sound));
            }

            if (entered && !disabled)
            {
                IReadOnlyList<TelemetryPressAction> enterActions = match.Rule.GetEnterActions();
                if (enterActions.Count > 0)
                {
                    Log.Info($"{GetType().Name}: rule became active, {enterActions.Count} automatic action(s) to run");
                    _ = RunActionsAsync(enterActions);
                }
            }

            if (entered && _flags.Apply(match.Rule.SetFlags))
            {
                // The flags changed what the rules match; evaluate again with them. The change notification has
                // already refreshed the keys that use flags, this one included.
                Refresh(force);
                return;
            }

            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                DateTime now = DateTime.UtcNow;
                TimeSpan? untilSwitch = null;
                TelemetryRuleAppearance look = _templates.Resolve(match.Rule);
                int flashMs = TelemetryFlash.Normalize(look.FlashMs);
                TelemetryFlashTarget flashTarget = TelemetryFlash.ParseTarget(look.FlashTarget);

                if (flashMs > 0)
                {
                    // Restart in the "shown" phase whenever another rule (or interval) takes over.
                    if (!ReferenceEquals(_flashRule, match.Rule) || _flashMs != flashMs)
                    {
                        _flashRule = match.Rule;
                        _flashMs = flashMs;
                        _flashStartUtc = now;
                    }

                    bool hidden = TelemetryFlash.IsHidden(now - _flashStartUtc, flashMs, out TimeSpan remaining);
                    untilSwitch = remaining;
                    model = model with { Hidden = hidden, FlashTarget = flashTarget };
                }
                else
                {
                    _flashRule = null;
                }

                ArmFlashTimer(untilSwitch);

                string key = $"{model.Text}|{model.ImagePath}|{model.TextColor}|{model.BackgroundColor}|{model.Hidden}|{model.FlashTarget}|{string.Join(',', model.LineColors ?? [])}|{AdditionalFeedbackCacheKey}";
                if (!force && key == _renderedKey)
                {
                    _dirty = false;
                    return;
                }

                // A flash switch must not be delayed by the update throttle.
                bool flashSwitch = model.Hidden != _renderedHidden;
                if (!force && !flashSwitch && now - _lastRenderUtc < s_minRenderInterval)
                {
                    _dirty = true;
                    return;
                }

                _renderedKey = key;
                _renderedHidden = model.Hidden;
                _lastRenderUtc = now;
                _dirty = false;

                using System.Drawing.Bitmap bitmap = _renderer.Render(model);
                _ = SendImageAsync(Tools.ImageToBase64(bitmap, true));
                _ = SendAdditionalFeedbackAsync(model);
            }
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(TelemetryDisplayKeyBase)}] Render failed: {ex.Message}", ex);
        }
    }

    private void ArmFlashTimer(TimeSpan? untilSwitch) =>
        // +1 ms so the timer fires just after the boundary and sees the new phase.
        _flashTimer.Change(untilSwitch is { } due ? due + TimeSpan.FromMilliseconds(1) : Timeout.InfiniteTimeSpan,
            Timeout.InfiniteTimeSpan);

    private async Task SendImageAsync(string base64)
    {
        try
        {
            await Connection.SetImageAsync(base64).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(TelemetryDisplayKeyBase)}] Failed to set image: {ex.Message}", ex);
        }
    }

    protected virtual Task SendAdditionalFeedbackAsync(TelemetryRenderModel model) => Task.CompletedTask;

    protected virtual string AdditionalFeedbackCacheKey => string.Empty;

    protected virtual void OnAdditionalEvaluation()
    {
    }

    protected bool SoundsEnabled => _liveSettings.SoundsEnabled;

    protected bool ApplyRuleFlags(TelemetryRule rule) => _flags.Apply(rule.SetFlags);

    private async Task ExecuteAsync(string function, bool isKeyDown)
    {
        if (!CanExecuteBindings ||
            !KeybindingService.TryGetAction(function, out KeybindingAction? action) || action == null)
        {
            return;
        }

        string? binding = KeybindingActionResolver.GetExecutableBinding(action);
        if (binding == null)
        {
            return;
        }

        KeybindingExecutionContext context = new()
        {
            ActionName = function, Binding = binding, ActivationMode = action.ActivationMode, IsKeyDown = isKeyDown
        };

        try
        {
            await KeybindingService.ExecuteAsync(context).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"{GetType().Name}: '{function}': {ex.Message}", ex);
        }
    }

    [ExcludeFromCodeCoverage]
    private void OnPropertyInspectorDidAppear(object? sender, SDEventReceivedEventArgs<PropertyInspectorDidAppear> e)
    {
        SendFieldsToPropertyInspector();
        SendGameActionsToPropertyInspector();
    }

    [ExcludeFromCodeCoverage]
    private void OnSendToPlugin(object? sender, SDEventReceivedEventArgs<SendToPlugin> e)
    {
        JObject? payload = e.Event?.Payload;
        if (payload != null && payload.TryGetValue("event", out JToken? eventName) &&
            eventName.ToString() == "propertyInspectorConnected")
        {
            SendFieldsToPropertyInspector();
            SendGameActionsToPropertyInspector();
        }
    }

    private void SendGameActionsToPropertyInspector() => _ = SendGameActionsToPropertyInspectorAsync();

    private async Task SendGameActionsToPropertyInspectorAsync()
    {
        try
        {
            IReadOnlyList<Sc.Game.Telemetry.V1.TriggerableAction> actions =
                await _gameActions.ListTriggerableActionsAsync().ConfigureAwait(false);
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["gameActionsLoaded"] = true,
                ["gameActions"] = new JArray(actions.Select(action => new JObject
                {
                    ["actionName"] = action.ActionName,
                    ["category"] = action.Category,
                    ["holdable"] = action.Holdable
                }))
            }).ConfigureAwait(false);
        }
        catch (Grpc.Core.RpcException ex)
        {
            Log.Warn($"[{nameof(TelemetryDisplayKeyBase)}] Could not load game actions: {ex.StatusCode}: {ex.Status.Detail}");
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["gameActionsLoaded"] = false,
                ["gameActionsError"] = "Could not load game actions. Check that Star Citizen is running and the telemetry passphrase is configured."
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(TelemetryDisplayKeyBase)}] Game action list request failed: {ex.Message}", ex);
            await Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["gameActionsLoaded"] = false,
                ["gameActionsError"] = "Could not load game actions. Check the plugin log for details."
            }).ConfigureAwait(false);
        }
    }

    private void SendFieldsToPropertyInspector()
    {
        try
        {
            Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["telemetryFields"] = JArray.FromObject(_schemas.Current.Fields.Concat(TelemetryCalculatedAttributes.Fields).ToList()),
                ["vjoyFields"] = JArray.FromObject(_vjoy.GetFields())
            });
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(TelemetryDisplayKeyBase)}] Failed to send telemetry fields: {ex.Message}", ex);
        }
    }
}
