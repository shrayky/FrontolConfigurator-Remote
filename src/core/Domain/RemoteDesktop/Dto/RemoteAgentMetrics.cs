using MessagePack;

namespace Domain.RemoteDesktop.Dto;

/// <summary>
/// Агрегированные метрики remote-модуля за окно отчёта (обычно 5 секунд).
/// </summary>
[MessagePackObject]
public class RemoteAgentMetrics
{
    [Key("sessionId")]
    public Guid SessionId { get; set; }

    [Key("windowMs")]
    public int WindowMs { get; set; }

    [Key("framesSent")]
    public int FramesSent { get; set; }

    [Key("framesSkipped")]
    public int FramesSkipped { get; set; }

    [Key("framesDropped")]
    public int FramesDropped { get; set; }

    [Key("emptyCaptures")]
    public int EmptyCaptures { get; set; }

    [Key("avgCaptureMs")]
    public double AvgCaptureMs { get; set; }

    [Key("maxCaptureMs")]
    public double MaxCaptureMs { get; set; }

    [Key("avgSendMs")]
    public double AvgSendMs { get; set; }

    [Key("maxSendMs")]
    public double MaxSendMs { get; set; }

    [Key("lastJpegBytes")]
    public int LastJpegBytes { get; set; }

    [Key("avgJpegBytes")]
    public int AvgJpegBytes { get; set; }

    [Key("quality")]
    public int Quality { get; set; }

    [Key("maxSide")]
    public int MaxSide { get; set; }

    [Key("intervalMs")]
    public int IntervalMs { get; set; }

    [Key("protocol")]
    public string Protocol { get; set; } = string.Empty;

    [Key("reportedAtUnixMs")]
    public long ReportedAtUnixMs { get; set; }

    [Key("totalFramesSent")]
    public long TotalFramesSent { get; set; }

    [Key("totalFramesDropped")]
    public long TotalFramesDropped { get; set; }

    [Key("totalBytesSent")]
    public long TotalBytesSent { get; set; }
}
