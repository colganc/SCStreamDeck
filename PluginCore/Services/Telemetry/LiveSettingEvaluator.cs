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

/// <summary>
///     Setting keys: the Selector key shows the setting that is currently selected and its value, and pressing it
///     selects the next setting; the Decrease and Increase keys change the selected setting by one step and only
///     show that change (the value is on the Selector key). Rules, images, colors, flash and sounds work as on the
///     other telemetry keys; rules
///     can test the selected value (<see cref="LiveSettingsService.SelectedPath" />) and every setting
///     (<c>setting.radar</c>, ...). Texts can use {value}, {name}, {step}, {change}, {unit} and {label}. The DECEL
///     setting is an action on the recorded deceleration runs: Decrease removes those of the current ship, Increase
///     starts recording a run (when none is in progress). Keys with the same set name (<c>SetName</c>) work
///     together; the Select key of a set can limit the settings the set cycles through (<c>SettingIds</c>).
/// </summary>
public sealed class LiveSettingEvaluator(
    LiveSettingsService settings, LiveSettingAction action, DecelerationProfileService? profiles = null)
    : ITelemetryKeyEvaluator, ITelemetryKeyPressHandler
{
    private volatile string _set = string.Empty;

    private LiveSettingsService Settings { get; } = settings ?? throw new ArgumentNullException(nameof(settings));

    // The key is always evaluated before it is pressed, so the set name is that of the current key settings.
    public void OnKeyPressed()
    {
        string set = _set;
        switch (action)
        {
            case LiveSettingAction.Select:
                Settings.SelectNext(set);
                break;
            default:
                bool increase = action == LiveSettingAction.Increase;
                if (Settings.SelectedFor(set).Id == LiveSettingsService.DecelId)
                {
                    PressDecel(increase);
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

        string valueText = selected.IsAction ? RunsText(snapshot) : selected.Format(value);
        string stepText = LiveSettingDefinition.FormatAmount(selected.Step, selected.Unit);
        string label = string.IsNullOrWhiteSpace(display.Label) ? selected.Name : display.Label;
        string template = string.IsNullOrEmpty(match.Rule.Text) ? DefaultTemplate(action) : match.Rule.Text;

        Dictionary<string, string> tokens = new(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = selected.Name, ["step"] = stepText, ["unit"] = selected.Unit,
            ["change"] = action == LiveSettingAction.Select ? string.Empty : selected.Change(action == LiveSettingAction.Increase)
        };
        string text = TelemetryTextFormatter.Apply(
            template, label, valueText,
            path => TelemetryTextFormatter.FormatValue(Resolve(path), display.Decimals), tokens);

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

    private static TelemetryValue Number(double value) => new(TelemetryValueKind.Number, value);
}
