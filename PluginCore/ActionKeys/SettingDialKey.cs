using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using BarRaider.SdTools;
using BarRaider.SdTools.Payloads;
using Newtonsoft.Json.Linq;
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
private const int TouchPanelHeight = 100;

    public SettingDialKey(SDConnection connection, InitialPayload payload) : this(connection, payload, CreateEvaluator())
    {
    }

    private SettingDialKey(SDConnection connection, InitialPayload payload, LiveSettingEvaluator evaluator)
        : base(connection, payload, evaluator)
    {
    }

    private LiveSettingEvaluator DialEvaluator => (LiveSettingEvaluator)KeyEvaluator;

    protected override string? KeyFaceTextOverride => "Settings";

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

    protected override async Task SendAdditionalFeedbackAsync(TelemetryRenderModel model)
    {
        try
        {
            LiveSettingDialFeedback feedback = DialEvaluator.DialFeedback;
            await Connection.SetFeedbackAsync(
                BuildFeedbackPayload(feedback, model.TextColor, model.BackgroundColor)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(SettingDialKey)}] Failed to update the touch display: {ex.Message}", ex);
        }
    }

    internal static JObject BuildFeedbackPayload(
        LiveSettingDialFeedback feedback, string? textColor, string? backgroundColor)
    {
        return new JObject
        {
            ["left"] = RenderPanel(feedback.Left, 61, textColor, backgroundColor ?? "#20252c"),
            ["center"] = RenderPanel(feedback.Center, 74, textColor, backgroundColor ?? "#303741"),
            ["right"] = RenderPanel(feedback.Right, 61, textColor, backgroundColor ?? "#20252c")
        };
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

    private static string RenderPanel(string text, int width, string? textColor, string backgroundColor)
    {
        using Bitmap bitmap = TelemetryKeyRenderer.RenderTextPanel(text, width, TouchPanelHeight, textColor, backgroundColor);
        return Tools.ImageToBase64(bitmap, true);
    }
}
