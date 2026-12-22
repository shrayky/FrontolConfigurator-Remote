using Capture;
using Domain.Configuration;
using Domain.RemoteDesktop;
using Domain.RemoteDesktop.Dto;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Net.Http;

namespace CommanderExchange;

public class SignalRRemoteClient
{
    private readonly ILogger<SignalRRemoteClient> _logger;
    private readonly Parameters _parameters;
    private readonly JpegSessionStreamer _streamer;
    private readonly StreamCaptureSettings _captureSettings;
    private readonly Win32MouseInput _mouse;
    private readonly Win32KeyboardInput _keyboard;
    private readonly Win32Clipboard _clipboard;
    private readonly Win32TaskManagerStart _taskManager;
    private readonly Win32FrontolAdminStart _frontolAdmin;
    private readonly Win32FrontolDbFolderOpen _frontolDbFolder;
    private readonly CancellationTokenSource _cancellationTokenSource = new();
    private readonly SemaphoreSlim _startLock = new(1, 1);

    private HubConnection? _connection;
    private Func<Exception?, Task>? _closedHandler;
    private string _hubUrl = string.Empty;
    private string _token = string.Empty;
    private int _sendingFrame;
    private CancellationTokenSource? _clipboardCts;
    private long _lastInputTicks;
    private Timer? _idleTimer;
    private string _protocol = "json";

    /// <summary>
    /// Последняя начатая сессия: нужна, чтобы возобновить стрим после автопереподключения,
    /// когда сервер не присылает RemoteSessionStart повторно.
    /// </summary>
    private readonly object _sessionSync = new();
    private Guid _persistedSessionId = Guid.Empty;

    public SignalRRemoteClient(
        ILogger<SignalRRemoteClient> logger,
        Parameters parameters,
        JpegSessionStreamer streamer,
        StreamCaptureSettings captureSettings,
        Win32MouseInput mouse,
        Win32KeyboardInput keyboard,
        Win32Clipboard clipboard,
        Win32TaskManagerStart taskManager,
        Win32FrontolAdminStart frontolAdmin,
        Win32FrontolDbFolderOpen frontolDbFolder)
    {
        _logger = logger;
        _parameters = parameters;
        _streamer = streamer;
        _captureSettings = captureSettings;
        _mouse = mouse;
        _keyboard = keyboard;
        _clipboard = clipboard;
        _taskManager = taskManager;
        _frontolAdmin = frontolAdmin;
        _frontolDbFolder = frontolDbFolder;
    }

    /// <summary>
    /// Возвращает true, если соединение с хабом установлено.
    /// </summary>
    public bool ConnectionUp() =>
        _connection != null && _connection.State == HubConnectionState.Connected;

    /// <summary>
    /// Текущая фаза хаба для heartbeat.
    /// </summary>
    public RemoteConnectionPhase Phase => ToPhase(_connection);

