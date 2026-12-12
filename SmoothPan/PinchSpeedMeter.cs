using System.Diagnostics;

namespace SmoothPan;

internal sealed class PinchSpeedMeter
{
    internal const double RatingStepPerSecond = 0.12;
    private const double NominalFirstFrameSeconds = 1.0 / 120.0;
    private const double SmoothingSeconds = 0.05;
    private readonly double timestampFrequency;
    private long lastTimestamp;
    private bool initialized;

    internal double SmoothedLogScalePerSecond { get; private set; }
    internal int Rating { get; private set; } = 1;
    internal double Multiplier { get; private set; } = 0.25;

    internal PinchSpeedMeter(double timestampFrequency = 0)
    {
        this.timestampFrequency = timestampFrequency > 0 ? timestampFrequency : Stopwatch.Frequency;
    }

    internal double Update(double logarithmicScale, long timestamp)
    {
        if (!double.IsFinite(logarithmicScale))
            throw new ArgumentOutOfRangeException(nameof(logarithmicScale));

        double elapsedSeconds = initialized
            ? Math.Clamp((timestamp - lastTimestamp) / timestampFrequency, 0.001, 0.1)
            : NominalFirstFrameSeconds;
        double instantaneousRate = Math.Abs(logarithmicScale) / elapsedSeconds;

        if (!initialized)
        {
            SmoothedLogScalePerSecond = instantaneousRate;
            initialized = true;
        }
        else
        {
            double smoothingWeight = 1 - Math.Exp(-elapsedSeconds / SmoothingSeconds);
            SmoothedLogScalePerSecond +=
                (instantaneousRate - SmoothedLogScalePerSecond) * smoothingWeight;
        }

        lastTimestamp = timestamp;
        Rating = RatingFromRate(SmoothedLogScalePerSecond);
        Multiplier = MultiplierForRating(Rating);
        return Multiplier;
    }

    internal void Reset()
    {
        lastTimestamp = 0;
        initialized = false;
        SmoothedLogScalePerSecond = 0;
        Rating = 1;
        Multiplier = 0.25;
    }

    internal static int RatingFromRate(double logarithmicScalePerSecond)
    {
        if (!double.IsFinite(logarithmicScalePerSecond) || logarithmicScalePerSecond <= 0)
            return 1;
        return Math.Clamp((int)Math.Ceiling(logarithmicScalePerSecond / RatingStepPerSecond), 1, 9);
    }

    internal static double MultiplierForRating(int rating) => rating switch
    {
        <= 1 => 0.25,
        <= 3 => 0.5,
        <= 6 => 0.75,
        <= 8 => 1.0,
        _ => 1.5
    };
}
