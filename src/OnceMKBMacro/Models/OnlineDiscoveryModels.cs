namespace OnceMKBMacro.Models;

public sealed record GameIconOption(
    string ProviderName,
    string ImageUrl,
    string Label,
    string? SourcePageUrl);

public sealed record OnlineGameSearchResult(
    string Name,
    string? Description,
    string PrimaryProvider,
    string? PrimaryIconUrl,
    string? SourceUrl,
    IReadOnlyList<GameIconOption> IconOptions)
{
    public string DisplaySubtitle => string.IsNullOrWhiteSpace(Description)
        ? $"Source: {PrimaryProvider}"
        : $"{Description} • {PrimaryProvider}";
}

public sealed record OnlineGameSearchResponse(
    bool Succeeded,
    IReadOnlyList<OnlineGameSearchResult> Results,
    string? WarningOrError);

public enum SuggestionVerificationStatus
{
    ExtractedFromCommunitySource,
    ReferenceOnly,
    UnverifiedStartingPoint
}

public sealed record OnlinePresetSuggestion(
    string Title,
    string Description,
    string SourceName,
    string? SourceUrl,
    SuggestionVerificationStatus VerificationStatus,
    string VerificationBadge,
    string Disclaimer,
    KeyboardPresetConfig? SuggestedKeyboard,
    MousePresetConfig? SuggestedMouse,
    string? ExtractedSnippet)
{
    public bool HasApplicablePreset => SuggestedKeyboard is not null || SuggestedMouse is not null;
    public bool HasSourceUrl => !string.IsNullOrWhiteSpace(SourceUrl);
    public bool HasSnippet => !string.IsNullOrWhiteSpace(ExtractedSnippet);
}

public sealed record OnlineSuggestionsResponse(
    bool Succeeded,
    IReadOnlyList<OnlinePresetSuggestion> Suggestions,
    string DisclaimerBanner,
    string? ErrorMessage);
