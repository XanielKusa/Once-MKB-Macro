using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace OnceMKBMacro.Models;

/// <summary>
/// Metadata describing a single semantic color token in a <see cref="ThemePalette"/>.
/// </summary>
public sealed record ThemeTokenDescriptor(
    string Key,
    string ResourceKey,
    string DisplayName,
    string Category,
    string Description);

/// <summary>
/// Complete 45-token semantic color palette persisted per custom theme and applied dynamically at runtime.
/// Default values correspond to the built-in Night Mode palette.
/// </summary>
public sealed class ThemePalette
{
    // Surfaces (7)
    public string AppBg { get; set; } = "#1A1D24";
    public string CardBg { get; set; } = "#222630";
    public string InputBg { get; set; } = "#161920";
    public string SubtleBg { get; set; } = "#1D212A";
    public string ElevatedBg { get; set; } = "#2A2F3C";
    public string HoverBg { get; set; } = "#333949";
    public string SelectedBg { get; set; } = "#1E3A5F";

    // Borders & Dividers (5)
    public string CardBorder { get; set; } = "#333A4A";
    public string Divider { get; set; } = "#2D3342";
    public string InputBorder { get; set; } = "#3E4659";
    public string InputBorderHover { get; set; } = "#53607A";
    public string StrongBorder { get; set; } = "#4A556E";

    // Typography (5)
    public string PrimaryText { get; set; } = "#F1F5F9";
    public string SecondaryText { get; set; } = "#A1AEBE";
    public string MutedText { get; set; } = "#8290A3";
    public string OnAccentText { get; set; } = "#FFFFFF";
    public string LinkText { get; set; } = "#93C5FD";

    // Controls & Accent (8)
    public string Accent { get; set; } = "#3B82F6";
    public string AccentHover { get; set; } = "#2563EB";
    public string AccentPressed { get; set; } = "#1D4ED8";
    public string AccentSubtleBg { get; set; } = "#1B2E4B";
    public string SecondaryButtonBg { get; set; } = "#2D3342";
    public string SecondaryButtonHoverBg { get; set; } = "#384054";
    public string SecondaryButtonPressedBg { get; set; } = "#232835";
    public string KeycapBg { get; set; } = "#272C38";

    // Status & Semantic Feedback (16)
    public string Running { get; set; } = "#22C55E";
    public string RunningBg { get; set; } = "#143D28";
    public string RunningText { get; set; } = "#A7F3D0";
    public string Waiting { get; set; } = "#F59E0B";
    public string WaitingBg { get; set; } = "#3D2C10";
    public string WaitingText { get; set; } = "#FDE68A";
    public string Danger { get; set; } = "#EF4444";
    public string DangerHover { get; set; } = "#DC2626";
    public string DangerPressed { get; set; } = "#991B1B";
    public string DangerBg { get; set; } = "#3B1A20";
    public string DangerText { get; set; } = "#FCA5A5";
    public string Stopped { get; set; } = "#64748B";
    public string StoppedBg { get; set; } = "#2C3341";
    public string Info { get; set; } = "#38BDF8";
    public string InfoBg { get; set; } = "#122B42";
    public string InfoText { get; set; } = "#BAE6FD";

    // Preset Category Badges (4)
    public string KindKeyBg { get; set; } = "#1E3A8A";
    public string KindKeyboardBg { get; set; } = "#0F766E";
    public string KindMouseBg { get; set; } = "#B45309";
    public string KindMacroBg { get; set; } = "#6D28D9";

    /// <summary>
    /// The 8 guided tokens exposed in Custom Theme Studio Option 1 (Customize from Base).
    /// </summary>
    public static IReadOnlyList<string> BasicEditableKeys { get; } = new[]
    {
        nameof(AppBg),
        nameof(CardBg),
        nameof(InputBg),
        nameof(Accent),
        nameof(PrimaryText),
        nameof(SecondaryText),
        nameof(CardBorder),
        nameof(SecondaryButtonBg)
    };

