using Domain.RemoteDesktop;
using Xunit;

namespace Domain.Tests;

public class InputIdlePolicyTests
{
    /// <summary>
    /// Пока есть недавние события, зажатое не трогаем: оператор может держать Shift или Ctrl.
    /// </summary>
    [Fact]
    public void свежий_ввод_не_отпускаем()
    {
        Assert.False(InputIdlePolicy.ShouldRelease(TimeSpan.FromSeconds(3), hasPressed: true));
        Assert.False(InputIdlePolicy.ShouldRelease(TimeSpan.Zero, hasPressed: true));
    }

    /// <summary>
    /// После порога простоя зажатое отпускаем.
    /// </summary>
    [Fact]
    public void простой_дольше_порога_отпускаем()
    {
        Assert.True(InputIdlePolicy.ShouldRelease(InputIdlePolicy.ReleaseAfter, hasPressed: true));
        Assert.True(InputIdlePolicy.ShouldRelease(InputIdlePolicy.ReleaseAfter + TimeSpan.FromSeconds(5), hasPressed: true));
    }

    /// <summary>
    /// Отпускать нечего — не трогаем ничего, даже спустя час.
    /// </summary>
    [Fact]
    public void без_зажатого_ничего_не_делаем()
    {
        Assert.False(InputIdlePolicy.ShouldRelease(TimeSpan.FromHours(1), hasPressed: false));
    }

    /// <summary>
    /// Проверка чаще порога, иначе зажатое висело бы лишние секунды.
    /// </summary>
    [Fact]
    public void проверка_чаще_порога()
    {
        Assert.True(InputIdlePolicy.CheckInterval < InputIdlePolicy.ReleaseAfter);
    }
}
