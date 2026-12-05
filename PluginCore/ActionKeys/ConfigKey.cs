using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Events;
using BarRaider.SdTools.Payloads;
using BarRaider.SdTools.Wrappers;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Holds the settings shared by the telemetry keys: the flags rules can set and test, and the format templates
///     (colors, image, flash) rules can use, plus the reset of the UEC session count. Everything is edited in this
///     key's property inspector; the key itself does nothing when pressed.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.jarex985.scstreamdeck.config")]
public sealed class ConfigKey : KeyAndEncoderBase
{
    private readonly TelemetryTemplateService _templates;
    private readonly TelemetryFlagService _flags;
    private readonly TemplateGroupRuleService _groupRules;
    private readonly ITelemetrySchemaProvider _schemas;
    private readonly UecSessionTracker _uec;

    [ExcludeFromCodeCoverage]
    public ConfigKey(SDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        ConfigKeyDependencies deps = ActionDependencies.ForConfigKey();
        _templates = deps.Templates;
        _flags = deps.Flags;
        _groupRules = deps.GroupRules;
        _schemas = deps.Schemas;
        _uec = deps.Uec;

        Connection.OnPropertyInspectorDidAppear += OnPropertyInspectorDidAppear;
        Connection.OnSendToPlugin += OnSendToPlugin;
        _schemas.Changed += SendFieldsToPropertyInspector;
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

    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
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
        Connection.OnPropertyInspectorDidAppear -= OnPropertyInspectorDidAppear;
        Connection.OnSendToPlugin -= OnSendToPlugin;
        GC.SuppressFinalize(this);
    }

    [ExcludeFromCodeCoverage]
    private void OnPropertyInspectorDidAppear(object? sender, SDEventReceivedEventArgs<PropertyInspectorDidAppear> e) =>
        SendFieldsToPropertyInspector();

    [ExcludeFromCodeCoverage]
    private void OnSendToPlugin(object? sender, SDEventReceivedEventArgs<SendToPlugin> e)
    {
        JObject? payload = e.Event?.Payload;
        if (payload == null || !payload.TryGetValue("event", out JToken? eventName))
        {
            return;
        }

        switch (eventName.ToString())
        {
            case "propertyInspectorConnected":
                SendFieldsToPropertyInspector();
                break;
            case "resetUec":
                _uec.Reset();
                break;
        }
    }

    // The attributes group rules can test: the game's, the calculated ones; the PI adds the flags itself.
    private void SendFieldsToPropertyInspector()
    {
        try
        {
            Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["telemetryFields"] = JArray.FromObject(_schemas.Current.Fields.Concat(TelemetryCalculatedAttributes.Fields).ToList())
            });
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ConfigKey)}] Failed to send telemetry fields: {ex.Message}", ex);
        }
    }
}
