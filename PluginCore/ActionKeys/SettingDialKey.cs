using System.Diagnostics.CodeAnalysis;
using BarRaider.SdTools;
using BarRaider.SdTools.Payloads;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.ActionKeys;

/// <summary>
///     Shows the selected live setting and value on the dial's touch display, with the effect of turning left or
///     right. Rotate to adjust it and press to select the next setting.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.jarex985.scstreamdeck.settingdial")]
public sealed class SettingDialKey : TelemetryDisplayKeyBase
{
    public SettingDialKey(SDConnection connection, InitialPayload payload) : this(connection, payload, CreateEvaluator())
    {
    }

    private SettingDialKey(SDConnection connection, InitialPayload payload, LiveSettingEvaluator evaluator)
        : base(connection, payload, evaluator)
    {
    }

    private LiveSettingEvaluator DialEvaluator => (LiveSettingEvaluator)KeyEvaluator;

    public override void DialRotate(DialRotatePayload payload)
    {
        try
        {
            DialEvaluator.OnDialRotated(payload.Ticks);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(SettingDialKey)}] Failed to adjust the selected setting: {ex.Message}", ex);
        }
    }

    public override async void DialDown(DialPayload payload)
    {
        await HandlePressAsync("dial").ConfigureAwait(false);
    }

    public override async void DialUp(DialPayload payload)
    {
        await HandleReleaseAsync().ConfigureAwait(false);
    }

    protected override async Task SendAdditionalFeedbackAsync(string text)
    {
        try
        {
            LiveSettingDialFeedback feedback = DialEvaluator.DialFeedback;
            await Connection.SetFeedbackAsync(new Dictionary<string, string>
            {
                ["left"] = feedback.Left,
                ["center"] = feedback.Center,
                ["right"] = feedback.Right
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(SettingDialKey)}] Failed to update the touch display: {ex.Message}", ex);
        }
    }

    protected override string AdditionalFeedbackCacheKey
    {
        get
        {
            LiveSettingDialFeedback feedback = DialEvaluator.DialFeedback;
            return $"{feedback.Left}|{feedback.Center}|{feedback.Right}";
        }
    }

    private static LiveSettingEvaluator CreateEvaluator() =>
        new(
            ServiceLocator.GetService<LiveSettingsService>(), LiveSettingAction.Select,
            ServiceLocator.GetService<DecelerationProfileService>(),
            ServiceLocator.GetService<TelemetryTemplateService>(),
            ServiceLocator.GetService<UecSessionTracker>());
}
