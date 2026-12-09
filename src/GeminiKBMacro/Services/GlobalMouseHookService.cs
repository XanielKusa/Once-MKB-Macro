using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using GeminiKBMacro.Interop;
using GeminiKBMacro.Models;

namespace GeminiKBMacro.Services;

/// <summary>
/// On-demand low-level Windows mouse hook (WH_MOUSE_LL). Installed only while
/// recording mouse macro events or picking a screen coordinate, so normal gaming
/// mouse polling incurs zero hook overhead.
/// </summary>
public sealed class GlobalMouseHookService : IGlobalMouseHookService
{
    private readonly Dispatcher _dispatcher;
    private readonly NativeMethods.LowLevelMouseProc _hookDelegate;
    private readonly object _stateLock = new();
    private readonly uint _currentProcessId = (uint)Environment.ProcessId;

    private IntPtr _hookHandle = IntPtr.Zero;
    private bool _isRecording;
    private Action<int, int>? _positionPickCallback;
    private bool _disposed;

    public event Action<MouseButtonKind, bool, int, int, long>? PhysicalMouseEvent;

    public GlobalMouseHookService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _hookDelegate = HookCallback;
    }

    public void SetRecordingActive(bool isRecording)
    {
        bool shouldInstall;
        bool shouldUninstall;

        lock (_stateLock)
        {
            if (_disposed)
            {
                return;
            }

            _isRecording = isRecording;
            var needHook = _isRecording || _positionPickCallback is not null;
            shouldInstall = needHook && _hookHandle == IntPtr.Zero;
            shouldUninstall = !needHook && _hookHandle != IntPtr.Zero;
        }

        if (shouldInstall)
        {
            InstallHook();
        }
        else if (shouldUninstall)
        {
            UninstallHook();
        }
    }

    public void StartPositionPick(Action<int, int> onPicked)
    {
        ArgumentNullException.ThrowIfNull(onPicked);

        bool shouldInstall;
        lock (_stateLock)
        {
            if (_disposed)
            {
                return;
            }

            _positionPickCallback = onPicked;
            shouldInstall = _hookHandle == IntPtr.Zero;
        }

        if (shouldInstall)
        {
            InstallHook();
        }
    }

    public void CancelPositionPick()
    {
        bool shouldUninstall;
        lock (_stateLock)
        {
            _positionPickCallback = null;
            shouldUninstall = !_isRecording && _hookHandle != IntPtr.Zero;
        }

        if (shouldUninstall)
        {
            UninstallHook();
        }
    }

    private void InstallHook()
    {
        if (_disposed || _hookHandle != IntPtr.Zero)
        {
            return;
        }

        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        var moduleHandle = NativeMethods.GetModuleHandleW(curModule?.ModuleName);

        _hookHandle = NativeMethods.SetWindowsHookExW(
            NativeMethods.WH_MOUSE_LL,
            _hookDelegate,
            moduleHandle,
            0);
    }

    private void UninstallHook()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
        {
            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        var msg = wParam.ToInt32();
        if (!TryMapMouseMessage(msg, lParam, out var button, out var isDown, out var hookStruct))
        {
            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        // Ignore software-injected events (including our own SendInput calls).
        if ((hookStruct.flags & NativeMethods.LLMHF_INJECTED) != 0 ||
            hookStruct.dwExtraInfo == InputSenderService.InjectedExtraInfo)
        {
            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        Action<int, int>? pickCallback = null;
        bool isRecording;
        bool shouldUninstallAfterPick = false;

        lock (_stateLock)
        {
            if (_positionPickCallback is not null && button == MouseButtonKind.Left && isDown)
            {
                pickCallback = _positionPickCallback;
                _positionPickCallback = null;
                shouldUninstallAfterPick = !_isRecording;
            }

            isRecording = _isRecording;
        }

        if (pickCallback is not null)
        {
            var x = hookStruct.pt.X;
            var y = hookStruct.pt.Y;
            _dispatcher.BeginInvoke(() =>
            {
                if (shouldUninstallAfterPick)
                {
                    UninstallHook();
                }

                pickCallback(x, y);
            });

            // Swallow the pick click so it doesn't click whatever window is underneath.
            return new IntPtr(1);
        }

        if (isRecording)
        {
            // Ignore clicks over our own app window (e.g., clicking "Stop Recording").
            if (IsPointOverOwnProcess(hookStruct.pt))
            {
                return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
            }

            var nowTicks = Stopwatch.GetTimestamp();
            PhysicalMouseEvent?.Invoke(button, isDown, hookStruct.pt.X, hookStruct.pt.Y, nowTicks);
        }

        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private bool IsPointOverOwnProcess(NativeMethods.POINT pt)
    {
        var hwnd = NativeMethods.WindowFromPoint(pt);
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        return pid == _currentProcessId;
    }

    private static bool TryMapMouseMessage(
        int msg,
        IntPtr lParam,
        out MouseButtonKind button,
        out bool isDown,
        out NativeMethods.MSLLHOOKSTRUCT hookStruct)
    {
        hookStruct = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);

        switch (msg)
        {
            case NativeMethods.WM_LBUTTONDOWN:
                button = MouseButtonKind.Left;
                isDown = true;
                return true;
            case NativeMethods.WM_LBUTTONUP:
                button = MouseButtonKind.Left;
                isDown = false;
                return true;
            case NativeMethods.WM_RBUTTONDOWN:
                button = MouseButtonKind.Right;
                isDown = true;
                return true;
            case NativeMethods.WM_RBUTTONUP:
                button = MouseButtonKind.Right;
                isDown = false;
                return true;
            case NativeMethods.WM_MBUTTONDOWN:
                button = MouseButtonKind.Middle;
                isDown = true;
                return true;
            case NativeMethods.WM_MBUTTONUP:
                button = MouseButtonKind.Middle;
                isDown = false;
                return true;
            case NativeMethods.WM_XBUTTONDOWN:
            case NativeMethods.WM_XBUTTONUP:
                var xButton = (hookStruct.mouseData >> 16) & 0xFFFF;
                button = xButton == NativeMethods.XBUTTON2
                    ? MouseButtonKind.XButton2
                    : MouseButtonKind.XButton1;
                isDown = msg == NativeMethods.WM_XBUTTONDOWN;
                return true;
            default:
                button = default;
                isDown = false;
                return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        lock (_stateLock)
        {
            _isRecording = false;
            _positionPickCallback = null;
        }

        UninstallHook();
    }
}
