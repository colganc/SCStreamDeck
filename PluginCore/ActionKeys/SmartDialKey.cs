using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using BarRaider.SdTools;
using BarRaider.SdTools.Payloads;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.ActionKeys;

[SuppressMessage("ReSharper", "UnusedType.Global", Justification = "Stream Deck action instantiated via SDK reflection")]
[PluginActionId("com.jarex985.scstreamdeck.smartdial")]
public sealed class SmartDialKey : TelemetryDisplayKeyBase
{
    private const int LeftRightPanelWidth = 61;
    private const int CenterPanelWidth = 74;
    private const int TouchPanelHeight = 100;

    private readonly TelemetryKeyRenderer _panelRenderer = new();
    private readonly TelemetryRuleTransitionTracker[] _panelTransitions =
        [new(), new(), new()];
    private readonly int[] _panelRuleIndexes = [-2, -2, -2];
    private readonly DateTime[] _panelFlashStarts = [DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow];

    public SmartDialKey(SDConnection connection, InitialPayload payload) : this(connection, payload, new SmartDialEvaluator())
    {
    }

    private SmartDialKey(SDConnection connection, InitialPayload payload, SmartDialEvaluator evaluator)
        : base(connection, payload, evaluator)
    {
    }

    private SmartDialEvaluator DialEvaluator => (SmartDialEvaluator)KeyEvaluator;

    public override async void DialRotate(DialRotatePayload payload)
    {
        int ticks = payload.Ticks;
        if (ticks == 0)
        {
            return;
        }

        int panelIndex = ticks > 0 ? 2 : 0;
        for (long i = 0; i < Math.Abs((long)ticks); i++)
        {
            Refresh(true);
            await HandlePanelPressAsync("dial rotate", DialEvaluator.GetPanel(panelIndex), true).ConfigureAwait(false);
        }
    }

    public override async void DialDown(DialPayload payload)
    {
        Refresh(true);
        await HandlePanelPressAsync("dial", DialEvaluator.GetPanel(1), false).ConfigureAwait(false);
    }

    public override async void DialUp(DialPayload payload)
    {
        await HandleReleaseAsync().ConfigureAwait(false);
    }

    public override async void TouchPress(TouchpadPressPayload payload)
    {
        Refresh(true);
        int x = payload.TapPosition is { Length: > 0 } position ? position[0] : CenterPanelWidth + 1;
        int panelIndex = x < 62 ? 0 : x < 139 ? 1 : 2;
        await HandlePanelPressAsync("touch panel", DialEvaluator.GetPanel(panelIndex), true).ConfigureAwait(false);
    }

    public override void OnTick()
    {
        base.OnTick();
        if (Enumerable.Range(0, 3).Any(index => GetPanelFlashInterval(index) > 0))
        {
            Refresh(false);
        }
    }

    protected override void OnAdditionalEvaluation()
    {
        for (int index = 0; index < 3; index++)
        {
            SmartDialPanelEvaluation panel = DialEvaluator.GetPanel(index);
            if (_panelRuleIndexes[index] != panel.Evaluation.Match.Index)
            {
                _panelRuleIndexes[index] = panel.Evaluation.Match.Index;
                _panelFlashStarts[index] = DateTime.UtcNow;
            }

            if (index == 1)
            {
                continue;
            }

            string? sound = _panelTransitions[index].OnEvaluated(panel.Evaluation.Match, out bool entered);
            if (sound != null && SoundsEnabled)
            {
                _ = Task.Run(() => PlaySoundFile(sound));
            }

            if (!entered)
            {
                continue;
            }

            IReadOnlyList<TelemetryPressAction> actions = panel.Evaluation.Match.Rule.GetEnterActions();
            if (actions.Count > 0)
            {
                _ = RunActionsAsync(actions);
            }

            ApplyRuleFlags(panel.Evaluation.Match.Rule);
        }
    }

