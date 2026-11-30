namespace Domain.RemoteDesktop;

/// <summary>
/// Сторож простоя удалённого ввода. Если оператор давно не прислал ни одного события,
/// а клавиша или кнопка мыши числится нажатой, значит отпускание потерялось
/// (ушёл фокус, закрылось окно, оборвался вызов) — такой ввод надо снять.
/// </summary>
public static class InputIdlePolicy
{
    /// <summary>
    /// Порог бездействия. Модификаторы держат секундами, поэтому 10 с заметно больше
    /// обычной паузы между событиями, но меньше, чем кассир готов терпеть зажатую клавишу.
    /// </summary>
    public static readonly TimeSpan ReleaseAfter = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Как часто проверять простой. Чаще раза в 2 с смысла нет.
    /// </summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Пора ли отпускать: есть что отпускать и событий не было дольше порога.
    /// </summary>
    public static bool ShouldRelease(TimeSpan idle, bool hasPressed) =>
        hasPressed && idle >= ReleaseAfter;
}
