using Domain.RemoteDesktop;
using Xunit;

namespace Domain.Tests;

public class StreamSettingsGuardTests
{
    [Fact]
    public void IsAllowed_true_для_среднего_качества_и_обычной_скорости()
    {
        Assert.True(StreamSettingsGuard.IsAllowed(40, 1280, 67));
    }

    [Fact]
    public void IsAllowed_true_для_всех_пресетов()
    {
        Assert.True(StreamSettingsGuard.IsAllowed(25, 960, 200));
        Assert.True(StreamSettingsGuard.IsAllowed(60, 1600, 40));
    }

    [Fact]
    public void IsAllowed_true_для_адаптивных_значений_внутри_диапазонов()
    {
        Assert.True(StreamSettingsGuard.IsAllowed(20, 480, 33));
        Assert.True(StreamSettingsGuard.IsAllowed(55, 1120, 120));
        Assert.True(StreamSettingsGuard.IsAllowed(80, 1920, 500));
    }

    [Fact]
    public void IsAllowed_false_для_чисел_вне_диапазонов()
    {
        Assert.False(StreamSettingsGuard.IsAllowed(19, 1280, 67));
        Assert.False(StreamSettingsGuard.IsAllowed(81, 1280, 67));
        Assert.False(StreamSettingsGuard.IsAllowed(40, 479, 67));
        Assert.False(StreamSettingsGuard.IsAllowed(40, 1921, 67));
        Assert.False(StreamSettingsGuard.IsAllowed(40, 1280, 32));
        Assert.False(StreamSettingsGuard.IsAllowed(40, 1280, 501));
    }
}
