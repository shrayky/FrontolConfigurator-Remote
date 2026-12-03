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
    /// Вводит символы на кассе. Сначала пробует обычные VK-события — их касса принимает
    /// так же, как физическую клавиатуру; если символа нет в раскладке кассы, кладёт
    /// WM_CHAR в сфокусированное окно, и только в крайнем случае — Unicode-инъекцию.
    /// Содержимое в лог не пишется — там может быть пароль.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public void ApplyText(string text)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(text))
            return;

        lock (_sync)
        {
            var foreground = NativeMethods.GetForegroundWindow();
            var threadId = foreground != IntPtr.Zero
                ? NativeMethods.GetWindowThreadProcessId(foreground, out _)
                : 0;
            var layout = threadId != 0 ? NativeMethods.GetKeyboardLayout(threadId) : IntPtr.Zero;

            var viaKeys = 0;
            var viaMessage = 0;
            var viaUnicode = 0;

            foreach (var symbol in text)
            {
                if (TryTypeAsKey(symbol, layout))
                {
                    viaKeys++;
                    continue;
                }

                if (TryPostChar(symbol, threadId, foreground))
                {
                    viaMessage++;
                    continue;
                }

                SendUnicodeChar(symbol);
                viaUnicode++;
            }

            // По этой строке видно, что текст дошёл до агента и каким путём вводился.
            logger.LogInformation(
                "Текст оператора: {Count} симв. (клавиши {Keys}, WM_CHAR {Messages}, Unicode {Unicode})",
                text.Length, viaKeys, viaMessage, viaUnicode);
        }
    }

    /// <summary>
    /// Печатает символ обычным нажатием клавиши в текущей раскладке кассы.
    /// VkKeyScanEx возвращает -1, если символа в этой раскладке нет.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private bool TryTypeAsKey(char symbol, IntPtr layout)
    {
        if (layout == IntPtr.Zero)
            return false;

        var mapped = NativeMethods.VkKeyScanEx(symbol, layout);
        if (mapped == -1)
            return false;

        var vk = mapped & 0xFF;
        if (!KeyboardSendFlags.ShouldSend(vk))
            return false;

        var state = (mapped >> 8) & 0xFF;
        var shift = (state & 1) != 0;
        var control = (state & 2) != 0;
        var alt = (state & 4) != 0;

        try
        {
            if (shift) Send(0xA0, down: true);
            if (control) Send(0xA2, down: true);
            if (alt) Send(0xA4, down: true);

            var pressed = Send(vk, down: true);
            Send(vk, down: false);
            return pressed;
        }
        finally
        {
            if (alt) Send(0xA4, down: false);
            if (control) Send(0xA2, down: false);
            if (shift) Send(0xA0, down: false);
        }
    }

    /// <summary>
    /// Кладёт WM_CHAR прямо в сфокусированный контрол: клавиатурные хуки,
    /// отбрасывающие инъекцию, такое сообщение не видят.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static bool TryPostChar(char symbol, uint threadId, IntPtr foreground)
    {
        if (threadId == 0)
            return false;

        var info = new NativeMethods.GuiThreadInfo
        {
            cbSize = Marshal.SizeOf<NativeMethods.GuiThreadInfo>()
        };

        if (!NativeMethods.GetGUIThreadInfo(threadId, ref info))
            return false;

        var target = info.hwndFocus != IntPtr.Zero ? info.hwndFocus : foreground;
        if (target == IntPtr.Zero)
            return false;

        return NativeMethods.PostMessage(target, NativeMethods.WM_CHAR, (IntPtr)(int)symbol, (IntPtr)1);
    }

    [SupportedOSPlatform("windows")]
    private void SendUnicodeChar(char symbol)
    {
        var inputs = new[] { UnicodeInput(symbol, down: true), UnicodeInput(symbol, down: false) };
        var sent = NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.Input>());
        if (sent == 0)
            logger.LogWarning("SendInput не ввёл символ, код {Error}", Marshal.GetLastWin32Error());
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
