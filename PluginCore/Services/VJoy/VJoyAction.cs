using Newtonsoft.Json;

namespace SCStreamDeck.Services.VJoy;

public static class VJoyTarget
{
    public const string Axis = "axis";
    public const string Button = "button";
}

public static class VJoyMode
{
    public const string Set = "set";
    public const string Increase = "increase";
    public const string Decrease = "decrease";
    public const string Pulse = "pulse";
    public const string Hold = "hold";
    public const string Toggle = "toggle";
    public const string On = "on";
    public const string Off = "off";
}

/// <summary>
///     A press action that changes a vJoy virtual joystick: sets or nudges an axis, or presses a button.
/// </summary>
public sealed class VJoyAction
{
    public const int MaxDevice = 16;
    public const int MaxButton = 128;
    public const double DefaultStepPercent = 10;
    public const double CenterPercent = 50;

    // HID usage ids that vJoy uses to identify axes.
    private static readonly Dictionary<string, int> s_axisUsages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["x"] = 0x30,
        ["y"] = 0x31,
        ["z"] = 0x32,
        ["rx"] = 0x33,
        ["ry"] = 0x34,
        ["rz"] = 0x35,
        ["slider"] = 0x36,
        ["dial"] = 0x37
    };

    private static readonly string[] s_axisModes = [VJoyMode.Set, VJoyMode.Increase, VJoyMode.Decrease];
    private static readonly string[] s_buttonModes = [VJoyMode.Pulse, VJoyMode.Hold, VJoyMode.Toggle, VJoyMode.On, VJoyMode.Off];

    /// <summary>The axis names in the order of their vJoy axis ids.</summary>
    public static IReadOnlyList<string> AxisNames { get; } = s_axisUsages.OrderBy(pair => pair.Value).Select(pair => pair.Key).ToList();

    /// <summary>The vJoy axis id of an axis name, or null when the name is not a known axis.</summary>
    public static int? UsageOf(string axisName) => s_axisUsages.TryGetValue(axisName, out int usage) ? usage : null;

    /// <summary>vJoy device number, 1-16 (default 1).</summary>
    [JsonProperty("device")] public int? Device { get; set; }

    /// <summary><see cref="VJoyTarget.Axis" /> (default) or <see cref="VJoyTarget.Button" />.</summary>
    [JsonProperty("target")] public string? Target { get; set; }

    /// <summary>Axis name: x, y, z, rx, ry, rz, slider or dial.</summary>
    [JsonProperty("axis")] public string? Axis { get; set; }

    /// <summary>Button number, 1-128.</summary>
    [JsonProperty("button")] public int? Button { get; set; }

    [JsonProperty("mode")] public string? Mode { get; set; }

    /// <summary>
    ///     Axis position in percent (0 = minimum, 100 = maximum) for <see cref="VJoyMode.Set" />, or the size of the
    ///     step in percent for <see cref="VJoyMode.Increase" /> and <see cref="VJoyMode.Decrease" />.
    /// </summary>
    [JsonProperty("value")] public double? Value { get; set; }

    [JsonIgnore] public int EffectiveDevice => Device ?? 1;

    [JsonIgnore]
    public bool IsButton => string.Equals(Target?.Trim(), VJoyTarget.Button, StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public string EffectiveMode
    {
        get
        {
            string? mode = Mode?.Trim().ToLowerInvariant();
            string[] allowed = IsButton ? s_buttonModes : s_axisModes;
            return mode != null && allowed.Contains(mode) ? mode : allowed[0];
        }
    }

    /// <summary>The vJoy axis id, or null when <see cref="Axis" /> is not a known axis.</summary>
    [JsonIgnore]
    public int? AxisUsage => Axis != null && s_axisUsages.TryGetValue(Axis.Trim(), out int usage) ? usage : null;

    /// <summary>Whether the button is pressed while the key is held (a single action without delay).</summary>
    [JsonIgnore] public bool IsHold => IsButton && EffectiveMode == VJoyMode.Hold;

    /// <summary>Whether the button is pressed for a moment and released again.</summary>
    [JsonIgnore] public bool IsMomentary => IsButton && EffectiveMode is VJoyMode.Pulse or VJoyMode.Hold;

    [JsonIgnore]
    public double StepPercent => Math.Clamp(Value ?? DefaultStepPercent, 0, 100);

    [JsonIgnore]
    public double TargetPercent => Math.Clamp(Value ?? CenterPercent, 0, 100);

    [JsonIgnore]
    public bool IsValid => EffectiveDevice is >= 1 and <= MaxDevice &&
                           (IsButton ? Button is >= 1 and <= MaxButton : AxisUsage != null);

    public override string ToString() => IsButton
        ? $"vJoy {EffectiveDevice} button {Button} {EffectiveMode}"
        : $"vJoy {EffectiveDevice} axis {Axis} {EffectiveMode} {Value}";
}
