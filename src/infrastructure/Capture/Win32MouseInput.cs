using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Domain.RemoteDesktop;
using Domain.RemoteDesktop.Dto;
using Microsoft.Extensions.Logging;

namespace Capture;

public sealed class Win32MouseInput(ILogger<Win32MouseInput> logger)
{
    private int _wheelRemainder;
    private int _pressedButtons;

    /// <summary>
    /// Есть ли кнопка мыши, которую агент нажал и ещё не отпустил. По этому признаку
    /// сторож простоя понимает, что отпускание потерялось.
    /// </summary>
    public bool HasPressed => Volatile.Read(ref _pressedButtons) != 0;

    /// <summary>
    /// Ставит курсор через SendInput (абсолютные 0..65535) и эмулирует down/up.
    /// Щелчок колеса — отдельная ветка: флаги только WHEEL, а mouseData кратен 120.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public void Apply(RemotePointer pointer)
    {
        if (!OperatingSystem.IsWindows())
            return;

        var flags = NativeMethods.MOUSEEVENTF_MOVE | NativeMethods.MOUSEEVENTF_ABSOLUTE;
        var ev = pointer.Ev;
        if (ev is "down")
            flags |= DownFlags(pointer.Buttons);
        else if (ev is "up")
            flags |= UpFlags(pointer.Buttons);

        var mouseData = 0u;
        if (ev is "wheel")
        {
            var (data, remainder) = WheelMapping.Consume(_wheelRemainder, pointer.Delta);
            _wheelRemainder = remainder;
            if (data == 0)
                return;

            flags = NativeMethods.MOUSEEVENTF_WHEEL;
            mouseData = unchecked((uint)data);
        }

        var input = new NativeMethods.Input
        {
            type = NativeMethods.INPUT_MOUSE,
            u = new NativeMethods.InputUnion
            {
                mi = new NativeMethods.MouseInput
                {
                    dx = SendInputMapping.ToAbsolute(pointer.X),
                    dy = SendInputMapping.ToAbsolute(pointer.Y),
                    mouseData = mouseData,
                    dwFlags = flags
                }
            }
        };

        var sent = NativeMethods.SendInput(1, [input], Marshal.SizeOf<NativeMethods.Input>());
        if (sent == 0)
        {
            logger.LogWarning("SendInput не применил мышь, код {Error}", Marshal.GetLastWin32Error());
            return;
        }

        if (ev is "down" or "up")
            TrackButtons(pointer.Buttons, down: ev == "down");
    }

    /// <summary>
    /// Помнит нажатые кнопки маской: 1 — ЛКМ, 2 — ПКМ, 4 — СКМ. Ноль в протоколе значит ЛКМ.
    /// </summary>
    private void TrackButtons(int buttons, bool down)
    {
        var mask = buttons == 0 ? 1 : buttons & 7;
        if (down)
            Interlocked.Or(ref _pressedButtons, mask);
        else
            Interlocked.And(ref _pressedButtons, ~mask);
    }

    /// <summary>
    /// Отпускает кнопки мыши: после обрыва ввода «up» может потеряться, и касса
    /// останется с зажатой кнопкой — выделение тянется, меню не закрывается.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public void ReleaseButtons()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var input = new NativeMethods.Input
        {
            type = NativeMethods.INPUT_MOUSE,
            u = new NativeMethods.InputUnion
            {
                mi = new NativeMethods.MouseInput
                {
                    dwFlags = NativeMethods.MOUSEEVENTF_LEFTUP
                        | NativeMethods.MOUSEEVENTF_RIGHTUP
                        | NativeMethods.MOUSEEVENTF_MIDDLEUP
                }
            }
        };

        var sent = NativeMethods.SendInput(1, [input], Marshal.SizeOf<NativeMethods.Input>());
        if (sent == 0)
        {
            logger.LogWarning("SendInput не отпустил кнопки мыши, код {Error}", Marshal.GetLastWin32Error());
            return;
        }

        Interlocked.Exchange(ref _pressedButtons, 0);
    }

    private static uint DownFlags(int buttons)
    {
        if (buttons == 0)
            return NativeMethods.MOUSEEVENTF_LEFTDOWN;

        uint flags = 0;
        if ((buttons & 1) != 0)
            flags |= NativeMethods.MOUSEEVENTF_LEFTDOWN;
        if ((buttons & 2) != 0)
            flags |= NativeMethods.MOUSEEVENTF_RIGHTDOWN;
        if ((buttons & 4) != 0)
            flags |= NativeMethods.MOUSEEVENTF_MIDDLEDOWN;
        return flags;
    }

    private static uint UpFlags(int buttons)
    {
        if (buttons == 0)
            return NativeMethods.MOUSEEVENTF_LEFTUP;

        uint flags = 0;
        if ((buttons & 1) != 0)
            flags |= NativeMethods.MOUSEEVENTF_LEFTUP;
        if ((buttons & 2) != 0)
            flags |= NativeMethods.MOUSEEVENTF_RIGHTUP;
        if ((buttons & 4) != 0)
            flags |= NativeMethods.MOUSEEVENTF_MIDDLEUP;
        return flags;
    }
}
