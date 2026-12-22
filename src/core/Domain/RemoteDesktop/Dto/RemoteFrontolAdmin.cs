using MessagePack;

namespace Domain.RemoteDesktop.Dto;

/// <summary>
/// Запрос запуска Frontol Администратор на кассе.
/// </summary>
[MessagePackObject]
public class RemoteFrontolAdmin
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }
}
