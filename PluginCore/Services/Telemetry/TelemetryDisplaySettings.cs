using Newtonsoft.Json;
using SCStreamDeck.Services.VJoy;

namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     One step of a press-action sequence.
/// </summary>
public sealed class TelemetryPressAction
{
    public const int MaxDelayMs = 60_000;

    /// <summary>Star Citizen action name (as used in defaultProfile.xml).</summary>
    [JsonProperty("function")] public string? Function { get; set; }

    /// <summary>Star Citizen action name sent through the telemetry API instead of a simulated key press.</summary>
    [JsonProperty("gameAction")] public string? GameAction { get; set; }

    /// <summary>Optional telemetry API hold duration in milliseconds; the game clamps this to 10 seconds.</summary>
    [JsonProperty("holdMs")] public int? HoldMs { get; set; }

    /// <summary>
    ///     Id of a flag to change instead of running a Star Citizen action; <see cref="FlagMode" /> says how.
    /// </summary>
    [JsonProperty("flag")] public string? Flag { get; set; }

    /// <summary><see cref="TelemetryFlagMode.On" />, <see cref="TelemetryFlagMode.Off" /> or <see cref="TelemetryFlagMode.Toggle" /> (default).</summary>
    [JsonProperty("flagMode")] public string? FlagMode { get; set; }

    [JsonIgnore] public bool IsFlagAction => !string.IsNullOrWhiteSpace(Flag);

    [JsonIgnore] public bool IsGameAction => !string.IsNullOrWhiteSpace(GameAction);

    /// <summary>A vJoy virtual joystick change to make instead of running a Star Citizen action.</summary>
    [JsonProperty("vjoy")] public VJoyAction? VJoy { get; set; }

    [JsonIgnore] public bool IsVJoyAction => VJoy is { IsValid: true };

    /// <summary>
    ///     A web page to open instead of running a Star Citizen action; may contain {ship}, {class} and
    ///     {manufacturer} (empty without a ship).
    /// </summary>
    [JsonProperty("url")] public string? Url { get; set; }

    [JsonIgnore] public bool IsUrlAction => !string.IsNullOrWhiteSpace(Url);

    /// <summary>Restarts the UEC session count from the current balance instead of running a Star Citizen action.</summary>
    [JsonProperty("uecReset")] public bool? UecReset { get; set; }

    [JsonIgnore] public bool IsUecResetAction => UecReset == true;

    /// <summary>Whether the action needs neither the game nor telemetry (flags, vJoy, web pages and the UEC reset).</summary>
    [JsonIgnore] public bool IsLocalAction => IsFlagAction || IsVJoyAction || IsUrlAction || IsUecResetAction;

    /// <summary>Wait this many milliseconds before running this action.</summary>
    [JsonProperty("delayMs")] public int? DelayMs { get; set; }

    public int EffectiveDelayMs => Math.Clamp(DelayMs ?? 0, 0, MaxDelayMs);
}

/// <summary>
///     One test on one attribute, used by advanced rules.
/// </summary>
public sealed class TelemetryCondition
{
    [JsonProperty("fieldPath")] public string? FieldPath { get; set; }

    [JsonProperty("op")] public string Op { get; set; } = TelemetryRule.OpEquals;

    [JsonProperty("value")] public string? Value { get; set; }

    [JsonProperty("value2")] public string? Value2 { get; set; }
}

/// <summary>
///     Appearance (and optional press action) applied while a rule is the active one.
/// </summary>
public sealed class TelemetryRule
{
    public const string OpAlways = "always";
    public const string OpLessThan = "lt";
    public const string OpLessOrEqual = "lte";
    public const string OpGreaterThan = "gt";
    public const string OpGreaterOrEqual = "gte";
    public const string OpEquals = "eq";
    public const string OpNotEquals = "neq";
    public const string OpBetween = "between";
    public const string OpContains = "contains";
    public const string OpNotContains = "ncontains";
    public const string MatchAll = "all";
    public const string MatchAny = "any";

    [JsonProperty("op")] public string Op { get; set; } = OpAlways;

    [JsonProperty("value")] public string? Value { get; set; }

