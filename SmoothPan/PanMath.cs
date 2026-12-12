namespace SmoothPan;

internal static class PanMath
{
    internal static (double X, double Y) MoveCenter(double x, double y,
        double pixelX, double pixelY, double viewWidth, double viewHeight,
        double pixelWidth, double pixelHeight, double sensitivity)
    {
        if (!double.IsFinite(pixelX) || !double.IsFinite(pixelY) ||
            !double.IsFinite(sensitivity) || sensitivity <= 0 ||
            pixelWidth <= 0 || pixelHeight <= 0 || viewWidth <= 0 || viewHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(pixelX));
        // Screen Y points down; drawing display coordinates point up.
        return (x - pixelX * viewWidth / pixelWidth * sensitivity,
                y + pixelY * viewHeight / pixelHeight * sensitivity);
    }
}

internal sealed class SubpixelMotion
{
    private double x;
    private double y;

    internal (int X, int Y) Add(double deltaX, double deltaY)
    {
        if (!double.IsFinite(deltaX) || !double.IsFinite(deltaY))
            throw new ArgumentOutOfRangeException(nameof(deltaX));
        x += deltaX;
        y += deltaY;
        int wholeX = (int)Math.Truncate(x);
        int wholeY = (int)Math.Truncate(y);
        x -= wholeX;
        y -= wholeY;
        return (wholeX, wholeY);
    }

    internal void Reset() => x = y = 0;
}
