using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.ViewModels;

/// <summary>
/// ViewModel for decoding, validating, previewing, and choosing how to import
/// a self-contained Once MKB Macro sharing code without requiring internet access.
/// </summary>
public sealed class ImportPresetViewModel : INotifyPropertyChanged
{
    private readonly IPresetShareService _shareService;
    private readonly IIconService _iconService;

    private string _rawCode = string.Empty;
    private string _editableProfileName = string.Empty;
    private string _windowTitleRule = string.Empty;
    private bool _linkToDetectedApp;
    private string? _errorMessage;
    private PresetShareDecodeResult? _decodedResult;
    private ImageSource? _previewIcon;

    public event PropertyChangedEventHandler? PropertyChanged;

    public DetectedAppInfo? CurrentDetectedApp { get; }
    public bool HasDetectedApp => CurrentDetectedApp is not null;
    public string LinkDetectedAppLabel => CurrentDetectedApp is not null
        ? $"Associate with currently detected app ({CurrentDetectedApp.DisplayName})"
        : string.Empty;

    public RelayCommand DecodeCodeCommand { get; }

    public ImportPresetViewModel(
        IPresetShareService shareService,
        IIconService iconService,
        DetectedAppInfo? currentDetectedApp)
    {
        _shareService = shareService ?? throw new ArgumentNullException(nameof(shareService));
        _iconService = iconService ?? throw new ArgumentNullException(nameof(iconService));
        CurrentDetectedApp = currentDetectedApp;
        _linkToDetectedApp = currentDetectedApp is not null;

        DecodeCodeCommand = new RelayCommand(DecodeCode);
    }

    public string RawCode
    {
        get => _rawCode;
        set
        {
            if (SetField(ref _rawCode, value))
            {
                if (!string.IsNullOrWhiteSpace(value) && value.TrimStart().StartsWith("OMKB", StringComparison.OrdinalIgnoreCase))
                {
                    DecodeCode();
                }
            }
        }
    }

    public string EditableProfileName
    {
        get => _editableProfileName;
        set => SetField(ref _editableProfileName, value);
    }

    public string WindowTitleRule
    {
        get => _windowTitleRule;
        set => SetField(ref _windowTitleRule, value);
    }

    public bool LinkToDetectedApp
    {
        get => _linkToDetectedApp;
        set => SetField(ref _linkToDetectedApp, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetField(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(_errorMessage);
    public bool HasPreview => _decodedResult is { Succeeded: true, ReconstructedProfile: not null };

    public ImageSource? PreviewIcon
    {
        get => _previewIcon;
        private set => SetField(ref _previewIcon, value);
    }

    public string KeyboardSummary
    {
        get
        {
            var kb = _decodedResult?.ReconstructedProfile?.Configuration.Keyboard;
            if (kb is null) return string.Empty;
            if (kb.HoldKey)
            {
                return $"Key: {kb.TargetKey?.DisplayName ?? "?"} • Hold";
            }

            var ms = IntervalCalculator.CalculateEffectiveIntervalMs(kb.Minutes, kb.Seconds, kb.Milliseconds);
            var offset = kb.RandomOffsetEnabled && kb.RandomOffsetMs > 0 ? $" ±{kb.RandomOffsetMs} ms" : string.Empty;
            return $"Key: {kb.TargetKey?.DisplayName ?? "?"} • {ms} ms{offset}";
        }
    }

    public string MouseSummary
    {
        get
        {
            var m = _decodedResult?.ReconstructedProfile?.Configuration.Mouse;
            if (m is null) return string.Empty;
            var btn = MouseButtonLabels.GetDisplayName(m.MouseButton);
            var pos = m.UseFixedPosition ? $" @ ({m.FixedX}, {m.FixedY})" : string.Empty;
            if (m.MouseClickType == MouseClickType.Hold)
            {
                return $"Mouse: {btn} (Hold){pos}";
            }

            var ms = IntervalCalculator.CalculateEffectiveIntervalMs(m.Minutes, m.Seconds, m.Milliseconds);
            return $"Mouse: {btn} ({m.MouseClickType}) • {ms} ms{pos}";
        }
    }

    public string MacroAndFavouritesSummary
    {
        get
        {
            var cfg = _decodedResult?.ReconstructedProfile?.Configuration;
            if (cfg is null) return string.Empty;
            return $"Macros: {cfg.Macro.Macros.Count} • Favourites: {cfg.Favourites.Count}";
        }
    }

    public string SuggestedPlatformHint
    {
        get
        {
            var plat = _decodedResult?.SuggestedPlatformName;
            return string.IsNullOrWhiteSpace(plat)
                ? "Platform: Portable (works on any app/platform)"
                : $"Originally exported from: {plat}";
        }
    }

    public PresetShareDecodeResult? DecodedResult => _decodedResult;

    public void DecodeCode()
    {
        var result = _shareService.ImportCode(_rawCode);
        _decodedResult = result;

        if (!result.Succeeded || result.ReconstructedProfile is null)
        {
            ErrorMessage = result.ErrorMessage ?? "Could not decode preset code.";
            PreviewIcon = null;
            NotifyPreviewProperties();
            return;
        }

        ErrorMessage = null;
        EditableProfileName = result.ReconstructedProfile.Name;
        WindowTitleRule = result.SuggestedTitleRule ?? string.Empty;
        PreviewIcon = result.EmbeddedIconPngBytes is not null
            ? _iconService.LoadIconFromBytes(result.EmbeddedIconPngBytes)
            : null;
        NotifyPreviewProperties();
    }

    public GameProfile? FinalizeProfileForImport(bool isSessionOnly)
    {
        if (_decodedResult is not { Succeeded: true, ReconstructedProfile: not null })
        {
            return null;
        }

        var profile = _decodedResult.ReconstructedProfile;
        profile.Name = string.IsNullOrWhiteSpace(_editableProfileName)
            ? profile.Name
            : _editableProfileName.Trim();
        profile.IsSessionOnly = isSessionOnly;

        if (_decodedResult.EmbeddedIconPngBytes is { Length: > 0 })
        {
            var cached = _iconService.SavePngBytesToCache(_decodedResult.EmbeddedIconPngBytes, "shared");
            if (!string.IsNullOrWhiteSpace(cached))
            {
                profile.Icon = new ProfileIconInfo
                {
                    SourceKind = ProfileIconSourceKind.EmbeddedShare,
                    CachedIconFileName = cached
                };
            }
        }

        return profile;
    }

    private void NotifyPreviewProperties()
    {
        OnPropertyChanged(nameof(HasPreview));
        OnPropertyChanged(nameof(KeyboardSummary));
        OnPropertyChanged(nameof(MouseSummary));
        OnPropertyChanged(nameof(MacroAndFavouritesSummary));
        OnPropertyChanged(nameof(SuggestedPlatformHint));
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
}
