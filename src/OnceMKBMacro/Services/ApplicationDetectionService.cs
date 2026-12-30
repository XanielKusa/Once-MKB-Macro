using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Threading;
using OnceMKBMacro.Interop;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Monitors the Windows foreground window using SetWinEventHook (EVENT_SYSTEM_FOREGROUND) plus
/// periodic title/liveness polling, retaining the last external application whenever
/// Once MKB Macro itself becomes focused.
/// </summary>
public sealed class ApplicationDetectionService : IApplicationDetectionService
{
    private readonly Dispatcher _dispatcher;
    private readonly uint _ownProcessId;
    private readonly NativeMethods.WinEventDelegate _winEventDelegate;
    private readonly DispatcherTimer _pollTimer;

    private IntPtr _winEventHook = IntPtr.Zero;
    private DetectedAppInfo? _currentExternalApp;
    private bool _started;
    private bool _disposed;

    public event Action<DetectedAppInfo?>? ForegroundAppChanged;

    public DetectedAppInfo? CurrentExternalApp => _currentExternalApp;

    public ApplicationDetectionService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _ownProcessId = (uint)Environment.ProcessId;
        _winEventDelegate = OnWinEvent;

        _pollTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(750)
        };
        _pollTimer.Tick += OnPollTick;
    }

    public void Start()
    {
        if (_disposed || _started)
        {
            return;
        }

        _started = true;
        _winEventHook = NativeMethods.SetWinEventHook(
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _winEventDelegate,
            0,
            0,
            NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);

        _pollTimer.Start();
        RefreshNow();
    }

    public void Stop()
    {
        if (!_started)
        {
            return;
        }

        _started = false;
        _pollTimer.Stop();

        if (_winEventHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_winEventHook);
            _winEventHook = IntPtr.Zero;
        }
    }

    public DetectedAppInfo? RefreshNow()
    {
        if (_disposed)
        {
            return _currentExternalApp;
        }

        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return HandleClosedOrMissingWindow();
        }

        var candidate = InspectWindow(foreground);
        if (candidate is null)
        {
            // Either our own window or an ignored shell surface (Start menu / taskbar / tray).
            // Check if the retained external window has since closed.
            return ValidateRetainedExternalWindow();
        }

        return ApplyDetectedSnapshot(candidate);
    }

    public IReadOnlyList<DetectedAppInfo> GetRunningApplications()
    {
        var results = new List<DetectedAppInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        NativeMethods.EnumWindows((hWnd, _) =>
        {
            if (!NativeMethods.IsWindowVisible(hWnd))
            {
                return true;
            }

            var info = InspectWindow(hWnd, requireTitle: true);
            if (info is null)
            {
                return true;
            }

            var dedupKey = $"{info.ProcessName}|{info.WindowTitle}";
            if (seen.Add(dedupKey))
            {
                results.Add(info);
            }

            return true;
        }, IntPtr.Zero);

        return results
            .OrderBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.WindowTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    internal DetectedAppInfo? ApplyDetectedSnapshot(DetectedAppInfo? candidate)
    {
        if (candidate is null || candidate.ProcessId == _ownProcessId)
        {
            return _currentExternalApp;
        }

        if (_currentExternalApp == candidate)
        {
            return _currentExternalApp;
        }

        _currentExternalApp = candidate;
        ForegroundAppChanged?.Invoke(_currentExternalApp);
        return _currentExternalApp;
    }

    internal DetectedAppInfo? MarkRetainedAppClosedIfNeeded(Func<IntPtr, bool> isWindowAlive)
    {
        if (_currentExternalApp is null || !_currentExternalApp.IsWindowOpen)
        {
            return _currentExternalApp;
        }

        if (_currentExternalApp.WindowHandle != IntPtr.Zero && !isWindowAlive(_currentExternalApp.WindowHandle))
        {
            _currentExternalApp = _currentExternalApp with { IsWindowOpen = false };
            ForegroundAppChanged?.Invoke(_currentExternalApp);
        }

        return _currentExternalApp;
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (_disposed || !_started || eventType != NativeMethods.EVENT_SYSTEM_FOREGROUND)
        {
            return;
        }

        _dispatcher.BeginInvoke(() => RefreshNow());
    }

    private void OnPollTick(object? sender, EventArgs e)
    {
        RefreshNow();
    }

    private DetectedAppInfo? HandleClosedOrMissingWindow() => ValidateRetainedExternalWindow();

    private DetectedAppInfo? ValidateRetainedExternalWindow()
    {
        return MarkRetainedAppClosedIfNeeded(hWnd => NativeMethods.IsWindow(hWnd));
    }

    private DetectedAppInfo? InspectWindow(IntPtr hWnd, bool requireTitle = false)
    {
        if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd))
        {
            return null;
        }

        _ = NativeMethods.GetWindowThreadProcessId(hWnd, out var pid);
        if (pid == 0 || pid == _ownProcessId)
        {
            return null;
        }

        var className = ReadClassName(hWnd);
        var processName = ResolveProcessName(pid);

        if (string.Equals(processName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
        {
            var childPid = FindUwpChildProcessId(hWnd, pid);
            if (childPid != 0 && childPid != _ownProcessId)
            {
                pid = childPid;
                processName = ResolveProcessName(pid);
            }
        }

        var exePath = QueryProcessExecutablePath(pid);
        if (string.Equals(processName, "Unknown", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(exePath))
        {
            processName = Path.GetFileNameWithoutExtension(exePath);
        }

        if (ApplicationMetadataResolver.IsIgnoredShellProcess(processName, className))
        {
            return null;
        }

        var exeName = !string.IsNullOrWhiteSpace(exePath)
            ? Path.GetFileName(exePath)
            : $"{processName}.exe";

        string? fileDesc = null;
        string? productName = null;
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            try
            {
                var versionInfo = FileVersionInfo.GetVersionInfo(exePath);
                fileDesc = versionInfo.FileDescription;
                productName = versionInfo.ProductName;
            }
            catch
            {
                // Ignore version info read failures on protected paths.
            }
        }

        var friendlyName = ApplicationMetadataResolver.ResolveFriendlyName(
            processName,
            exePath,
            fileDesc,
            productName);

        var isMultiGame = ApplicationMetadataResolver.IsMultiGamePlatform(
            processName,
            exeName,
            friendlyName);

        var title = ReadWindowTitle(hWnd);
        if (requireTitle && string.IsNullOrWhiteSpace(title) && !isMultiGame)
        {
            return null;
        }

        return new DetectedAppInfo(
            WindowHandle: hWnd,
            ProcessId: pid,
            ProcessName: processName,
            ExecutableName: exeName,
            ExecutablePath: exePath,
            DisplayName: friendlyName,
            WindowTitle: title,
            IsMultiGamePlatform: isMultiGame,
            IsWindowOpen: true);
    }

    private static uint FindUwpChildProcessId(IntPtr parentHwnd, uint hostPid)
    {
        uint foundPid = 0;
        NativeMethods.EnumChildWindows(parentHwnd, (childHwnd, lParam) =>
        {
            _ = NativeMethods.GetWindowThreadProcessId(childHwnd, out var childPid);
            if (childPid != 0 && childPid != hostPid)
            {
                foundPid = childPid;
                return false;
            }

            return true;
        }, IntPtr.Zero);

        return foundPid;
    }

    private static string ResolveProcessName(uint pid)
    {
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName;
        }
        catch
        {
            return "Unknown";
        }
    }

    private static string? QueryProcessExecutablePath(uint pid)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var sb = new StringBuilder(1024);
            var capacity = (uint)sb.Capacity;
            return NativeMethods.QueryFullProcessImageNameW(handle, 0, sb, ref capacity)
                ? sb.ToString(0, (int)capacity)
                : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            _ = NativeMethods.CloseHandle(handle);
        }
    }

    private static string ReadWindowTitle(IntPtr hWnd)
    {
        var length = NativeMethods.GetWindowTextLengthW(hWnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder(length + 1);
        return NativeMethods.GetWindowTextW(hWnd, sb, sb.Capacity) > 0
            ? sb.ToString().Trim()
            : string.Empty;
    }

    private static string ReadClassName(IntPtr hWnd)
    {
        var sb = new StringBuilder(256);
        var len = NativeMethods.GetClassNameW(hWnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString(0, len) : string.Empty;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _pollTimer.Tick -= OnPollTick;
    }
}
