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

public sealed record LiveSettingDialFeedback(string Left, string Center, string Right)
{
    public Dictionary<string, string> ToLayoutFeedback()
    {
        Dictionary<string, string> feedback = new(StringComparer.Ordinal);
        AddPanel("left", Left);
        AddPanel("center", Center);
        AddPanel("right", Right);
        return feedback;

        void AddPanel(string panel, string text)
        {
            string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n')
                .Split('\n');
            string[] rows = ["", "", ""];
            switch (lines.Length)
            {
                case 1:
                    rows[1] = lines[0];
                    break;
                case 2:
                    rows[0] = lines[0];
                    rows[2] = lines[1];
                    break;
                default:
                    rows[0] = lines[0];
                    rows[1] = lines[1];
                    rows[2] = string.Join(" ", lines.Skip(2));
                    break;
            }

            for (int i = 0; i < rows.Length; i++)
            {
                feedback[$"{panel}{i + 1}"] = rows[i];
            }
        }
    }
}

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
    TelemetryTemplateService? templates = null, UecSessionTracker? uec = null)
    : ITelemetryKeyEvaluator, ITelemetryKeyPressHandler
{
    private volatile string _set = string.Empty;
    private LiveSettingDialFeedback _dialFeedback = new(string.Empty, string.Empty, string.Empty);

    private LiveSettingsService Settings { get; } = settings ?? throw new ArgumentNullException(nameof(settings));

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

        TelemetryValue? Resolve(string path)
        {
            if (path == LiveSettingsService.SelectedPath)
            {
                return Number(value);
            }

            return path.StartsWith(LiveSettingsService.PathPrefix, StringComparison.Ordinal) &&
                   LiveSettingsService.Find(path[LiveSettingsService.PathPrefix.Length..]) is { } other
                ? Number(Settings.Get(other.Id))
                : snapshot != null && snapshot.TryGetValue(path, out TelemetryValue read) ? read : null;
        }

        TelemetryRuleMatch match = TelemetryRuleEvaluator.EvaluateWithPrimary(display, Number(value), Resolve);

        string valueText = selected.Id switch
        {
            LiveSettingsService.DecelId => RunsText(snapshot),
            LiveSettingsService.TemplateGroupId => templates?.ActiveGroupName ?? TelemetryTemplateService.DefaultGroupName,
            LiveSettingsService.UecId => UecChangeText(snapshot),
            _ => selected.Format(value)
        };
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
            path => TelemetryTextFormatter.FormatValue(Resolve(path), display.Decimals, display.Abbreviate), tokens);

        string FormatDialTemplate(string? dialTemplate, string defaultTemplate) =>
            TelemetryTextFormatter.Apply(
                string.IsNullOrEmpty(dialTemplate) ? defaultTemplate : dialTemplate,
                label, valueText,
                path => TelemetryTextFormatter.FormatValue(Resolve(path), display.Decimals, display.Abbreviate), tokens);

        Volatile.Write(ref _dialFeedback, new LiveSettingDialFeedback(
            FormatDialTemplate(display.DialLeftTemplate, TelemetryDisplaySettings.DefaultDialLeftTemplate),
            FormatDialTemplate(display.DialCenterTemplate, TelemetryDisplaySettings.DefaultDialCenterTemplate),
            FormatDialTemplate(display.DialRightTemplate, TelemetryDisplaySettings.DefaultDialRightTemplate)));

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
