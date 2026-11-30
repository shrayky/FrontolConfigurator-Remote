using Domain.RemoteDesktop;
using Xunit;

namespace Domain.Tests;

public class SystemKeyHoldTests
{
    private static readonly DateTime Now = new(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Win запоминается со сроком MaxHold.
    /// </summary>
    [Fact]
    public void Hold_ставит_срок()
    {
        var hold = new SystemKeyHold();

        Assert.True(hold.Hold(0x5B, Now));
        Assert.True(hold.IsHeld(0x5B));
        Assert.Equal(1, hold.Count);
        Assert.Equal(Now + SystemKeyHold.MaxHold, hold.NextDeadline());
    }

    /// <summary>
    /// Обычные клавиши не удерживаются: им таймаут не нужен.
    /// </summary>
    [Theory]
    [InlineData(0x41)]
    [InlineData(0xA2)]
    [InlineData(0xBB)]
    public void Hold_игнорирует_не_системные(int vk)
    {
        var hold = new SystemKeyHold();

        Assert.False(hold.Hold(vk, Now));
        Assert.Equal(0, hold.Count);
        Assert.Null(hold.NextDeadline());
    }

    /// <summary>
    /// До срока клавиша не отпускается, после срока — отдаётся один раз.
    /// </summary>
    [Fact]
    public void TakeExpired_отдаёт_клавишу_по_сроку()
    {
        var hold = new SystemKeyHold();
        hold.Hold(0x5B, Now);

        Assert.Empty(hold.TakeExpired(Now + TimeSpan.FromMilliseconds(400)));
        Assert.True(hold.IsHeld(0x5B));

        Assert.Equal([0x5B], hold.TakeExpired(Now + SystemKeyHold.MaxHold));
        Assert.False(hold.IsHeld(0x5B));
        Assert.Empty(hold.TakeExpired(Now + SystemKeyHold.MaxHold));
    }

    /// <summary>
    /// Если клиент отпустил клавишу сам, таймаут ей уже не нужен.
    /// </summary>
    [Fact]
    public void Release_снимает_срок()
    {
        var hold = new SystemKeyHold();
        hold.Hold(0x5B, Now);

        Assert.True(hold.Release(0x5B));
        Assert.Equal(0, hold.Count);
        Assert.Empty(hold.TakeExpired(Now + SystemKeyHold.MaxHold));
    }

    /// <summary>
    /// Отпускание незнакомой клавиши ничего не ломает.
    /// </summary>
    [Fact]
    public void Release_без_нажатия()
    {
        var hold = new SystemKeyHold();

        Assert.False(hold.Release(0x5B));
        Assert.Equal(0, hold.Count);
    }

    /// <summary>
    /// Две системные клавиши держатся независимо, срок — самый ранний.
    /// </summary>
    [Fact]
    public void две_клавиши_держатся_независимо()
    {
        var hold = new SystemKeyHold();
        hold.Hold(0x5B, Now);
        hold.Hold(0x5D, Now + TimeSpan.FromMilliseconds(100));

        Assert.Equal(Now + SystemKeyHold.MaxHold, hold.NextDeadline());
        Assert.Equal([0x5B], hold.TakeExpired(Now + SystemKeyHold.MaxHold));
        Assert.Equal([0x5D], hold.TakeExpired(Now + SystemKeyHold.MaxHold + TimeSpan.FromMilliseconds(100)));
    }

    /// <summary>
    /// TakeAll забирает всё и очищает набор: дальше клавиши отпускает общий сброс ввода.
    /// </summary>
    [Fact]
    public void TakeAll_очищает_набор()
    {
        var hold = new SystemKeyHold();
        hold.Hold(0x5B, Now);
        hold.Hold(0x5C, Now);

        var keys = hold.TakeAll();

        Assert.Equal(2, keys.Length);
        Assert.Contains(0x5B, keys);
        Assert.Contains(0x5C, keys);
        Assert.Equal(0, hold.Count);
        Assert.Empty(hold.TakeAll());
    }
}