    protected override async Task SendAdditionalFeedbackAsync(TelemetryRenderModel model)
    {
        try
        {
            SmartDialPanelEvaluation left = DialEvaluator.GetPanel(0);
            SmartDialPanelEvaluation center = DialEvaluator.GetPanel(1);
            SmartDialPanelEvaluation right = DialEvaluator.GetPanel(2);
            float fontSize = TelemetryKeyRenderer.GetCommonTextPanelFontSize(
            [
                (left.Evaluation.Text, LeftRightPanelWidth, TouchPanelHeight),
                (center.Evaluation.Text, CenterPanelWidth, TouchPanelHeight),
                (right.Evaluation.Text, LeftRightPanelWidth, TouchPanelHeight)
            ]);

            JObject feedback = new()
            {
                ["left"] = RenderPanel(left, 0, LeftRightPanelWidth, fontSize, addLeftEdgeSeparator: true),
                ["center"] = RenderPanel(center, 1, CenterPanelWidth, fontSize),
                ["right"] = RenderPanel(right, 2, LeftRightPanelWidth, fontSize, addRightEdgeSeparator: true)
            };
            await Connection.SetFeedbackAsync(feedback).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Err($"[{nameof(SmartDialKey)}] Failed to update the touch display: {ex.Message}", ex);
        }
    }

    protected override string AdditionalFeedbackCacheKey
    {
        get
        {
            List<string> parts = [];
            for (int index = 0; index < 3; index++)
            {
                SmartDialPanelEvaluation panel = DialEvaluator.GetPanel(index);
                TelemetryRuleAppearance appearance = ResolveFormatTemplateAppearance(panel.Evaluation.Match.Rule.TemplateId);
                parts.Add(string.Join("|",
                    panel.Evaluation.Text,
                    panel.Evaluation.Match.Index,
                    appearance.TextColor,
                    appearance.BackgroundColor,
                    appearance.ImagePath,
                    appearance.FlashMs,
                    appearance.FlashTarget,
                    string.Join(',', panel.Evaluation.LineColors ?? []),
                    GetPanelHidden(index)));
            }

            return string.Join("||", parts);
        }
    }

    public override void ReceivedSettings(ReceivedSettingsPayload payload)
    {
        foreach (TelemetryRuleTransitionTracker transition in _panelTransitions)
        {
            transition.Reset();
        }

        Array.Fill(_panelRuleIndexes, -2);
        base.ReceivedSettings(payload);
    }

    public override void Dispose()
    {
        _panelRenderer.Dispose();
        base.Dispose();
    }

    private string RenderPanel(
        SmartDialPanelEvaluation panel, int index, int width, float fontSize,
        bool addLeftEdgeSeparator = false, bool addRightEdgeSeparator = false)
    {
        TelemetryRuleAppearance appearance = ResolveFormatTemplateAppearance(panel.Evaluation.Match.Rule.TemplateId);
        TelemetryRenderModel render = new(
            panel.Evaluation.Text,
            appearance.ImagePath,
            appearance.TextColor,
            appearance.BackgroundColor,
            GetPanelHidden(index),
            TelemetryFlash.ParseTarget(appearance.FlashTarget),
            panel.Evaluation.LineColors);

        using Bitmap bitmap = _panelRenderer.RenderPanel(
            render, width, TouchPanelHeight, fontSize, addLeftEdgeSeparator, addRightEdgeSeparator);
        return Tools.ImageToBase64(bitmap, true);
    }

    private int GetPanelFlashInterval(int index)
    {
        SmartDialPanelEvaluation panel = DialEvaluator.GetPanel(index);
        TelemetryRuleAppearance appearance = ResolveFormatTemplateAppearance(panel.Evaluation.Match.Rule.TemplateId);
        return TelemetryFlash.Normalize(appearance.FlashMs);
    }

    private bool GetPanelHidden(int index)
    {
        int interval = GetPanelFlashInterval(index);
        return interval > 0 && TelemetryFlash.IsHidden(DateTime.UtcNow - _panelFlashStarts[index], interval, out _);
    }
}
