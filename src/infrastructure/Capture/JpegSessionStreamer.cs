using System.Diagnostics;
using Domain.RemoteDesktop;
using Domain.RemoteDesktop.Dto;
using Microsoft.Extensions.Logging;

namespace Capture;

public sealed class JpegSessionStreamer
{
    private readonly IScreenCapture _capture;
    private readonly StreamCaptureSettings _settings;
    private readonly ILogger<JpegSessionStreamer> _logger;
    private readonly object _sync = new();

    private CancellationTokenSource? _cts;
    private Guid _sessionId;

    public JpegSessionStreamer(IScreenCapture capture, StreamCaptureSettings settings, ILogger<JpegSessionStreamer> logger)
    {
        _capture = capture;
        _settings = settings;
        _logger = logger;
    }

    /// <summary>
    /// Возвращает true, если сейчас идёт захват кадров.
    /// </summary>
    public bool IsRunning
    {
        get
        {
            lock (_sync)
                return _cts is { IsCancellationRequested: false };
        }
    }

    /// <summary>
    /// Сессия, кадры которой отправляются сейчас. Guid.Empty — стрим остановлен.
    /// </summary>
    public Guid ActiveSessionId
    {
        get
        {
            lock (_sync)
                return _cts is { IsCancellationRequested: false } ? _sessionId : Guid.Empty;
        }
    }

    /// <summary>
    /// Идёт ли стрим именно этой сессии: по этому признаку принимается ввод.
    /// </summary>
    public bool IsSessionActive(Guid sessionId)
    {
        lock (_sync)
            return _cts is { IsCancellationRequested: false } && _sessionId == sessionId;
    }

    /// <summary>
    /// Запускает цикл захвата экрана и отправки JPEG для сессии (политика ограничивает до ~15 кадр/с).
    /// </summary>
    public void Start(
        Guid sessionId,
        Func<RemoteJpegFrame, CancellationToken, Task<bool>> sendFrame,
        Func<RemoteAgentMetrics, CancellationToken, Task>? reportMetrics = null)
    {
        CancellationTokenSource cts;
        lock (_sync)
        {
            CancelUnlocked();
            _sessionId = sessionId;
            cts = new CancellationTokenSource();
            _cts = cts;
        }

        var token = cts.Token;
        _ = Task.Run(() => RunAsync(sessionId, sendFrame, reportMetrics, token, cts), token);
    }

    /// <summary>
    /// Останавливает стрим указанной сессии.
    /// </summary>
    public void Stop(Guid sessionId)
    {
        lock (_sync)
        {
            if (_cts == null || _sessionId != sessionId)
                return;
            CancelUnlocked();
        }
    }

    /// <summary>
    /// Останавливает текущий стрим независимо от идентификатора сессии.
    /// </summary>
    public void Stop()
    {
        lock (_sync)
            CancelUnlocked();
    }

    private void CancelUnlocked()
    {
        _cts?.Cancel();
        _cts = null;
    }

    /// <summary>
    /// Сбрасывает состояние, когда цикл кадров завершился сам (в том числе из-за ошибки):
    /// иначе IsRunning и ActiveSessionId продолжали бы врать, и агент принимал бы ввод
    /// при отсутствии кадров. Сбрасываем только если стрим не перезапустили на другую сессию.
    /// </summary>
    private void EndSession(Guid sessionId, CancellationTokenSource cts, bool faulted, Exception? error)
    {
        lock (_sync)
        {
            if (_cts != cts)
                return;

            _cts = null;
            _sessionId = Guid.Empty;
            cts.Cancel();
        }

        if (faulted)
        {
            _logger.LogError(
                error,
                "Стрим JPEG сессии {SessionId} аварийно завершён, ввод более не принимается",
                sessionId);
        }
        else
        {
            _logger.LogInformation("Стрим JPEG сессии {SessionId} остановлен", sessionId);
        }
    }

