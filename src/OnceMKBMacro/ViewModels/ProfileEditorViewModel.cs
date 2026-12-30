using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Threading;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.ViewModels;

public sealed class IconChoiceItem : INotifyPropertyChanged
{
    private string? _cachedFileName;
    private ImageSource? _previewImage;

    public string Label { get; init; } = string.Empty;
    public string Provider { get; init; } = string.Empty;
    public string? ImageUrl { get; init; }
    public ProfileIconSourceKind SourceKind { get; init; }

    public string? CachedFileName
    {
        get => _cachedFileName;
        set
        {
            if (_cachedFileName != value)
            {
                _cachedFileName = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CachedFileName)));
            }
        }
    }

    public ImageSource? PreviewImage
    {
        get => _previewImage;
        set
        {
            if (!ReferenceEquals(_previewImage, value))
            {
                _previewImage = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PreviewImage)));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class ExistingProfileLinkOption
{
    public GameProfile Profile { get; init; } = new();
    public string DisplayName { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public ImageSource? Icon { get; init; }
}

/// <summary>
/// ViewModel for creating a new game/app profile (with browser-style online search suggestions,
/// multi-icon selection, local custom icon import, and top-left platform overlay preview),
/// editing an existing profile, or linking an existing reusable preset to the current platform.
/// </summary>
public sealed class ProfileEditorViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly IOnlineGameSearchService _onlineSearchService;
    private readonly IIconService _iconService;
    private readonly string? _effectivePlatformIconFileName;
    private readonly DispatcherTimer _searchDebounceTimer;
    private CancellationTokenSource? _searchCts;
    private CancellationTokenSource? _thumbnailCts;

    private string _profileName = string.Empty;
    private string _windowTitleContains = string.Empty;
    private string _notes = string.Empty;
    private bool _usePlatformOverlay;
    private bool _copyFromGeneral;
    private bool _isLinkExistingMode;
    private bool _isSearching;
    private bool _showSuggestionsPopup;
    private string? _searchStatusMessage;
    private string? _validationMessage;
    private OnlineGameSearchResult? _selectedSearchResult;
    private IconChoiceItem? _selectedIconChoice;
    private ExistingProfileLinkOption? _selectedExistingProfile;
    private ImageSource? _compositePreviewIcon;
    private bool _suppressNextSearch;
    private bool _isBusySaving;
    private bool _disposed;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsEditMode { get; }
    public string WindowTitle => IsEditMode ? "Edit Profile" : "Create or Link Game Profile";
    public string SaveButtonText => IsLinkExistingMode ? "Link Preset to Platform" : (IsEditMode ? "Save Changes" : "Create Profile");

    public DetectedAppInfo? TargetApp { get; }
    public PlatformDefinition? TargetPlatform { get; }
    public GameProfile? EditingProfile { get; }
    public ProfilePlatformAssociation? EditingAssociation { get; }

    public string PlatformDisplayName => TargetPlatform?.DisplayName ?? TargetApp?.DisplayName ?? "Standalone Profile";
    public string PlatformSubtitle => TargetApp is not null
        ? $"{TargetApp.ExecutableName}{(TargetApp.IsMultiGamePlatform ? " • Multi-game platform" : string.Empty)}"
        : (TargetPlatform is not null ? TargetPlatform.ExecutableName : "Not bound to a specific executable");
    public ImageSource? PlatformIconPreview { get; }

    public ObservableCollection<OnlineGameSearchResult> SearchSuggestions { get; } = new();
    public ObservableCollection<IconChoiceItem> AvailableIcons { get; } = new();
    public ObservableCollection<ExistingProfileLinkOption> LinkableProfiles { get; } = new();

    public RelayCommand SearchNowCommand { get; }
    public RelayCommand UsePlatformIconCommand { get; }

    public int GeneralPresetsCount { get; }
    public bool HasGeneralPresets => !IsEditMode && GeneralPresetsCount > 0;
    public string CopyFromGeneralLabel => GeneralPresetsCount == 1
        ? "Start with a copy of my 1 saved preset & macro from General"
        : $"Start with a copy of my {GeneralPresetsCount} saved presets & macros from General";

    public bool CopyFromGeneral
    {
        get => _copyFromGeneral;
        set => SetField(ref _copyFromGeneral, value);
    }

    public ProfileEditorViewModel(
        Dispatcher dispatcher,
        IOnlineGameSearchService onlineSearchService,
        IIconService iconService,
        DetectedAppInfo? targetApp,
        PlatformDefinition? targetPlatform,
        string? detectedPlatformIconFileName,
        IReadOnlyList<GameProfile> existingProfiles,
        IProfileManagerService profileManager,
        GameProfile? editingProfile = null,
        ProfilePlatformAssociation? editingAssociation = null,
        int generalPresetsCount = 0)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _onlineSearchService = onlineSearchService ?? throw new ArgumentNullException(nameof(onlineSearchService));
        _iconService = iconService ?? throw new ArgumentNullException(nameof(iconService));
        GeneralPresetsCount = Math.Max(0, generalPresetsCount);

        TargetApp = targetApp;
        TargetPlatform = targetPlatform;
        EditingProfile = editingProfile;
        EditingAssociation = editingAssociation;
        IsEditMode = editingProfile is not null;

        var effectivePlatformIcon = targetPlatform?.CachedIconFileName ?? detectedPlatformIconFileName;
        _effectivePlatformIconFileName = effectivePlatformIcon;
        PlatformIconPreview = _iconService.LoadDisplayIcon(effectivePlatformIcon, null, false);

        _searchDebounceTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(350)
        };
        _searchDebounceTimer.Tick += OnSearchDebounceTick;

        SearchNowCommand = new RelayCommand(() => _ = ExecuteSearchAsync());
        UsePlatformIconCommand = new RelayCommand(SelectPlatformDefaultIcon);

        if (editingProfile is not null)
        {
            _suppressNextSearch = true;
            _profileName = editingProfile.Name;
            _notes = editingProfile.Notes ?? string.Empty;
            _windowTitleContains = editingAssociation?.WindowTitleContains ?? string.Empty;
            _usePlatformOverlay = editingAssociation?.UsePlatformOverlay
                ?? (targetPlatform?.IsMultiGamePlatform ?? targetApp?.IsMultiGamePlatform ?? false);

            var currentIconItem = new IconChoiceItem
            {
                Label = editingProfile.Icon.SourceKind == ProfileIconSourceKind.None
                    ? "Platform Default"
                    : "Current Icon",
                Provider = editingProfile.Icon.SourceKind.ToString(),
                CachedFileName = editingProfile.Icon.CachedIconFileName,
                ImageUrl = editingProfile.Icon.OriginalSourceUrl,
                SourceKind = editingProfile.Icon.SourceKind,
                PreviewImage = _iconService.LoadDisplayIcon(editingProfile.Icon.CachedIconFileName, effectivePlatformIcon, false)
            };
            AvailableIcons.Add(currentIconItem);
            _selectedIconChoice = currentIconItem;
        }
        else
        {
            var isMultiGame = targetPlatform?.IsMultiGamePlatform ?? targetApp?.IsMultiGamePlatform ?? false;
            _usePlatformOverlay = isMultiGame;

            if (!isMultiGame && targetApp is not null)
            {
                _suppressNextSearch = true;
                _profileName = targetApp.DisplayName;
            }

            var platformChoice = new IconChoiceItem
            {
                Label = "Platform Default",
                Provider = PlatformDisplayName,
                CachedFileName = null,
                SourceKind = ProfileIconSourceKind.None,
                PreviewImage = PlatformIconPreview
            };
            AvailableIcons.Add(platformChoice);
            _selectedIconChoice = platformChoice;

            var linkedToThisPlatform = targetPlatform is null
                ? new HashSet<string>(StringComparer.Ordinal)
                : profileManager.Associations
                    .Where(a => a.PlatformId == targetPlatform.Id)
                    .Select(a => a.ProfileId)
                    .ToHashSet(StringComparer.Ordinal);

            foreach (var p in existingProfiles.Where(p => !linkedToThisPlatform.Contains(p.Id)))
            {
                LinkableProfiles.Add(new ExistingProfileLinkOption
                {
                    Profile = p,
                    DisplayName = p.Name,
                    Subtitle = $"{p.Configuration.Keyboard.TargetKey?.DisplayName ?? "?"} • {p.Configuration.Favourites.Count} favs • {p.Configuration.Macro.Macros.Count} macros",
                    Icon = _iconService.LoadDisplayIcon(p.Icon.CachedIconFileName, effectivePlatformIcon, false)
                });
            }

            _selectedExistingProfile = LinkableProfiles.FirstOrDefault();
        }

        RefreshCompositePreview();
    }

    public bool HasLinkableProfiles => !IsEditMode && LinkableProfiles.Count > 0;
    public bool IsCreateNewMode
    {
        get => !IsLinkExistingMode;
        set
        {
            if (value)
            {
                IsLinkExistingMode = false;
            }
        }
    }

    public void SetNoticeMessage(string message)
    {
        ValidationMessage = message;
    }

    public bool IsLinkExistingMode
    {
        get => _isLinkExistingMode;
        set
        {
            if (SetField(ref _isLinkExistingMode, value))
            {
                OnPropertyChanged(nameof(IsCreateNewMode));
                OnPropertyChanged(nameof(SaveButtonText));
                ValidationMessage = null;
            }
        }
    }

    public string ProfileName
    {
        get => _profileName;
        set
        {
            if (SetField(ref _profileName, value))
            {
                ValidationMessage = null;
                if (_suppressNextSearch)
                {
                    _suppressNextSearch = false;
                    return;
                }

                ScheduleOnlineSearch();
            }
        }
    }

    public string WindowTitleContains
    {
        get => _windowTitleContains;
        set => SetField(ref _windowTitleContains, value);
    }

    public string Notes
    {
        get => _notes;
        set => SetField(ref _notes, value);
    }

    public bool UsePlatformOverlay
    {
        get => _usePlatformOverlay;
        set
        {
            if (SetField(ref _usePlatformOverlay, value))
            {
                RefreshCompositePreview();
            }
        }
    }

    public bool CanUsePlatformOverlay => TargetPlatform is not null || TargetApp is not null;

    public bool IsSearching
    {
        get => _isSearching;
        private set => SetField(ref _isSearching, value);
    }

    public bool ShowSuggestionsPopup
    {
        get => _showSuggestionsPopup;
        set => SetField(ref _showSuggestionsPopup, value);
    }

    public string? SearchStatusMessage
    {
        get => _searchStatusMessage;
        private set
        {
            if (SetField(ref _searchStatusMessage, value))
            {
                OnPropertyChanged(nameof(HasSearchStatusMessage));
            }
        }
    }

    public bool HasSearchStatusMessage => !string.IsNullOrWhiteSpace(_searchStatusMessage);

    public string? ValidationMessage
    {
        get => _validationMessage;
        private set
        {
            if (SetField(ref _validationMessage, value))
            {
                OnPropertyChanged(nameof(HasValidationMessage));
            }
        }
    }

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(_validationMessage);

    public bool IsBusySaving
    {
        get => _isBusySaving;
        private set
        {
            if (SetField(ref _isBusySaving, value))
            {
                OnPropertyChanged(nameof(IsNotBusySaving));
            }
        }
    }

    public bool IsNotBusySaving => !IsBusySaving;

    public OnlineGameSearchResult? SelectedSearchResult
    {
        get => _selectedSearchResult;
        set
        {
            if (SetField(ref _selectedSearchResult, value) && value is not null)
            {
                _ = ApplySearchResultAsync(value);
            }
        }
    }

    public IconChoiceItem? SelectedIconChoice
    {
        get => _selectedIconChoice;
        set
        {
            if (SetField(ref _selectedIconChoice, value))
            {
                RefreshCompositePreview();
            }
        }
    }

    public ExistingProfileLinkOption? SelectedExistingProfile
    {
        get => _selectedExistingProfile;
        set => SetField(ref _selectedExistingProfile, value);
    }

    public ImageSource? CompositePreviewIcon
    {
        get => _compositePreviewIcon;
        private set => SetField(ref _compositePreviewIcon, value);
    }

    public void ImportCustomImage(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return;
        }

        var cached = _iconService.ImportCustomIconFile(filePath);
        if (cached is null)
        {
            ValidationMessage = "Could not load that image file. Try a PNG, JPG, ICO, or BMP image.";
            return;
        }

        ValidationMessage = null;
        var item = new IconChoiceItem
        {
            Label = Path.GetFileName(filePath),
            Provider = "Custom File",
            CachedFileName = cached,
            SourceKind = ProfileIconSourceKind.CustomLocal,
            PreviewImage = _iconService.LoadDisplayIcon(cached, null, false)
        };

        AvailableIcons.Insert(0, item);
        SelectedIconChoice = item;
    }

    public async Task<(bool Ok, ProfileIconInfo Icon)> PrepareChosenIconAsync()
    {
        IsBusySaving = true;
        try
        {
            var choice = _selectedIconChoice;
            if (choice is null || choice.SourceKind == ProfileIconSourceKind.None)
            {
                return (true, new ProfileIconInfo { SourceKind = ProfileIconSourceKind.None });
            }

            if (!string.IsNullOrWhiteSpace(choice.CachedFileName))
            {
                return (true, new ProfileIconInfo
                {
                    SourceKind = choice.SourceKind,
                    CachedIconFileName = choice.CachedFileName,
                    OriginalSourceUrl = choice.ImageUrl
                });
            }

            if (!string.IsNullOrWhiteSpace(choice.ImageUrl))
            {
                var downloaded = await _iconService.DownloadAndCacheIconAsync(choice.ImageUrl);
                if (!string.IsNullOrWhiteSpace(downloaded))
                {
                    choice.CachedFileName = downloaded;
                    return (true, new ProfileIconInfo
                    {
                        SourceKind = ProfileIconSourceKind.OnlineCached,
                        CachedIconFileName = downloaded,
                        OriginalSourceUrl = choice.ImageUrl
                    });
                }
            }

            return (true, new ProfileIconInfo { SourceKind = ProfileIconSourceKind.None });
        }
        finally
        {
            IsBusySaving = false;
        }
    }

    public bool ValidateBeforeAccept()
    {
        if (IsLinkExistingMode)
        {
            if (_selectedExistingProfile is null)
            {
                ValidationMessage = "Select an existing preset to link to this platform.";
                return false;
            }

            ValidationMessage = null;
            return true;
        }

        if (string.IsNullOrWhiteSpace(_profileName))
        {
            ValidationMessage = "Enter a game or profile name (you don't have to pick an online result).";
            return false;
        }

        ValidationMessage = null;
        return true;
    }

    private void SelectPlatformDefaultIcon()
    {
        var existing = AvailableIcons.FirstOrDefault(i => i.SourceKind == ProfileIconSourceKind.None);
        if (existing is null)
        {
            existing = new IconChoiceItem
            {
                Label = "Platform Default",
                Provider = PlatformDisplayName,
                SourceKind = ProfileIconSourceKind.None,
                PreviewImage = PlatformIconPreview
            };
            AvailableIcons.Add(existing);
        }

        SelectedIconChoice = existing;
    }

    private void ScheduleOnlineSearch()
    {
        _searchDebounceTimer.Stop();
        var trimmed = _profileName?.Trim() ?? string.Empty;
        if (trimmed.Length < 2)
        {
            ShowSuggestionsPopup = false;
            SearchStatusMessage = null;
            return;
        }

        _searchDebounceTimer.Start();
    }

    private void OnSearchDebounceTick(object? sender, EventArgs e)
    {
        _searchDebounceTimer.Stop();
        _ = ExecuteSearchAsync();
    }

    private async Task ExecuteSearchAsync()
    {
        var query = _profileName?.Trim() ?? string.Empty;
        if (query.Length < 2 || _disposed)
        {
            return;
        }

        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;

        IsSearching = true;
        SearchStatusMessage = "Searching online games & icons…";

        try
        {
            var response = await _onlineSearchService.SearchGamesAsync(query, token);
            if (token.IsCancellationRequested || _disposed)
            {
                return;
            }

            SearchSuggestions.Clear();
            foreach (var item in response.Results)
            {
                SearchSuggestions.Add(item);
            }

            if (!response.Succeeded)
            {
                SearchStatusMessage = response.WarningOrError;
                ShowSuggestionsPopup = false;
            }
            else if (SearchSuggestions.Count == 0)
            {
                SearchStatusMessage = "No online matches found — you can continue with your custom name.";
                ShowSuggestionsPopup = false;
            }
            else
            {
                SearchStatusMessage = $"{SearchSuggestions.Count} online match(es) found — click one to use its name & icons, or keep typing.";
                ShowSuggestionsPopup = true;
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer typing.
        }
        finally
        {
            IsSearching = false;
        }
    }

    private async Task ApplySearchResultAsync(OnlineGameSearchResult result)
    {
        _suppressNextSearch = true;
        ProfileName = result.Name;
        ShowSuggestionsPopup = false;
        SearchStatusMessage = $"Selected '{result.Name}' ({result.PrimaryProvider}). Choose an icon below or continue.";

        // Populate icon choices from the selected game's IconOptions while preserving Platform Default and any Custom File.
        var preserved = AvailableIcons
            .Where(i => i.SourceKind is ProfileIconSourceKind.None or ProfileIconSourceKind.CustomLocal)
            .ToList();

        AvailableIcons.Clear();
        foreach (var opt in result.IconOptions)
        {
            var choice = new IconChoiceItem
            {
                Label = opt.Label,
                Provider = opt.ProviderName,
                ImageUrl = opt.ImageUrl,
                SourceKind = ProfileIconSourceKind.OnlineCached
            };
            AvailableIcons.Add(choice);
        }

        foreach (var p in preserved)
        {
            AvailableIcons.Add(p);
        }

        SelectedIconChoice = AvailableIcons.FirstOrDefault();

        _thumbnailCts?.Cancel();
        _thumbnailCts?.Dispose();
        _thumbnailCts = new CancellationTokenSource();
        var thumbToken = _thumbnailCts.Token;

        // Download thumbnails concurrently and update existing IconChoiceItem instances on the UI thread
        // so DataTemplate bindings refresh cleanly without resetting ListBox.SelectedItem.
        var toDownload = AvailableIcons
            .Where(c => !string.IsNullOrWhiteSpace(c.ImageUrl) && c.PreviewImage is null)
            .ToList();

        var downloadTasks = toDownload.Select(async choice =>
        {
            try
            {
                var cached = await _iconService.DownloadAndCacheIconAsync(choice.ImageUrl!, thumbToken);
                if (cached is null || thumbToken.IsCancellationRequested || _disposed)
                {
                    return;
                }

                await _dispatcher.InvokeAsync(() =>
                {
                    if (thumbToken.IsCancellationRequested || _disposed)
                    {
                        return;
                    }

                    choice.CachedFileName = cached;
                    choice.PreviewImage = _iconService.LoadDisplayIcon(cached, null, false);

                    if (SelectedIconChoice is null || ReferenceEquals(SelectedIconChoice, choice))
                    {
                        RefreshCompositePreview();
                    }
                });
            }
            catch (OperationCanceledException)
            {
                // Superseded by another selection or dialog closed.
            }
        });

        await Task.WhenAll(downloadTasks);
    }

    private void RefreshCompositePreview()
    {
        var platformIcon = _effectivePlatformIconFileName;
        var selected = _selectedIconChoice;

        if (selected is null || selected.SourceKind == ProfileIconSourceKind.None)
        {
            CompositePreviewIcon = PlatformIconPreview;
            return;
        }

        if (!string.IsNullOrWhiteSpace(selected.CachedFileName))
        {
            CompositePreviewIcon = _iconService.LoadDisplayIcon(
                selected.CachedFileName,
                platformIcon,
                _usePlatformOverlay && CanUsePlatformOverlay);
        }
        else
        {
            CompositePreviewIcon = selected.PreviewImage ?? PlatformIconPreview;
        }
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _searchDebounceTimer.Stop();
        _searchDebounceTimer.Tick -= OnSearchDebounceTick;
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _thumbnailCts?.Cancel();
        _thumbnailCts?.Dispose();
    }
}