    /// <summary>
    /// Подключается к хабу remote и регистрирует модуль по токену агента.
    /// </summary>
    public async Task StartAsync()
    {
        var phase = ToPhase(_connection);
        if (!RemoteHubStartPolicy.CanStart(phase))
        {
            _logger.LogInformation("StartAsync пропущен, фаза {Phase}", phase);
            return;
        }

        try
        {
            await _startLock.WaitAsync(_cancellationTokenSource.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var connectWatch = Stopwatch.StartNew();
        try
        {
            phase = ToPhase(_connection);
            if (!RemoteHubStartPolicy.CanStart(phase))
            {
                _logger.LogInformation("StartAsync пропущен после lock, фаза {Phase}", phase);
                return;
            }

            _hubUrl = RemoteHubUrl.FromAddress(_parameters.CentralServerSettings.Address);
            _token = _parameters.CentralServerSettings.Token;

            if (_hubUrl == string.Empty || _token == string.Empty)
            {
                _logger.LogDebug("Нет настроек для подключения к центральному серверу");
                return;
            }

            await DisposeConnectionUnlockedAsync();

            _connection = CreateConnection(useMessagePack: true);
            _protocol = "messagepack";
            try
            {
                await _connection.StartAsync(_cancellationTokenSource.Token);
            }
            catch (Exception ex) when (!_cancellationTokenSource.IsCancellationRequested)
            {
                // Старый Командер не знает MessagePack: переходим на JSON, чтобы не терять кассу.
                _logger.LogDebug(ex, "Не удалось подключиться по MessagePack, пробуем JSON");
                await DisposeConnectionUnlockedAsync();
                _connection = CreateConnection(useMessagePack: false);
                _protocol = "json";
                await _connection.StartAsync(_cancellationTokenSource.Token);
                _logger.LogInformation("Сервер не поддержал MessagePack, используется протокол JSON");
            }

            AttachClosedHandler(_connection);
            _logger.LogInformation(
                "Подключено к SignalR серверу: {HubUrl} за {ElapsedMs} мс, протокол {Protocol}",
                _hubUrl, connectWatch.ElapsedMilliseconds, _protocol);

            await RegisterRemoteAsync();
        }
        catch (OperationCanceledException)
        {
            if (RemoteHubCancelKindPolicy.Classify(_cancellationTokenSource.IsCancellationRequested) ==
                RemoteHubCancelKind.HostStop)
            {
                _logger.LogWarning(
                    "Подключение к SignalR отменено за {ElapsedMs} мс: {HubUrl}",
                    connectWatch.ElapsedMilliseconds, _hubUrl);
            }
            else
            {
                _logger.LogWarning(
                    "Таймаут handshake SignalR за {ElapsedMs} мс: {HubUrl}",
                    connectWatch.ElapsedMilliseconds, _hubUrl);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Ошибка при подключении к SignalR серверу за {ElapsedMs} мс: {HubUrl}",
                connectWatch.ElapsedMilliseconds, _hubUrl);
        }
        finally
        {
            _startLock.Release();
        }
    }

    public async Task RefreshRegistrationAsync()
    {
        if (_connection == null || _connection.State != HubConnectionState.Connected)
        {
            _logger.LogWarning("Невозможно обновить присутствие remote-модуля: соединение не установлено");
            return;
        }

        try
        {
            await RemoteRegistrationRefresher.Refresh(
                () => _connection.InvokeAsync(
                    "RefreshRemotePresence",
                    _token,
                    _cancellationTokenSource.Token),
                RegisterRemoteAsync);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка при обновлении присутствия remote-модуля");
        }
    }

    /// <summary>
    /// Останавливает клиент SignalR и освобождает соединение.
    /// </summary>
    public async Task StopAsync()
    {
        StopClipboardWatch();
        _streamer.Stop();
        ReleaseInput();
        StopIdleWatch();
        await _cancellationTokenSource.CancelAsync();

        var acquired = await _startLock.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            await DisposeConnectionUnlockedAsync();
        }
        finally
        {
            if (acquired)
                _startLock.Release();
        }

        _logger.LogInformation("Клиент SignalR остановлен");
    }

    /// <summary>
    /// Отправляет JPEG-кадр на хаб Командера методом UploadFrame без ожидания ответа сервера.
    /// </summary>
    public async Task<bool> UploadFrameAsync(RemoteJpegFrame frame, CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref _sendingFrame, 1, 0) != 0)
            return false;

