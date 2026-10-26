using System.Drawing;
using System.Runtime.Versioning;

namespace Capture;

internal static class DesktopBitmapRotation
{
    /// <summary>
    /// Поворачивает кадр по часовой, чтобы он совпал с логическим столом.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static void Apply(Bitmap bitmap, int clockwiseDegrees)
    {
        var flip = clockwiseDegrees switch
        {
            90 => RotateFlipType.Rotate90FlipNone,
            180 => RotateFlipType.Rotate180FlipNone,
            270 => RotateFlipType.Rotate270FlipNone,
            _ => RotateFlipType.RotateNoneFlipNone
        };

        if (flip == RotateFlipType.RotateNoneFlipNone)
            return;

        bitmap.RotateFlip(flip);
    }
}
