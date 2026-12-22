using MessagePack;

namespace Domain.RemoteDesktop.Dto;

[MessagePackObject]
public class RemoteStreamSettings
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }

    [Key("quality")]
    public int Quality { get; set; }

    [Key("maxSide")]
    public int MaxSide { get; set; }

    [Key("intervalMs")]
    public int IntervalMs { get; set; }
}
