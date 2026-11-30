namespace Domain.RemoteDesktop;

/// <summary>
/// Ограничивает текст одного сообщения мобильной клавиатуры.
/// </summary>
public static class TextInputGuard
{
    public const int MaxChars = 1024;

    public static bool IsAllowed(string? text) =>
        !string.IsNullOrEmpty(text) && text.Length <= MaxChars;
}
