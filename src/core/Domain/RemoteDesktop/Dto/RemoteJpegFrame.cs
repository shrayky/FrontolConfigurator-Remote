using MessagePack;

namespace Domain.RemoteDesktop.Dto;

[MessagePackObject]
public class RemoteJpegFrame
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }

    [Key("width")]
    public int Width { get; set; }

    [Key("height")]
    public int Height { get; set; }

    [Key("jpeg")]
    public byte[] Jpeg { get; set; } = [];

    [Key("capturedAtUnixMs")]
    public long CapturedAtUnixMs { get; set; }
}
