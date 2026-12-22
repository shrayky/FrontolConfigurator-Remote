using MessagePack;

namespace Domain.RemoteDesktop.Dto;

/// <summary>
/// Запрос открытия каталога базы Frontol на кассе.
/// </summary>
[MessagePackObject]
public class RemoteFrontolDbFolder
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }
}
