using System.Diagnostics;
using System.Text;
using OnceMKBMacro.Interop;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Enumerates visible top-level windows and checks whether a selected target window
/// currently owns keyboard focus.
/// </summary>
public sealed class WindowFocusService : IWindowFocusService
{
    public IReadOnlyList<WindowInfo> GetOpenWindows()
    {
        var results = new List<WindowInfo>();
        var currentProcessId = (uint)Environment.ProcessId;
        var processNames = new Dictionary<uint, string>();

        NativeMethods.EnumWindows((hWnd, lParam) =>
        {
            if (!NativeMethods.IsWindowVisible(hWnd))
            {
                return true;
            }

            var length = NativeMethods.GetWindowTextLengthW(hWnd);
            if (length <= 0)
            {
                return true;
            }

            var sb = new StringBuilder(length + 1);
            if (NativeMethods.GetWindowTextW(hWnd, sb, sb.Capacity) <= 0)
            {
                return true;
            }

            var title = sb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(title))
            {
                return true;
            }

            _ = NativeMethods.GetWindowThreadProcessId(hWnd, out var pid);
            if (pid == 0 || pid == currentProcessId)
            {
                return true;
            }

            if (!processNames.TryGetValue(pid, out var processName))
            {
                processName = ResolveProcessName(pid);
                processNames[pid] = processName;
            }

            // Skip Windows shell host overlay windows that have no meaningful user window.
            if (string.Equals(processName, "TextInputHost", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            results.Add(new WindowInfo(hWnd, title, processName, pid));
            return true;
        }, IntPtr.Zero);

        return results
            .OrderBy(w => w.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public bool IsTargetWindowFocused(WindowInfo? target)
    {
        if (target is null)
        {
            return false;
        }

        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }

        var matchedWindow = false;

        if (target.Handle != IntPtr.Zero && foreground == target.Handle)
        {
            matchedWindow = true;
        }
        else
        {
            _ = NativeMethods.GetWindowThreadProcessId(foreground, out var fgPid);
            if (fgPid != 0 && target.ProcessId != 0 && fgPid == target.ProcessId)
            {
                matchedWindow = true;
            }
            else if (fgPid != 0 && !string.IsNullOrWhiteSpace(target.ProcessName))
            {
                var fgProcessName = ResolveProcessName(fgPid);
                matchedWindow = (target.Handle == IntPtr.Zero &&
                                 target.ProcessId == 0 &&
                                 string.Equals(fgProcessName, target.ProcessName, StringComparison.OrdinalIgnoreCase))
                                || ApplicationMetadataResolver.AreSamePlatformFamily(fgProcessName, target.ProcessName);
            }
        }

        if (!matchedWindow)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(target.RequiredTitleContains))
        {
            var title = ReadWindowTitle(foreground);
            return title.Contains(target.RequiredTitleContains, StringComparison.OrdinalIgnoreCase);
        }

        return true;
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
            ? sb.ToString()
            : string.Empty;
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
            return "Protected Process";
        }
    }
}
