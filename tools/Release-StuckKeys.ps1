<#
.SYNOPSIS
    Ищет и снимает залипшие клавиши (Win, Ctrl, Alt, Shift) и кнопки мыши на кассе.

.DESCRIPTION
    Скрипт только читает состояние ввода и запущенные процессы, если не указан -Fix.
    Отвечает на вопросы:
      1. Какая клавиша сейчас считается зажатой (GetAsyncKeyState / GetKeyState).
      2. Запущена ли «Экранная лупа» (magnify.exe) — её открывает Win + «+».
      3. Какое окно на переднем плане (видно, что перекрывает Frontol).
      4. Есть ли в логе fc-remote записи о Win/Menu, которые присылал клиент.

    С -Fix отпускает все модификаторы, Win, Menu и кнопки мыши через keybd_event
    и mouse_event. Нажатия не делает, поэтому кассе это не мешает.

    Запускать НА КАССЕ в сеансе кассира (не по RDP и не из Session 0):
    зажатое состояние живёт в сеансе пользователя. Лучше от администратора:
    так видны все процессы и ввод не режет UIPI.

.PARAMETER Fix
    Отпустить залипшие клавиши и кнопки мыши.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Release-StuckKeys.ps1
    powershell -ExecutionPolicy Bypass -File .\Release-StuckKeys.ps1 -Fix
#>

[CmdletBinding()]
param(
    [switch] $Fix
)

$ErrorActionPreference = 'Continue'

if (-not ('Fc.InputState' -as [type])) {
    Add-Type -Namespace Fc -Name InputState -MemberDefinition @'
[DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
[DllImport("user32.dll")] static extern short GetKeyState(int vKey);
[DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
[DllImport("user32.dll")] static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);
[DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int max);
[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

const uint KEYEVENTF_KEYUP = 0x0002;
const uint MOUSEEVENTF_LEFTUP = 0x0004;
const uint MOUSEEVENTF_RIGHTUP = 0x0010;
const uint MOUSEEVENTF_MIDDLEUP = 0x0040;

// 0x8000 — клавиша логически нажата; 0x0001 — нажата с прошлого вызова.
public static bool IsDown(int vk)
{
    return (GetAsyncKeyState(vk) & 0x8000) != 0;
}

public static bool IsToggled(int vk)
{
    return (GetKeyState(vk) & 0x0001) != 0;
}

public static void ReleaseKey(int vk)
{
    keybd_event((byte)vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
}

public static void ReleaseMouse()
{
    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
    mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
    mouse_event(MOUSEEVENTF_MIDDLEUP, 0, 0, 0, UIntPtr.Zero);
}

public static string ForegroundProcess()
{
    IntPtr window = GetForegroundWindow();
    if (window == IntPtr.Zero) return "нет окна";

    var title = new System.Text.StringBuilder(512);
    GetWindowText(window, title, title.Capacity);

    uint processId;
    GetWindowThreadProcessId(window, out processId);

    string name = "?";
    try { name = System.Diagnostics.Process.GetProcessById((int)processId).ProcessName; } catch { }

    return string.Format("{0} (PID {1}) — «{2}»", name, processId, title.ToString());
}
'@
}

# Клавиши, которые проверяем: имя и виртуальный код.
$keys = @(
    @{ Name = 'Win (левая)';    Vk = 0x5B },
    @{ Name = 'Win (правая)';   Vk = 0x5C },
    @{ Name = 'Menu';           Vk = 0x5D },
    @{ Name = 'Ctrl (левый)';   Vk = 0xA2 },
    @{ Name = 'Ctrl (правый)';  Vk = 0xA3 },
    @{ Name = 'Alt (левый)';    Vk = 0xA4 },
    @{ Name = 'Alt (правый)';   Vk = 0xA5 },
    @{ Name = 'Shift (левый)';  Vk = 0xA0 },
    @{ Name = 'Shift (правый)'; Vk = 0xA1 }
)

$down = @()
foreach ($key in $keys) {
    if ([Fc.InputState]::IsDown($key.Vk)) {
        $down += ("{0} (0x{1:X2})" -f $key.Name, $key.Vk)
    }
}

$lines = @()
$lines += "Когда:            $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
$lines += "Компьютер:        $env:COMPUTERNAME"
$lines += "Пользователь:     $env:USERDOMAIN\$env:USERNAME"
$lines += "SessionId:        $((Get-Process -Id $PID).SessionId)"

if ($down.Count -eq 0) {
    $lines += "Зажатых клавиш:   нет"
} else {
    $lines += "Зажатых клавиш:   $($down -join ', ')"
}

$caps = [Fc.InputState]::IsToggled(0x14)
$num = [Fc.InputState]::IsToggled(0x90)
$lines += "CapsLock:         $caps; NumLock: $num"

$magnifiers = @(Get-Process -Name 'magnify', 'Magnifier' -ErrorAction SilentlyContinue)
if ($magnifiers.Count -gt 0) {
    $lines += "Экранная лупа:    запущена (PID $($magnifiers.Id -join ', '))"
} else {
    $lines += "Экранная лупа:    не запущена"
}

$lines += "Передний план:    $([Fc.InputState]::ForegroundProcess())"

# В логе нового агента видно, если клиент присылал Win/Menu.
$logDir = Join-Path $env:ProgramData 'Automation\fc-remote\log'
$latest = Get-ChildItem $logDir -Filter 'fc-remote-*.log' -ErrorAction SilentlyContinue |
          Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($latest) {
    $hits = Select-String -Path $latest.FullName -Pattern 'Win/Menu|Отпущены зажатые' -ErrorAction SilentlyContinue
    if ($hits) {
        $lines += "Лог $($latest.Name): последние записи о залипании:"
        $lines += ($hits | Select-Object -Last 5 | ForEach-Object { "  " + $_.Line.Trim() })
    } else {
        $lines += "Лог $($latest.Name): записей о Win/Menu и зажатых клавишах пока нет"
    }
} else {
    $lines += "Лог: $logDir — файлов fc-remote-*.log нет"
}

$bar = '=' * 78
$report = @($bar, ' ЗАЛИПШИЕ КЛАВИШИ НА КАССЕ (fc-remote)', $bar) + $lines + @($bar)
Write-Host ($report -join [Environment]::NewLine)

if (-not $Fix) {
    Write-Host ""
    Write-Host "Ничего не менял. Отпустить зажатое: .\Release-StuckKeys.ps1 -Fix" -ForegroundColor Yellow
    return
}

foreach ($key in $keys) {
    [Fc.InputState]::ReleaseKey($key.Vk)
}
[Fc.InputState]::ReleaseMouse()

Write-Host "Отпущены: Win, Menu, Ctrl, Alt, Shift и кнопки мыши." -ForegroundColor Green
Write-Host "Проверьте строку «Зажатых клавиш» повторным запуском без -Fix." -ForegroundColor Green
