using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Media;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.ViewModels;

public enum CustomThemeEditorMode
{
    CustomizeFromBase,
    AiGenerator
}

public sealed class EditableColorSlot : INotifyPropertyChanged
{
    private string _hexText;
    private string _baseHex;
    private bool _isSelected;
    private bool _isInvalidHex;
    private readonly Action<EditableColorSlot> _onChanged;

    public string Key { get; }
    public string DisplayName { get; }
    public string Description { get; }

    public string BaseHex
    {
        get => _baseHex;
        set
        {
            if (ThemeColorMath.TryNormalizeHex(value, out var norm) && _baseHex != norm)
            {
                _baseHex = norm;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsModified));
            }
        }
    }

    public string HexText
    {
        get => _hexText;
        set
        {
            if (_hexText == value)
            {
                return;
            }

            _hexText = value;
            OnPropertyChanged();

            if (ThemeColorMath.TryNormalizeHex(value, out var norm))
            {
                _isInvalidHex = false;
                OnPropertyChanged(nameof(IsInvalidHex));
                OnPropertyChanged(nameof(NormalizedHex));
                OnPropertyChanged(nameof(SwatchBrush));
                OnPropertyChanged(nameof(IsModified));
                _onChanged(this);
            }
            else
            {
                _isInvalidHex = true;
                OnPropertyChanged(nameof(IsInvalidHex));
            }
        }
    }

    public string NormalizedHex =>
        ThemeColorMath.TryNormalizeHex(_hexText, out var norm) ? norm : _baseHex;

    public bool IsInvalidHex => _isInvalidHex;

    public bool IsModified =>
        !string.Equals(NormalizedHex, _baseHex, StringComparison.OrdinalIgnoreCase);

    public Brush SwatchBrush
    {
        get
        {
            var (r, g, b) = ThemeColorMath.HexToRgb(NormalizedHex);
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
            }
        }
    }

    public ICommand ResetCommand { get; }

    public EditableColorSlot(
        string key,
        string displayName,
        string description,
        string initialHex,
        string baseHex,
        Action<EditableColorSlot> onChanged)
    {
        Key = key;
        DisplayName = displayName;
        Description = description;
        _baseHex = ThemeColorMath.TryNormalizeHex(baseHex, out var bNorm) ? bNorm : "#1A1D24";
        _hexText = ThemeColorMath.TryNormalizeHex(initialHex, out var iNorm) ? iNorm : _baseHex;
        _onChanged = onChanged;
        ResetCommand = new RelayCommand(() => HexText = _baseHex);
    }

    public void SetBaseSilently(string newBaseHex, bool resetValue)
    {
        if (!ThemeColorMath.TryNormalizeHex(newBaseHex, out var norm))
        {
            return;
        }

        _baseHex = norm;
        OnPropertyChanged(nameof(BaseHex));

        if (resetValue)
        {
            _hexText = norm;
            _isInvalidHex = false;
            OnPropertyChanged(nameof(HexText));
            OnPropertyChanged(nameof(IsInvalidHex));
            OnPropertyChanged(nameof(NormalizedHex));
            OnPropertyChanged(nameof(SwatchBrush));
        }

        OnPropertyChanged(nameof(IsModified));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed record ParsedSwatchItem(string Key, string Label, string Hex)
{
    public Brush SwatchBrush
    {
        get
        {
            var (r, g, b) = ThemeColorMath.HexToRgb(Hex);
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}

public sealed class CustomThemeViewModel : INotifyPropertyChanged
{
    private readonly IThemeService _themeService;
    private readonly string? _editingThemeId;
    private readonly Action<ThemeDefinition>? _previewLiveCallback;
    private readonly Action? _revertLivePreviewCallback;
    private bool _suppressDerivation;

    private CustomThemeEditorMode _mode;
    private string _themeName = "My Custom Theme";
    private ThemeDefinition _selectedBaseTheme;
    private EditableColorSlot? _selectedSlot;
    private string _pickerHex = "#2563EB";
    private bool _previewLiveOnApp;
    private string? _validationMessage;

    // AI Generator fields
    private ThemeDefinition _selectedAiFallbackTheme;
    private string _aiPromptText = string.Empty;
    private string _aiPastedText = string.Empty;
    private string _aiParseStatus = string.Empty;
    private bool _aiParseSucceeded;
    private string _aiWarningsText = string.Empty;
    private bool _promptCopiedRecently;

    private ThemePalette _previewPalette;

    public string WindowTitle => _editingThemeId is null
        ? "Create Custom Theme — Once MKB Macro"
        : "Edit Custom Theme — Once MKB Macro";

    public string SaveButtonText => _editingThemeId is null
        ? "Save & Apply Theme"
        : "Update & Apply Theme";

    public ObservableCollection<ThemeDefinition> BaseThemeOptions { get; }
    public ObservableCollection<EditableColorSlot> EditableSlots { get; }
    public ObservableCollection<ParsedSwatchItem> ParsedSwatches { get; }

    public CustomThemeEditorMode Mode
    {
        get => _mode;
        set
        {
            if (_mode != value)
            {
                _mode = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsBaseEditorMode));
                OnPropertyChanged(nameof(IsAiImportMode));
                ValidationMessage = null;
                RecomputePreviewPalette();
            }
        }
    }

    public bool IsBaseEditorMode => _mode == CustomThemeEditorMode.CustomizeFromBase;
    public bool IsAiImportMode => _mode == CustomThemeEditorMode.AiGenerator;

    public string ThemeName
    {
        get => _themeName;
        set
        {
            if (_themeName != value)
            {
                _themeName = value;
                OnPropertyChanged();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    ValidationMessage = null;
                }
            }
        }
    }

    public ThemeDefinition SelectedBaseTheme
    {
        get => _selectedBaseTheme;
        set
        {
            if (value is null || _selectedBaseTheme == value)
            {
                return;
            }

            _selectedBaseTheme = value;
            OnPropertyChanged();
            ResetSlotsToBase();
        }
    }

    public EditableColorSlot? SelectedSlot
    {
        get => _selectedSlot;
        set
        {
            if (_selectedSlot == value)
            {
                return;
            }

            if (_selectedSlot is not null)
            {
                _selectedSlot.IsSelected = false;
            }

            _selectedSlot = value;
            OnPropertyChanged();

            if (_selectedSlot is not null)
            {
                _selectedSlot.IsSelected = true;
                _suppressDerivation = true;
                try
                {
                    PickerHex = _selectedSlot.NormalizedHex;
                }
                finally
                {
                    _suppressDerivation = false;
                }
            }

            OnPropertyChanged(nameof(SelectedSlotTitle));
            OnPropertyChanged(nameof(SelectedSlotDescription));
        }
    }

    public string SelectedSlotTitle => _selectedSlot?.DisplayName ?? "Select a color slot";
    public string SelectedSlotDescription => _selectedSlot?.Description ?? "Pick any slot on the left to adjust it with the color gradient or hex code.";

    public string PickerHex
    {
        get => _pickerHex;
        set
        {
            if (_pickerHex == value)
            {
                return;
            }

            _pickerHex = value;
            OnPropertyChanged();

            if (!_suppressDerivation && _selectedSlot is not null && ThemeColorMath.TryNormalizeHex(value, out var norm))
            {
                _selectedSlot.HexText = norm;
            }
        }
    }

    public bool PreviewLiveOnApp
    {
        get => _previewLiveOnApp;
        set
        {
            if (_previewLiveOnApp != value)
            {
                _previewLiveOnApp = value;
                OnPropertyChanged();
                if (value)
                {
                    _previewLiveCallback?.Invoke(BuildThemeSnapshot());
                }
                else
                {
                    _revertLivePreviewCallback?.Invoke();
                }
            }
        }
    }

    public string? ValidationMessage
    {
        get => _validationMessage;
        set
        {
            if (_validationMessage != value)
            {
                _validationMessage = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasValidationMessage));
            }
        }
    }

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(_validationMessage);

    public ThemeDefinition SelectedAiFallbackTheme
    {
        get => _selectedAiFallbackTheme;
        set
        {
            if (value is null || _selectedAiFallbackTheme == value)
            {
                return;
            }

            _selectedAiFallbackTheme = value;
            OnPropertyChanged();
            AiPromptText = _themeService.BuildAiThemePrompt(value);
        }
    }

    public string AiPromptText
    {
        get => _aiPromptText;
        private set
        {
            if (_aiPromptText != value)
            {
                _aiPromptText = value;
                OnPropertyChanged();
            }
        }
    }

    public string AiPastedText
    {
        get => _aiPastedText;
        set
        {
            if (_aiPastedText != value)
            {
                _aiPastedText = value;
                OnPropertyChanged();
            }
        }
    }

    public string AiParseStatus
    {
        get => _aiParseStatus;
        private set
        {
            if (_aiParseStatus != value)
            {
                _aiParseStatus = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasAiParseStatus));
            }
        }
    }

    public bool HasAiParseStatus => !string.IsNullOrWhiteSpace(_aiParseStatus);

    public bool AiParseSucceeded
    {
        get => _aiParseSucceeded;
        private set
        {
            if (_aiParseSucceeded != value)
            {
                _aiParseSucceeded = value;
                OnPropertyChanged();
            }
        }
    }

    public string AiWarningsText
    {
        get => _aiWarningsText;
        private set
        {
            if (_aiWarningsText != value)
            {
                _aiWarningsText = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasAiWarnings));
            }
        }
    }

    public bool HasAiWarnings => !string.IsNullOrWhiteSpace(_aiWarningsText);

    public bool PromptCopiedRecently
    {
        get => _promptCopiedRecently;
        set
        {
            if (_promptCopiedRecently != value)
            {
                _promptCopiedRecently = value;
                OnPropertyChanged();
            }
        }
    }

    // Mini-preview Brushes
    public Brush PreviewAppBgBrush => MakeBrush(_previewPalette.AppBg);
    public Brush PreviewCardBgBrush => MakeBrush(_previewPalette.CardBg);
    public Brush PreviewCardBorderBrush => MakeBrush(_previewPalette.CardBorder);
    public Brush PreviewInputBgBrush => MakeBrush(_previewPalette.InputBg);
    public Brush PreviewInputBorderBrush => MakeBrush(_previewPalette.InputBorder);
    public Brush PreviewPrimaryTextBrush => MakeBrush(_previewPalette.PrimaryText);
    public Brush PreviewSecondaryTextBrush => MakeBrush(_previewPalette.SecondaryText);
    public Brush PreviewAccentBrush => MakeBrush(_previewPalette.Accent);
    public Brush PreviewOnAccentTextBrush => MakeBrush(_previewPalette.OnAccentText);
    public Brush PreviewSecondaryBtnBgBrush => MakeBrush(_previewPalette.SecondaryButtonBg);
    public Brush PreviewStrongBorderBrush => MakeBrush(_previewPalette.StrongBorder);
    public Brush PreviewRunningBgBrush => MakeBrush(_previewPalette.RunningBg);
    public Brush PreviewRunningBrush => MakeBrush(_previewPalette.Running);
    public Brush PreviewKindKeyboardBrush => MakeBrush(_previewPalette.KindKeyboardBg);
    public Brush PreviewKindMouseBrush => MakeBrush(_previewPalette.KindMouseBg);
    public Brush PreviewKindMacroBrush => MakeBrush(_previewPalette.KindMacroBg);

    public ICommand SelectBaseEditorModeCommand { get; }
    public ICommand SelectAiGeneratorModeCommand { get; }
    public ICommand ResetAllToBaseCommand { get; }
    public ICommand SelectSlotCommand { get; }
    public ICommand ParseAiThemeCommand { get; }

    public CustomThemeViewModel(
        IThemeService themeService,
        IEnumerable<ThemeDefinition> availableThemes,
        CustomThemeEditorMode initialMode = CustomThemeEditorMode.CustomizeFromBase,
        ThemeDefinition? editingTheme = null,
        Action<ThemeDefinition>? previewLiveCallback = null,
        Action? revertLivePreviewCallback = null)
    {
        _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));
        _previewLiveCallback = previewLiveCallback;
        _revertLivePreviewCallback = revertLivePreviewCallback;
        _editingThemeId = editingTheme?.IsBuiltIn == false ? editingTheme.Id : null;

        var options = (availableThemes ?? Array.Empty<ThemeDefinition>())
            .Where(t => _editingThemeId is null || !string.Equals(t.Id, _editingThemeId, StringComparison.OrdinalIgnoreCase))
            .Select(t => t.Clone())
            .ToList();

        if (options.Count == 0)
        {
            options.AddRange(_themeService.GetBuiltInThemes());
        }

        BaseThemeOptions = new ObservableCollection<ThemeDefinition>(options);
        ParsedSwatches = new ObservableCollection<ParsedSwatchItem>();

        var defaultBase = options.FirstOrDefault(t => string.Equals(t.Id, editingTheme?.BaseThemeId, StringComparison.OrdinalIgnoreCase))
                          ?? options.FirstOrDefault(t => string.Equals(t.Id, ThemeService.NightThemeId, StringComparison.OrdinalIgnoreCase))
                          ?? options[0];

        _selectedBaseTheme = defaultBase;
        _selectedAiFallbackTheme = defaultBase;
        _mode = initialMode;
        _themeName = editingTheme is not null ? editingTheme.Name : "My Custom Theme";
        _previewPalette = (editingTheme?.Palette ?? defaultBase.Palette).Clone();
        _aiPromptText = _themeService.BuildAiThemePrompt(_selectedAiFallbackTheme);

        EditableSlots = new ObservableCollection<EditableColorSlot>();
        foreach (var key in ThemePalette.BasicEditableKeys)
        {
            var desc = ThemePalette.TokenDescriptors.First(d => d.Key == key);
            var baseHex = _selectedBaseTheme.Palette.GetValue(key) ?? "#1A1D24";
            var initHex = editingTheme?.Palette.GetValue(key) ?? baseHex;
            EditableSlots.Add(new EditableColorSlot(key, desc.DisplayName, desc.Description, initHex, baseHex, OnSlotColorChanged));
        }

        if (editingTheme is not null && editingTheme.IsAiImported)
        {
            PopulateParsedSwatches(editingTheme.Palette);
            AiParseSucceeded = true;
            AiParseStatus = $"Loaded saved AI custom theme ({ThemePalette.TokenDescriptors.Count} tokens). Paste a new palette below to replace it.";
        }

        SelectBaseEditorModeCommand = new RelayCommand(() => Mode = CustomThemeEditorMode.CustomizeFromBase);
        SelectAiGeneratorModeCommand = new RelayCommand(() => Mode = CustomThemeEditorMode.AiGenerator);
        ResetAllToBaseCommand = new RelayCommand(ResetSlotsToBase);
        SelectSlotCommand = new RelayCommand<EditableColorSlot>(slot => SelectedSlot = slot);
        ParseAiThemeCommand = new RelayCommand(ParseAiTheme);

        SelectedSlot = EditableSlots.FirstOrDefault();
    }

    public ThemeDefinition? TryBuildFinalTheme()
    {
        var name = _themeName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            ValidationMessage = "Please enter a name for your custom theme.";
            return null;
        }

        if (name.Length > 60)
        {
            name = name[..60].Trim();
        }

        if (IsAiImportMode && !AiParseSucceeded && _editingThemeId is null)
        {
            ValidationMessage = "Click \"Parse & Preview\" with a valid AI color list before saving.";
            return null;
        }

        return BuildThemeSnapshot(name);
    }

    public void RevertLivePreviewIfActive()
    {
        if (_previewLiveOnApp)
        {
            _revertLivePreviewCallback?.Invoke();
        }
    }

    private ThemeDefinition BuildThemeSnapshot(string? explicitName = null)
    {
        var name = string.IsNullOrWhiteSpace(explicitName)
            ? (string.IsNullOrWhiteSpace(_themeName) ? "Custom Theme Preview" : _themeName.Trim())
            : explicitName.Trim();

        return new ThemeDefinition
        {
            Id = _editingThemeId ?? $"custom-{Guid.NewGuid():N}",
            Name = name,
            IsBuiltIn = false,
            BaseThemeId = IsAiImportMode ? _selectedAiFallbackTheme.Id : _selectedBaseTheme.Id,
            IsAiImported = IsAiImportMode,
            Palette = _previewPalette.Clone(),
            UpdatedUtc = DateTime.UtcNow
        };
    }

    private void OnSlotColorChanged(EditableColorSlot slot)
    {
        if (_suppressDerivation)
        {
            return;
        }

        if (_selectedSlot == slot)
        {
            _suppressDerivation = true;
            try
            {
                PickerHex = slot.NormalizedHex;
            }
            finally
            {
                _suppressDerivation = false;
            }
        }

        RecomputePreviewPalette();
    }

    private void ResetSlotsToBase()
    {
        _suppressDerivation = true;
        try
        {
            foreach (var slot in EditableSlots)
            {
                var baseHex = _selectedBaseTheme.Palette.GetValue(slot.Key) ?? "#1A1D24";
                slot.SetBaseSilently(baseHex, resetValue: true);
            }

            if (_selectedSlot is not null)
            {
                PickerHex = _selectedSlot.NormalizedHex;
            }
        }
        finally
        {
            _suppressDerivation = false;
        }

        RecomputePreviewPalette();
    }

    private void ParseAiTheme()
    {
        var result = _themeService.ParseAiThemeResponse(_aiPastedText, _selectedAiFallbackTheme.Palette);
        if (!result.Success)
        {
            AiParseSucceeded = false;
            AiParseStatus = result.ErrorMessage ?? "Could not parse theme colors.";
            AiWarningsText = string.Empty;
            ParsedSwatches.Clear();
            return;
        }

        AiParseSucceeded = true;
        _previewPalette = result.Palette.Clone();
        AiParseStatus = $"Matched {result.MatchedTokenCount} of {result.TotalTokenCount} color tokens.";
        AiWarningsText = result.Warnings.Count > 0
            ? string.Join(" ", result.Warnings)
            : "WCAG AA contrast check passed for PrimaryText and Accent button text.";

        if (!string.IsNullOrWhiteSpace(result.SuggestedName) &&
            (string.IsNullOrWhiteSpace(_themeName) || _themeName == "My Custom Theme"))
        {
            ThemeName = result.SuggestedName;
        }

        ValidationMessage = null;
        PopulateParsedSwatches(_previewPalette);
        NotifyPreviewBrushes();

        if (_previewLiveOnApp)
        {
            _previewLiveCallback?.Invoke(BuildThemeSnapshot());
        }
    }

    private void PopulateParsedSwatches(ThemePalette palette)
    {
        ParsedSwatches.Clear();
        var showcaseKeys = new[]
        {
            nameof(ThemePalette.AppBg),
            nameof(ThemePalette.CardBg),
            nameof(ThemePalette.InputBg),
            nameof(ThemePalette.CardBorder),
            nameof(ThemePalette.PrimaryText),
            nameof(ThemePalette.SecondaryText),
            nameof(ThemePalette.Accent),
            nameof(ThemePalette.Running),
            nameof(ThemePalette.Waiting),
            nameof(ThemePalette.Danger),
            nameof(ThemePalette.KindKeyBg),
            nameof(ThemePalette.KindKeyboardBg),
            nameof(ThemePalette.KindMouseBg),
            nameof(ThemePalette.KindMacroBg)
        };

        foreach (var key in showcaseKeys)
        {
            var desc = ThemePalette.TokenDescriptors.First(d => d.Key == key);
            ParsedSwatches.Add(new ParsedSwatchItem(key, desc.Key, palette.GetValue(key) ?? "#000000"));
        }
    }

    private void RecomputePreviewPalette()
    {
        if (IsBaseEditorMode)
        {
            var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var slot in EditableSlots)
            {
                overrides[slot.Key] = slot.NormalizedHex;
            }

            _previewPalette = ThemeColorMath.DerivePaletteFromOverrides(_selectedBaseTheme.Palette, overrides);
        }

        NotifyPreviewBrushes();

        if (_previewLiveOnApp)
        {
            _previewLiveCallback?.Invoke(BuildThemeSnapshot());
        }
    }

    private void NotifyPreviewBrushes()
    {
        OnPropertyChanged(nameof(PreviewAppBgBrush));
        OnPropertyChanged(nameof(PreviewCardBgBrush));
        OnPropertyChanged(nameof(PreviewCardBorderBrush));
        OnPropertyChanged(nameof(PreviewInputBgBrush));
        OnPropertyChanged(nameof(PreviewInputBorderBrush));
        OnPropertyChanged(nameof(PreviewPrimaryTextBrush));
        OnPropertyChanged(nameof(PreviewSecondaryTextBrush));
        OnPropertyChanged(nameof(PreviewAccentBrush));
        OnPropertyChanged(nameof(PreviewOnAccentTextBrush));
        OnPropertyChanged(nameof(PreviewSecondaryBtnBgBrush));
        OnPropertyChanged(nameof(PreviewStrongBorderBrush));
        OnPropertyChanged(nameof(PreviewRunningBgBrush));
        OnPropertyChanged(nameof(PreviewRunningBrush));
        OnPropertyChanged(nameof(PreviewKindKeyboardBrush));
        OnPropertyChanged(nameof(PreviewKindMouseBrush));
        OnPropertyChanged(nameof(PreviewKindMacroBrush));
    }

    private static Brush MakeBrush(string hex)
    {
        var (r, g, b) = ThemeColorMath.HexToRgb(hex);
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
