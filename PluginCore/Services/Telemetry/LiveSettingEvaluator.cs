namespace SCStreamDeck.Services.Telemetry;

/// <summary>What a Setting key does when it is pressed.</summary>
public enum LiveSettingAction
{
    /// <summary>Shows the selected setting; pressing selects the next one.</summary>
    Select,

    /// <summary>Lowers the selected setting by one step.</summary>
    Decrease,

    /// <summary>Raises the selected setting by one step.</summary>
    Increase
}

public sealed record LiveSettingDialFontSample(string Left, string Center, string Right);

public sealed record LiveSettingDialFeedback(
    string Left, string Center, string Right, IReadOnlyList<LiveSettingDialFontSample>? FontSizeSamples = null);

/// <summary>
///     Setting keys: the Selector key shows the setting that is currently selected and its value, and pressing it
///     selects the next setting; the Decrease and Increase keys change the selected setting by one step and only
///     show that change (the value is on the Selector key). Rules, images, colors, flash and sounds work as on the
///     other telemetry keys; rules
///     can test the selected value (<see cref="LiveSettingsService.SelectedPath" />) and every setting
///     (<c>setting.radar</c>, ...). Texts can use {value}, {name}, {step}, {change}, {unit} and {label}. The DECEL
///     setting is an action on the recorded deceleration runs: Decrease removes those of the current ship, Increase
///     starts recording a run (when none is in progress). Keys with the same set name (<c>SetName</c>) work
///     together; the Select key of a set can limit the settings the set cycles through (<c>SettingIds</c>). The GROUP
///     setting is an action on the template groups: Decrease and Increase activate the previous / next group (the
///     main templates come before the first group), and the Select key shows the name of the active group. The UEC
///     setting shows the UEC earned or lost this session; Decrease and Increase restart that count.
/// </summary>
public sealed class LiveSettingEvaluator(
    LiveSettingsService settings, LiveSettingAction action, DecelerationProfileService? profiles = null,
    TelemetryTemplateService? templates = null, UecSessionTracker? uec = null, bool includeDialFontSamples = false)
    : ITelemetryKeyEvaluator, ITelemetryKeyPressHandler
{
    private volatile string _set = string.Empty;
    private LiveSettingDialFeedback _dialFeedback = new(string.Empty, string.Empty, string.Empty);

    private LiveSettingsService Settings { get; } = settings ?? throw new ArgumentNullException(nameof(settings));

    private bool IncludeDialFontSamples { get; } = includeDialFontSamples;

    public LiveSettingDialFeedback DialFeedback => Volatile.Read(ref _dialFeedback);

    // The key is always evaluated before it is pressed, so the set name is that of the current key settings.
    public void OnKeyPressed() => Perform(action);

    public void OnDialRotated(int ticks)
    {
        int direction = Math.Sign(ticks);
        for (long i = 0; i < Math.Abs((long)ticks); i++)
        {
            Perform(direction > 0 ? LiveSettingAction.Increase : LiveSettingAction.Decrease);
        }
    }

    private void Perform(LiveSettingAction requestedAction)
    {
        string set = _set;
        switch (requestedAction)
        {
            case LiveSettingAction.Select:
                Settings.SelectNext(set);
                break;
            default:
                bool increase = requestedAction == LiveSettingAction.Increase;
                string selectedId = Settings.SelectedFor(set).Id;
                if (selectedId == LiveSettingsService.DecelId)
                {
                    PressDecel(increase);
                }
                else if (selectedId == LiveSettingsService.TemplateGroupId)
                {
                    templates?.SelectGroup(increase ? 1 : -1);
                }
                else if (selectedId == LiveSettingsService.UecId)
                {
                    uec?.Reset();
                }
                else
                {
                    Settings.Adjust(increase ? 1 : -1, set);
                }

                break;
        }
    }

    private void PressDecel(bool record)
    {
        if (profiles == null)
        {
            return;
        }

        if (!record)
        {
            profiles.ClearCurrentShip();
            return;
        }

        DateTime now = DateTime.UtcNow;
        if (profiles.Status(now).Phase == DecelerationRecordingPhase.Idle)
        {
            profiles.Arm(now);
        }
    }

    public TelemetryEvaluation Evaluate(
        TelemetryDisplaySettings display, TelemetrySnapshot? snapshot, TelemetrySchema schema, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(display);

        string set = display.SetName?.Trim() ?? string.Empty;
        _set = set;
        if (action == LiveSettingAction.Select)
        {
            Settings.ConfigureSet(set, display.SettingIds);
        }

        LiveSettingDefinition selected = Settings.SelectedFor(set);
        double value = Settings.Get(selected.Id);

        TelemetryValue? Resolve(string path, double selectedValue)
        {
            if (path == LiveSettingsService.SelectedPath)
            {
                return Number(selectedValue);
            }

            return path.StartsWith(LiveSettingsService.PathPrefix, StringComparison.Ordinal) &&
                   LiveSettingsService.Find(path[LiveSettingsService.PathPrefix.Length..]) is { } other
                ? Number(Settings.Get(other.Id))
                : snapshot != null && snapshot.TryGetValue(path, out TelemetryValue read) ? read : null;
        }

        TelemetryValue? ResolveSelected(string path) => Resolve(path, value);

        TelemetryRuleMatch match = TelemetryRuleEvaluator.EvaluateWithPrimary(display, Number(value), ResolveSelected);

        string ValueText(LiveSettingDefinition definition, double settingValue) =>
            definition.Id switch
            {
                LiveSettingsService.DecelId => RunsText(snapshot),
                LiveSettingsService.TemplateGroupId => templates?.ActiveGroupName ?? TelemetryTemplateService.DefaultGroupName,
                LiveSettingsService.UecId => UecChangeText(snapshot),
                _ => definition.Format(settingValue)
            };

        string valueText = ValueText(selected, value);
        string stepText = LiveSettingDefinition.FormatAmount(selected.Step, selected.Unit);
        string label = string.IsNullOrWhiteSpace(display.Label) ? selected.Name : display.Label;
        string template = string.IsNullOrEmpty(match.Rule.Text) ? DefaultTemplate(action) : match.Rule.Text;

        Dictionary<string, string> tokens = new(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = selected.Name, ["step"] = stepText, ["unit"] = selected.Unit,
            ["change"] = action == LiveSettingAction.Select ? string.Empty : selected.Change(action == LiveSettingAction.Increase),
            ["decrease"] = selected.Change(false), ["increase"] = selected.Change(true)
        };
        string text = TelemetryTextFormatter.Apply(
            template, label, valueText,
            path => TelemetryTextFormatter.FormatValue(ResolveSelected(path), display.Decimals, display.Abbreviate), tokens);

        LiveSettingDialFeedback FormatDialFeedback(LiveSettingDefinition definition, double settingValue)
        {
            string settingLabel = string.IsNullOrWhiteSpace(display.Label) ? definition.Name : display.Label;
            string settingValueText = ValueText(definition, settingValue);
            Dictionary<string, string> settingTokens = new(StringComparer.OrdinalIgnoreCase)
            {
                ["name"] = definition.Name,
                ["step"] = LiveSettingDefinition.FormatAmount(definition.Step, definition.Unit),
                ["unit"] = definition.Unit,
                ["change"] = action == LiveSettingAction.Select ? string.Empty : definition.Change(action == LiveSettingAction.Increase),
                ["decrease"] = definition.Change(false),
                ["increase"] = definition.Change(true)
            };

            string Format(string? dialTemplate, string defaultTemplate) =>
                TelemetryTextFormatter.Apply(
                    string.IsNullOrEmpty(dialTemplate) ? defaultTemplate : dialTemplate,
                    settingLabel, settingValueText,
                    path => TelemetryTextFormatter.FormatValue(Resolve(path, settingValue), display.Decimals,
                        display.Abbreviate),
                    settingTokens);

            return new LiveSettingDialFeedback(
                Format(display.DialLeftTemplate, TelemetryDisplaySettings.DefaultDialLeftTemplate),
                Format(display.DialCenterTemplate, TelemetryDisplaySettings.DefaultDialCenterTemplate),
                Format(display.DialRightTemplate, TelemetryDisplaySettings.DefaultDialRightTemplate));
        }

        LiveSettingDialFeedback dialFeedback = FormatDialFeedback(selected, value);
        if (IncludeDialFontSamples)
        {
            List<LiveSettingDialFontSample> samples = [];
            HashSet<string> allowedIds = new(display.SettingIds ?? [], StringComparer.Ordinal);
            List<LiveSettingDefinition> fontSettings = LiveSettingsService.Definitions
                .Where(definition => allowedIds.Count == 0 || allowedIds.Contains(definition.Id))
                .ToList();
            if (fontSettings.Count == 0)
            {
                fontSettings = [.. LiveSettingsService.Definitions];
            }

            foreach (LiveSettingDefinition definition in fontSettings)
            {
                LiveSettingDialFeedback candidate = FormatDialFeedback(definition, Settings.Get(definition.Id));
                samples.Add(new LiveSettingDialFontSample(candidate.Left, candidate.Center, candidate.Right));
            }

            dialFeedback = dialFeedback with { FontSizeSamples = samples };
        }

        Volatile.Write(ref _dialFeedback, dialFeedback);

        return new TelemetryEvaluation(match, text);
    }

    public static string DefaultTemplate(LiveSettingAction action) => action switch
    {
        LiveSettingAction.Decrease or LiveSettingAction.Increase => "{change}",
        _ => "{label}\n{value}"
    };

    // The DECEL setting shows how many runs are saved for the current ship and master mode, like the Deceleration key.
    private string RunsText(TelemetrySnapshot? snapshot) =>
        $"{profiles?.RunCount(DecelerationProfileService.ShipKey(snapshot)) ?? 0} RUNS";

    // The UEC setting shows what was earned or lost this session (accounting style), as {uec_change} does.
    private static string UecChangeText(TelemetrySnapshot? snapshot) =>
        snapshot != null && snapshot.TryGetValue(TelemetryCalculatedAttributes.UecChangePath, out TelemetryValue change) &&
        change.Kind == TelemetryValueKind.Number
            ? TelemetryTextFormatter.FormatAccounting((long)change.Number)
            : TelemetryTextFormatter.NoDataText;

    private static TelemetryValue Number(double value) => new(TelemetryValueKind.Number, value);
}
