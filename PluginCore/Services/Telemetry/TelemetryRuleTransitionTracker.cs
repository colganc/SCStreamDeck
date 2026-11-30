namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     Detects when a different explicit rule becomes active so its sound can be played once.
///     The first evaluation after construction or <see cref="Reset" /> only records the state (no sound), so
///     page switches and settings edits do not replay sounds.
/// </summary>
public sealed class TelemetryRuleTransitionTracker
{
    private readonly object _gate = new();
    private bool _hasBaseline;
    private readonly Func<DateTime> _utcNow;
    private readonly Dictionary<int, DateTime> _lastPlayed = [];
    private int _activeIndex = -1;

    public TelemetryRuleTransitionTracker() : this(() => DateTime.UtcNow)
    {
    }

    public TelemetryRuleTransitionTracker(Func<DateTime> utcNow)
    {
        _utcNow = utcNow;
    }

    public void Reset()
    {
        lock (_gate)
        {
            _hasBaseline = false;
            _lastPlayed.Clear();
        }
    }

    /// <summary>
    ///     Returns the sound to play when an explicit rule with data just became active; otherwise null.
    /// </summary>
    public string? OnEvaluated(TelemetryRuleMatch match) => OnEvaluated(match, out _);

    /// <summary>
    ///     Like <see cref="OnEvaluated(TelemetryRuleMatch)" />; <paramref name="entered" /> also tells when the
    ///     default rule just took over (with data), so its flags can be applied.
    /// </summary>
    public string? OnEvaluated(TelemetryRuleMatch match, out bool entered)
    {
        lock (_gate)
        {
            int previous = _activeIndex;
            bool hadBaseline = _hasBaseline;
            _activeIndex = match.Index;
            _hasBaseline = true;

            entered = hadBaseline && previous != match.Index && match.HasData;
            if (!entered || match.Index < 0)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(match.Rule.SoundPath))
            {
                return null;
            }

            DateTime now = _utcNow();
            if (match.Rule.SoundCooldownMs is > 0 and var cooldownMs
                && _lastPlayed.TryGetValue(match.Index, out DateTime last)
                && now - last < TimeSpan.FromMilliseconds(cooldownMs))
            {
                return null;
            }

            _lastPlayed[match.Index] = now;
            return match.Rule.SoundPath;
        }
    }
}
