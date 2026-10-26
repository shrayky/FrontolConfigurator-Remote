using System.Drawing;
using System.Runtime.Versioning;
using Capture;
using Xunit;

namespace Domain.Tests;

[SupportedOSPlatform("windows")]
public class DesktopBitmapRotationTests
{
    [Fact]
    public void без_поворота_пиксели_на_месте()
    {
        using var bitmap = Row(Color.Red, Color.Blue);

        DesktopBitmapRotation.Apply(bitmap, 0);

        Assert.Equal(2, bitmap.Width);
        Assert.Equal(1, bitmap.Height);
        Assert.Equal(Color.FromArgb(255, 255, 0, 0), bitmap.GetPixel(0, 0));
        Assert.Equal(Color.FromArgb(255, 0, 0, 255), bitmap.GetPixel(1, 0));
    }

    [Fact]
    public void поворот_90_ставит_левый_пиксель_сверху()
    {
        using var bitmap = Row(Color.Red, Color.Blue);

        DesktopBitmapRotation.Apply(bitmap, 90);

        Assert.Equal(1, bitmap.Width);
        Assert.Equal(2, bitmap.Height);
        Assert.Equal(Color.FromArgb(255, 255, 0, 0), bitmap.GetPixel(0, 0));
        Assert.Equal(Color.FromArgb(255, 0, 0, 255), bitmap.GetPixel(0, 1));
    }

    [Fact]
    public void поворот_180_меняет_пиксели_местами()
    {
        using var bitmap = Row(Color.Red, Color.Blue);

        DesktopBitmapRotation.Apply(bitmap, 180);

        Assert.Equal(2, bitmap.Width);
        Assert.Equal(1, bitmap.Height);
        Assert.Equal(Color.FromArgb(255, 0, 0, 255), bitmap.GetPixel(0, 0));
        Assert.Equal(Color.FromArgb(255, 255, 0, 0), bitmap.GetPixel(1, 0));
    }

    [Fact]
    public void поворот_270_ставит_правый_пиксель_сверху()
    {
        using var bitmap = Row(Color.Red, Color.Blue);

        DesktopBitmapRotation.Apply(bitmap, 270);

        Assert.Equal(1, bitmap.Width);
        Assert.Equal(2, bitmap.Height);
        Assert.Equal(Color.FromArgb(255, 0, 0, 255), bitmap.GetPixel(0, 0));
        Assert.Equal(Color.FromArgb(255, 255, 0, 0), bitmap.GetPixel(0, 1));
    }

    private static Bitmap Row(Color left, Color right)
    {
        var bitmap = new Bitmap(2, 1);
        bitmap.SetPixel(0, 0, left);
        bitmap.SetPixel(1, 0, right);
        return bitmap;
    }
}
