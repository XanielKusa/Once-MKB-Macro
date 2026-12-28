namespace OnceMKBMacro.Models;

/// <summary>
/// A single recorded press/click step inside a macro sequence with exact hold duration
/// and the gap or overlap relative to the preceding step.
/// </summary>
public sealed record PresetInputStep(
    int StepNumber,
    string InputLabel,
    bool IsMouse,
    string? PositionText,
    long HoldDurationMs,
    string HoldDurationLabel,
    long? GapBeforeMs,
    string? GapLabel)
{
    public bool HasGap => !string.IsNullOrWhiteSpace(GapLabel);
    public bool HasPosition => !string.IsNullOrWhiteSpace(PositionText);
}

/// <summary>
/// High-contrast inspection summary for a selected Keyboard, Key, Mouse, or Macro preset.
/// </summary>
public sealed record SelectedPresetDetails(
    string PresetName,
    string KindBadge,
    FavouriteKind Kind,
    string PrimaryButtonLabel,
    bool IsMousePrimary,
    string ModeBadge,
    string HoldSummary,
    string GapSummary,
    string? ExtraInfo,
    IReadOnlyList<PresetInputStep> Steps)
{
    public bool HasExtraInfo => !string.IsNullOrWhiteSpace(ExtraInfo);
    public bool HasSteps => Steps.Count > 0;
}
