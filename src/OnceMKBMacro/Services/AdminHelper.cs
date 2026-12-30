using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace OnceMKBMacro.Services;

/// <summary>
/// Checks the current process elevation status and supports UAC relaunch for UIPI awareness.
/// </summary>
public static class AdminHelper
{
    private const int ErrorCancelled = 1223;

    public static bool IsRunningAsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Attempts to relaunch the current executable elevated via UAC.
    /// Returns <c>true</c> if already elevated or the elevated process was started.
    /// If the user cancels the UAC prompt, returns <c>false</c> with <paramref name="errorMessage"/> set to <c>null</c>.
    /// </summary>
    public static bool TryRelaunchAsAdministrator(out string? errorMessage)
    {
        errorMessage = null;
        if (IsRunningAsAdministrator())
        {
            return true;
        }

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            errorMessage = "Could not locate the application executable to relaunch.";
            return false;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
                UseShellExecute = true,
                Verb = "runas"
            };

            Process.Start(startInfo);
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            // User declined or cancelled the UAC prompt.
            return false;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
    }
}
