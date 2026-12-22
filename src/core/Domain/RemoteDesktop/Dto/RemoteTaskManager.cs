using MessagePack;

namespace Domain.RemoteDesktop.Dto;

/// <summary>
/// Запрос запуска диспетчера задач на кассе.
/// </summary>
[MessagePackObject]
public class RemoteTaskManager
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }
}
