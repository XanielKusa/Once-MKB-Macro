namespace GeminiKBMacro.Models;

/// <summary>
/// Represents a physical keyboard key with its virtual key code, hardware scan code,
/// extended-key flag, and localized display name.
/// </summary>
public sealed record KeyBinding(
    ushort VirtualKey,
    ushort ScanCode,
    bool IsExtended,
    string DisplayName)
{
    /// <summary>
    /// Gets a human-readable scan code string (e.g., "0x21" or "E0 0x48").
    /// </summary>
    public string FormattedScanCode => IsExtended
        ? $"E0 0x{ScanCode:X2}"
        : $"0x{ScanCode:X2}";

    /// <summary>
    /// Compares two bindings by physical key identity (scan code + extended flag when available,
    /// falling back to virtual key if scan code is zero).
    /// </summary>
    public bool MatchesPhysicalKey(KeyBinding? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ScanCode != 0 && other.ScanCode != 0)
        {
            return ScanCode == other.ScanCode && IsExtended == other.IsExtended;
        }

        return VirtualKey == other.VirtualKey;
    }

    /// <summary>
    /// Compares a raw low-level hook event against this key binding.
    /// </summary>
    public bool Matches(uint vkCode, uint scanCode, bool isExtended)
    {
        if (ScanCode != 0 && scanCode != 0)
        {
            return ScanCode == (ushort)(scanCode & 0xFF) && IsExtended == isExtended;
        }

        return VirtualKey == (ushort)vkCode;
    }

    public override string ToString() => DisplayName;
}
