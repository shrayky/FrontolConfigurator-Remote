using Domain.RemoteDesktop;
using Xunit;

namespace Domain.Tests;

public class AgentMetricsCollectorTests
{
    private static readonly Guid SessionId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    [Fact]
    public void снимок_считает_средние_и_сбрасывает_окно()
    {
        var collector = new AgentMetricsCollector();
        var start = new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc);
        collector.Reset(start);

        collector.RecordCapture(10, 50_000);
        collector.RecordSent(50_000, 2);
        collector.RecordCapture(20, 70_000);
        collector.RecordSent(70_000, 4);
        collector.RecordSkipped();
        collector.RecordDropped();
        collector.RecordEmptyCapture();

        var snapshot = collector.Snapshot(SessionId, 40, 1280, 67, start.AddSeconds(5));

        Assert.Equal(SessionId, snapshot.SessionId);
        Assert.Equal(5000, snapshot.WindowMs);
        Assert.Equal(2, snapshot.FramesSent);
        Assert.Equal(1, snapshot.FramesSkipped);
        Assert.Equal(1, snapshot.FramesDropped);
        Assert.Equal(1, snapshot.EmptyCaptures);
        Assert.Equal(15, snapshot.AvgCaptureMs, 3);
        Assert.Equal(20, snapshot.MaxCaptureMs, 3);
        Assert.Equal(3, snapshot.AvgSendMs, 3);
        Assert.Equal(4, snapshot.MaxSendMs, 3);
        Assert.Equal(60_000, snapshot.AvgJpegBytes);
        Assert.Equal(70_000, snapshot.LastJpegBytes);
        Assert.Equal(40, snapshot.Quality);
        Assert.Equal(1280, snapshot.MaxSide);
        Assert.Equal(67, snapshot.IntervalMs);
        Assert.Equal(2, snapshot.TotalFramesSent);
        Assert.Equal(120_000, snapshot.TotalBytesSent);
        Assert.Equal(1, snapshot.TotalFramesDropped);
        Assert.Equal(new DateTimeOffset(start.AddSeconds(5)).ToUnixTimeMilliseconds(), snapshot.ReportedAtUnixMs);

        var next = collector.Snapshot(SessionId, 40, 1280, 67, start.AddSeconds(10));

        Assert.Equal(5000, next.WindowMs);
        Assert.Equal(0, next.FramesSent);
        Assert.Equal(0, next.AvgCaptureMs, 3);
        Assert.Equal(0, next.AvgJpegBytes);
        Assert.Equal(2, next.TotalFramesSent);
        Assert.Equal(120_000, next.TotalBytesSent);
    }

    [Fact]
    public void пустое_окно_не_делит_на_ноль()
    {
        var collector = new AgentMetricsCollector();
        var start = new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc);
        collector.Reset(start);

        var snapshot = collector.Snapshot(SessionId, 25, 960, 200, start.AddSeconds(5));

        Assert.Equal(0, snapshot.AvgCaptureMs, 3);
        Assert.Equal(0, snapshot.AvgSendMs, 3);
        Assert.Equal(0, snapshot.AvgJpegBytes);
        Assert.Equal(5000, snapshot.WindowMs);
    }

    [Fact]
    public void окно_отчёта_пять_секунд()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), AgentMetricsCollector.ReportInterval);
    }
}