    /// <summary>
    /// Ordered descriptors for all 45 semantic color tokens.
    /// </summary>
    public static IReadOnlyList<ThemeTokenDescriptor> TokenDescriptors { get; } = new ThemeTokenDescriptor[]
    {
        // Surfaces
        new(nameof(AppBg), "AppBgBrush", "Window Background", "Surfaces", "Main app canvas behind all cards"),
        new(nameof(CardBg), "CardBgBrush", "Card Surface", "Surfaces", "Primary card panels and dropdown popups"),
        new(nameof(InputBg), "InputBgBrush", "Input / Well Background", "Surfaces", "Text boxes, dropdowns, icon wells, and progress track"),
        new(nameof(SubtleBg), "SubtleBgBrush", "Subtle Track / Empty State", "Surfaces", "Segmented bar tracks, callout banners, and empty states"),
        new(nameof(ElevatedBg), "ElevatedBgBrush", "List Item / Pill Surface", "Surfaces", "Favourite cards, footer pills, and elevated tiles"),
        new(nameof(HoverBg), "HoverBgBrush", "Item Hover Surface", "Surfaces", "Hovered favourite cards and dropdown rows"),
        new(nameof(SelectedBg), "SelectedBgBrush", "Item Selected Surface", "Surfaces", "Selected list rows, active profile pill, and active combos"),

        // Borders & Dividers
        new(nameof(CardBorder), "CardBorderBrush", "Card Border", "Borders", "Card outlines, popups, and segmented bar frames"),
        new(nameof(Divider), "DividerBrush", "Divider / Separator", "Borders", "Horizontal and vertical separator hairlines"),
        new(nameof(InputBorder), "InputBorderBrush", "Input Border", "Borders", "Text box and combo box default borders"),
        new(nameof(InputBorderHover), "InputBorderHoverBrush", "Input Hover Border", "Borders", "Combo box border when hovered"),
        new(nameof(StrongBorder), "StrongBorderBrush", "Strong / Keycap Border", "Borders", "Keycap badges, secondary buttons, and emphasized outlines"),

        // Typography
        new(nameof(PrimaryText), "PrimaryTextBrush", "Primary Text", "Typography", "Main headings, body labels, and input values"),
        new(nameof(SecondaryText), "SecondaryTextBrush", "Secondary Text", "Typography", "Section headers, subtitles, and helper descriptions"),
        new(nameof(MutedText), "MutedTextBrush", "Muted / Placeholder Text", "Typography", "Placeholder hints and subtle metadata"),
        new(nameof(OnAccentText), "OnAccentTextBrush", "Text on Accent / Solid Badges", "Typography", "Text and icons placed on accent, danger, or badge fills"),
        new(nameof(LinkText), "LinkTextBrush", "Link / Soft Accent Text", "Typography", "Hyperlinks, footer action text, and highlighted hints"),

        // Controls & Accent
        new(nameof(Accent), "AccentBrush", "Primary Accent", "Controls & Accent", "Primary buttons, active tabs, focus rings, and checked states"),
        new(nameof(AccentHover), "AccentHoverBrush", "Accent Hover", "Controls & Accent", "Primary buttons and active controls on hover"),
        new(nameof(AccentPressed), "AccentPressedBrush", "Accent Pressed", "Controls & Accent", "Primary buttons when pressed"),
        new(nameof(AccentSubtleBg), "AccentSubtleBgBrush", "Accent Subtle Fill", "Controls & Accent", "Custom trigger keycap background and tinted highlights"),
        new(nameof(SecondaryButtonBg), "SecondaryButtonBgBrush", "Secondary Button Fill", "Controls & Accent", "Default secondary buttons and inactive Multi-Active toggle"),
        new(nameof(SecondaryButtonHoverBg), "SecondaryButtonHoverBgBrush", "Secondary Button Hover", "Controls & Accent", "Secondary buttons on hover"),
        new(nameof(SecondaryButtonPressedBg), "SecondaryButtonPressedBgBrush", "Secondary Button Pressed", "Controls & Accent", "Secondary buttons when pressed"),
        new(nameof(KeycapBg), "KeycapBgBrush", "Keycap Badge Fill", "Controls & Accent", "Keyboard and trigger keycap badge background"),

        // Status & Semantic Feedback
        new(nameof(Running), "RunningBrush", "Running Indicator", "Status", "Active/running status dot and running trigger border"),
        new(nameof(RunningBg), "RunningBgBrush", "Running Pill Background", "Status", "Running status pill, latest tag, and hold-duration fill"),
        new(nameof(RunningText), "RunningTextBrush", "Running / Success Text", "Status", "Success badges, changelog Added heading, and hold-duration text"),
        new(nameof(Waiting), "WaitingBrush", "Waiting / Warning Indicator", "Status", "Waiting-for-window dot and warning border"),
        new(nameof(WaitingBg), "WaitingBgBrush", "Warning Pill Background", "Status", "Waiting status pill and disclaimer banner fill"),
        new(nameof(WaitingText), "WaitingTextBrush", "Warning Text", "Status", "Warning banner text, coordinate hints, and changelog Fixed heading"),
        new(nameof(Danger), "DangerBrush", "Danger / Stop / Recording", "Status", "Stop button, validation border, and recording indicator"),
        new(nameof(DangerHover), "DangerHoverBrush", "Danger Hover / Record Idle", "Status", "Record button idle fill and danger hover"),
        new(nameof(DangerPressed), "DangerPressedBrush", "Danger Pressed / Recording", "Status", "Record button while recording and danger pressed"),
        new(nameof(DangerBg), "DangerBgBrush", "Error Banner Background", "Status", "Validation banners, error cards, and delete hover fill"),
        new(nameof(DangerText), "DangerTextBrush", "Error Text", "Status", "Validation error messages and delete hover icon"),
        new(nameof(Stopped), "StoppedBrush", "Stopped Indicator", "Status", "Idle/stopped status dot"),
        new(nameof(StoppedBg), "StoppedBgBrush", "Stopped Pill Background", "Status", "Idle/stopped status pill fill"),
        new(nameof(Info), "InfoBrush", "Info Accent", "Status", "Gap indicator pill border and info accents"),
        new(nameof(InfoBg), "InfoBgBrush", "Info Pill Background", "Status", "Macro gap pill and info tag fill"),
        new(nameof(InfoText), "InfoTextBrush", "Info Text", "Status", "Macro gap pill text and info label text"),

        // Preset Category Badges
        new(nameof(KindKeyBg), "KindKeyBgBrush", "Key Badge Background", "Category Badges", "KEY favourite badge, version tag, and multi-game host tag"),
        new(nameof(KindKeyboardBg), "KindKeyboardBgBrush", "Keyboard Badge Background", "Category Badges", "KEYBOARD / SPAM preset badge and shared badge"),
        new(nameof(KindMouseBg), "KindMouseBgBrush", "Mouse Badge Background", "Category Badges", "MOUSE preset badge and mouse button chip fill"),
        new(nameof(KindMacroBg), "KindMacroBgBrush", "Macro Badge Background", "Category Badges", "MACRO preset badge and macro header accent")
    };

