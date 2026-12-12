using System.Diagnostics;

namespace SmoothPan;

internal sealed class MiddleButtonGuard
{
    private readonly double timestampFrequency;
    private long lastReleaseTimestamp;
    private bool hasReleased;

    internal MiddleButtonGuard(double timestampFrequency = 0)
    {
        this.timestampFrequency = timestampFrequency > 0 ? timestampFrequency : Stopwatch.Frequency;
    }

    internal bool CanPress(long timestamp, int minimumGapMilliseconds, out int remainingMilliseconds)
    {
        if (minimumGapMilliseconds <= 0 || !hasReleased)
        {
            remainingMilliseconds = 0;
            return true;
        }

        double elapsedMilliseconds = Math.Max(0,
            (timestamp - lastReleaseTimestamp) * 1000.0 / timestampFrequency);
        if (elapsedMilliseconds >= minimumGapMilliseconds)
        {
            remainingMilliseconds = 0;
            return true;
        }

        remainingMilliseconds = (int)Math.Ceiling(minimumGapMilliseconds - elapsedMilliseconds);
        return false;
    }

    internal void RecordRelease(long timestamp)
    {
        lastReleaseTimestamp = timestamp;
        hasReleased = true;
    }
}
