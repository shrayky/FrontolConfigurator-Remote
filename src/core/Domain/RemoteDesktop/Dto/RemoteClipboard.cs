using MessagePack;

namespace Domain.RemoteDesktop.Dto;

[MessagePackObject]
public class RemoteClipboard
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }

    [Key("text")]
    public string Text { get; set; } = string.Empty;
}
