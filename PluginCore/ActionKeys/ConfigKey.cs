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

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Holds the settings shared by the telemetry keys: the flags rules can set and test, and the format templates
///     (colors, image, flash) rules can use. Everything is edited in this key's property inspector; the key itself
///     does nothing when pressed.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.jarex985.scstreamdeck.config")]
public sealed class ConfigKey : KeyAndEncoderBase
{
    private readonly TelemetryTemplateService _templates;
    private readonly TelemetryFlagService _flags;
    private readonly TemplateGroupRuleService _groupRules;
    private readonly ITelemetrySchemaProvider _schemas;
    private readonly DeprecatedKeyRegistry _deprecatedKeys;
    private volatile bool _propertyInspectorOpen;

    [ExcludeFromCodeCoverage]
    public ConfigKey(SDConnection connection, InitialPayload payload) : base(connection, payload)
    {
        ConfigKeyDependencies deps = ActionDependencies.ForConfigKey();
        _templates = deps.Templates;
        _flags = deps.Flags;
        _groupRules = deps.GroupRules;
        _schemas = deps.Schemas;
        _deprecatedKeys = deps.DeprecatedKeys;

        Connection.OnPropertyInspectorDidAppear += OnPropertyInspectorDidAppear;
        Connection.OnPropertyInspectorDidDisappear += OnPropertyInspectorDidDisappear;
        Connection.OnSendToPlugin += OnSendToPlugin;
        _schemas.Changed += SendFieldsToPropertyInspector;
        _deprecatedKeys.Changed += SendDeprecatedKeysToPropertyInspector;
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
        _deprecatedKeys.Changed -= SendDeprecatedKeysToPropertyInspector;
        Connection.OnPropertyInspectorDidAppear -= OnPropertyInspectorDidAppear;
        Connection.OnPropertyInspectorDidDisappear -= OnPropertyInspectorDidDisappear;
        Connection.OnSendToPlugin -= OnSendToPlugin;
        GC.SuppressFinalize(this);
    }

    [ExcludeFromCodeCoverage]
    private void OnPropertyInspectorDidAppear(object? sender, SDEventReceivedEventArgs<PropertyInspectorDidAppear> e)
    {
        _propertyInspectorOpen = true;
        SendFieldsToPropertyInspector();
        SendDeprecatedKeysToPropertyInspector();
    }

    [ExcludeFromCodeCoverage]
    private void OnPropertyInspectorDidDisappear(object? sender, SDEventReceivedEventArgs<PropertyInspectorDidDisappear> e) =>
        _propertyInspectorOpen = false;

    [ExcludeFromCodeCoverage]
    private void OnSendToPlugin(object? sender, SDEventReceivedEventArgs<SendToPlugin> e)
    {
        JObject? payload = e.Event?.Payload;
        if (payload != null && payload.TryGetValue("event", out JToken? eventName) &&
            eventName.ToString() == "propertyInspectorConnected")
        {
            _propertyInspectorOpen = true;
            SendFieldsToPropertyInspector();
            SendDeprecatedKeysToPropertyInspector();
        }
    }

    // Keys of deprecated types that are loaded now; only sent while the page is open, as profiles load many keys at once.
    private void SendDeprecatedKeysToPropertyInspector()
    {
        if (!_propertyInspectorOpen)
        {
            return;
        }

        try
        {
            Connection.SendToPropertyInspectorAsync(new JObject
            {
                ["deprecatedKeys"] = JArray.FromObject(_deprecatedKeys.GetKeys().Select(k => new
                {
                    keyType = k.KeyType,
                    row = k.Row,
                    column = k.Column,
                    function = k.Function
                }).ToList())
            });
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(ConfigKey)}] Failed to send deprecated keys: {ex.Message}", ex);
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
