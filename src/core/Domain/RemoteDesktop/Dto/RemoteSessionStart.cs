using MessagePack;

namespace Domain.RemoteDesktop.Dto;

/// <summary>
/// Уведомление о старте сессии: модулю достаточно идентификатора, остальные поля не обязательны.
/// </summary>
[MessagePackObject]
public class RemoteSessionStart
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }
}
