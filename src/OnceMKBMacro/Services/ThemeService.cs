using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Manages built-in themes (Light, Night, Dark), live dynamic resource application,
/// AI theme generation prompts, and robust paste-back response parsing.
/// </summary>
public sealed class ThemeService : IThemeService
{
    public const string LightThemeId = "default-light";
    public const string NightThemeId = "default-night";
    public const string DarkThemeId = "default-dark";
    public const string DefaultThemeId = NightThemeId;

    private static readonly Regex ThemeNameRegex = new(
        @"^\s*""?(?:ThemeName|Name)""?\s*[=:]\s*""?([^""\r\n]+?)""?\s*,?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex KeyHexPairRegex = new(
        @"^\s*(?:[-*•]\s*)?""?([A-Za-z][A-Za-z0-9_]*?)""?\s*[=:]\s*""?(#[0-9A-Fa-f]{3,8}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})""?(?:\s*[,;])?(?:\s*(?://|<!--|#|\().*)?$",
        RegexOptions.Compiled);

    private static readonly Regex XamlColorRegex = new(
        @"x:Key\s*=\s*""([A-Za-z][A-Za-z0-9_]*?)""[^>]*?(?:Color\s*=\s*""(#[0-9A-Fa-f]{3,8})""|>\s*(#[0-9A-Fa-f]{3,8})\s*</)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex InlineHexTokenRegex = new(
        @"""?([A-Za-z][A-Za-z0-9_]*?)""?\s*[=:]\s*""?(#[0-9A-Fa-f]{3,8})""?",
        RegexOptions.Compiled);

    private static readonly Lazy<IReadOnlyList<ThemeDefinition>> BuiltInThemesLazy = new(CreateBuiltInThemes);

    public static bool IsBuiltInThemeId(string? id) =>
        string.Equals(id, LightThemeId, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(id, NightThemeId, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(id, DarkThemeId, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<ThemeDefinition> GetBuiltInThemes() =>
        BuiltInThemesLazy.Value.Select(t => t.Clone()).ToList();

    public ThemeDefinition ResolveTheme(string? themeId, IEnumerable<ThemeDefinition>? customThemes)
    {
        if (!string.IsNullOrWhiteSpace(themeId))
        {
            var builtIn = BuiltInThemesLazy.Value.FirstOrDefault(
                t => string.Equals(t.Id, themeId, StringComparison.OrdinalIgnoreCase));
            if (builtIn is not null)
            {
                return builtIn.Clone();
            }

            if (customThemes is not null)
            {
                var custom = customThemes.FirstOrDefault(
                    t => string.Equals(t.Id, themeId, StringComparison.OrdinalIgnoreCase));
                if (custom is not null)
                {
                    var cloned = custom.Clone();
                    cloned.Palette = (cloned.Palette ?? new ThemePalette()).Sanitized(GetDefaultPalette());
                    return cloned;
                }
            }
        }

        return BuiltInThemesLazy.Value
            .First(t => string.Equals(t.Id, DefaultThemeId, StringComparison.OrdinalIgnoreCase))
            .Clone();
    }

    public static ThemePalette GetDefaultPalette() =>
        BuiltInThemesLazy.Value
            .First(t => string.Equals(t.Id, DefaultThemeId, StringComparison.OrdinalIgnoreCase))
            .Palette
            .Clone();

    public void ApplyThemeToApplication(ThemeDefinition theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        var palette = (theme.Palette ?? new ThemePalette()).Sanitized(GetDefaultPalette());

        void Apply()
        {
            var resources = app.Resources;
            foreach (var descriptor in ThemePalette.TokenDescriptors)
            {
                var hex = palette.GetValue(descriptor.Key) ?? "#1A1D24";
                var (r, g, b) = ThemeColorMath.HexToRgb(hex);
                var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
                brush.Freeze();
                resources[descriptor.ResourceKey] = brush;
            }
        }

        if (app.Dispatcher.CheckAccess())
        {
            Apply();
        }
        else
        {
            app.Dispatcher.Invoke(Apply);
        }
    }

    public string BuildAiThemePrompt(ThemeDefinition? referenceTheme = null)
    {
        var refTheme = referenceTheme ?? ResolveTheme(DefaultThemeId, null);
        var refPalette = (refTheme.Palette ?? new ThemePalette()).Sanitized(GetDefaultPalette());

        var sb = new StringBuilder();
        sb.AppendLine("You are designing a complete UI color theme for the Windows desktop app \"Once MKB Macro\".");
        sb.AppendLine();
        sb.AppendLine("MY DESIRED THEME / INSPIRATION:");
        sb.AppendLine("[DESCRIBE YOUR DESIRED THEME HERE — e.g., \"Studio Ghibli forest\", \"Cyberpunk neon city\", \"Discord warm dark\", \"Nord frost\", \"Solarized daylight\", \"Tron Legacy\", or a specific game/movie/brand palette.]");
        sb.AppendLine();
        sb.AppendLine("DESIGN & ACCESSIBILITY RULES:");
        sb.AppendLine("1. Output ALL 45 tokens below as valid 6-digit uppercase hex codes (#RRGGBB). No alpha/RGBA, no HSL, no named colors.");
        sb.AppendLine("2. Ensure WCAG AA contrast (>= 4.5:1) for PrimaryText on AppBg and CardBg, SecondaryText on CardBg, and OnAccentText on Accent.");
        sb.AppendLine("3. Keep semantic status hues immediately recognizable: Running = green family, Waiting = amber/yellow family, Danger = red family, Info = sky/cyan/blue family.");
        sb.AppendLine("4. Keep category badge hues distinct and legible against OnAccentText: KindKeyBg (blue), KindKeyboardBg (teal), KindMouseBg (amber/orange), KindMacroBg (purple/violet).");
        sb.AppendLine("5. Return your answer as a SINGLE plain-text code block containing ONLY ThemeName=... and the TokenName=#RRGGBB lines below (no commentary inside the block).");
        sb.AppendLine();
        sb.AppendLine($"CURRENT REFERENCE PALETTE ({refTheme.Name}):");
        sb.AppendLine("```text");
        sb.AppendLine($"ThemeName=Custom Inspired Theme");

        string? currentCategory = null;
        foreach (var d in ThemePalette.TokenDescriptors)
        {
            if (!string.Equals(currentCategory, d.Category, StringComparison.Ordinal))
            {
                currentCategory = d.Category;
                sb.AppendLine();
                sb.AppendLine($"# {currentCategory}");
            }

            var hex = refPalette.GetValue(d.Key) ?? "#000000";
            sb.AppendLine($"{d.Key}={hex} // {d.Description}");
        }

        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("Now generate the new theme matching my inspiration above in the exact same ThemeName=... and TokenName=#RRGGBB format (without the // comments).");
        return sb.ToString();
    }

    public ThemeParseResult ParseAiThemeResponse(string rawText, ThemePalette fallbackBasePalette)
    {
        var fallback = (fallbackBasePalette ?? GetDefaultPalette()).Sanitized(GetDefaultPalette());
        var total = ThemePalette.TokenDescriptors.Count;

        if (string.IsNullOrWhiteSpace(rawText))
        {
            return new ThemeParseResult(
                Success: false,
                SuggestedName: null,
                Palette: fallback.Clone(),
                MatchedTokenCount: 0,
                TotalTokenCount: total,
                FallbackTokenNames: ThemePalette.TokenDescriptors.Select(d => d.Key).ToList(),
                Warnings: Array.Empty<string>(),
                ErrorMessage: "Paste the AI's color list output first.");
        }

        string? suggestedName = null;
        var matched = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Pass 1: XAML <Color x:Key="..."> or <SolidColorBrush x:Key="..." Color="..."/>
        foreach (Match match in XamlColorRegex.Matches(rawText))
        {
            var rawKey = match.Groups[1].Value;
            var rawHex = match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;
            var descriptor = ThemePalette.FindDescriptor(rawKey);
            if (descriptor is not null && ThemeColorMath.TryNormalizeHex(rawHex, out var norm))
            {
                matched[descriptor.Key] = norm;
            }
        }

        // Pass 2: Line-by-line (Key=#RRGGBB, Key: #RRGGBB, JSON "Key": "#RRGGBB")
        var lines = rawText.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("```", StringComparison.Ordinal) ||
                line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            // Strip trailing inline comments like " // description" safely (after hex code).
            var commentIndex = line.IndexOf("//", StringComparison.Ordinal);
            if (commentIndex >= 0)
            {
                line = line[..commentIndex].Trim();
            }

            var nameMatch = ThemeNameRegex.Match(line);
            if (nameMatch.Success && suggestedName is null)
            {
                var candidate = nameMatch.Groups[1].Value.Trim();
                if (!string.IsNullOrWhiteSpace(candidate) && candidate.Length <= 60)
                {
                    suggestedName = candidate;
                }
                continue;
            }

            var pairMatch = KeyHexPairRegex.Match(line);
            if (pairMatch.Success)
            {
                var descriptor = ThemePalette.FindDescriptor(pairMatch.Groups[1].Value);
                if (descriptor is not null && ThemeColorMath.TryNormalizeHex(pairMatch.Groups[2].Value, out var norm))
                {
                    matched[descriptor.Key] = norm;
                }
                continue;
            }

            // Fallback: inline matches inside a line (e.g. minified JSON or markdown bold **Key**: `#RRGGBB`).
            var cleanedLine = line.Replace("`", string.Empty).Replace("**", string.Empty);
            foreach (Match inline in InlineHexTokenRegex.Matches(cleanedLine))
            {
                var descriptor = ThemePalette.FindDescriptor(inline.Groups[1].Value);
                if (descriptor is not null && ThemeColorMath.TryNormalizeHex(inline.Groups[2].Value, out var norm))
                {
                    matched[descriptor.Key] = norm;
                }
            }
        }

        if (matched.Count == 0)
        {
            return new ThemeParseResult(
                Success: false,
                SuggestedName: suggestedName,
                Palette: fallback.Clone(),
                MatchedTokenCount: 0,
                TotalTokenCount: total,
                FallbackTokenNames: ThemePalette.TokenDescriptors.Select(d => d.Key).ToList(),
                Warnings: Array.Empty<string>(),
                ErrorMessage: "No recognized color tokens were found. Make sure the text includes lines like AppBg=#1A1D24 and Accent=#2563EB.");
        }

        var resultPalette = ThemePalette.FromDictionary(matched, fallback);
        var fallbackNames = ThemePalette.TokenDescriptors
            .Where(d => !matched.ContainsKey(d.Key))
            .Select(d => d.Key)
            .ToList();

        var warnings = new List<string>();
        if (fallbackNames.Count > 0)
        {
            warnings.Add($"{fallbackNames.Count} missing token(s) were filled from the selected fallback base theme.");
        }

        var appTextRatio = ThemeColorMath.ContrastRatio(resultPalette.PrimaryText, resultPalette.AppBg);
        if (appTextRatio < 4.5)
        {
            warnings.Add($"PrimaryText on AppBg contrast is {appTextRatio:0.0}:1 (below WCAG AA 4.5:1).");
        }

        var cardTextRatio = ThemeColorMath.ContrastRatio(resultPalette.PrimaryText, resultPalette.CardBg);
        if (cardTextRatio < 4.5)
        {
            warnings.Add($"PrimaryText on CardBg contrast is {cardTextRatio:0.0}:1 (below WCAG AA 4.5:1).");
        }

        var accentTextRatio = ThemeColorMath.ContrastRatio(resultPalette.OnAccentText, resultPalette.Accent);
        if (accentTextRatio < 4.5)
        {
            warnings.Add($"OnAccentText on Accent contrast is {accentTextRatio:0.0}:1 (below WCAG AA 4.5:1).");
        }

        return new ThemeParseResult(
            Success: true,
            SuggestedName: suggestedName,
            Palette: resultPalette,
            MatchedTokenCount: matched.Count,
            TotalTokenCount: total,
            FallbackTokenNames: fallbackNames,
            Warnings: warnings,
            ErrorMessage: null);
    }

    private static IReadOnlyList<ThemeDefinition> CreateBuiltInThemes()
    {
        var epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        var light = new ThemeDefinition
        {
            Id = LightThemeId,
            Name = "Light Mode",
            IsBuiltIn = true,
            CreatedUtc = epoch,
            UpdatedUtc = epoch,
            Palette = new ThemePalette
            {
                // Surfaces (clean white / soft cool gray)
                AppBg = "#F1F5F9",
                CardBg = "#FFFFFF",
                InputBg = "#F8FAFC",
                SubtleBg = "#E9EEF5",
                ElevatedBg = "#F1F5F9",
                HoverBg = "#E2E8F0",
                SelectedBg = "#DBEAFE",

                // Borders & Dividers
                CardBorder = "#CBD5E1",
                Divider = "#E2E8F0",
                InputBorder = "#B6C2D1",
                InputBorderHover = "#94A3B8",
                StrongBorder = "#94A3B8",

                // Typography
                PrimaryText = "#0F172A",
                SecondaryText = "#475569",
                MutedText = "#64748B",
                OnAccentText = "#FFFFFF",
                LinkText = "#1D4ED8",

                // Controls & Accent
                Accent = "#2563EB",
                AccentHover = "#1D4ED8",
                AccentPressed = "#1E40AF",
                AccentSubtleBg = "#DBEAFE",
                SecondaryButtonBg = "#E2E8F0",
                SecondaryButtonHoverBg = "#CBD5E1",
                SecondaryButtonPressedBg = "#B6C2D1",
                KeycapBg = "#E9EEF5",

                // Status & Semantic Feedback
                Running = "#16A34A",
                RunningBg = "#DCFCE7",
                RunningText = "#166534",
                Waiting = "#D97706",
                WaitingBg = "#FEF3C7",
                WaitingText = "#92400E",
                Danger = "#DC2626",
                DangerHover = "#B91C1C",
                DangerPressed = "#991B1B",
                DangerBg = "#FEE2E2",
                DangerText = "#991B1B",
                Stopped = "#64748B",
                StoppedBg = "#E2E8F0",
                Info = "#0284C7",
                InfoBg = "#E0F2FE",
                InfoText = "#075985",

                // Preset Category Badges
                KindKeyBg = "#1D4ED8",
                KindKeyboardBg = "#0F766E",
                KindMouseBg = "#B45309",
                KindMacroBg = "#6D28D9"
            }
        };

        var night = new ThemeDefinition
        {
            Id = NightThemeId,
            Name = "Night Mode",
            IsBuiltIn = true,
            CreatedUtc = epoch,
            UpdatedUtc = epoch,
            Palette = new ThemePalette
            {
                // Surfaces (soft grey-ish slate)
                AppBg = "#1A1D24",
                CardBg = "#222630",
                InputBg = "#161920",
                SubtleBg = "#1D212A",
                ElevatedBg = "#2A2F3C",
                HoverBg = "#333949",
                SelectedBg = "#1E3A5F",

                // Borders & Dividers
                CardBorder = "#333A4A",
                Divider = "#2D3342",
                InputBorder = "#3E4659",
                InputBorderHover = "#53607A",
                StrongBorder = "#4A556E",

                // Typography
                PrimaryText = "#F1F5F9",
                SecondaryText = "#A1AEBE",
                MutedText = "#8290A3",
                OnAccentText = "#FFFFFF",
                LinkText = "#93C5FD",

                // Controls & Accent
                Accent = "#2563EB",
                AccentHover = "#1D4ED8",
                AccentPressed = "#1E40AF",
                AccentSubtleBg = "#1B2E4B",
                SecondaryButtonBg = "#2D3342",
                SecondaryButtonHoverBg = "#384054",
                SecondaryButtonPressedBg = "#232835",
                KeycapBg = "#272C38",

                // Status & Semantic Feedback
                Running = "#22C55E",
                RunningBg = "#143D28",
                RunningText = "#A7F3D0",
                Waiting = "#F59E0B",
                WaitingBg = "#3D2C10",
                WaitingText = "#FDE68A",
                Danger = "#DC2626",
                DangerHover = "#B91C1C",
                DangerPressed = "#991B1B",
                DangerBg = "#3B1A20",
                DangerText = "#FCA5A5",
                Stopped = "#64748B",
                StoppedBg = "#2C3341",
                Info = "#38BDF8",
                InfoBg = "#122B42",
                InfoText = "#BAE6FD",

                // Preset Category Badges
                KindKeyBg = "#1E3A8A",
                KindKeyboardBg = "#0F766E",
                KindMouseBg = "#B45309",
                KindMacroBg = "#6D28D9"
            }
        };

        var dark = new ThemeDefinition
        {
            Id = DarkThemeId,
            Name = "Dark Mode",
            IsBuiltIn = true,
            CreatedUtc = epoch,
            UpdatedUtc = epoch,
            Palette = new ThemePalette
            {
                // Surfaces (true black / OLED)
                AppBg = "#07080B",
                CardBg = "#0F1117",
                InputBg = "#050608",
                SubtleBg = "#0B0D12",
                ElevatedBg = "#161A22",
                HoverBg = "#1F2530",
                SelectedBg = "#172D4D",

                // Borders & Dividers
                CardBorder = "#232936",
                Divider = "#1C212C",
                InputBorder = "#2D3545",
                InputBorderHover = "#434F66",
                StrongBorder = "#3A4459",

                // Typography
                PrimaryText = "#F8FAFC",
                SecondaryText = "#94A3B8",
                MutedText = "#7B8BA1",
                OnAccentText = "#FFFFFF",
                LinkText = "#93C5FD",

                // Controls & Accent
                Accent = "#2563EB",
                AccentHover = "#1D4ED8",
                AccentPressed = "#1E40AF",
                AccentSubtleBg = "#13223D",
                SecondaryButtonBg = "#1B202B",
                SecondaryButtonHoverBg = "#252C3B",
                SecondaryButtonPressedBg = "#13161E",
                KeycapBg = "#141820",

                // Status & Semantic Feedback
                Running = "#22C55E",
                RunningBg = "#0D2B1B",
                RunningText = "#86EFAC",
                Waiting = "#F59E0B",
                WaitingBg = "#2C1E08",
                WaitingText = "#FDE68A",
                Danger = "#DC2626",
                DangerHover = "#B91C1C",
                DangerPressed = "#991B1B",
                DangerBg = "#2D1116",
                DangerText = "#FCA5A5",
                Stopped = "#64748B",
                StoppedBg = "#1C212C",
                Info = "#38BDF8",
                InfoBg = "#0C2133",
                InfoText = "#BAE6FD",

                // Preset Category Badges
                KindKeyBg = "#1E3A8A",
                KindKeyboardBg = "#0F766E",
                KindMouseBg = "#B45309",
                KindMacroBg = "#6D28D9"
            }
        };

        return new[] { light, night, dark };
    }
}