    private async Task RunAsync(
        Guid sessionId,
        Func<RemoteJpegFrame, CancellationToken, Task<bool>> sendFrame,
        Func<RemoteAgentMetrics, CancellationToken, Task>? reportMetrics,
        CancellationToken token,
        CancellationTokenSource cts)
    {
        var policy = new FrameSendPolicy();
        var collector = new AgentMetricsCollector();
        var lastEmptyLog = DateTime.MinValue;
        var firstSendLogged = false;
        var faulted = false;
        Exception? failure = null;
        var metricsNow = DateTime.UtcNow;
        var lastMetricsReport = metricsNow;
        collector.Reset(metricsNow);
        try
        {
            while (!token.IsCancellationRequested)
            {
                // Пресет читается на каждой итерации: он может смениться на лету, стрим при этом не перезапускается.
                var intervalMs = _settings.IntervalMs;
                policy.SetIntervalMs(intervalMs);

                if (!OperatingSystem.IsWindows())
                {
                    await Task.Delay(intervalMs, token);
                    continue;
                }

                var captureWatch = Stopwatch.StartNew();
                var (width, height, jpeg) = _capture.Capture();
                captureWatch.Stop();
                var utcNow = DateTime.UtcNow;
                var captureMs = captureWatch.Elapsed.TotalMilliseconds;

                if (jpeg.Length == 0)
                {
                    collector.RecordEmptyCapture();
                    if (utcNow - lastEmptyLog >= TimeSpan.FromSeconds(5))
                    {
                        lastEmptyLog = utcNow;
                        _logger.LogWarning(
                            "Пустой JPEG-кадр сессии {SessionId}: захват экрана недоступен (возможно Session 0)",
                            sessionId);
                    }
                }
                else
                {
                    collector.RecordCapture(captureMs, jpeg.Length);
                }

                if (policy.ShouldSend(jpeg, utcNow))
                {
                    var sendWatch = Stopwatch.StartNew();
                    var sent = await sendFrame(new RemoteJpegFrame
                    {
                        SessionId = sessionId,
                        Width = width,
                        Height = height,
                        Jpeg = jpeg,
                        CapturedAtUnixMs = new DateTimeOffset(utcNow).ToUnixTimeMilliseconds()
                    }, token);
                    sendWatch.Stop();

                    if (sent && !firstSendLogged)
                    {
                        collector.RecordSent(jpeg.Length, sendWatch.Elapsed.TotalMilliseconds);
                        firstSendLogged = true;
                        _logger.LogInformation(
                            "Первый JPEG-кадр сессии {SessionId}: {Width}x{Height}, {Bytes} байт",
                            sessionId, width, height, jpeg.Length);
                    }
                    else if (sent)
                    {
                        collector.RecordSent(jpeg.Length, sendWatch.Elapsed.TotalMilliseconds);
                    }
                    else
                    {
                        collector.RecordDropped();
                    }
                }
                else
                {
                    collector.RecordSkipped();
                }

                if (reportMetrics != null && utcNow - lastMetricsReport >= AgentMetricsCollector.ReportInterval)
                {
                    lastMetricsReport = utcNow;
                    var metrics = collector.Snapshot(
                        sessionId,
                        _settings.Quality,
                        _settings.MaxSide,
                        intervalMs,
                        utcNow);
                    _ = ReportMetricsAsync(sessionId, reportMetrics, metrics, token);
                }

                await Task.Delay(intervalMs, token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            faulted = true;
            failure = ex;
            _logger.LogError(ex, "Ошибка стрима JPEG сессии {SessionId}", sessionId);
        }
        finally
        {
            EndSession(sessionId, cts, faulted, failure);
        }
    }

    /// <summary>
    /// Отправка метрик не должна тормозить захват кадров: ошибка транспорта только пишется в лог.
    /// </summary>
    private async Task ReportMetricsAsync(
        Guid sessionId,
        Func<RemoteAgentMetrics, CancellationToken, Task> reportMetrics,
        RemoteAgentMetrics metrics,
        CancellationToken token)
    {
        try
        {
            await reportMetrics(metrics, token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Не удалось отправить метрики сессии {SessionId}", sessionId);
        }
    }
}
