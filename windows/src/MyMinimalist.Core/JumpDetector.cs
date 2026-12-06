namespace MyMinimalist.Core;

/// <summary>
/// Notices the wall clock being set by hand: between two observations, wall-clock time (which can be changed) should
/// advance as much as a monotonic tick count (which can't). Daylight saving and time-zone changes don't count, because
/// the wall clock is observed in UTC.
/// </summary>
public sealed class JumpDetector
{
    /// <summary>Windows' own time sync makes small corrections; anything bigger than this was a deliberate change.</summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(2);

    private DateTime lastWallUtc;
    private long? lastTickMs;

    /// <summary>Records an observation; true if the wall clock jumped since the previous one.</summary>
    public bool Observe(DateTime wallUtc, long tickMs)
    {
        var jumped = false;
        if (lastTickMs is { } lastTick)
        {
            var wallDelta = wallUtc - lastWallUtc;
            var tickDelta = TimeSpan.FromMilliseconds(tickMs - lastTick);
            jumped = (wallDelta - tickDelta).Duration() > Tolerance;
        }
        lastWallUtc = wallUtc;
        lastTickMs = tickMs;
        return jumped;
    }

    /// <summary>Forgets the last observation, e.g. after the computer was asleep.</summary>
    public void Reset() => lastTickMs = null;
}
