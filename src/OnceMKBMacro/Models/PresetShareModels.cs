namespace OnceMKBMacro.Models;

/// <summary>
/// Portable, self-contained JSON payload embedded inside share codes.
/// Contains zero local file paths, window handles, or machine-specific settings.
/// </summary>
public sealed class SharedPresetPayload
{
    public int PayloadVersion { get; set; } = 1;
    public string App { get; set; } = "OnceMKBMacro";
    public string ProfileName { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string? SuggestedPlatformName { get; set; }
    public string? SuggestedTitleRule { get; set; }

    public KeyboardPresetConfig Keyboard { get; set; } = KeyboardPresetConfig.CreateDefault();
    public MousePresetConfig Mouse { get; set; } = MousePresetConfig.CreateDefault();
    public List<MacroDefinition> Macros { get; set; } = new();
    public List<FavouriteItem> Favourites { get; set; } = new();

    public MacroPlaybackMode LastMacroPlaybackMode { get; set; } = MacroPlaybackMode.Once;
    public int LastMacroRepeatCount { get; set; } = 3;
    public double LastMacroPlaybackSpeed { get; set; } = 1.0;
    public bool RecordMouseInMacros { get; set; } = true;
    public bool ReplayMouseAtRecordedPosition { get; set; }
    public MouseRecordMode MouseRecordMode { get; set; } = MouseRecordMode.ActionsOnly;
    public MacroCoordinateMode MacroCoordinateMode { get; set; } = MacroCoordinateMode.ScreenAbsolute;

    public string? EmbeddedIconPngBase64 { get; set; }
}

public sealed record PresetShareEncodeResult(
    bool Succeeded,
    string FullCode,
    string ShortPreview,
    int PayloadBytes,
    bool IconIncluded,
    bool IconOmittedDueToSize,
    string? ErrorMessage);

public sealed record PresetShareDecodeResult(
    bool Succeeded,
    SharedPresetPayload? Payload,
    GameProfile? ReconstructedProfile,
    byte[]? EmbeddedIconPngBytes,
    string? SuggestedPlatformName,
    string? SuggestedTitleRule,
    string? ErrorMessage,
    int? UnsupportedVersion = null);
