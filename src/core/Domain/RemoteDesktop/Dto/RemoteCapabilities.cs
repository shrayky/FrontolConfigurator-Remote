using MessagePack;

namespace Domain.RemoteDesktop.Dto;

[MessagePackObject]
public class RemoteCapabilities
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }

    [Key("streamSettings")]
    public bool StreamSettings { get; set; }

    [Key("clipboard")]
    public bool Clipboard { get; set; }

    [Key("textInput")]
    public bool TextInput { get; set; }
}
