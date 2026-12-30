using System.Globalization;
using System.IO;

namespace OnceMKBMacro.Services;

/// <summary>
/// Resolves friendly application names, multi-game host platforms (browsers &amp; cloud gaming),
/// and Windows shell overlay filters without requiring hardcoded profiles.
/// </summary>
public static class ApplicationMetadataResolver
{
    private static readonly HashSet<string> MultiGameProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        // Web Browsers
        "firefox",
        "chrome",
        "msedge",
        "brave",
        "opera",
        "opera_gx",
        "vivaldi",
        "waterfox",
        "librewolf",
        "floorp",
        "zen",
        "arc",
        "chromium",
        "iexplore",

        // Cloud Gaming & Game Streaming Clients
        "geforcenow",
        "geforcenowstreamer",
        "geforcenowcontainer",
        "boosteroid",
        "shadow",
        "parsec",
        "parsecd",
        "moonlight",
        "steamlink",
        "chiaki",
        "xboxpcapp",
        "remoteplay",

        // Multi-Game Emulators / App Hosts
        "bluestacks",
        "hd-player",
        "ldplayer",
        "dnplayer",
        "nox",
        "mumuplayer",
        "retroarch",
        "robloxplayerbeta"
    };

    private static readonly Dictionary<string, string> KnownFriendlyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["firefox"] = "Firefox",
        ["chrome"] = "Google Chrome",
        ["msedge"] = "Microsoft Edge",
        ["brave"] = "Brave Browser",
        ["opera"] = "Opera",
        ["opera_gx"] = "Opera GX",
        ["vivaldi"] = "Vivaldi",
        ["waterfox"] = "Waterfox",
        ["librewolf"] = "LibreWolf",
        ["floorp"] = "Floorp",
        ["zen"] = "Zen Browser",
        ["arc"] = "Arc",
        ["geforcenow"] = "GeForce NOW",
        ["geforcenowstreamer"] = "GeForce NOW",
        ["geforcenowcontainer"] = "GeForce NOW",
        ["boosteroid"] = "Boosteroid",
        ["parsec"] = "Parsec",
        ["parsecd"] = "Parsec",
        ["moonlight"] = "Moonlight",
        ["xboxpcapp"] = "Xbox App",
        ["bluestacks"] = "BlueStacks",
        ["hd-player"] = "BlueStacks",
        ["retroarch"] = "RetroArch",
        ["ffxiv_dx11"] = "Final Fantasy XIV",
        ["ffxiv"] = "Final Fantasy XIV",
        ["blackdesert64"] = "Black Desert",
        ["blackdesert32"] = "Black Desert",
        ["blackdesertlauncher"] = "Black Desert Launcher",
        ["notepad"] = "Notepad",
        ["code"] = "Visual Studio Code",
        ["discord"] = "Discord",
        ["steam"] = "Steam",
        ["epicgameslauncher"] = "Epic Games Launcher"
    };

    private static readonly HashSet<string> GenericDescriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft® Windows® Operating System",
        "Microsoft Windows Operating System",
        "Electron",
        "Chromium",
        "nwjs",
        "Application",
        "Host Process for Windows Services",
        "Application Frame Host"
    };

    private static readonly HashSet<string> IgnoredShellProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "SearchHost",
        "SearchApp",
        "StartMenuExperienceHost",
        "ShellExperienceHost",
        "TextInputHost",
        "LockApp",
        "SystemSettingsBroker",
        "ShellHost"
    };

    private static readonly HashSet<string> IgnoredWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow",
        "Windows.UI.Core.CoreWindow",
        "XamlExplorerHostIslandWindow",
        "MultitaskingViewFrame",
        "TaskSwitcherWnd",
        "ForegroundStaging",
        "Shell_InputSwitchTopLevelWindow",
        "Shell_InputSwitchDismissOverlay",
        "TopLevelWindowForOverflowXamlIsland",
        "ApplicationManager_ImmersiveShellWindow"
    };

    private static readonly HashSet<string> RealExplorerWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "CabinetWClass",
        "ExploreWClass"
    };

    public static string GetCanonicalPlatformKey(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return string.Empty;
        }

        var trimmed = processName.Trim();
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = Path.GetFileNameWithoutExtension(trimmed);
        }

        if (trimmed.StartsWith("geforcenow", StringComparison.OrdinalIgnoreCase))
        {
            return "geforcenow";
        }

        if (trimmed.Equals("parsec", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("parsecd", StringComparison.OrdinalIgnoreCase))
        {
            return "parsec";
        }

        if (trimmed.Equals("bluestacks", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("hd-player", StringComparison.OrdinalIgnoreCase))
        {
            return "bluestacks";
        }

        if (trimmed.Equals("ldplayer", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("dnplayer", StringComparison.OrdinalIgnoreCase))
        {
            return "ldplayer";
        }

        return trimmed.ToLowerInvariant();
    }

    public static bool AreSamePlatformFamily(string? processA, string? processB)
    {
        var keyA = GetCanonicalPlatformKey(processA);
        var keyB = GetCanonicalPlatformKey(processB);
        return keyA.Length > 0 && string.Equals(keyA, keyB, StringComparison.Ordinal);
    }

    public static bool IsMultiGamePlatform(
        string? processName,
        string? executableName = null,
        string? displayName = null)
    {
        if (!string.IsNullOrWhiteSpace(processName))
        {
            var trimmed = processName.Trim();
            if (MultiGameProcessNames.Contains(trimmed) ||
                trimmed.StartsWith("geforcenow", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(executableName))
        {
            var baseExe = Path.GetFileNameWithoutExtension(executableName.Trim());
            if (MultiGameProcessNames.Contains(baseExe) ||
                baseExe.StartsWith("geforcenow", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(displayName))
        {
            var trimmed = displayName.Trim();
            if (trimmed.Contains("GeForce NOW", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("Firefox", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("Google Chrome", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("Microsoft Edge", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("Brave Browser", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("Boosteroid", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static string ResolveFriendlyName(
        string processName,
        string? executablePath,
        string? fileDescription,
        string? productName)
    {
        var cleanProcess = string.IsNullOrWhiteSpace(processName)
            ? Path.GetFileNameWithoutExtension(executablePath ?? string.Empty)
            : processName.Trim();

        if (!string.IsNullOrWhiteSpace(cleanProcess) &&
            KnownFriendlyNames.TryGetValue(cleanProcess, out var known))
        {
            return known;
        }

        if (!string.IsNullOrWhiteSpace(cleanProcess) &&
            cleanProcess.StartsWith("geforcenow", StringComparison.OrdinalIgnoreCase))
        {
            return "GeForce NOW";
        }

        var normalizedDesc = NormalizeMetadataCandidate(fileDescription, cleanProcess);
        if (normalizedDesc is not null)
        {
            return normalizedDesc;
        }

        var normalizedProduct = NormalizeMetadataCandidate(productName, cleanProcess);
        if (normalizedProduct is not null)
        {
            return normalizedProduct;
        }

        if (string.IsNullOrWhiteSpace(cleanProcess))
        {
            return "Unknown Application";
        }

        return HumanizeProcessName(cleanProcess);
    }

    public static bool IsIgnoredShellProcess(string? processName, string? windowClassName)
    {
        if (!string.IsNullOrWhiteSpace(processName))
        {
            var cleanProcess = processName.Trim();
            if (IgnoredShellProcesses.Contains(cleanProcess))
            {
                return true;
            }

            // Ignore explorer.exe shell overlays (Alt+Tab, Win+Tab, taskbar, desktop, transitions)
            // unless the window is an actual File Explorer folder window.
            if (cleanProcess.Equals("explorer", StringComparison.OrdinalIgnoreCase))
            {
                return string.IsNullOrWhiteSpace(windowClassName) ||
                       !RealExplorerWindowClasses.Contains(windowClassName.Trim());
            }
        }

        if (!string.IsNullOrWhiteSpace(windowClassName) && IgnoredWindowClasses.Contains(windowClassName.Trim()))
        {
            return true;
        }

        return false;
    }

    private static string? NormalizeMetadataCandidate(string? raw, string processName)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (GenericDescriptions.Contains(trimmed))
        {
            return null;
        }

        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = Path.GetFileNameWithoutExtension(trimmed);
        }

        if (trimmed.Length <= 1)
        {
            return null;
        }

        // If the metadata is literally just the lowercase process name, let HumanizeProcessName format it nicely.
        if (string.Equals(trimmed, processName, StringComparison.Ordinal) &&
            trimmed.All(c => char.IsLower(c) || !char.IsLetter(c)))
        {
            return null;
        }

        return trimmed;
    }

    private static string HumanizeProcessName(string processName)
    {
        var replaced = processName.Replace('_', ' ').Replace('-', ' ').Trim();
        if (string.IsNullOrWhiteSpace(replaced))
        {
            return processName;
        }

        // If mixed-case already (e.g. "GuildWars2"), keep readable spacing.
        if (replaced.Any(char.IsUpper))
        {
            return replaced;
        }

        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(replaced);
    }
}
