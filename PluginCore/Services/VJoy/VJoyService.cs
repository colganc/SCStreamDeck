using SCStreamDeck.Logging;
using SCStreamDeck.Services.Telemetry;

namespace SCStreamDeck.Services.VJoy;

/// <summary>
///     Runs vJoy actions: sets or nudges axes and presses buttons on a vJoy virtual joystick. Devices are acquired when
///     first used and kept until the plugin stops, so the game sees one steady device. vJoy cannot report an axis
///     position, so the service remembers the values it set (a nudge of an axis not set yet starts at the center).
///     Rules can read those values as the attributes <c>vjoy.&lt;device&gt;.&lt;axis&gt;</c> (percent) and
///     <c>vjoy.&lt;device&gt;.button&lt;n&gt;</c> (pressed), see <see cref="Overlay" />.
/// </summary>
public sealed class VJoyService(IVJoyDriver driver) : IDisposable
{
    public const string PathPrefix = "vjoy.";
    public static readonly TimeSpan PulseDuration = TimeSpan.FromMilliseconds(50);

    private const string Part = "vjoy";
    private const string Group = "vJoy";

    private readonly object _gate = new();
    private readonly HashSet<int> _owned = [];
    private readonly Dictionary<(int Device, int Axis), double> _axisPercent = [];
    private readonly Dictionary<(int Device, int Button), bool> _buttons = [];

    public VJoyService() : this(new VJoyNativeDriver())
    {
    }

    /// <summary>Raised after a write that set an axis or a button.</summary>
    public event Action? Changed;

    public static string AxisPath(int device, string axisName) => $"{PathPrefix}{device}.{axisName.ToLowerInvariant()}";

    public static string ButtonPath(int device, int button) => $"{PathPrefix}{device}.button{button}";

    /// <summary>
    ///     The attributes of the devices, axes and buttons that are configured in vJoy, for the attribute lists of the
    ///     Property Inspector. Empty when vJoy is not installed.
    /// </summary>
    public IReadOnlyList<TelemetryField> GetFields()
    {
        List<TelemetryField> fields = [];
        for (int device = 1; device <= VJoyAction.MaxDevice; device++)
        {
            if (!driver.DeviceExists(device))
            {
                continue;
            }

            foreach (string axis in VJoyAction.AxisNames)
            {
                if (driver.TryGetAxisRange(device, VJoyAction.UsageOf(axis)!.Value, out _, out _))
                {
                    fields.Add(new TelemetryField(
                        AxisPath(device, axis), $"Device {device} axis {axis.ToUpperInvariant()} (%)", Group,
                        TelemetryValueKind.Number, false, null));
                }
            }

            int buttons = Math.Min(driver.GetButtonCount(device), VJoyAction.MaxButton);
            for (int button = 1; button <= buttons; button++)
            {
                fields.Add(new TelemetryField(
                    ButtonPath(device, button), $"Device {device} button {button}", Group,
                    TelemetryValueKind.Boolean, false, null));
            }
        }

        return fields;
    }

    /// <summary>
    ///     The snapshot with the last values set on vJoy added as the part <c>vjoy</c>: axes in percent (0 = minimum,
    ///     100 = maximum) and buttons as pressed or not. An axis or button that was not set since the plugin started
    ///     has no value, so a condition on it is false.
    /// </summary>
    public TelemetrySnapshot? Overlay(TelemetrySnapshot? snapshot)
    {
        Dictionary<string, TelemetryValue> values = new(StringComparer.Ordinal);
        lock (_gate)
        {
            if (_axisPercent.Count == 0 && _buttons.Count == 0)
            {
                return snapshot;
            }

            foreach (string axis in VJoyAction.AxisNames)
            {
                int usage = VJoyAction.UsageOf(axis)!.Value;
                foreach (((int device, int known), double percent) in _axisPercent)
                {
                    if (known == usage)
                    {
                        values[AxisPath(device, axis)] = new TelemetryValue(TelemetryValueKind.Number, percent);
                    }
                }
            }

            foreach (((int device, int button), bool pressed) in _buttons)
            {
                values[ButtonPath(device, button)] = new TelemetryValue(TelemetryValueKind.Boolean, Boolean: pressed);
            }
        }

        return (snapshot ?? TelemetrySnapshot.Empty).WithPart(Part, values);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (int device in _owned)
            {
                driver.Relinquish(device);
            }

            _owned.Clear();
        }

