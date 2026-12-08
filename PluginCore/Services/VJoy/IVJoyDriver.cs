namespace SCStreamDeck.Services.VJoy;

/// <summary>
///     The part of the vJoy driver interface (vJoyInterface.dll) the plugin uses. Device numbers are 1-16 and axes
///     are vJoy axis ids (HID usages).
/// </summary>
public interface IVJoyDriver
{
    /// <summary>Whether the vJoy driver is installed and enabled.</summary>
    bool IsAvailable { get; }

    /// <summary>Whether the device is configured in vJoy, whoever uses it. Quiet when vJoy is not installed.</summary>
    bool DeviceExists(int device);

    /// <summary>Takes ownership of the device. Returns false when it is missing or used by another application.</summary>
    bool Acquire(int device);

    void Relinquish(int device);

    /// <summary>Gets the value range of an axis; false when the device does not have the axis.</summary>
    bool TryGetAxisRange(int device, int axis, out int min, out int max);

    bool SetAxis(int device, int axis, int value);

    int GetButtonCount(int device);

    bool SetButton(int device, int button, bool pressed);
}
