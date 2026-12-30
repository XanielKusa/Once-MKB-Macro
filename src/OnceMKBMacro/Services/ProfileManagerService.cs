using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Manages platforms (native apps, browsers, cloud gaming clients), reusable game profiles,
/// and platform-to-profile associations with explicit ambiguity handling.
/// </summary>
public sealed class ProfileManagerService : IProfileManagerService
{
    private readonly List<PlatformDefinition> _platforms = new();
    private readonly List<GameProfile> _profiles = new();
    private readonly List<ProfilePlatformAssociation> _associations = new();

    public IReadOnlyList<PlatformDefinition> Platforms => _platforms;
    public IReadOnlyList<GameProfile> Profiles => _profiles;
    public IReadOnlyList<ProfilePlatformAssociation> Associations => _associations;

    public void LoadFromSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _platforms.Clear();
        _platforms.AddRange(settings.Platforms ?? new List<PlatformDefinition>());

        _profiles.Clear();
        _profiles.AddRange(settings.Profiles ?? new List<GameProfile>());

        _associations.Clear();
        _associations.AddRange(settings.PlatformAssociations ?? new List<ProfilePlatformAssociation>());
    }

    public void WriteToSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        settings.Platforms = _platforms.ToList();

        // Never persist session-only imported profiles or their associations.
        var persistentProfiles = _profiles.Where(p => !p.IsSessionOnly).ToList();
        var persistentProfileIds = persistentProfiles.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);

        settings.Profiles = persistentProfiles;
        settings.PlatformAssociations = _associations
            .Where(a => persistentProfileIds.Contains(a.ProfileId))
            .ToList();
    }

    public PlatformDefinition GetOrRegisterPlatform(DetectedAppInfo app, string? cachedIconFileName = null)
    {
        ArgumentNullException.ThrowIfNull(app);

        var existing = FindPlatform(app);
        if (existing is not null)
        {
            if (string.IsNullOrWhiteSpace(existing.ExecutablePath) && !string.IsNullOrWhiteSpace(app.ExecutablePath))
            {
                existing.ExecutablePath = app.ExecutablePath;
            }

            if (!string.IsNullOrWhiteSpace(cachedIconFileName))
            {
                existing.CachedIconFileName = cachedIconFileName;
            }

            if (!string.IsNullOrWhiteSpace(app.DisplayName))
            {
                existing.DisplayName = app.DisplayName;
            }

            existing.IsMultiGamePlatform = existing.IsMultiGamePlatform || app.IsMultiGamePlatform;
            return existing;
        }

        var created = new PlatformDefinition
        {
            Id = Guid.NewGuid().ToString("N"),
            ProcessName = app.ProcessName,
            ExecutableName = app.ExecutableName,
            ExecutablePath = app.ExecutablePath,
            DisplayName = string.IsNullOrWhiteSpace(app.DisplayName) ? app.ProcessName : app.DisplayName,
            IsMultiGamePlatform = app.IsMultiGamePlatform,
            CachedIconFileName = cachedIconFileName
        };

        _platforms.Add(created);
        return created;
    }

    public ProfileMatchResult ResolveMatchesForApp(DetectedAppInfo? app)
    {
        if (app is null)
        {
            return new ProfileMatchResult(
                ProfileMatchStatus.NoProfilesForApp,
                null,
                Array.Empty<ProfilePlatformAssociation>(),
                null,
                "Focus an application or select one from the list to view or create profiles.");
        }

        var platform = FindPlatform(app);
        if (platform is null)
        {
            var hint = app.IsMultiGamePlatform
                ? $"Detected {app.DisplayName} (multi-game platform). Create a game profile or link an existing preset."
                : $"No saved profiles for {app.DisplayName} yet. Create one to store app-specific settings.";

            return new ProfileMatchResult(
                ProfileMatchStatus.NoProfilesForApp,
                null,
                Array.Empty<ProfilePlatformAssociation>(),
                null,
                hint);
        }

        var validProfileIds = _profiles.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var platformAssociations = _associations
            .Where(a => a.PlatformId == platform.Id && validProfileIds.Contains(a.ProfileId))
            .OrderByDescending(a => a.LastUsedUtc)
            .ToList();

        if (platformAssociations.Count == 0)
        {
            var hint = platform.IsMultiGamePlatform
                ? $"Detected {platform.DisplayName} (multi-game platform). Create a game profile or link an existing preset."
                : $"No saved profiles for {platform.DisplayName} yet. Create one to store app-specific settings.";

            return new ProfileMatchResult(
                ProfileMatchStatus.NoProfilesForApp,
                platform,
                Array.Empty<ProfilePlatformAssociation>(),
                null,
                hint);
        }

        // Check optional window-title matching rules first.
        var titleMatches = platformAssociations
            .Where(a => !string.IsNullOrWhiteSpace(a.WindowTitleContains) &&
                        !string.IsNullOrWhiteSpace(app.WindowTitle) &&
                        app.WindowTitle.Contains(a.WindowTitleContains, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (titleMatches.Count == 1)
        {
            var matchedProfile = _profiles.FirstOrDefault(p => p.Id == titleMatches[0].ProfileId);
            return new ProfileMatchResult(
                ProfileMatchStatus.TitleRuleMatch,
                platform,
                platformAssociations,
                titleMatches[0].ProfileId,
                $"Matched '{matchedProfile?.Name ?? "Profile"}' via window title rule \"{titleMatches[0].WindowTitleContains}\".");
        }

        if (titleMatches.Count > 1)
        {
            return new ProfileMatchResult(
                ProfileMatchStatus.AmbiguousMultipleProfiles,
                platform,
                platformAssociations,
                null,
                $"Multiple profiles matched '{platform.DisplayName}' — select the active game profile manually.");
        }

        // Multi-game platforms (browsers / cloud gaming) must NEVER assume a single executable uniquely identifies the game.
        if (platform.IsMultiGamePlatform || app.IsMultiGamePlatform)
        {
            var status = platformAssociations.Count == 1
                ? ProfileMatchStatus.MultiGameRequiresSelection
                : ProfileMatchStatus.AmbiguousMultipleProfiles;

            return new ProfileMatchResult(
                status,
                platform,
                platformAssociations,
                null,
                $"{platform.DisplayName} can host multiple games. Select the game profile you are currently playing (or add a title rule).");
        }

        if (platformAssociations.Count == 1)
        {
            var uniqueProfile = _profiles.FirstOrDefault(p => p.Id == platformAssociations[0].ProfileId);
            return new ProfileMatchResult(
                ProfileMatchStatus.UniqueMatch,
                platform,
                platformAssociations,
                platformAssociations[0].ProfileId,
                $"Loaded '{uniqueProfile?.Name ?? platform.DisplayName}' for {platform.DisplayName}.");
        }

        return new ProfileMatchResult(
            ProfileMatchStatus.AmbiguousMultipleProfiles,
            platform,
            platformAssociations,
            null,
            $"{platformAssociations.Count} profiles exist for {platform.DisplayName} — choose which one to activate.");
    }

    public GameProfile CreateProfile(
        string name,
        PlatformDefinition? platform,
        ProfileIconInfo icon,
        string? windowTitleContains,
        bool usePlatformOverlay,
        PresetConfiguration? initialConfig = null,
        bool isSessionOnly = false,
        string? notes = null,
        string? sourceAttribution = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Profile name cannot be empty.", nameof(name));
        }

        var now = DateTime.UtcNow;
        var config = (initialConfig ?? PresetConfiguration.CreateDefault()).Clone();
        if (platform is not null && string.IsNullOrWhiteSpace(config.Focus.TargetWindowProcessName))
        {
            config.Focus.TargetWindowProcessName = platform.ProcessName;
        }

        var profile = new GameProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name.Trim(),
            Icon = icon?.Clone() ?? new ProfileIconInfo(),
            Configuration = config,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            SourceAttribution = string.IsNullOrWhiteSpace(sourceAttribution) ? null : sourceAttribution.Trim(),
            CreatedUtc = now,
            UpdatedUtc = now,
            IsSessionOnly = isSessionOnly
        };

        _profiles.Insert(0, profile);

        if (platform is not null)
        {
            LinkProfileToPlatform(profile.Id, platform, windowTitleContains, usePlatformOverlay);
        }

        return profile;
    }

    public ProfilePlatformAssociation LinkProfileToPlatform(
        string profileId,
        PlatformDefinition platform,
        string? windowTitleContains,
        bool usePlatformOverlay)
    {
        ArgumentNullException.ThrowIfNull(platform);

        if (_profiles.All(p => p.Id != profileId))
        {
            throw new InvalidOperationException($"Profile '{profileId}' does not exist.");
        }

        if (_platforms.All(p => p.Id != platform.Id))
        {
            _platforms.Add(platform);
        }

        var normalizedRule = string.IsNullOrWhiteSpace(windowTitleContains)
            ? null
            : windowTitleContains.Trim();

        var existing = _associations.FirstOrDefault(a =>
            a.ProfileId == profileId &&
            a.PlatformId == platform.Id &&
            string.Equals(a.WindowTitleContains ?? string.Empty, normalizedRule ?? string.Empty, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            existing.UsePlatformOverlay = usePlatformOverlay;
            existing.LastUsedUtc = DateTime.UtcNow;
            return existing;
        }

        var association = new ProfilePlatformAssociation
        {
            Id = Guid.NewGuid().ToString("N"),
            ProfileId = profileId,
            PlatformId = platform.Id,
            WindowTitleContains = normalizedRule,
            UsePlatformOverlay = usePlatformOverlay,
            CreatedUtc = DateTime.UtcNow,
            LastUsedUtc = DateTime.UtcNow
        };

        _associations.Add(association);
        return association;
    }

    public GameProfile ForkProfileForPlatform(
        string existingProfileId,
        PlatformDefinition platform,
        string? newName = null)
    {
        ArgumentNullException.ThrowIfNull(platform);

        var source = _profiles.FirstOrDefault(p => p.Id == existingProfileId)
            ?? throw new InvalidOperationException($"Profile '{existingProfileId}' does not exist.");

        var currentAssoc = _associations.FirstOrDefault(a => a.ProfileId == existingProfileId && a.PlatformId == platform.Id);
        var titleRule = currentAssoc?.WindowTitleContains;
        var useOverlay = currentAssoc?.UsePlatformOverlay ?? platform.IsMultiGamePlatform;

        var clonedConfig = source.Configuration.Clone(regenerateIds: true);
        clonedConfig.Focus.TargetWindowProcessName = platform.ProcessName;

        var forkName = !string.IsNullOrWhiteSpace(newName)
            ? newName.Trim()
            : $"{source.Name} ({platform.DisplayName})";

        var forked = new GameProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = forkName,
            Icon = source.Icon.Clone(),
            Configuration = clonedConfig,
            Notes = source.Notes,
            SourceAttribution = source.SourceAttribution,
            CreatedUtc = DateTime.UtcNow,
            UpdatedUtc = DateTime.UtcNow,
            IsSessionOnly = source.IsSessionOnly
        };

        _profiles.Insert(0, forked);

        if (currentAssoc is not null)
        {
            currentAssoc.ProfileId = forked.Id;
            currentAssoc.LastUsedUtc = DateTime.UtcNow;
        }
        else
        {
            LinkProfileToPlatform(forked.Id, platform, titleRule, useOverlay);
        }

        return forked;
    }

    public void SaveSessionProfilePermanently(string profileId)
    {
        var profile = _profiles.FirstOrDefault(p => p.Id == profileId);
        if (profile is not null)
        {
            profile.IsSessionOnly = false;
            profile.UpdatedUtc = DateTime.UtcNow;
        }
    }

    public void UpdateProfileMetadata(string profileId, string newName, ProfileIconInfo newIcon, string? notes = null)
    {
        var profile = _profiles.FirstOrDefault(p => p.Id == profileId);
        if (profile is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(newName))
        {
            profile.Name = newName.Trim();
        }

        if (newIcon is not null)
        {
            profile.Icon = newIcon.Clone();
        }

        profile.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        profile.UpdatedUtc = DateTime.UtcNow;
    }

    public void UpdateAssociation(string associationId, string? windowTitleContains, bool usePlatformOverlay)
    {
        var assoc = _associations.FirstOrDefault(a => a.Id == associationId);
        if (assoc is null)
        {
            return;
        }

        assoc.WindowTitleContains = string.IsNullOrWhiteSpace(windowTitleContains)
            ? null
            : windowTitleContains.Trim();
        assoc.UsePlatformOverlay = usePlatformOverlay;
        assoc.LastUsedUtc = DateTime.UtcNow;
    }

    public void UnlinkAssociation(string associationId)
    {
        _associations.RemoveAll(a => a.Id == associationId);
    }

    public void DeleteProfile(string profileId)
    {
        _profiles.RemoveAll(p => p.Id == profileId);
        _associations.RemoveAll(a => a.ProfileId == profileId);
    }

    public int GetLinkedPlatformCount(string profileId)
        => _associations
            .Where(a => a.ProfileId == profileId)
            .Select(a => a.PlatformId)
            .Distinct(StringComparer.Ordinal)
            .Count();

    public IReadOnlyList<PlatformDefinition> GetLinkedPlatforms(string profileId)
    {
        var platformIds = _associations
            .Where(a => a.ProfileId == profileId)
            .Select(a => a.PlatformId)
            .ToHashSet(StringComparer.Ordinal);

        return _platforms.Where(p => platformIds.Contains(p.Id)).ToList();
    }

    private PlatformDefinition? FindPlatform(DetectedAppInfo app)
    {
        return _platforms.FirstOrDefault(p =>
                   !string.IsNullOrWhiteSpace(app.ExecutableName) &&
                   string.Equals(p.ExecutableName, app.ExecutableName, StringComparison.OrdinalIgnoreCase))
               ?? _platforms.FirstOrDefault(p =>
                   string.Equals(p.ProcessName, app.ProcessName, StringComparison.OrdinalIgnoreCase))
               ?? _platforms.FirstOrDefault(p =>
                   ApplicationMetadataResolver.AreSamePlatformFamily(p.ProcessName, app.ProcessName));
    }
}