    /// <summary>Upper bound (inclusive) for <see cref="OpBetween" />; <see cref="Value" /> is the lower bound.</summary>
    [JsonProperty("value2")] public string? Value2 { get; set; }

    /// <summary>
    ///     Advanced rules: conditions on several attributes. When there are any, they replace
    ///     <see cref="Op" />/<see cref="Value" /> and the rule matches according to <see cref="Match" />.
    /// </summary>
    [JsonProperty("conditions")] public List<TelemetryCondition>? Conditions { get; set; }

    /// <summary><see cref="MatchAll" /> (AND, default) or <see cref="MatchAny" /> (OR) for <see cref="Conditions" />.</summary>
    [JsonProperty("match")] public string? Match { get; set; }

    /// <summary>Text template, supports {value} and {label} and line breaks. Empty uses the default template.</summary>
    [JsonProperty("text")] public string? Text { get; set; }

    [JsonProperty("imagePath")] public string? ImagePath { get; set; }

    [JsonProperty("textColor")] public string? TextColor { get; set; }

    [JsonProperty("backgroundColor")] public string? BackgroundColor { get; set; }

    /// <summary>
    ///     Id of a shared format template (<see cref="TelemetryFormatTemplate" />) supplying colors, image and flash
    ///     for whatever this rule does not set itself.
    /// </summary>
    [JsonProperty("templateId")] public string? TemplateId { get; set; }

    /// <summary>Star Citizen action name executed on key press while this rule is active.</summary>
    [JsonProperty("function")] public string? Function { get; set; }

    /// <summary>Game action triggered through the telemetry API while this rule is active.</summary>
    [JsonProperty("gameAction")] public string? GameAction { get; set; }

    /// <summary>Optional telemetry API hold duration in milliseconds.</summary>
    [JsonProperty("holdMs")] public int? HoldMs { get; set; }

    /// <summary>
    ///     Advanced rules: several actions run in order on key press (each optionally after a delay). When present
    ///     they replace <see cref="Function" />.
    /// </summary>
    [JsonProperty("actions")] public List<TelemetryPressAction>? Actions { get; set; }

    /// <summary>
    ///     The actions to run on key press: <see cref="Actions" /> if any, otherwise the single <see cref="Function" />.
    /// </summary>
    public IReadOnlyList<TelemetryPressAction> GetPressActions()
    {
        List<TelemetryPressAction> configured = ValidActions(Actions);

        if (configured.Count > 0)
        {
            return configured;
        }

        if (!string.IsNullOrWhiteSpace(GameAction))
        {
            return [new TelemetryPressAction { GameAction = GameAction, HoldMs = HoldMs }];
        }

        return string.IsNullOrWhiteSpace(Function) ? [] : [new TelemetryPressAction { Function = Function }];
    }

    /// <summary>
    ///     Actions that run automatically, in order, once whenever this rule becomes the active one, without a key
    ///     press (Distance key looks).
    /// </summary>
    [JsonProperty("enterActions")] public List<TelemetryPressAction>? EnterActions { get; set; }

    public IReadOnlyList<TelemetryPressAction> GetEnterActions() => ValidActions(EnterActions);

    private static List<TelemetryPressAction> ValidActions(List<TelemetryPressAction>? actions) =>
        (actions ?? [])
        .Where(a => a != null && (a.IsLocalAction || a.IsGameAction || !string.IsNullOrWhiteSpace(a.Function)))
        .ToList();

    /// <summary>
    ///     Flags to change when this rule becomes the active one (like <see cref="SoundPath" />, once per activation).
    /// </summary>
    [JsonProperty("setFlags")] public List<TelemetryFlagAssignment>? SetFlags { get; set; }

    /// <summary>Optional sound file (.wav/.mp3) played once when this rule becomes the active one.</summary>
    [JsonProperty("soundPath")] public string? SoundPath { get; set; }

    /// <summary>
    ///     When set, <see cref="SoundPath" /> is not played again until this many milliseconds have passed since it
    ///     last played, even if the rule becomes active again. Empty or 0 = always play.
    /// </summary>
    [JsonProperty("soundCooldownMs")] public int? SoundCooldownMs { get; set; }

