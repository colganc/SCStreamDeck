using System.Runtime.InteropServices;
using Microsoft.Win32;
using SCStreamDeck.Logging;

namespace SCStreamDeck.Services.VJoy;

/// <summary>
///     Talks to the installed vJoy driver (Brunner Innovation or original build) through its vJoyInterface.dll. The dll
///     is located and loaded on first use, so the plugin works without vJoy as long as no vJoy action runs.
/// </summary>
public sealed class VJoyNativeDriver : IVJoyDriver, IDisposable
{
    private const string LibraryName = "vJoyInterface.dll";
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{8E31F76F-74C3-47F1-9550-E041EEDC5FBB}_is1";

    private const int StatusOwn = 0;
    private const int StatusFree = 1;
    private const int StatusBusy = 2;

    private readonly object _gate = new();
    private nint _library;
    private NativeFunctions? _native;

    public bool IsAvailable
    {
        get
        {
            NativeFunctions? native = GetNative();
            return native != null && native.VJoyEnabled() != 0;
        }
    }

    public bool DeviceExists(int device) =>
        GetNative(quiet: true)?.GetVJDStatus((uint)device) is StatusOwn or StatusFree or StatusBusy;

    public bool Acquire(int device)
    {
        NativeFunctions? native = GetNative();
        if (native == null)
        {
            return false;
        }

        return native.GetVJDStatus((uint)device) switch
        {
            StatusOwn => true,
            StatusFree => native.AcquireVJD((uint)device) != 0,
            _ => false
        };
    }

    public void Relinquish(int device) => GetNative()?.RelinquishVJD((uint)device);

    public bool TryGetAxisRange(int device, int axis, out int min, out int max)
    {
        min = 0;
        max = 0;

        NativeFunctions? native = GetNative();
        return native != null &&
               native.GetVJDAxisExist((uint)device, (uint)axis) != 0 &&
               native.GetVJDAxisMin((uint)device, (uint)axis, out min) != 0 &&
               native.GetVJDAxisMax((uint)device, (uint)axis, out max) != 0;
    }

    public bool SetAxis(int device, int axis, int value) =>
        GetNative()?.SetAxis(value, (uint)device, (uint)axis) is not (null or 0);

    public int GetButtonCount(int device) => GetNative()?.GetVJDButtonNumber((uint)device) ?? 0;

    public bool SetButton(int device, int button, bool pressed) =>
        GetNative()?.SetBtn(pressed ? 1 : 0, (uint)device, (byte)button) is not (null or 0);

    public void Dispose()
    {
        lock (_gate)
        {
            if (_library != 0)
            {
                NativeLibrary.Free(_library);
                _library = 0;
            }

            _native = null;
        }
    }

    private NativeFunctions? GetNative(bool quiet = false)
    {
        lock (_gate)
        {
            // A failed load is retried on the next call: vJoy may not be installed or ready yet when the plugin starts.
            if (_native != null)
            {
                return _native;
            }

            try
            {
                string? path = FindLibrary();
                if (path == null)
                {
                    if (!quiet)
                    {
                        Log.Warn("[VJoy] vJoyInterface.dll not found. Is vJoy installed?");
                    }

                    return null;
                }

                nint library = NativeLibrary.Load(path);
                try
                {
                    _native = new NativeFunctions(library);
                    _library = library;
                }
                catch
                {
                    NativeLibrary.Free(library);
                    throw;
                }

                Log.Info($"[VJoy] Loaded {path}");
            }
            catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
            {
                Log.Warn($"[VJoy] Failed to load vJoyInterface.dll: {ex.Message}");
                _native = null;
            }

            return _native;
        }
    }

    internal static string? FindLibrary()
    {
        string arch = Environment.Is64BitProcess ? "x64" : "x86";
        List<string> roots = [];

        foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using RegistryKey? key = baseKey.OpenSubKey(UninstallKey);
                if (key?.GetValue("InstallLocation") is string location && !string.IsNullOrWhiteSpace(location))
                {
                    roots.Add(location);
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                // Fall back to the default install folders.
            }
        }

        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "vJoy"));
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "vJoy"));

        return roots
            .Select(root => Path.Combine(root, arch, LibraryName))
            .FirstOrDefault(File.Exists);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int BoolFn();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DeviceFn(uint device);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DeviceVoidFn(uint device);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AxisFn(uint device, uint axis);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AxisLimitFn(uint device, uint axis, out int limit);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetAxisFn(int value, uint device, uint axis);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetButtonFn(int value, uint device, byte button);

    private sealed class NativeFunctions(nint library)
    {
        public BoolFn VJoyEnabled { get; } = Load<BoolFn>(library, "vJoyEnabled");
        public DeviceFn GetVJDStatus { get; } = Load<DeviceFn>(library, "GetVJDStatus");
        public DeviceFn AcquireVJD { get; } = Load<DeviceFn>(library, "AcquireVJD");
        public DeviceVoidFn RelinquishVJD { get; } = Load<DeviceVoidFn>(library, "RelinquishVJD");
        public DeviceFn GetVJDButtonNumber { get; } = Load<DeviceFn>(library, "GetVJDButtonNumber");
        public AxisFn GetVJDAxisExist { get; } = Load<AxisFn>(library, "GetVJDAxisExist");
        public AxisLimitFn GetVJDAxisMin { get; } = Load<AxisLimitFn>(library, "GetVJDAxisMin");
        public AxisLimitFn GetVJDAxisMax { get; } = Load<AxisLimitFn>(library, "GetVJDAxisMax");
        public SetAxisFn SetAxis { get; } = Load<SetAxisFn>(library, "SetAxis");
        public SetButtonFn SetBtn { get; } = Load<SetButtonFn>(library, "SetBtn");

        private static T Load<T>(nint library, string name) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));
    }
}
