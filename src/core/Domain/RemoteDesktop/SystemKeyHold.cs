namespace Domain.RemoteDesktop;

/// <summary>
/// Держит Win/Menu не дольше <see cref="MaxHold"/>. Отпускание может потеряться
/// (открылось «Пуск», ушёл фокус), а залипшая Win превращает «+» кассира в Win + «+»
/// и открывает Лупу. Поэтому по сроку клавиша снимается сама.
/// </summary>
public sealed class SystemKeyHold
{
    /// <summary>
    /// Сколько Win/Menu могут оставаться нажатыми. Человек не держит их дольше,
    /// а Windows успевает открыть «Пуск» или поймать Win+R.
    /// </summary>
    public static readonly TimeSpan MaxHold = TimeSpan.FromMilliseconds(500);

    private readonly Dictionary<int, DateTime> _deadlines = [];

    public int Count => _deadlines.Count;

    /// <summary>
    /// Запоминает нажатие системной клавиши и срок, когда её нужно отпустить.
    /// Обычные клавиши не удерживаются.
    /// </summary>
    public bool Hold(int vk, DateTime utcNow)
    {
        if (!KeyboardSendFlags.IsSystemKey(vk))
            return false;

        _deadlines[vk] = utcNow + MaxHold;
        return true;
    }

    /// <summary>
    /// Забывает клавишу: клиент прислал отпускание сам, таймаут ей уже не нужен.
    /// </summary>
    public bool Release(int vk) => _deadlines.Remove(vk);

    public bool IsHeld(int vk) => _deadlines.ContainsKey(vk);

    /// <summary>
    /// Ближайший срок отпускания или null, если держать нечего.
    /// </summary>
    public DateTime? NextDeadline()
    {
        if (_deadlines.Count == 0)
            return null;

        var next = DateTime.MaxValue;
        foreach (var deadline in _deadlines.Values)
        {
            if (deadline < next)
                next = deadline;
        }

        return next;
    }

    /// <summary>
    /// Отдаёт клавиши, у которых срок вышел, и убирает их из набора.
    /// </summary>
    public int[] TakeExpired(DateTime utcNow)
    {
        if (_deadlines.Count == 0)
            return [];

        var expired = new List<int>();
        foreach (var pair in _deadlines)
        {
            if (pair.Value <= utcNow)
                expired.Add(pair.Key);
        }

        foreach (var vk in expired)
            _deadlines.Remove(vk);

        return expired.ToArray();
    }

    /// <summary>
    /// Забывает все клавиши: их отпускает общий сброс ввода.
    /// </summary>
    public int[] TakeAll()
    {
        if (_deadlines.Count == 0)
            return [];

        var keys = _deadlines.Keys.ToArray();
        _deadlines.Clear();
        return keys;
    }
}
