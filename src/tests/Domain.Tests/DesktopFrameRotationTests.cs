using Domain.RemoteDesktop;
using Xunit;

namespace Domain.Tests;

public class DesktopFrameRotationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    public void без_поворота_размер_как_у_матрицы(int dxgiModeRotation)
    {
        Assert.Equal(0, DesktopFrameRotation.ClockwiseDegrees(dxgiModeRotation));
        Assert.Equal((1920, 1080), DesktopFrameRotation.SizeAfter(dxgiModeRotation, 1920, 1080));
    }

    [Fact]
    public void поворот_90_меняет_стороны()
    {
        Assert.Equal(90, DesktopFrameRotation.ClockwiseDegrees(2));
        Assert.Equal((1080, 1920), DesktopFrameRotation.SizeAfter(2, 1920, 1080));
    }

    [Fact]
    public void поворот_180_оставляет_стороны()
    {
        Assert.Equal(180, DesktopFrameRotation.ClockwiseDegrees(3));
        Assert.Equal((1920, 1080), DesktopFrameRotation.SizeAfter(3, 1920, 1080));
    }

    [Fact]
    public void поворот_270_меняет_стороны()
    {
        Assert.Equal(270, DesktopFrameRotation.ClockwiseDegrees(4));
        Assert.Equal((1080, 1920), DesktopFrameRotation.SizeAfter(4, 1920, 1080));
    }
}
