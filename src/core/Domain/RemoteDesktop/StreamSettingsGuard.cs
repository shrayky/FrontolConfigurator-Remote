namespace Domain.RemoteDesktop;

/// <summary>
/// Допустимые диапазоны параметров потока: пресеты оператора и адаптивный режим должны
/// укладываться в них, а не в жёсткий список пар.
/// </summary>
public static class StreamSettingsGuard
{
    public const int MinQuality = 20;
    public const int MaxQuality = 80;
    public const int MinMaxSide = 480;
    public const int MaxMaxSide = 1920;
    public const int MinIntervalMs = 33;
    public const int MaxIntervalMs = 500;

    public static bool IsAllowed(int quality, int maxSide, int intervalMs) =>
        quality is >= MinQuality and <= MaxQuality
        && maxSide is >= MinMaxSide and <= MaxMaxSide
        && IsIntervalAllowed(intervalMs);

    public static bool IsIntervalAllowed(int intervalMs) =>
        intervalMs is >= MinIntervalMs and <= MaxIntervalMs;
}
