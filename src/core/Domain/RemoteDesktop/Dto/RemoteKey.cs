using MessagePack;

namespace Domain.RemoteDesktop.Dto;

[MessagePackObject]
public class RemoteKey
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }

    /// <summary>
    /// KeyboardEvent.code из браузера.
    /// </summary>
    [Key("code")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Windows virtual-key, заполняет сервер Командера.
    /// </summary>
    [Key("vk")]
    public int Vk { get; set; }

    [Key("down")]
    public bool Down { get; set; }

    [Key("repeat")]
    public bool Repeat { get; set; }
}
