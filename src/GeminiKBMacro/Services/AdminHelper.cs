using System.Security.Principal;

namespace GeminiKBMacro.Services;

/// <summary>
/// Checks the current process elevation status for UIPI awareness.
/// </summary>
public static class AdminHelper
{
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
}