    public string? GetValue(string key) => key switch
    {
        nameof(AppBg) => AppBg,
        nameof(CardBg) => CardBg,
        nameof(InputBg) => InputBg,
        nameof(SubtleBg) => SubtleBg,
        nameof(ElevatedBg) => ElevatedBg,
        nameof(HoverBg) => HoverBg,
        nameof(SelectedBg) => SelectedBg,
        nameof(CardBorder) => CardBorder,
        nameof(Divider) => Divider,
        nameof(InputBorder) => InputBorder,
        nameof(InputBorderHover) => InputBorderHover,
        nameof(StrongBorder) => StrongBorder,
        nameof(PrimaryText) => PrimaryText,
        nameof(SecondaryText) => SecondaryText,
        nameof(MutedText) => MutedText,
        nameof(OnAccentText) => OnAccentText,
        nameof(LinkText) => LinkText,
        nameof(Accent) => Accent,
        nameof(AccentHover) => AccentHover,
        nameof(AccentPressed) => AccentPressed,
        nameof(AccentSubtleBg) => AccentSubtleBg,
        nameof(SecondaryButtonBg) => SecondaryButtonBg,
        nameof(SecondaryButtonHoverBg) => SecondaryButtonHoverBg,
        nameof(SecondaryButtonPressedBg) => SecondaryButtonPressedBg,
        nameof(KeycapBg) => KeycapBg,
        nameof(Running) => Running,
        nameof(RunningBg) => RunningBg,
        nameof(RunningText) => RunningText,
        nameof(Waiting) => Waiting,
        nameof(WaitingBg) => WaitingBg,
        nameof(WaitingText) => WaitingText,
        nameof(Danger) => Danger,
        nameof(DangerHover) => DangerHover,
        nameof(DangerPressed) => DangerPressed,
        nameof(DangerBg) => DangerBg,
        nameof(DangerText) => DangerText,
        nameof(Stopped) => Stopped,
        nameof(StoppedBg) => StoppedBg,
        nameof(Info) => Info,
        nameof(InfoBg) => InfoBg,
        nameof(InfoText) => InfoText,
        nameof(KindKeyBg) => KindKeyBg,
        nameof(KindKeyboardBg) => KindKeyboardBg,
        nameof(KindMouseBg) => KindMouseBg,
        nameof(KindMacroBg) => KindMacroBg,
        _ => null
    };

