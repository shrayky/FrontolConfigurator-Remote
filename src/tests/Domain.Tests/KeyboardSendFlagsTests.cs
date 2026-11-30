using Domain.RemoteDesktop;
using Xunit;

namespace Domain.Tests;

public class KeyboardSendFlagsTests
{
    /// <summary>
    /// Обычная буква — без extended, down без KEYUP.
    /// </summary>
    [Fact]
    public void From_буква_вниз_без_флагов()
    {
        Assert.Equal(0u, KeyboardSendFlags.From(down: true, vk: 0x41));
    }

    /// <summary>
    /// Отпускание буквы — только KEYUP.
    /// </summary>
    [Fact]
    public void From_буква_вверх_keyup()
    {
        Assert.Equal(KeyboardSendFlags.KeyUp, KeyboardSendFlags.From(down: false, vk: 0x41));
    }

    /// <summary>
    /// Стрелки, Delete, правый Ctrl и Win/Menu — extended, иначе Windows шлёт не ту клавишу.
    /// </summary>
    [Theory]
    [InlineData(0x25)]
    [InlineData(0x26)]
    [InlineData(0x27)]
    [InlineData(0x28)]
    [InlineData(0x2E)]
    [InlineData(0xA3)]
    [InlineData(0xA5)]
    [InlineData(0x5B)]
    [InlineData(0x5C)]
    [InlineData(0x5D)]
    public void From_extended_клавиши(int vk)
    {
        Assert.Equal(KeyboardSendFlags.Extended, KeyboardSendFlags.From(down: true, vk: vk));
        Assert.Equal(
            KeyboardSendFlags.Extended | KeyboardSendFlags.KeyUp,
            KeyboardSendFlags.From(down: false, vk: vk));
    }

    /// <summary>
    /// Vk 0 не отправляем — это неизвестный code с сервера.
    /// </summary>
    [Fact]
    public void ShouldSend_false_если_vk_0()
    {
        Assert.False(KeyboardSendFlags.ShouldSend(0));
        Assert.True(KeyboardSendFlags.ShouldSend(0x41));
    }

    /// <summary>
    /// Win и Menu — системные: их держим по таймауту, а не до отпускания клиентом.
    /// </summary>
    [Theory]
    [InlineData(0x5B, true)]
    [InlineData(0x5C, true)]
    [InlineData(0x5D, true)]
    [InlineData(0xA2, false)]
    [InlineData(0x41, false)]
    public void IsSystemKey_только_win_и_menu(int vk, bool expected)
    {
        Assert.Equal(expected, KeyboardSendFlags.IsSystemKey(vk));
    }

    /// <summary>
    /// «+»/«−» (верхний ряд и цифровой блок) — клавиши зума: с зажатой Win это Лупа.
    /// </summary>
    [Theory]
    [InlineData(0xBB, true)]
    [InlineData(0x6B, true)]
    [InlineData(0xBD, true)]
    [InlineData(0x6D, true)]
    [InlineData(0x41, false)]
    [InlineData(0xA0, false)]
    public void IsZoomKey_плюс_и_минус(int vk, bool expected)
    {
        Assert.Equal(expected, KeyboardSendFlags.IsZoomKey(vk));
    }

    /// <summary>
    /// Перед диспетчером и при стопе сессии отпускаем Ctrl, Alt, Shift, оба Win и Menu.
    /// </summary>
    [Fact]
    public void ReleaseVirtualKeys_модификаторы_и_системные()
    {
        Assert.Equal([0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C, 0x5D], KeyboardSendFlags.ReleaseVirtualKeys);
    }
}
