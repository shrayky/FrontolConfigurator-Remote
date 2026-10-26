namespace Domain.RemoteDesktop;

public static class DesktopFrameRotation
{
    /// <summary>
    /// Градусы по часовой, чтобы кадр DXGI совпал с логическим столом.
    /// Код — DXGI_MODE_ROTATION: 0 и 1 без поворота, 2/3/4 — 90/180/270.
    /// </summary>
    public static int ClockwiseDegrees(int dxgiModeRotation) => dxgiModeRotation switch
    {
        2 => 90,
        3 => 180,
        4 => 270,
        _ => 0
    };

    /// <summary>
    /// Размер кадра после поворота. При 90° и 270° стороны меняются местами.
    /// </summary>
    public static (int Width, int Height) SizeAfter(int dxgiModeRotation, int width, int height)
    {
        var degrees = ClockwiseDegrees(dxgiModeRotation);
        if (degrees is 90 or 270)
            return (height, width);

        return (width, height);
    }
}