    public bool SetValue(string key, string hex)
    {
        if (!ThemeColorMath.TryNormalizeHex(hex, out var normalized))
        {
            return false;
        }

        switch (key)
        {
            case nameof(AppBg): AppBg = normalized; return true;
            case nameof(CardBg): CardBg = normalized; return true;
            case nameof(InputBg): InputBg = normalized; return true;
            case nameof(SubtleBg): SubtleBg = normalized; return true;
            case nameof(ElevatedBg): ElevatedBg = normalized; return true;
            case nameof(HoverBg): HoverBg = normalized; return true;
            case nameof(SelectedBg): SelectedBg = normalized; return true;
            case nameof(CardBorder): CardBorder = normalized; return true;
            case nameof(Divider): Divider = normalized; return true;
            case nameof(InputBorder): InputBorder = normalized; return true;
            case nameof(InputBorderHover): InputBorderHover = normalized; return true;
            case nameof(StrongBorder): StrongBorder = normalized; return true;
            case nameof(PrimaryText): PrimaryText = normalized; return true;
            case nameof(SecondaryText): SecondaryText = normalized; return true;
            case nameof(MutedText): MutedText = normalized; return true;
            case nameof(OnAccentText): OnAccentText = normalized; return true;
            case nameof(LinkText): LinkText = normalized; return true;
            case nameof(Accent): Accent = normalized; return true;
            case nameof(AccentHover): AccentHover = normalized; return true;
            case nameof(AccentPressed): AccentPressed = normalized; return true;
            case nameof(AccentSubtleBg): AccentSubtleBg = normalized; return true;
            case nameof(SecondaryButtonBg): SecondaryButtonBg = normalized; return true;
            case nameof(SecondaryButtonHoverBg): SecondaryButtonHoverBg = normalized; return true;
            case nameof(SecondaryButtonPressedBg): SecondaryButtonPressedBg = normalized; return true;
            case nameof(KeycapBg): KeycapBg = normalized; return true;
            case nameof(Running): Running = normalized; return true;
            case nameof(RunningBg): RunningBg = normalized; return true;
            case nameof(RunningText): RunningText = normalized; return true;
            case nameof(Waiting): Waiting = normalized; return true;
            case nameof(WaitingBg): WaitingBg = normalized; return true;
            case nameof(WaitingText): WaitingText = normalized; return true;
            case nameof(Danger): Danger = normalized; return true;
            case nameof(DangerHover): DangerHover = normalized; return true;
            case nameof(DangerPressed): DangerPressed = normalized; return true;
            case nameof(DangerBg): DangerBg = normalized; return true;
            case nameof(DangerText): DangerText = normalized; return true;
            case nameof(Stopped): Stopped = normalized; return true;
            case nameof(StoppedBg): StoppedBg = normalized; return true;
            case nameof(Info): Info = normalized; return true;
            case nameof(InfoBg): InfoBg = normalized; return true;
            case nameof(InfoText): InfoText = normalized; return true;
            case nameof(KindKeyBg): KindKeyBg = normalized; return true;
            case nameof(KindKeyboardBg): KindKeyboardBg = normalized; return true;
            case nameof(KindMouseBg): KindMouseBg = normalized; return true;
            case nameof(KindMacroBg): KindMacroBg = normalized; return true;
            default: return false;
        }
    }