        (driver as IDisposable)?.Dispose();
    }


    /// <summary>
    ///     Runs a complete action. Pulse and hold buttons are pressed and released after <see cref="PulseDuration" />.
    ///     Returns whether the vJoy device was changed.
    /// </summary>
    public async Task<bool> RunAsync(VJoyAction action, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (!action.IsMomentary)
        {
            return Apply(action);
        }

        if (!SetButton(action, true))
        {
            return false;
        }

        try
        {
            await Task.Delay(PulseDuration, token).ConfigureAwait(false);
        }
        finally
        {
            SetButton(action, false);
        }

        return true;
    }

    /// <summary>
    ///     Applies an action that changes state at once: sets or nudges an axis, or sets or toggles a button.
    ///     Pulse and hold buttons are only pressed, see <see cref="SetButton" />.
    /// </summary>
    public bool Apply(VJoyAction action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (!action.IsValid)
        {
            Log.Warn($"[VJoy] Ignoring incomplete action: {action}");
            return false;
        }

        // Logged before taking the lock: if a native call hangs, the last "Running" line without a result shows where.
        Log.Info($"[VJoy] Running {action}");
        bool applied;
        lock (_gate)
        {
            applied = EnsureOwned(action.EffectiveDevice) &&
                      (action.IsButton ? ApplyButtonLocked(action) : ApplyAxisLocked(action));
        }

        if (applied)
        {
            Changed?.Invoke();
        }

        return applied;
    }

    /// <summary>Presses or releases the button of an action, used for hold and pulse buttons.</summary>
    public bool SetButton(VJoyAction action, bool pressed)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (!action.IsValid || !action.IsButton)
        {
            Log.Warn($"[VJoy] Ignoring incomplete action: {action}");
            return false;
        }

        Log.Info($"[VJoy] {(pressed ? "Pressing" : "Releasing")} {action}");
        bool written;
        lock (_gate)
        {
            written = EnsureOwned(action.EffectiveDevice) && WriteButtonLocked(action.EffectiveDevice, action.Button!.Value, pressed);
        }

        if (written)
        {
            Changed?.Invoke();
        }

        return written;
    }

    private bool ApplyAxisLocked(VJoyAction action)
    {
        int device = action.EffectiveDevice;
        int axis = action.AxisUsage!.Value;

        if (!driver.TryGetAxisRange(device, axis, out int min, out int max))
        {
            Log.Warn($"[VJoy] Device {device} has no {action.Axis} axis. Enable it in the vJoy configuration.");
            return false;
        }

        double current = _axisPercent.TryGetValue((device, axis), out double known) ? known : VJoyAction.CenterPercent;
        double percent = action.EffectiveMode switch
        {
            VJoyMode.Increase => current + action.StepPercent,
            VJoyMode.Decrease => current - action.StepPercent,
            _ => action.TargetPercent
        };
        percent = Math.Clamp(percent, 0, 100);

        int value = min + (int)Math.Round((max - min) * percent / 100.0);
        if (!driver.SetAxis(device, axis, value) && !(Reacquire(device) && driver.SetAxis(device, axis, value)))
        {
            Log.Warn($"[VJoy] Could not set {action}");
            return false;
        }

        _axisPercent[(device, axis)] = percent;
        Log.Info($"[VJoy] Set device {device} {action.Axis} to {value} ({percent:0.#}%)");
        return true;
    }

    private bool ApplyButtonLocked(VJoyAction action)
    {
        int device = action.EffectiveDevice;
        int button = action.Button!.Value;

        bool pressed = action.EffectiveMode switch
        {
            VJoyMode.Toggle => !(_buttons.TryGetValue((device, button), out bool current) && current),
            VJoyMode.Off => false,
            _ => true
        };

        return WriteButtonLocked(device, button, pressed);
    }

    private bool WriteButtonLocked(int device, int button, bool pressed)
    {
        int count = driver.GetButtonCount(device);
        if (button > count)
        {
            Log.Warn($"[VJoy] Device {device} has {count} button(s), so button {button} does not exist. Enable it in the vJoy configuration.");
            return false;
        }

        if (!driver.SetButton(device, button, pressed) && !(Reacquire(device) && driver.SetButton(device, button, pressed)))
        {
            Log.Warn($"[VJoy] Could not set button {button} on device {device}");
            return false;
        }

        _buttons[(device, button)] = pressed;
        Log.Info($"[VJoy] Set device {device} button {button} to {(pressed ? "pressed" : "released")}");
        return true;
    }

    // The driver can lose a device (vJoy restarted, reconfigured or taken by another app), so a failed write retries once
    // with a fresh acquire instead of keeping a stale ownership forever.
    private bool Reacquire(int device)
    {
        driver.Relinquish(device);
        _owned.Remove(device);
        return EnsureOwned(device);
    }

    private bool EnsureOwned(int device)
    {
        if (_owned.Contains(device))
        {
            return true;
        }

        if (!driver.IsAvailable)
        {
            Log.Warn("[VJoy] vJoy is not installed or not enabled.");
            return false;
        }

        if (!driver.Acquire(device))
        {
            Log.Warn($"[VJoy] Device {device} is missing, disabled or used by another application.");
            return false;
        }

        _owned.Add(device);
        Log.Info($"[VJoy] Acquired device {device}");
        return true;
    }
}
