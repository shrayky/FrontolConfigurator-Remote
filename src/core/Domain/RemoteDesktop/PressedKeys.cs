namespace Domain.RemoteDesktop;

/// <summary>
/// Помнит клавиши, которые агент нажал через SendInput: при обрыве ввода отпускание
/// может потеряться, и касса останется с зажатой клавишей.
/// </summary>
public sealed class PressedKeys
{
    private readonly HashSet<int> _down = [];

    public int Count => _down.Count;

    /// <summary>
    /// Запоминает нажатие или отпускание. Повторное нажатие уже зажатой клавиши
    /// (автоповтор браузера) набор не меняет.
    /// </summary>
    public bool Track(int vk, bool down)
    {
        if (!KeyboardSendFlags.ShouldSend(vk))
            return false;

        return down ? _down.Add(vk) : _down.Remove(vk);
    }

    public bool IsDown(int vk) => _down.Contains(vk);

    /// <summary>
    /// Отдаёт зажатые клавиши и очищает набор: отпустить их нужно ровно один раз.
    /// </summary>
    public int[] TakeAll()
    {
        if (_down.Count == 0)
            return [];

        var keys = _down.ToArray();
        _down.Clear();
        return keys;
    }
}
