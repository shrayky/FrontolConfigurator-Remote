using MessagePack;

namespace Domain.RemoteDesktop.Dto;

[MessagePackObject]
public class RemotePointer
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }

    [Key("x")]
    public float X { get; set; }

    [Key("y")]
    public float Y { get; set; }

    [Key("ev")]
    public string Ev { get; set; } = string.Empty;

    [Key("buttons")]
    public int Buttons { get; set; }

    [Key("delta")]
    public int Delta { get; set; }
}
