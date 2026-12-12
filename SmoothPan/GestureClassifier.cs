namespace SmoothPan;

internal enum GestureMode
{
    Waiting,
    Pan,
    Pinch
}

internal static class GestureClassifier
{
    // A scale change must be clear enough to beat normal finger-spacing noise.
    internal const double PinchLogThreshold = 0.0065;
    // Any ordinary centroid motion defaults immediately to the high-priority pan path.
    internal const double PanPixelThreshold = 0.45;
    // A provisional pan can still become pinch briefly, but only with stronger evidence.
    internal const double PanCorrectionPinchLogThreshold = 0.015;
    internal const int PanCorrectionFrames = 10;

    internal static GestureMode Decide(double translationX, double translationY, double logarithmicScale)
    {
        if (!double.IsFinite(translationX) || !double.IsFinite(translationY) ||
            !double.IsFinite(logarithmicScale))
            throw new ArgumentOutOfRangeException(nameof(translationX));

        if (Math.Abs(logarithmicScale) >= PinchLogThreshold) return GestureMode.Pinch;
        double panThresholdSquared = PanPixelThreshold * PanPixelThreshold;
        if (translationX * translationX + translationY * translationY >= panThresholdSquared)
            return GestureMode.Pan;
        return GestureMode.Waiting;
    }

    internal static double LogScale(float scale) =>
        float.IsFinite(scale) && scale > 0 ? Math.Log(scale) : 0;
}
