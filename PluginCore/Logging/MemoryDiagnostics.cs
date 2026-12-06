using System.Diagnostics;

namespace SCStreamDeck.Logging;

/// <summary>
///     Low-overhead memory snapshots for troubleshooting high memory usage.
///     Snapshots are single Info lines logged at a few key moments and by a slow monitor that only logs when
///     the working set changed noticeably. No allocations are tracked or retained between snapshots.
/// </summary>
public static class MemoryDiagnostics
{
    private const long MonitorIntervalMs = 10 * 60 * 1000;
    private const long MonitorChangeThresholdBytes = 50L * 1024 * 1024;

    private static readonly object s_lock = new();
    private static Timer? s_timer;
    private static long s_lastLoggedWorkingSet;

    public static void LogSnapshot(string stage)
    {
        try
        {
            Log.Info(Format(stage));
            Interlocked.Exchange(ref s_lastLoggedWorkingSet, Environment.WorkingSet);
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException)
        {
            Log.Warn($"[{nameof(MemoryDiagnostics)}] Snapshot failed: {ex.Message}");
        }
    }

    public static void StartMonitor()
    {
        lock (s_lock)
        {
            s_timer ??= new Timer(static _ => OnTick(), null, MonitorIntervalMs, MonitorIntervalMs);
        }
    }

    private static void OnTick()
    {
        long workingSet = Environment.WorkingSet;
        if (Math.Abs(workingSet - Interlocked.Read(ref s_lastLoggedWorkingSet)) >= MonitorChangeThresholdBytes)
        {
            LogSnapshot("monitor");
        }
    }

    private static string Format(string stage)
    {
        GCMemoryInfo gc = GC.GetGCMemoryInfo();
        using Process process = Process.GetCurrentProcess();

        return $"[{nameof(MemoryDiagnostics)}] {stage}: " +
               $"workingSet={ToMb(process.WorkingSet64)}MB private={ToMb(process.PrivateMemorySize64)}MB " +
               $"gcHeap={ToMb(GC.GetTotalMemory(false))}MB gcCommitted={ToMb(gc.TotalCommittedBytes)}MB " +
               $"gcFragmented={ToMb(gc.FragmentedBytes)}MB " +
               $"collections=gen0:{GC.CollectionCount(0)}/gen1:{GC.CollectionCount(1)}/gen2:{GC.CollectionCount(2)} " +
               $"threads={process.Threads.Count} handles={process.HandleCount}";
    }

    private static long ToMb(long bytes) => bytes / (1024 * 1024);
}