    /// <summary>
    ///     When set, text and image alternate between shown and hidden, each for this many milliseconds,
    ///     while this rule is active. Empty or 0 disables flashing; <see cref="FlashTarget" /> picks what blinks.
    /// </summary>
    [JsonProperty("flashMs")] public int? FlashMs { get; set; }

    /// <summary>What blinks while flashing: "text" (default), "background" (background color and image) or "everything".</summary>
    [JsonProperty("flashTarget")] public string? FlashTarget { get; set; }
}

/// <summary>
///     Settings of the Deceleration key: how the estimate is derived and shown.
/// </summary>
public sealed class TelemetryDecelerationSettings
{
    public const string OutputUnits = "units";
    public const string OutputTime = "time";
    public const string OutputBoth = "both";

    public const int DefaultWindowMs = 1000;
    public const int MinWindowMs = 200;
    public const int MaxWindowMs = 30_000;

    /// <summary>Observation period over which the reduction is measured.</summary>
    [JsonProperty("windowMs")] public int? WindowMs { get; set; }

    /// <summary><see cref="OutputUnits" />, <see cref="OutputTime" /> or <see cref="OutputBoth" /> (default).</summary>
    [JsonProperty("output")] public string? Output { get; set; }

    /// <summary>Round the cumulative units to a multiple of this value (for example 50 m). Empty = one decimal.</summary>
    [JsonProperty("unitsRounding")] public double? UnitsRounding { get; set; }

    /// <summary>
    ///     The cumulative units are divided by this before rounding and display, to change the order of magnitude
    ///     (1000: meters become kilometers). Empty or invalid = 1.
    /// </summary>
    [JsonProperty("unitsDivisor")] public double? UnitsDivisor { get; set; }

    [JsonIgnore]
    public double EffectiveUnitsDivisor =>
        UnitsDivisor is { } d && d > 0 && double.IsFinite(d) ? d : 1;

    /// <summary>Round the time (seconds) to a multiple of this value. Empty = one decimal.</summary>
    [JsonProperty("timeRounding")] public double? TimeRounding { get; set; }

    /// <summary>Suffix shown after the cumulative units, for example "m".</summary>
    [JsonProperty("unit")] public string? Unit { get; set; }

    [JsonIgnore]
    public TimeSpan Window =>
        TimeSpan.FromMilliseconds(Math.Clamp(WindowMs ?? DefaultWindowMs, MinWindowMs, MaxWindowMs));

    [JsonIgnore]
    public string EffectiveOutput =>
        string.Equals(Output, OutputUnits, StringComparison.OrdinalIgnoreCase) ? OutputUnits
        : string.Equals(Output, OutputTime, StringComparison.OrdinalIgnoreCase) ? OutputTime
        : OutputBoth;
}

public sealed class TelemetryDisplaySettings
{
    public const string DefaultDialLeftTemplate = "LEFT\\n{decrease}";
    public const string DefaultDialCenterTemplate = "{label}\\n{value}";
    public const string DefaultDialRightTemplate = "RIGHT\\n{increase}";

    [JsonProperty("fieldPath")] public string? FieldPath { get; set; }

    /// <summary>Deceleration key only.</summary>
    [JsonProperty("deceleration")] public TelemetryDecelerationSettings Deceleration { get; set; } = new();

    /// <summary>Text used for {label}. Empty uses the field's friendly name.</summary>
    [JsonProperty("label")] public string? Label { get; set; }

    /// <summary>Setting keys only: the name of the set the key belongs to. Empty = the default set.</summary>
    [JsonProperty("setName")] public string? SetName { get; set; }

    /// <summary>Setting Select key only: the ids of the settings its set cycles through. Empty = all of them.</summary>
    [JsonProperty("settingIds")] public List<string>? SettingIds { get; set; }

    [JsonProperty("dialLeftTemplate")] public string? DialLeftTemplate { get; set; }

    [JsonProperty("dialCenterTemplate")] public string? DialCenterTemplate { get; set; }

    [JsonProperty("dialRightTemplate")] public string? DialRightTemplate { get; set; }

    [JsonProperty("dialLeftFormatTemplateId")] public string? DialLeftFormatTemplateId { get; set; }

