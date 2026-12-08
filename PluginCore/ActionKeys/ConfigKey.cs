using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Payloads;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.VJoy;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Holds the settings shared by the telemetry keys: the flags rules can set and test, and the format templates
///     (colors, image, flash) rules can use. Everything is edited in this key's property inspector; the key itself
///     does nothing when pressed. Optionally the key shows a text with a format template applied.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.jarex985.scstreamdeck.config")]
public sealed class ConfigKey : KeyAndEncoderBase
{
    private readonly TelemetryTemplateService _templates;
    private readonly TelemetryFlagService _flags;
    private readonly TemplateGroupRuleService _groupRules;
    private readonly ITelemetrySchemaProvider _schemas;
    private readonly VJoyService _vjoy;
    private readonly TelemetryKeyRenderer _renderer = new();
    private readonly Timer _flashTimer;
    private readonly object _gate = new();
    private string? _templateId;
    private string _text = string.Empty;
    private int _flashMs;
    private DateTime _flashStartUtc;
    private bool _customized;
    private bool _disposed;

    [ExcludeFromCodeCoverage]
    public ConfigKey(SDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        ConfigKeyDependencies deps = ActionDependencies.ForConfigKey();
        _templates = deps.Templates;
        _flags = deps.Flags;
        _groupRules = deps.GroupRules;
        _schemas = deps.Schemas;
        _vjoy = deps.VJoy;
        _flashTimer = new Timer(_ => Render(), null, Timeout.Infinite, Timeout.Infinite);
        ApplySettings(payload.Settings);

        Connection.OnPropertyInspectorDidAppear += OnPropertyInspectorDidAppear;
        Connection.OnSendToPlugin += OnSendToPlugin;
        _schemas.Changed += SendFieldsToPropertyInspector;
        _templates.Changed += Render;
        _schemas.EnsureRefreshStarted();

        try
        {
            // The answer arrives in ReceivedGlobalSettings; it also restores lists Stream Deck lost.
            _ = Connection.GetGlobalSettingsAsync();
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ConfigKey)}] Failed to request global settings: {ex.Message}", ex);
        }

        Render();
    }

    [ExcludeFromCodeCoverage]
    public override void ReceivedGlobalSettings(ReceivedGlobalSettingsPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        JObject? restored = TelemetryGlobalSettings.Apply(_templates, _flags, payload.Settings, _groupRules);
        if (restored == null)
        {
            return;
        }

        try
        {
            _ = Connection.SetGlobalSettingsAsync(restored);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ConfigKey)}] Failed to restore the format templates and flags: {ex.Message}", ex);
        }
    }

    public override void KeyPressed(KeyPayload payload)
    {
    }

    public override void KeyReleased(KeyPayload payload)
    {
    }

    public override void OnTick()
    {
    }

    [ExcludeFromCodeCoverage]
    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        ApplySettings(payload.Settings);
        Render();
    }

    public override void DialRotate(DialRotatePayload payload)
    {
    }

    public override void DialDown(DialPayload payload)
    {
    }

    public override void DialUp(DialPayload payload)
    {
    }

    public override void TouchPress(TouchpadPressPayload payload)
    {
    }

    public override void Dispose()
    {
        _schemas.Changed -= SendFieldsToPropertyInspector;
        _templates.Changed -= Render;
        Connection.OnPropertyInspectorDidAppear -= OnPropertyInspectorDidAppear;
        Connection.OnSendToPlugin -= OnSendToPlugin;

        lock (_gate)
        {
            _disposed = true;
            _flashTimer.Dispose();
            _renderer.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    private void ApplySettings(JObject? settings)
    {
        string? templateId = settings?["templateId"]?.Type == JTokenType.String ? settings["templateId"]!.Value<string>() : null;
        string text = settings?["text"]?.Type == JTokenType.String ? settings["text"]!.Value<string>() ?? string.Empty : string.Empty;

        lock (_gate)
        {
            _templateId = string.IsNullOrWhiteSpace(templateId) ? null : templateId;
            _text = text.Replace("\\n", "\n", StringComparison.Ordinal);
            _flashMs = 0;
        }
    }

    // Draws the key with the chosen template; a key with neither text nor template keeps its default image.
    private void Render()
    {
        try
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                if (_templateId == null && _text.Length == 0)
                {
                    _flashTimer.Change(Timeout.Infinite, Timeout.Infinite);
                    if (_customized)
                    {
                        _customized = false;
                        _ = SetImageAsync(null);
                    }

                    return;
                }

                TelemetryRuleAppearance look = _templates.Resolve(new TelemetryRule { TemplateId = _templateId });
                TelemetryRenderModel model = new(_text, look.ImagePath, look.TextColor, look.BackgroundColor);

                int flashMs = TelemetryFlash.Normalize(look.FlashMs);
                TimeSpan? untilSwitch = null;
                if (flashMs > 0)
                {
                    if (_flashMs != flashMs)
                    {
                        _flashMs = flashMs;
                        _flashStartUtc = DateTime.UtcNow;
                    }

                    bool hidden = TelemetryFlash.IsHidden(DateTime.UtcNow - _flashStartUtc, flashMs, out TimeSpan remaining);
                    untilSwitch = remaining;
                    model = model with { Hidden = hidden, FlashTarget = TelemetryFlash.ParseTarget(look.FlashTarget) };
                }
                else
                {
                    _flashMs = 0;
                }

                // +1 ms so the timer fires just after the boundary and sees the new phase.
                _flashTimer.Change(untilSwitch is { } due ? due + TimeSpan.FromMilliseconds(1) : Timeout.InfiniteTimeSpan,
                    Timeout.InfiniteTimeSpan);

                _customized = true;
                using System.Drawing.Bitmap bitmap = _renderer.Render(model);
                _ = SetImageAsync(Tools.ImageToBase64(bitmap, true));
            }
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ConfigKey)}] Render failed: {ex.Message}", ex);
        }
    }

    private async Task SetImageAsync(string? base64)
    {
        try
        {
            if (base64 == null)
            {
                await Connection.SetDefaultImageAsync().ConfigureAwait(false);
            }
            else
            {
                await Connection.SetImageAsync(base64).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ConfigKey)}] Failed to set image: {ex.Message}", ex);
        }
    }

    [ExcludeFromCodeCoverage]
    private void OnPropertyInspectorDidAppear(object? sender, SDEventReceivedEventArgs<PropertyInspectorDidAppear> e) =>
        SendFieldsToPropertyInspector();

    [ExcludeFromCodeCoverage]
    private void OnSendToPlugin(object? sender, SDEventReceivedEventArgs<SendToPlugin> e)
    {
        JObject? payload = e.Event?.Payload;
        if (payload != null && payload.TryGetValue("event", out JToken? eventName) &&
            eventName.ToString() == "propertyInspectorConnected")
        {
            SendFieldsToPropertyInspector();
        }
    }

    // The attributes group rules can test: the game's, the calculated ones and the vJoy ones; the PI adds the flags itself.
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
            Log.Err($"[{nameof(ConfigKey)}] Failed to send telemetry fields: {ex.Message}", ex);
        }
    }
}
