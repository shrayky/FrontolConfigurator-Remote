namespace Domain.RemoteDesktop;

/// <summary>
/// Флаги KEYBDINPUT для SendInput по virtual-key.
/// </summary>
public static class KeyboardSendFlags
{
    public const uint Extended = 0x0001;
    public const uint KeyUp = 0x0002;

    private const int LeftWin = 0x5B;
    private const int RightWin = 0x5C;
    private const int Apps = 0x5D;

    /// <summary>
    /// Vk 0 — неизвестный code, в SendInput не отправляем.
    /// </summary>
    public static bool ShouldSend(int vk) => vk != 0;

    /// <summary>
    /// Системная клавиша Windows: Win, второй Win и Menu. Их держим не дольше
    /// <see cref="SystemKeyHold.MaxHold"/>: залипшая Win открывает Лупу (Win + «+»).
    /// </summary>
    public static bool IsSystemKey(int vk) => vk is LeftWin or RightWin or Apps;

    /// <summary>
    /// Клавиши, из которых Windows собирает зум и Лупу: Win + «+»/«−».
    /// На кассе «+» закрывает чек, поэтому с зажатой Win они опаснее остальных.
    /// </summary>
    public static bool IsZoomKey(int vk) => vk is 0x6B or 0xBB or 0x6D or 0xBD;

    /// <summary>
    /// Клавиши, которые отпускаем даже без учёта нажатий: модификаторы и Win/Menu.
    /// </summary>
    public static readonly int[] ReleaseVirtualKeys = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, LeftWin, RightWin, Apps];

    /// <summary>
    /// Собирает dwFlags: KEYUP при отпускании, EXTENDED для стрелок и правых модификаторов.
    /// </summary>
    public static uint From(bool down, int vk)
    {
        uint flags = 0;
        if (!down)
            flags |= KeyUp;
        if (IsExtended(vk))
            flags |= Extended;
        return flags;
    }

    private static bool IsExtended(int vk) =>
        vk is 0x21 or 0x22 or 0x23 or 0x24
            or 0x25 or 0x26 or 0x27 or 0x28
            or 0x2C or 0x2D or 0x2E
            or LeftWin or RightWin or Apps
            or 0x6F or 0x90
            or 0xA3 or 0xA5;
}
