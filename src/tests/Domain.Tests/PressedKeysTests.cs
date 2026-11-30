using Domain.RemoteDesktop;
using Xunit;

namespace Domain.Tests;

public class PressedKeysTests
{
    /// <summary>
    /// Нажатие запоминается, отпускание убирает клавишу из набора.
    /// </summary>
    [Fact]
    public void Track_помнит_нажатие_и_отпускание()
    {
        var keys = new PressedKeys();

        Assert.True(keys.Track(0xA2, down: true));
        Assert.True(keys.IsDown(0xA2));
        Assert.Equal(1, keys.Count);

        Assert.True(keys.Track(0xA2, down: false));
        Assert.False(keys.IsDown(0xA2));
        Assert.Equal(0, keys.Count);
    }

    /// <summary>
    /// Автоповтор браузера присылает down повторно — клавиша остаётся в наборе один раз.
    /// </summary>
    [Fact]
    public void Track_повторное_нажатие_не_дублирует()
    {
        var keys = new PressedKeys();

        keys.Track(0x41, down: true);
        keys.Track(0x41, down: true);

        Assert.Equal(1, keys.Count);
    }

    /// <summary>
    /// Отпускание незнакомой клавиши ничего не ломает.
    /// </summary>
    [Fact]
    public void Track_отпускание_без_нажатия_ничего_не_меняет()
    {
        var keys = new PressedKeys();

        Assert.False(keys.Track(0x41, down: false));
        Assert.Equal(0, keys.Count);
    }

    /// <summary>
    /// Vk 0 — неизвестный code, его не запоминаем.
    /// </summary>
    [Fact]
    public void Track_игнорирует_vk_0()
    {
        var keys = new PressedKeys();

        Assert.False(keys.Track(0, down: true));
        Assert.Equal(0, keys.Count);
    }

    /// <summary>
    /// TakeAll отдаёт все зажатые клавиши и очищает набор: второй раз отпускать нечего.
    /// </summary>
    [Fact]
    public void TakeAll_отдаёт_клавиши_и_очищает()
    {
        var keys = new PressedKeys();
        keys.Track(0xA2, down: true);
        keys.Track(0xA0, down: true);

        var pressed = keys.TakeAll();

        Assert.Equal(2, pressed.Length);
        Assert.Contains(0xA2, pressed);
        Assert.Contains(0xA0, pressed);
        Assert.Empty(keys.TakeAll());
        Assert.Equal(0, keys.Count);
    }

    /// <summary>
    /// Пустой набор отдаётся пустым массивом, а не null.
    /// </summary>
    [Fact]
    public void TakeAll_пустой_набор()
    {
        var keys = new PressedKeys();

        Assert.Empty(keys.TakeAll());
    }
}