        try
        {
            if (_connection == null || _connection.State != HubConnectionState.Connected)
                return false;

            await _connection.SendAsync("UploadFrame", frame, cancellationToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Ошибка отправки JPEG-кадра сессии {SessionId}: {Message}",
                frame.SessionId,
                ex.Message);
            return false;
        }
        finally
        {
            Interlocked.Exchange(ref _sendingFrame, 0);
        }
    }

    private async Task RegisterRemoteAsync()
    {
        if (_connection == null || _connection.State != HubConnectionState.Connected)
        {
            _logger.LogWarning("Невозможно зарегистрировать remote-модуль: соединение не установлено");
            return;
        }

        var registerWatch = Stopwatch.StartNew();
        try
        {
            await _connection.InvokeAsync("RegisterRemote", _token, _cancellationTokenSource.Token);
            _logger.LogInformation("RegisterRemote выполнен за {ElapsedMs} мс", registerWatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка при регистрации remote-модуля за {ElapsedMs} мс", registerWatch.ElapsedMilliseconds);
        }
    }

    private async Task OnConnectionClosed(Exception? error)
    {
        _logger.LogError(error, "Соединение с SignalR сервером закрыто");
        StopClipboardWatch();
        _streamer.Stop();
        ReleaseInput();
        StopIdleWatch();
        _logger.LogWarning(
            "Стрим остановлен из-за закрытия хаба, кадры продолжатся только после нового RemoteSessionStart");

        if (!RemoteHubClosedPolicy.ShouldReconnect(_cancellationTokenSource.IsCancellationRequested))
            return;

        try
        {
            await Task.Delay(RemoteHubConnectPolicy.ClosedRetryDelay, _cancellationTokenSource.Token);
            await StartAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка повторного подключения к SignalR");
        }
    }

    private async Task DisposeConnectionUnlockedAsync()
    {
        if (_connection == null)
            return;

        var connection = _connection;
        _connection = null;
        if (_closedHandler != null)
        {
            connection.Closed -= _closedHandler;
            _closedHandler = null;
        }

        await connection.DisposeAsync();
    }

    private void OnRemoteRegistered(string token)
    {
        _logger.LogInformation("Remote-модуль зарегистрирован на сервере. Token: {Token}", token);
    }

    private void OnRemoteSessionStart(RemoteSessionStart payload)
    {
        try
        {
            if (payload == null || payload.SessionId == Guid.Empty)
            {
                _logger.LogWarning("RemoteSessionStart без sessionId: {Payload}", payload);
                return;
            }

            var sessionId = payload.SessionId;
            _logger.LogInformation("Старт JPEG-стрима сессии {SessionId}", sessionId);
            lock (_sessionSync)
                _persistedSessionId = sessionId;

            // Перед новой сессией снимаем зажатое: Win, оставшаяся от прошлого подключения,
            // превращает «+» кассира (закрытие чека) в Win + «+» и открывает Лупу.
            ReleaseInput();
            StartIdleWatch();
            _streamer.Start(sessionId, UploadFrameAsync, ReportMetricsAsync);
            StartClipboardWatch(sessionId);
            _ = ReportCapabilitiesAsync(sessionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка обработки RemoteSessionStart");
        }
    }

    private void OnRemoteSessionStop(Guid sessionId)
    {
        try
        {
            if (sessionId == Guid.Empty)
            {
                _logger.LogWarning("RemoteSessionStop без sessionId");
                return;
            }

            _logger.LogInformation("Остановка JPEG-стрима сессии {SessionId}", sessionId);
            ClearPersistedSession(sessionId);
            ReleaseInput();
            StopIdleWatch();
            StopClipboardWatch();
            _streamer.Stop(sessionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка обработки RemoteSessionStop");
        }
    }

    /// <summary>
    /// Забывает сессию, если сервер закрыл именно её (сессию могли уже заменить новой).
    /// </summary>
    private void ClearPersistedSession(Guid sessionId)
    {
        lock (_sessionSync)
        {
            if (_persistedSessionId == sessionId)
                _persistedSessionId = Guid.Empty;
        }
    }

    /// <summary>
    /// Возобновляет стрим последней сессии после автопереподключения: до этого кадры
    /// возобновлялись только по новому RemoteSessionStart, и оператор видел чёрный экран.
    /// Если сервер уже завершил сессию, кадры будут отвергнуты — это видно по ошибкам отправки.
    /// </summary>
    private async Task TryResumeSessionAsync()
    {
        Guid sessionId;
        lock (_sessionSync)
            sessionId = _persistedSessionId;

        if (sessionId == Guid.Empty)
            return;

        if (_streamer.IsRunning)
        {
            _logger.LogInformation("Стрим сессии {SessionId} уже идёт, возобновление не требуется", sessionId);
            return;
        }

        if (_connection == null || _connection.State != HubConnectionState.Connected)
        {
            _logger.LogWarning("Не удалось возобновить стрим сессии {SessionId}: соединение не установлено", sessionId);
            return;
        }

        _logger.LogInformation("Возобновление JPEG-стрима сессии {SessionId} после переподключения", sessionId);
        StartIdleWatch();
        _streamer.Start(sessionId, UploadFrameAsync, ReportMetricsAsync);
        StartClipboardWatch(sessionId);
        _ = ReportCapabilitiesAsync(sessionId);
        await Task.CompletedTask;
    }

    /// <summary>
    /// Принимать ли ввод: стрим должен быть жив и события должны принадлежать активной сессии,
    /// иначе ввод прошлой или чужой сессии попадёт на кассу.
    /// </summary>
    private bool ShouldApplyInput(Guid sessionId) =>
        RemoteInputAcceptancePolicy.ShouldApply(
            _streamer.IsRunning,
            _streamer.ActiveSessionId,
            sessionId);

    /// <summary>
    /// Снимает зажатый ввод прошлой сессии: отпускание клавиши или кнопки мыши могло
    /// потеряться при обрыве связи или закрытии окна оператора. Залипшая Win на кассе
    /// открывает Лупу (Win + «+») и блокирует сеанс (Win + L).
    /// </summary>
    private void ReleaseInput()
    {
        if (!OperatingSystem.IsWindows())
            return;

        _keyboard.ReleaseAll();
        _mouse.ReleaseButtons();
    }

    /// <summary>
    /// Запоминает, что от оператора пришло событие ввода: от него сторож простоя
    /// отсчитывает паузу.
    /// </summary>
    private void NoteInput() =>
        Interlocked.Exchange(ref _lastInputTicks, DateTime.UtcNow.Ticks);

    /// <summary>
    /// Включает сторож простоя на время сессии: если отпускание клавиши или кнопки мыши
    /// потерялось, через <see cref="InputIdlePolicy.ReleaseAfter"/> оно снимется само.
    /// </summary>
    private void StartIdleWatch()
    {
        NoteInput();
        _idleTimer ??= new Timer(_ => ReleaseOnIdle(), null, Timeout.Infinite, Timeout.Infinite);
        _idleTimer.Change(InputIdlePolicy.CheckInterval, InputIdlePolicy.CheckInterval);
    }

    private void StopIdleWatch() =>
        _idleTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    /// <summary>
    /// Отпускает зажатое, если оператор давно ничего не присылал: значит keyup или mouseup
    /// потерялся, и касса осталась с нажатой клавишей или кнопкой.
    /// </summary>
    private void ReleaseOnIdle()
    {
        try
        {
            if (!OperatingSystem.IsWindows())
                return;

            var last = new DateTime(Interlocked.Read(ref _lastInputTicks), DateTimeKind.Utc);
            var idle = DateTime.UtcNow - last;
            var hasPressed = _keyboard.HasPressed || _mouse.HasPressed;
            if (!InputIdlePolicy.ShouldRelease(idle, hasPressed))
                return;

            _logger.LogWarning(
                "Нет удалённого ввода {IdleSeconds:F0} с, отпускаем зажатое: клавиши={Keys}, кнопки мыши={Buttons}",
                idle.TotalSeconds,
                _keyboard.HasPressed,
                _mouse.HasPressed);

            ReleaseInput();
            // Иначе следующая проверка снова увидит тот же простой и повторит отпускание.
            NoteInput();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка сторожа простоя ввода");
        }
    }

    private void OnRemoteControllerChanged(Guid sessionId, string controllerUserLogin)
    {
        _logger.LogInformation(
            "Получено RemoteControllerChanged. SessionId: {SessionId}, Controller: {Controller}",
            sessionId, controllerUserLogin);

        // Управление перешло другому оператору: его предшественник мог оставить ввод зажатым.
        ReleaseInput();
    }

    private void OnRemotePointer(RemotePointer pointer)
    {
        try
        {
            NoteInput();
            if (!ShouldApplyInput(pointer.SessionId) || !OperatingSystem.IsWindows())
                return;

            if (pointer.Ev is not ("down" or "up" or "move" or "wheel"))
                return;

            _mouse.Apply(pointer);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка обработки RemotePointer");
        }
    }

    private void OnRemoteStreamSettings(RemoteStreamSettings settings)
    {
        try
        {
            if (settings == null || !ShouldApplyInput(settings.SessionId))
                return;

            _captureSettings.Apply(settings);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка обработки RemoteStreamSettings");
        }
    }

    private void OnRemoteClipboard(RemoteClipboard clipboard)
    {
        try
        {
            if (clipboard == null
                || !ShouldApplyInput(clipboard.SessionId)
                || !ClipboardTextGuard.IsAllowed(clipboard.Text)
                || !OperatingSystem.IsWindows())
                return;

            _clipboard.WriteText(clipboard.Text);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка обработки RemoteClipboard");
        }
    }

    private void OnRemoteKey(RemoteKey key)
    {
        try
        {
            NoteInput();
            if (!ShouldApplyInput(key.SessionId) || !OperatingSystem.IsWindows())
                return;

            _keyboard.Apply(key);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка обработки RemoteKey");
        }
    }

    /// <summary>
    /// Вводит символы с мягкой клавиатуры оператора; текст в лог не пишется.
    /// </summary>
    private void OnRemoteText(RemoteText text)
    {
        try
        {
            NoteInput();
            if (text == null
                || !ShouldApplyInput(text.SessionId)
                || !TextInputGuard.IsAllowed(text.Text)
                || !OperatingSystem.IsWindows())
                return;

            _keyboard.ApplyText(text.Text);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка обработки RemoteText");
        }
    }

    private void OnRemoteTaskManager(RemoteTaskManager request)
    {
        try
        {
            if (!ShouldApplyInput(request.SessionId) || !OperatingSystem.IsWindows())
                return;

            _logger.LogInformation("Запуск диспетчера задач, сессия {SessionId}", request.SessionId);
            _taskManager.Start();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка обработки RemoteTaskManager");
        }
    }

    private void OnRemoteFrontolAdmin(RemoteFrontolAdmin request)
    {
        try
        {
            if (!ShouldApplyInput(request.SessionId) || !OperatingSystem.IsWindows())
                return;

            _logger.LogInformation("Запуск Frontol Администратор, сессия {SessionId}", request.SessionId);
            _ = ReportActionResultAsync(_frontolAdmin.Start(request.SessionId));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка обработки RemoteFrontolAdmin");
            _ = ReportActionResultAsync(new RemoteActionResult
            {
                SessionId = request.SessionId,
                Action = RemoteActionResult.FrontolAdmin,
                Success = false,
                Error = ex.Message
            });
        }
    }

    private void OnRemoteFrontolDbFolder(RemoteFrontolDbFolder request)
    {
        try
        {
            if (!ShouldApplyInput(request.SessionId) || !OperatingSystem.IsWindows())
                return;

            _logger.LogInformation("Открытие каталога базы Frontol, сессия {SessionId}", request.SessionId);
            _ = ReportActionResultAsync(_frontolDbFolder.Open(request.SessionId));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка обработки RemoteFrontolDbFolder");
            _ = ReportActionResultAsync(new RemoteActionResult
            {
                SessionId = request.SessionId,
                Action = RemoteActionResult.FrontolDbFolder,
                Success = false,
                Error = ex.Message
            });
        }
    }

    /// <summary>
    /// Отправляет результат действия в окно оператора.
    /// </summary>
    private async Task ReportActionResultAsync(RemoteActionResult result)
    {
        try
        {
            if (_connection == null || _connection.State != HubConnectionState.Connected)
                return;

            await _connection.SendAsync("ReportActionResult", result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка отправки ReportActionResult");
        }
    }

    private void StartClipboardWatch(Guid sessionId)
    {
        StopClipboardWatch();
        if (OperatingSystem.IsWindows())
            _clipboard.Arm();

        var cts = new CancellationTokenSource();
        _clipboardCts = cts;
        _ = WatchClipboardAsync(sessionId, cts.Token);
    }

    private void StopClipboardWatch()
    {
        _clipboardCts?.Cancel();
        _clipboardCts = null;
    }

    private async Task WatchClipboardAsync(Guid sessionId, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(500, token);
                if (!ShouldApplyInput(sessionId) || !OperatingSystem.IsWindows())
                    continue;

                var text = _clipboard.ReadIfChanged();
                if (!ClipboardTextGuard.IsAllowed(text))
                    continue;

                await UploadClipboardAsync(sessionId, text!);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка опроса буфера сессии {SessionId}", sessionId);
        }
    }

    /// <summary>
    /// Отправляет текст буфера кассы оператору. Содержимое в лог не пишется.
    /// </summary>
    private async Task UploadClipboardAsync(Guid sessionId, string text)
    {
        try
        {
            if (_connection == null || _connection.State != HubConnectionState.Connected)
                return;

            await _connection.SendAsync("UploadClipboard", new RemoteClipboard
            {
                SessionId = sessionId,
                Text = text
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка отправки буфера сессии {SessionId}", sessionId);
        }
    }

    /// <summary>
    /// Отправляет агрегированные метрики стрима на Командер; протокол берётся у текущего соединения.
    /// </summary>
    private async Task ReportMetricsAsync(RemoteAgentMetrics metrics, CancellationToken cancellationToken = default)
    {
        try
        {
            if (_connection == null || _connection.State != HubConnectionState.Connected)
                return;

            metrics.Protocol = _protocol;
            await _connection.SendAsync("ReportMetrics", metrics, cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Ошибка отправки метрик сессии {SessionId}", metrics.SessionId);
        }
    }

    /// <summary>
    /// Сообщает Командеру, что агент умеет пресеты потока и текстовый буфер: без этого
    /// окно оператора прячет списки качества и блок буфера.
    /// </summary>
    private async Task ReportCapabilitiesAsync(Guid sessionId)
    {
        try
        {
            if (_connection == null || _connection.State != HubConnectionState.Connected)
                return;

            await _connection.SendAsync("ReportCapabilities", new RemoteCapabilities
            {
                SessionId = sessionId,
                StreamSettings = true,
                Clipboard = true,
                TextInput = true
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка отправки возможностей сессии {SessionId}", sessionId);
        }
    }

    /// <summary>
    /// Создаёт HTTP-handler для SignalR: на Windows 7/8 — HTTP/1.1 и TLS 1.2.
    /// </summary>
    private static HttpMessageHandler CreateHubHttpHandler()
    {
        var sockets = new SocketsHttpHandler
        {
            ConnectTimeout = RemoteHubConnectPolicy.ConnectTimeout
        };

        if (!ForceHttp11MessageHandler.IsRequiredOnThisOs)
            return sockets;

        return new ForceHttp11MessageHandler(sockets);
    }

    private static RemoteConnectionPhase ToPhase(HubConnection? connection) =>
        connection?.State switch
        {
            null => RemoteConnectionPhase.None,
            HubConnectionState.Disconnected => RemoteConnectionPhase.Disconnected,
            HubConnectionState.Connecting => RemoteConnectionPhase.Connecting,
            HubConnectionState.Connected => RemoteConnectionPhase.Connected,
            HubConnectionState.Reconnecting => RemoteConnectionPhase.Reconnecting,
            _ => RemoteConnectionPhase.Disconnected
        };

    /// <summary>
    /// Собирает подключение к хабу remote с обработчиками; протокол выбирается при создании.
    /// </summary>
    private HubConnection CreateConnection(bool useMessagePack)
    {
        var builder = new HubConnectionBuilder()
            .WithUrl(_hubUrl, options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.HttpMessageHandlerFactory = _ => CreateHubHttpHandler();
                if (ForceHttp11MessageHandler.IsRequiredOnThisOs)
                    ForceHttp11MessageHandler.ApplyLegacyOsHubOptions(options, CreateHubHttpHandler);
            });

        if (useMessagePack)
            builder.AddMessagePackProtocol();

        var connection = builder
            .WithAutomaticReconnect(RemoteHubConnectPolicy.ReconnectDelays)
            .Build();

        connection.HandshakeTimeout = RemoteHubConnectPolicy.HandshakeTimeout;
        connection.ServerTimeout = RemoteHubConnectPolicy.ServerTimeout;
        connection.KeepAliveInterval = RemoteHubConnectPolicy.KeepAliveInterval;

        connection.On<string>("RemoteRegistered", OnRemoteRegistered);
        connection.On<RemoteSessionStart>("RemoteSessionStart", OnRemoteSessionStart);
        connection.On<Guid>("RemoteSessionStop", OnRemoteSessionStop);
        connection.On<Guid, string>("RemoteControllerChanged", OnRemoteControllerChanged);
        connection.On<RemotePointer>("RemotePointer", OnRemotePointer);
        connection.On<RemoteStreamSettings>("RemoteStreamSettings", OnRemoteStreamSettings);
        connection.On<RemoteClipboard>("RemoteClipboard", OnRemoteClipboard);
        connection.On<RemoteText>("RemoteText", OnRemoteText);
        connection.On<RemoteKey>("RemoteKey", OnRemoteKey);
        connection.On<RemoteTaskManager>("RemoteTaskManager", OnRemoteTaskManager);
        connection.On<RemoteFrontolAdmin>("RemoteFrontolAdmin", OnRemoteFrontolAdmin);
        connection.On<RemoteFrontolDbFolder>("RemoteFrontolDbFolder", OnRemoteFrontolDbFolder);

        connection.Reconnecting += error =>
        {
            _logger.LogWarning(error, "Переподключение к SignalR серверу...");
            ReleaseInput();
            StopIdleWatch();
            StopClipboardWatch();
            _streamer.Stop();
            return Task.CompletedTask;
        };

        connection.Reconnected += connectionId =>
        {
            _logger.LogInformation("Переподключено к SignalR серверу. ConnectionId: {ConnectionId}", connectionId);
            _ = Task.Run(async () =>
            {
                await RegisterRemoteAsync();
                await TryResumeSessionAsync();
            });
            return Task.CompletedTask;
        };

        return connection;
    }

    private void AttachClosedHandler(HubConnection connection)
    {
        _closedHandler = error =>
        {
            _ = Task.Run(() => OnConnectionClosed(error));
            return Task.CompletedTask;
        };
        connection.Closed += _closedHandler;
    }
}
