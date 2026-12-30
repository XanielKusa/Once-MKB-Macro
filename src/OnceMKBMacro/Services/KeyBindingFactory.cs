using System.Text;
using OnceMKBMacro.Interop;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Resolves hardware scan codes, extended flags, and localized key names across
/// any keyboard layout or form factor (laptop, 80% TKL, or full-size numpad).
/// </summary>
public static class KeyBindingFactory
{
    private const ushort VkF = 0x46;
    private const ushort VkF6 = 0x75;
    private const ushort VkF7 = 0x76;
    private const ushort VkF8 = 0x77;
    private const ushort VkF10 = 0x79;

    public static KeyBinding DefaultTargetKey => FromVirtualKey(VkF);
    public static KeyBinding DefaultTriggerHotkey => FromVirtualKey(VkF6);
    public static KeyBinding DefaultEmergencyStopHotkey => FromVirtualKey(VkF8);
    public static KeyBinding DefaultRecordToggleHotkey => FromVirtualKey(VkF10);
    public static KeyBinding DefaultRecordPauseHotkey => FromVirtualKey(VkF7);

    /// <summary>
    /// Creates a <see cref="KeyBinding"/> from a Win32 virtual key code using the
    /// currently active keyboard layout.
    /// </summary>
    public static KeyBinding FromVirtualKey(ushort virtualKey)
    {
        var layout = NativeMethods.GetKeyboardLayout(0);
        var mapped = NativeMethods.MapVirtualKeyExW(virtualKey, NativeMethods.MAPVK_VK_TO_VSC_EX, layout);

        var scanCode = (ushort)(mapped & 0xFF);
        var prefix = (mapped >> 8) & 0xFF;
        var isExtended = prefix is 0xE0 or 0xE1;

        var displayName = ResolveDisplayName(virtualKey, scanCode, isExtended);
        return new KeyBinding(virtualKey, scanCode, isExtended, displayName);
    }

    /// <summary>
    /// Creates a <see cref="KeyBinding"/> directly from a WH_KEYBOARD_LL hook event,
    /// preserving the exact hardware scan code and extended flag.
    /// </summary>
    public static KeyBinding FromHookEvent(uint vkCode, uint rawScanCode, uint flags)
    {
        var vk = (ushort)vkCode;
        var scanCode = (ushort)(rawScanCode & 0xFF);
        var isExtended = (flags & NativeMethods.LLKHF_EXTENDED) != 0;

        if (scanCode == 0)
        {
            var layout = NativeMethods.GetKeyboardLayout(0);
            var mapped = NativeMethods.MapVirtualKeyExW(vk, NativeMethods.MAPVK_VK_TO_VSC_EX, layout);
            scanCode = (ushort)(mapped & 0xFF);
            if (!isExtended)
            {
                isExtended = ((mapped >> 8) & 0xFF) is 0xE0 or 0xE1;
            }
        }

        var displayName = ResolveDisplayName(vk, scanCode, isExtended);
        return new KeyBinding(vk, scanCode, isExtended, displayName);
    }

    /// <summary>
    /// Resolves a user-friendly key label using GetKeyNameTextW with clean fallbacks
    /// for extended, numpad, and system keys.
    /// </summary>
    public static string ResolveDisplayName(ushort virtualKey, ushort scanCode, bool isExtended)
    {
        // Explicit friendly names for keys where GetKeyNameTextW is ambiguous or blank.
        var explicitName = (virtualKey, isExtended) switch
        {
            (0x0D, true) => "Numpad Enter",
            (0xA1, _) => "Right Shift",
            (0xA0, _) => "Left Shift",
            (0xA3, _) => "Right Ctrl",
            (0xA2, _) => "Left Ctrl",
            (0xA5, _) => "Right Alt",
            (0xA4, _) => "Left Alt",
            (0x5B, _) => "Left Win",
            (0x5C, _) => "Right Win",
            (0x5D, _) => "Apps / Menu",
            (0x13, _) => "Pause",
            (0x2C, _) => "Print Screen",
            _ => null
        };

        if (explicitName is not null)
        {
            return explicitName;
        }

        if (scanCode != 0)
        {
            // Bit 24 indicates an extended key in GetKeyNameTextW's lParam.
            // NumLock (VK 0x90) requires the extended bit to avoid resolving as "Pause".
            var extendedBit = (isExtended || virtualKey == 0x90) ? (1 << 24) : 0;
            var lParam = (scanCode << 16) | extendedBit;

            var sb = new StringBuilder(64);
            var len = NativeMethods.GetKeyNameTextW(lParam, sb, sb.Capacity);
            if (len > 0)
            {
                var name = sb.ToString().Trim();
                if (!string.IsNullOrEmpty(name))
                {
                    return NormalizeKeyName(name, virtualKey);
                }
            }
        }

        var wpfKey = System.Windows.Input.KeyInterop.KeyFromVirtualKey(virtualKey);
        return wpfKey != System.Windows.Input.Key.None ? wpfKey.ToString() : $"VK 0x{virtualKey:X2}";
    }

    private static string NormalizeKeyName(string name, ushort virtualKey)
    {
        // Make single-letter keys uppercase for consistent keycap display.
        if (name.Length == 1 && char.IsLetter(name[0]))
        {
            return name.ToUpperInvariant();
        }

        return virtualKey switch
        {
            0x20 => "Space",
            _ => name
        };
    }
}
