using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Domain.RemoteDesktop;
using Domain.RemoteDesktop.Dto;
using Microsoft.Extensions.Logging;

namespace Capture;

public sealed class Win32KeyboardInput(ILogger<Win32KeyboardInput> logger) : IDisposable
{
    private readonly object _sync = new();
    private readonly PressedKeys _pressed = new();
    private readonly SystemKeyHold _hold = new();
    private Timer? _holdTimer;

    /// <summary>
    /// Эмулирует нажатие или отпускание клавиши через SendInput.
    /// Win/Menu передаём, но держим не дольше <see cref="SystemKeyHold.MaxHold"/>:
    /// залипшая Win открывает на кассе Лупу и системные меню.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public void Apply(RemoteKey key)
    {
        if (!OperatingSystem.IsWindows() || !KeyboardSendFlags.ShouldSend(key.Vk))
            return;

        lock (_sync)
        {
            // «+»/«−» закрывают чек и меняют количество. Если Win ещё удерживается,
            // сначала отпускаем её, иначе Windows увидит Win + «+» и откроет Лупу.
            if (key.Down && KeyboardSendFlags.IsZoomKey(key.Vk))
                ReleaseHeldSystemKeys();

            if (!Send(key.Vk, key.Down))
                return;

            _pressed.Track(key.Vk, key.Down);

            if (!KeyboardSendFlags.IsSystemKey(key.Vk))
                return;

            if (key.Down)
            {
                // По этой записи видно, что именно присылает клиент.
                logger.LogInformation(
                    "Win/Menu нажата клиентом: code={Code}, vk={Vk}; отпустим не позже {Hold} мс",
                    key.Code, key.Vk, (int)SystemKeyHold.MaxHold.TotalMilliseconds);
                _hold.Hold(key.Vk, DateTime.UtcNow);
            }
            else
            {
                _hold.Release(key.Vk);
            }

            ArmHoldTimer();
        }
    }

    /// <summary>
    /// Вводит символы как Unicode: раскладка кассы на них не влияет.
    /// Содержимое в лог не пишется — там может быть пароль.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public void ApplyText(string text)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(text))
            return;

        var inputs = new NativeMethods.Input[text.Length * 2];
        for (var index = 0; index < text.Length; index++)
        {
            inputs[index * 2] = UnicodeInput(text[index], down: true);
            inputs[index * 2 + 1] = UnicodeInput(text[index], down: false);
        }

        var sent = NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.Input>());
        if (sent == 0)
            logger.LogWarning("SendInput не ввёл текст, код {Error}", Marshal.GetLastWin32Error());
    }

    [SupportedOSPlatform("windows")]
    private static NativeMethods.Input UnicodeInput(char symbol, bool down)
    {
        var flags = NativeMethods.KEYEVENTF_UNICODE;
        if (!down)
            flags |= NativeMethods.KEYEVENTF_KEYUP;

        return new NativeMethods.Input
        {
            type = NativeMethods.INPUT_KEYBOARD,
            u = new NativeMethods.InputUnion
            {
                ki = new NativeMethods.KeyboardInput
                {
                    wVk = 0,
                    wScan = symbol,
                    dwFlags = flags
                }
            }
        };
    }

    /// <summary>
    /// Есть ли клавиша, которую агент нажал и ещё не отпустил. По этому признаку
    /// сторож простоя понимает, что отпускание потерялось.
    /// </summary>
    public bool HasPressed
    {
        get
        {
            lock (_sync)
                return _pressed.Count > 0 || _hold.Count > 0;
        }
    }

    /// <summary>
    /// Отпускает всё, что агент нажал, и модификаторы с Win/Menu. После обрыва ввода
    /// отпускание может потеряться, и касса остаётся с зажатой клавишей: Win + «+»
    /// открывает Лупу, Ctrl ломает горячие клавиши Frontol.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public void ReleaseAll()
    {
        if (!OperatingSystem.IsWindows())
            return;

        lock (_sync)
        {
            var held = _hold.TakeAll();
            var tracked = _pressed.TakeAll();
            var keys = tracked
                .Concat(held)
                .Concat(KeyboardSendFlags.ReleaseVirtualKeys)
                .Distinct();

            foreach (var vk in keys)
                Send(vk, down: false);

            ArmHoldTimer();

            if (tracked.Length > 0)
            {
                logger.LogWarning(
                    "Отпущены зажатые клавиши после обрыва ввода: {Keys}",
                    string.Join(", ", tracked));
            }
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _holdTimer?.Dispose();
            _holdTimer = null;
            _hold.TakeAll();
            _pressed.TakeAll();
        }
    }

    /// <summary>
    /// Отпускает Win/Menu, которые ещё удерживаются, и снимает их таймеры.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private void ReleaseHeldSystemKeys()
    {
        var held = _hold.TakeAll();
        if (held.Length == 0)
            return;

        foreach (var vk in held)
        {
            Send(vk, down: false);
            _pressed.Track(vk, down: false);
        }

        logger.LogInformation(
            "Win/Menu отпущена перед «+»/«−»: {Keys}",
            string.Join(", ", held));
        ArmHoldTimer();
    }

    /// <summary>
    /// Ставит таймер на ближайший срок отпускания Win/Menu или снимает его, если держать нечего.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private void ArmHoldTimer()
    {
        var next = _hold.NextDeadline();
        if (next is null)
        {
            _holdTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        _holdTimer ??= new Timer(_ => ReleaseExpiredSystemKeys(), null, Timeout.Infinite, Timeout.Infinite);

        var due = next.Value - DateTime.UtcNow;
        if (due < TimeSpan.Zero)
            due = TimeSpan.Zero;

        _holdTimer.Change(due, Timeout.InfiniteTimeSpan);
    }

    [SupportedOSPlatform("windows")]
    private void ReleaseExpiredSystemKeys()
    {
        if (!OperatingSystem.IsWindows())
            return;

        lock (_sync)
        {
            if (_holdTimer is null)
                return;

            var expired = _hold.TakeExpired(DateTime.UtcNow);
            foreach (var vk in expired)
            {
                Send(vk, down: false);
                _pressed.Track(vk, down: false);
            }

            if (expired.Length > 0)
            {
                logger.LogInformation(
                    "Win/Menu отпущена по таймауту {Hold} мс: {Keys}",
                    (int)SystemKeyHold.MaxHold.TotalMilliseconds,
                    string.Join(", ", expired));
            }

            ArmHoldTimer();
        }
    }

    [SupportedOSPlatform("windows")]
    private bool Send(int vk, bool down)
    {
        if (!OperatingSystem.IsWindows())
            return false;

        if (!KeyboardSendFlags.ShouldSend(vk))
            return false;

        var code = (ushort)vk;
        var input = new NativeMethods.Input
        {
            type = NativeMethods.INPUT_KEYBOARD,
            u = new NativeMethods.InputUnion
            {
                ki = new NativeMethods.KeyboardInput
                {
                    wVk = code,
                    wScan = (ushort)NativeMethods.MapVirtualKey(code, NativeMethods.MAPVK_VK_TO_VSC),
                    dwFlags = KeyboardSendFlags.From(down, vk)
                }
            }
        };

        var sent = NativeMethods.SendInput(1, [input], Marshal.SizeOf<NativeMethods.Input>());
        if (sent == 0)
        {
            logger.LogWarning("SendInput не применил клавишу vk={Vk}, код {Error}", vk, Marshal.GetLastWin32Error());
            return false;
        }

        return true;
    }
}
