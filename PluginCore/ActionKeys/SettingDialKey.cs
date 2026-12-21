using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using BarRaider.SdTools;
using BarRaider.SdTools.Payloads;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.ActionKeys;

internal readonly record struct SettingDialPanelStyle(string? TextColor, string? BackgroundColor);

/// <summary>
///     Shows the selected live setting and value on the dial's touch display, with the effect of turning left or
///     right. Rotate to adjust it and press to select the next setting.
/// </summary>
[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.jarex985.scstreamdeck.settingdial")]
public sealed class SettingDialKey : TelemetryDisplayKeyBase
{
    private const int LeftRightPanelWidth = 61;
    private const int CenterPanelWidth = 74;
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
            TelemetryDisplaySettings settings = DisplaySettings;
            await Connection.SetFeedbackAsync(
                BuildFeedbackPayload(
                    feedback,
                    ResolvePanelStyle(settings.DialLeftFormatTemplateId, model),
                    ResolvePanelStyle(settings.DialCenterFormatTemplateId, model),
                    ResolvePanelStyle(settings.DialRightFormatTemplateId, model))).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(SettingDialKey)}] Failed to update the touch display: {ex.Message}", ex);
        }
    }

    internal static JObject BuildFeedbackPayload(
        LiveSettingDialFeedback feedback, string? textColor, string? backgroundColor)
    {
        SettingDialPanelStyle sharedStyle = new(textColor, backgroundColor);
        return BuildFeedbackPayload(feedback, sharedStyle, sharedStyle, sharedStyle);
    }

    internal static JObject BuildFeedbackPayload(
        LiveSettingDialFeedback feedback,
        SettingDialPanelStyle leftStyle,
        SettingDialPanelStyle centerStyle,
        SettingDialPanelStyle rightStyle)
    {
        List<(string Text, int Width, int Height)> fontSamples = [];
        AddFontSample(feedback.Left, LeftRightPanelWidth);
        AddFontSample(feedback.Center, CenterPanelWidth);
        AddFontSample(feedback.Right, LeftRightPanelWidth);
        if (feedback.FontSizeSamples != null)
        {
            foreach (LiveSettingDialFontSample sample in feedback.FontSizeSamples)
            {
                AddFontSample(sample.Left, LeftRightPanelWidth);
                AddFontSample(sample.Center, CenterPanelWidth);
                AddFontSample(sample.Right, LeftRightPanelWidth);
            }
        }

        float commonFontSize = TelemetryKeyRenderer.GetCommonTextPanelFontSize(fontSamples);
        return new JObject
        {
            ["left"] = RenderPanel(feedback.Left, LeftRightPanelWidth, leftStyle.TextColor,
                leftStyle.BackgroundColor ?? "#000000", commonFontSize, addLeftEdgeSeparator: true),
            ["center"] = RenderPanel(feedback.Center, CenterPanelWidth, centerStyle.TextColor,
                centerStyle.BackgroundColor ?? "#303741", commonFontSize),
            ["right"] = RenderPanel(feedback.Right, LeftRightPanelWidth, rightStyle.TextColor,
                rightStyle.BackgroundColor ?? "#000000", commonFontSize, addRightEdgeSeparator: true)
        };

        void AddFontSample(string text, int width) => fontSamples.Add((text, width, TouchPanelHeight));
    }

    protected override string AdditionalFeedbackCacheKey
    {
        get
        {
            LiveSettingDialFeedback feedback = DialEvaluator.DialFeedback;
            IEnumerable<string> samples = feedback.FontSizeSamples == null
                ? Enumerable.Empty<string>()
                : feedback.FontSizeSamples.SelectMany(sample => new[] { sample.Left, sample.Center, sample.Right });
            TelemetryDisplaySettings settings = DisplaySettings;
            return string.Join("|", new[]
            {
                feedback.Left,
                feedback.Center,
                feedback.Right,
                PanelStyleCacheKey(settings.DialLeftFormatTemplateId),
                PanelStyleCacheKey(settings.DialCenterFormatTemplateId),
                PanelStyleCacheKey(settings.DialRightFormatTemplateId)
            }.Concat(samples));
        }
    }

    private static LiveSettingEvaluator CreateEvaluator() =>
        new(
            ServiceLocator.GetService<LiveSettingsService>(), LiveSettingAction.Select,
            ServiceLocator.GetService<DecelerationProfileService>(),
            ServiceLocator.GetService<TelemetryTemplateService>(),
            ServiceLocator.GetService<UecSessionTracker>(), includeDialFontSamples: true);

    private static string RenderPanel(
        string text, int width, string? textColor, string backgroundColor, float fontSize,
        bool addLeftEdgeSeparator = false, bool addRightEdgeSeparator = false)
    {
        using Bitmap bitmap = TelemetryKeyRenderer.RenderTextPanel(
            text, width, TouchPanelHeight, textColor, backgroundColor, fontSize,
            addLeftEdgeSeparator, addRightEdgeSeparator);
        return Tools.ImageToBase64(bitmap, true);
    }

    private SettingDialPanelStyle ResolvePanelStyle(string? templateId, TelemetryRenderModel model)
    {
        TelemetryRuleAppearance template = ResolveFormatTemplateAppearance(templateId);
        return new SettingDialPanelStyle(
            template.TextColor ?? model.TextColor,
            template.BackgroundColor ?? model.BackgroundColor);
    }

    private string PanelStyleCacheKey(string? templateId)
    {
        TelemetryRuleAppearance appearance = ResolveFormatTemplateAppearance(templateId);
        return $"{templateId}|{appearance.TextColor}|{appearance.BackgroundColor}";
    }
}