    [JsonProperty("dialCenterFormatTemplateId")] public string? DialCenterFormatTemplateId { get; set; }

    [JsonProperty("dialRightFormatTemplateId")] public string? DialRightFormatTemplateId { get; set; }

    [JsonProperty("decimals")] public int? Decimals { get; set; }

    /// <summary>Shows numbers from 1,000 on with an order of magnitude suffix (100,000 is 100k, 100,000,000 is 100m).</summary>
    [JsonProperty("abbreviate")] public bool Abbreviate { get; set; }

    /// <summary>Evaluated in order; the first matching rule wins.</summary>
    [JsonProperty("rules")] public List<TelemetryRule> Rules { get; set; } = [];

    [JsonProperty("smartDialPanels", NullValueHandling = NullValueHandling.Ignore)]
    public SmartDialPanels? SmartDialPanels { get; set; }

    /// <summary>Used when no rule matches (and while there is no data).</summary>
    [JsonProperty("defaultRule")] public TelemetryRule DefaultRule { get; set; } = new();

    /// <summary>Deceleration key: look while a recording is armed (waiting for the throttle to be released).</summary>
    [JsonProperty("armedRule")] public TelemetryRule ArmedRule { get; set; } = new();

    /// <summary>Deceleration key: look while a run is being recorded.</summary>
    [JsonProperty("recordingRule")] public TelemetryRule RecordingRule { get; set; } = new();

    /// <summary>Deceleration key: look shortly after a run was saved.</summary>
    [JsonProperty("savedRule")] public TelemetryRule SavedRule { get; set; } = new();

    /// <summary>Deceleration key: look shortly after a run was discarded.</summary>
    [JsonProperty("discardedRule")] public TelemetryRule DiscardedRule { get; set; } = new();

    /// <summary>Travel key: look and press actions while no measurement was started yet.</summary>
    [JsonProperty("startRule")] public TelemetryRule StartRule { get; set; } = new();

    /// <summary>Travel key: look and press actions while a measurement is running and can be stopped.</summary>
    [JsonProperty("runningRule")] public TelemetryRule RunningRule { get; set; } = new();

    /// <summary>Travel key: look and press actions while the values of a stopped measurement are shown.</summary>
    [JsonProperty("stoppedRule")] public TelemetryRule StoppedRule { get; set; } = new();

    /// <summary>Distance key: look and press actions while it is off (the default; pressing starts it).</summary>
    [JsonProperty("offRule")] public TelemetryRule OffRule { get; set; } = new();

    /// <summary>Distance key: look and press actions while the alert is shown (the ship has to brake now).</summary>
    [JsonProperty("alertRule")] public TelemetryRule AlertRule { get; set; } = new();

    /// <summary>Distance key: the longest time the alert is shown, in seconds. Empty = 30.</summary>
    [JsonProperty("alertSeconds")] public int? AlertSeconds { get; set; }

    [JsonIgnore]
    public TimeSpan AlertDuration =>
        TimeSpan.FromSeconds(Math.Clamp(AlertSeconds ?? DefaultAlertSeconds, MinAlertSeconds, MaxAlertSeconds));

    /// <summary>
    ///     Distance key: the target distance in kilometers for this key. Empty = the DIST setting of the Setting keys.
    ///     Keys with different targets count independently.
    /// </summary>
    [JsonProperty("distanceKm")] public double? DistanceKm { get; set; }

    [JsonIgnore]
    public double? TargetKm =>
        DistanceKm is { } km && double.IsFinite(km) && km > 0 ? Math.Min(km, MaxDistanceKm) : null;

    public const double MaxDistanceKm = 10_000;
    public const int DefaultAlertSeconds = 30;
    public const int MinAlertSeconds = 1;
    public const int MaxAlertSeconds = 600;
}

public sealed class SmartDialPanels
{
    [JsonProperty("left")] public TelemetryDisplaySettings Left { get; set; } = new();

    [JsonProperty("center")] public TelemetryDisplaySettings Center { get; set; } = new();

    [JsonProperty("right")] public TelemetryDisplaySettings Right { get; set; } = new();
}
