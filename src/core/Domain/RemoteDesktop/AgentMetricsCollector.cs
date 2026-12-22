using Domain.RemoteDesktop.Dto;

namespace Domain.RemoteDesktop;

/// <summary>
/// Копит метрики JPEG-стрима за окно и отдаёт снимок, сбрасывая окно.
/// </summary>
public sealed class AgentMetricsCollector
{
    public static readonly TimeSpan ReportInterval = TimeSpan.FromSeconds(5);

    private DateTime _windowStartUtc;
    private int _framesSent;
    private int _framesSkipped;
    private int _framesDropped;
    private int _emptyCaptures;
    private double _captureSum;
    private double _captureMax;
    private int _captureCount;
    private double _sendSum;
    private double _sendMax;
    private int _sendCount;
    private int _lastJpegBytes;
    private long _sentBytes;
    private int _sentCount;
    private long _totalFramesSent;
    private long _totalFramesDropped;
    private long _totalBytesSent;

    public void Reset(DateTime utcNow)
    {
        _windowStartUtc = utcNow;
        _framesSent = 0;
        _framesSkipped = 0;
        _framesDropped = 0;
        _emptyCaptures = 0;
        _captureSum = 0;
        _captureMax = 0;
        _captureCount = 0;
        _sendSum = 0;
        _sendMax = 0;
        _sendCount = 0;
        _lastJpegBytes = 0;
        _sentBytes = 0;
        _sentCount = 0;
        _totalFramesSent = 0;
        _totalFramesDropped = 0;
        _totalBytesSent = 0;
    }

    public void RecordCapture(double milliseconds, int jpegBytes)
    {
        if (!double.IsFinite(milliseconds) || milliseconds < 0)
            milliseconds = 0;

        _captureCount++;
        _captureSum += milliseconds;
        if (milliseconds > _captureMax)
            _captureMax = milliseconds;
        _lastJpegBytes = Math.Max(0, jpegBytes);
    }

    public void RecordSent(int jpegBytes, double sendMs)
    {
        if (!double.IsFinite(sendMs) || sendMs < 0)
            sendMs = 0;
        if (jpegBytes < 0)
            jpegBytes = 0;

        _framesSent++;
        _sentBytes += jpegBytes;
        _sentCount++;
        _totalFramesSent++;
        _totalBytesSent += jpegBytes;
        _sendCount++;
        _sendSum += sendMs;
        if (sendMs > _sendMax)
            _sendMax = sendMs;
        _lastJpegBytes = jpegBytes;
    }

    public void RecordSkipped() => _framesSkipped++;

    public void RecordDropped()
    {
        _framesDropped++;
        _totalFramesDropped++;
    }

    public void RecordEmptyCapture() => _emptyCaptures++;

    public RemoteAgentMetrics Snapshot(
        Guid sessionId,
        int quality,
        int maxSide,
        int intervalMs,
        DateTime utcNow)
    {
        if (_windowStartUtc == default)
            _windowStartUtc = utcNow;

        var snapshot = new RemoteAgentMetrics
        {
            SessionId = sessionId,
            WindowMs = (int)Math.Clamp((utcNow - _windowStartUtc).TotalMilliseconds, 0, int.MaxValue),
            FramesSent = _framesSent,
            FramesSkipped = _framesSkipped,
            FramesDropped = _framesDropped,
            EmptyCaptures = _emptyCaptures,
            AvgCaptureMs = _captureCount > 0 ? _captureSum / _captureCount : 0,
            MaxCaptureMs = _captureMax,
            AvgSendMs = _sendCount > 0 ? _sendSum / _sendCount : 0,
            MaxSendMs = _sendMax,
            LastJpegBytes = _lastJpegBytes,
            AvgJpegBytes = _sentCount > 0 ? (int)(_sentBytes / _sentCount) : 0,
            Quality = quality,
            MaxSide = maxSide,
            IntervalMs = intervalMs,
            ReportedAtUnixMs = new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)).ToUnixTimeMilliseconds(),
            TotalFramesSent = _totalFramesSent,
            TotalFramesDropped = _totalFramesDropped,
            TotalBytesSent = _totalBytesSent
        };

        ResetWindow(utcNow, keepTotals: true);
        return snapshot;
    }

    private void ResetWindow(DateTime utcNow, bool keepTotals)
    {
        _windowStartUtc = utcNow;
        _framesSent = 0;
        _framesSkipped = 0;
        _framesDropped = 0;
        _emptyCaptures = 0;
        _captureSum = 0;
        _captureMax = 0;
        _captureCount = 0;
        _sendSum = 0;
        _sendMax = 0;
        _sendCount = 0;
        _lastJpegBytes = 0;
        _sentBytes = 0;
        _sentCount = 0;

        if (keepTotals)
            return;

        _totalFramesSent = 0;
        _totalFramesDropped = 0;
        _totalBytesSent = 0;
    }
}