    public Dictionary<string, string> ToDictionary()
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in TokenDescriptors)
        {
            dict[d.Key] = GetValue(d.Key) ?? "#000000";
        }
        return dict;
    }

    public static ThemePalette FromDictionary(
        IReadOnlyDictionary<string, string>? values,
        ThemePalette? fallback = null)
    {
        var result = (fallback ?? new ThemePalette()).Clone();
        if (values is null)
        {
            return result;
        }

        foreach (var pair in values)
        {
            var matched = FindDescriptor(pair.Key);
            if (matched is not null)
            {
                result.SetValue(matched.Key, pair.Value);
            }
        }

        return result;
    }

    public static ThemeTokenDescriptor? FindDescriptor(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return null;
        }

        var cleaned = rawName.Trim();
        if (cleaned.EndsWith("Brush", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[..^5];
        }
        else if (cleaned.EndsWith("Color", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[..^5];
        }

        foreach (var d in TokenDescriptors)
        {
            if (string.Equals(d.Key, cleaned, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(d.ResourceKey, rawName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return d;
            }
        }

        return null;
    }

    public ThemePalette Clone() => new()
    {
        AppBg = AppBg,
        CardBg = CardBg,
        InputBg = InputBg,
        SubtleBg = SubtleBg,
        ElevatedBg = ElevatedBg,
        HoverBg = HoverBg,
        SelectedBg = SelectedBg,
        CardBorder = CardBorder,
        Divider = Divider,
        InputBorder = InputBorder,
        InputBorderHover = InputBorderHover,
        StrongBorder = StrongBorder,
        PrimaryText = PrimaryText,
        SecondaryText = SecondaryText,
        MutedText = MutedText,
        OnAccentText = OnAccentText,
        LinkText = LinkText,
        Accent = Accent,
        AccentHover = AccentHover,
        AccentPressed = AccentPressed,
        AccentSubtleBg = AccentSubtleBg,
        SecondaryButtonBg = SecondaryButtonBg,
        SecondaryButtonHoverBg = SecondaryButtonHoverBg,
        SecondaryButtonPressedBg = SecondaryButtonPressedBg,
        KeycapBg = KeycapBg,
        Running = Running,
        RunningBg = RunningBg,
        RunningText = RunningText,
        Waiting = Waiting,
        WaitingBg = WaitingBg,
        WaitingText = WaitingText,
        Danger = Danger,
        DangerHover = DangerHover,
        DangerPressed = DangerPressed,
        DangerBg = DangerBg,
        DangerText = DangerText,
        Stopped = Stopped,
        StoppedBg = StoppedBg,
        Info = Info,
        InfoBg = InfoBg,
        InfoText = InfoText,
        KindKeyBg = KindKeyBg,
        KindKeyboardBg = KindKeyboardBg,
        KindMouseBg = KindMouseBg,
        KindMacroBg = KindMacroBg
    };

    public ThemePalette Sanitized(ThemePalette? fallback = null)
    {
        var fb = fallback ?? new ThemePalette();
        var clean = Clone();
        foreach (var d in TokenDescriptors)
        {
            var raw = clean.GetValue(d.Key);
            if (ThemeColorMath.TryNormalizeHex(raw, out var normalized))
            {
                clean.SetValue(d.Key, normalized);
            }
            else
            {
                var fbVal = fb.GetValue(d.Key) ?? "#1A1D24";
                clean.SetValue(d.Key, ThemeColorMath.TryNormalizeHex(fbVal, out var fbNorm) ? fbNorm : "#1A1D24");
            }
        }
        return clean;
    }
}

/// <summary>
/// A selectable built-in or user-created custom theme definition.
/// </summary>
public sealed class ThemeDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsBuiltIn { get; set; }
    public string? BaseThemeId { get; set; }
    public bool IsAiImported { get; set; }
    public ThemePalette Palette { get; set; } = new();
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public string BadgeText => IsBuiltIn ? "DEFAULT" : (IsAiImported ? "AI CUSTOM" : "CUSTOM");

    [JsonIgnore]
    public string SwatchAppBg => Palette?.AppBg ?? "#1A1D24";

    [JsonIgnore]
    public string SwatchCardBg => Palette?.CardBg ?? "#222630";

    [JsonIgnore]
    public string SwatchAccent => Palette?.Accent ?? "#3B82F6";

    [JsonIgnore]
    public string SwatchPrimaryText => Palette?.PrimaryText ?? "#F1F5F9";

    public override string ToString() => Name;

    public ThemeDefinition Clone() => new()
    {
        Id = Id,
        Name = Name,
        IsBuiltIn = IsBuiltIn,
        BaseThemeId = BaseThemeId,
        IsAiImported = IsAiImported,
        Palette = (Palette ?? new ThemePalette()).Clone(),
        CreatedUtc = CreatedUtc,
        UpdatedUtc = UpdatedUtc
    };
}

/// <summary>
/// Result of parsing an AI-generated theme response pasted back by the user.
/// </summary>
public sealed record ThemeParseResult(
    bool Success,
    string? SuggestedName,
    ThemePalette Palette,
    int MatchedTokenCount,
    int TotalTokenCount,
    IReadOnlyList<string> FallbackTokenNames,
    IReadOnlyList<string> Warnings,
    string? ErrorMessage);

/// <summary>
/// Pure-math color helpers (zero WPF dependency) for hex normalization, HSV conversion,
/// WCAG contrast ratios, and smart derived palette generation.
/// </summary>
public static class ThemeColorMath
{
    private static readonly Regex HexCharsRegex = new("^[0-9A-Fa-f]+$", RegexOptions.Compiled);

    public static bool TryNormalizeHex(string? input, out string normalizedHex)
    {
        normalizedHex = "#000000";
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var trimmed = input.Trim();
        if (trimmed.StartsWith('#'))
        {
            trimmed = trimmed[1..];
        }

        if (!HexCharsRegex.IsMatch(trimmed))
        {
            return false;
        }

        if (trimmed.Length == 3)
        {
            var r = trimmed[0];
            var g = trimmed[1];
            var b = trimmed[2];
            normalizedHex = $"#{r}{r}{g}{g}{b}{b}".ToUpperInvariant();
            return true;
        }

        if (trimmed.Length == 6)
        {
            normalizedHex = $"#{trimmed}".ToUpperInvariant();
            return true;
        }

        if (trimmed.Length == 8)
        {
            // Strip alpha channel (#AARRGGBB -> #RRGGBB).
            normalizedHex = $"#{trimmed[2..]}".ToUpperInvariant();
            return true;
        }

        return false;
    }

    public static (byte R, byte G, byte B) HexToRgb(string hex)
    {
        if (!TryNormalizeHex(hex, out var normalized))
        {
            return (0, 0, 0);
        }

        var r = byte.Parse(normalized.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var g = byte.Parse(normalized.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var b = byte.Parse(normalized.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (r, g, b);
    }

    public static string RgbToHex(byte r, byte g, byte b) =>
        $"#{r:X2}{g:X2}{b:X2}";

    public static (double H, double S, double V) RgbToHsv(byte r, byte g, byte b)
    {
        var rf = r / 255.0;
        var gf = g / 255.0;
        var bf = b / 255.0;

        var max = Math.Max(rf, Math.Max(gf, bf));
        var min = Math.Min(rf, Math.Min(gf, bf));
        var delta = max - min;

        double h = 0;
        if (delta > 1e-6)
        {
            if (Math.Abs(max - rf) < 1e-6)
            {
                h = 60.0 * (((gf - bf) / delta) % 6.0);
            }
            else if (Math.Abs(max - gf) < 1e-6)
            {
                h = 60.0 * (((bf - rf) / delta) + 2.0);
            }
            else
            {
                h = 60.0 * (((rf - gf) / delta) + 4.0);
            }
        }

        if (h < 0)
        {
            h += 360.0;
        }

        var s = max <= 1e-6 ? 0.0 : delta / max;
        var v = max;
        return (h, s, v);
    }

    public static (byte R, byte G, byte B) HsvToRgb(double h, double s, double v)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        s = Math.Clamp(s, 0.0, 1.0);
        v = Math.Clamp(v, 0.0, 1.0);

        var c = v * s;
        var x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
        var m = v - c;

        double rf, gf, bf;
        if (h < 60.0)
        {
            (rf, gf, bf) = (c, x, 0);
        }
        else if (h < 120.0)
        {
            (rf, gf, bf) = (x, c, 0);
        }
        else if (h < 180.0)
        {
            (rf, gf, bf) = (0, c, x);
        }
        else if (h < 240.0)
        {
            (rf, gf, bf) = (0, x, c);
        }
        else if (h < 300.0)
        {
            (rf, gf, bf) = (x, 0, c);
        }
        else
        {
            (rf, gf, bf) = (c, 0, x);
        }

        var r = (byte)Math.Clamp((int)Math.Round((rf + m) * 255.0), 0, 255);
        var g = (byte)Math.Clamp((int)Math.Round((gf + m) * 255.0), 0, 255);
        var b = (byte)Math.Clamp((int)Math.Round((bf + m) * 255.0), 0, 255);
        return (r, g, b);
    }

    public static double RelativeLuminance(string hex)
    {
        var (r, g, b) = HexToRgb(hex);
        return (0.2126 * Linearize(r / 255.0))
               + (0.7152 * Linearize(g / 255.0))
               + (0.0722 * Linearize(b / 255.0));
    }

    public static double ContrastRatio(string hexA, string hexB)
    {
        var l1 = RelativeLuminance(hexA);
        var l2 = RelativeLuminance(hexB);
        var lighter = Math.Max(l1, l2);
        var darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    public static bool IsLightColor(string hex) => RelativeLuminance(hex) > 0.45;

    public static string PickContrastingText(string bgHex)
    {
        const string darkInk = "#0F172A";
        const string lightInk = "#FFFFFF";
        return ContrastRatio(bgHex, darkInk) >= ContrastRatio(bgHex, lightInk)
            ? darkInk
            : lightInk;
    }

    /// <summary>
    /// Linearly blends <paramref name="hexA"/> toward <paramref name="hexB"/> by <paramref name="t"/> (0..1).
    /// </summary>
    public static string Blend(string hexA, string hexB, double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        var (r1, g1, b1) = HexToRgb(hexA);
        var (r2, g2, b2) = HexToRgb(hexB);

        var r = (byte)Math.Clamp((int)Math.Round(r1 + ((r2 - r1) * t)), 0, 255);
        var g = (byte)Math.Clamp((int)Math.Round(g1 + ((g2 - g1) * t)), 0, 255);
        var b = (byte)Math.Clamp((int)Math.Round(b1 + ((b2 - b1) * t)), 0, 255);
        return RgbToHex(r, g, b);
    }

    public static string Darken(string hex, double amount) => Blend(hex, "#000000", amount);

    public static string Lighten(string hex, double amount) => Blend(hex, "#FFFFFF", amount);

    /// <summary>
    /// Applies guided slot overrides on top of <paramref name="basePalette"/> and smartly derives
    /// dependent tokens ONLY for groups whose primary slot actually changed.
    /// </summary>
    public static ThemePalette DerivePaletteFromOverrides(
        ThemePalette basePalette,
        IReadOnlyDictionary<string, string>? overrides)
    {
        ArgumentNullException.ThrowIfNull(basePalette);
        var result = basePalette.Sanitized();
        if (overrides is null || overrides.Count == 0)
        {
            return result;
        }

        var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in overrides)
        {
            if (!ThemePalette.BasicEditableKeys.Contains(pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!TryNormalizeHex(pair.Value, out var norm))
            {
                continue;
            }

            var prev = result.GetValue(pair.Key);
            if (!string.Equals(prev, norm, StringComparison.OrdinalIgnoreCase))
            {
                result.SetValue(pair.Key, norm);
                changed.Add(pair.Key);
            }
        }

        if (changed.Count == 0)
        {
            return result;
        }

        var isLight = IsLightColor(result.CardBg);

        if (changed.Contains(nameof(ThemePalette.AppBg)) || changed.Contains(nameof(ThemePalette.CardBg)))
        {
            result.SubtleBg = Blend(result.AppBg, result.CardBg, 0.5);
            result.ElevatedBg = isLight
                ? Blend(result.CardBg, result.AppBg, 0.45)
                : Blend(result.CardBg, "#FFFFFF", 0.06);
            result.HoverBg = isLight
                ? Blend(result.ElevatedBg, "#000000", 0.06)
                : Blend(result.ElevatedBg, "#FFFFFF", 0.08);
            if (!changed.Contains(nameof(ThemePalette.SecondaryButtonBg)))
            {
                result.KeycapBg = Blend(result.ElevatedBg, result.CardBg, 0.35);
            }
        }

        if (changed.Contains(nameof(ThemePalette.CardBorder)))
        {
            result.Divider = Blend(result.CardBorder, result.CardBg, 0.35);
            result.InputBorder = Blend(result.CardBorder, result.PrimaryText, 0.12);
            result.InputBorderHover = Blend(result.InputBorder, result.PrimaryText, 0.22);
            result.StrongBorder = Blend(result.CardBorder, result.PrimaryText, 0.18);
        }

        if (changed.Contains(nameof(ThemePalette.Accent)))
        {
            result.AccentHover = Darken(result.Accent, 0.14);
            result.AccentPressed = Darken(result.Accent, 0.26);
            result.OnAccentText = PickContrastingText(result.Accent);
            result.AccentSubtleBg = Blend(result.Accent, result.CardBg, 0.78);
            result.SelectedBg = Blend(result.Accent, result.CardBg, 0.72);
            result.LinkText = EnsureReadableAccentText(result.Accent, result.CardBg, isLight);
        }

        if (changed.Contains(nameof(ThemePalette.SecondaryButtonBg)))
        {
            result.SecondaryButtonHoverBg = Blend(result.SecondaryButtonBg, result.PrimaryText, 0.10);
            result.SecondaryButtonPressedBg = Blend(result.SecondaryButtonBg, result.AppBg, 0.16);
            result.KeycapBg = Blend(result.SecondaryButtonBg, result.CardBg, 0.20);
        }

        if (changed.Contains(nameof(ThemePalette.PrimaryText)) || changed.Contains(nameof(ThemePalette.SecondaryText)))
        {
            result.MutedText = Blend(result.SecondaryText, result.CardBg, 0.28);
        }

        return result;
    }

    private static string EnsureReadableAccentText(string accentHex, string cardBgHex, bool isLightTheme)
    {
        var candidate = accentHex;
        if (ContrastRatio(candidate, cardBgHex) >= 4.5)
        {
            return candidate;
        }

        var target = isLightTheme ? "#0F172A" : "#FFFFFF";
        for (var i = 1; i <= 10; i++)
        {
            candidate = Blend(accentHex, target, i * 0.08);
            if (ContrastRatio(candidate, cardBgHex) >= 4.5)
            {
                return candidate;
            }
        }

        return target;
    }

    private static double Linearize(double channel) =>
        channel <= 0.03928
            ? channel / 12.92
            : Math.Pow((channel + 0.055) / 1.055, 2.4);
}
