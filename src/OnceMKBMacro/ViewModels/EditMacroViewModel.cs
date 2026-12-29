using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.ViewModels;

public sealed class EditableMacroStep : INotifyPropertyChanged
{
    private MacroInputKind _inputKind;
    private KeyBinding? _key;
    private MouseButtonOption _selectedMouseButton;
    private string _mouseXText;
    private string _mouseYText;
    private string _gapSecondsText;
    private string _gapMillisecondsText;
    private bool _isGapClamped;
    private bool _isCapturingKey;
    private bool _preserveOverlap;
    private readonly long _overlapOffsetFromPrevStartMs;
    private bool _isInitializing;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? Changed;

    public int StepNumber { get; }
    public long HoldDurationMs { get; }
    public string HoldDurationLabel => $"Held {HoldDurationMs} ms";
    public bool CanEditGap => StepNumber > 1;
    public IReadOnlyList<MouseButtonOption> AvailableMouseButtons => MouseButtonLabels.All;

    public EditableMacroStep(int stepNumber, MacroStepData data)
    {
        _isInitializing = true;
        StepNumber = stepNumber;
        _inputKind = data.InputKind;
        _key = data.Key;
        _selectedMouseButton = MouseButtonLabels.All.FirstOrDefault(o => o.Button == (data.MouseButton ?? MouseButtonKind.Left))
            ?? MouseButtonLabels.All[0];
        _mouseXText = data.MouseX.ToString();
        _mouseYText = data.MouseY.ToString();
        HoldDurationMs = Math.Max(1L, data.HoldDurationMs);
        _preserveOverlap = data.PreserveOverlap;
        _overlapOffsetFromPrevStartMs = data.OverlapOffsetFromPrevStartMs;

        var (sec, ms) = MacroStepEditorService.SplitGapMs(data.GapBeforeMs);
        _gapSecondsText = sec.ToString();
        _gapMillisecondsText = ms.ToString();
        _isInitializing = false;
    }

    public MacroInputKind InputKind
    {
        get => _inputKind;
        set
        {
            if (SetField(ref _inputKind, value))
            {
                OnPropertyChanged(nameof(IsKeyboard));
                OnPropertyChanged(nameof(IsMouse));
                Changed?.Invoke();
            }
        }
    }

    public bool IsKeyboard
    {
        get => _inputKind == MacroInputKind.Keyboard;
        set
        {
            if (value) InputKind = MacroInputKind.Keyboard;
        }
    }

    public bool IsMouse
    {
        get => _inputKind == MacroInputKind.Mouse;
        set
        {
            if (value) InputKind = MacroInputKind.Mouse;
        }
    }

    public KeyBinding? Key
    {
        get => _key;
        set
        {
            if (SetField(ref _key, value))
            {
                OnPropertyChanged(nameof(KeyDisplay));
                Changed?.Invoke();
            }
        }
    }

    public string KeyDisplay => _key?.DisplayName ?? "Not set";

    public MouseButtonOption SelectedMouseButton
    {
        get => _selectedMouseButton;
        set
        {
            if (value is not null && SetField(ref _selectedMouseButton, value))
            {
                Changed?.Invoke();
            }
        }
    }

    public string MouseXText
    {
        get => _mouseXText;
        set
        {
            if (SetField(ref _mouseXText, value))
            {
                Changed?.Invoke();
            }
        }
    }

    public string MouseYText
    {
        get => _mouseYText;
        set
        {
            if (SetField(ref _mouseYText, value))
            {
                Changed?.Invoke();
            }
        }
    }

    public string GapSecondsText
    {
        get => _gapSecondsText;
        set
        {
            if (SetField(ref _gapSecondsText, value) && !_isInitializing)
            {
                OnGapEdited();
            }
        }
    }

    public string GapMillisecondsText
    {
        get => _gapMillisecondsText;
        set
        {
            if (SetField(ref _gapMillisecondsText, value) && !_isInitializing)
            {
                OnGapEdited();
            }
        }
    }

    public bool IsGapClamped
    {
        get => _isGapClamped;
        private set => SetField(ref _isGapClamped, value);
    }

    public bool IsCapturingKey
    {
        get => _isCapturingKey;
        set
        {
            if (SetField(ref _isCapturingKey, value))
            {
                OnPropertyChanged(nameof(ChangeKeyButtonText));
            }
        }
    }

    public string ChangeKeyButtonText => _isCapturingKey ? "Press key…" : "Change Key";

    public bool PreserveOverlap => _preserveOverlap;

    public string GapStatusLabel
    {
        get
        {
            if (_preserveOverlap)
            {
                return $"Overlap (+{_overlapOffsetFromPrevStartMs} ms after prev press) — edit to set manual gap";
            }

            return IsGapClamped ? "Capped at 60s max" : string.Empty;
        }
    }

    public bool HasGapStatusLabel => !string.IsNullOrWhiteSpace(GapStatusLabel);

    public long EffectiveGapMs
    {
        get
        {
            var sec = ParseNonNegativeInt(_gapSecondsText);
            var ms = ParseNonNegativeInt(_gapMillisecondsText);
            return MacroStepEditorService.ClampGapMs(sec, ms);
        }
    }

    public MacroStepData ToStepData()
    {
        return new MacroStepData(
            InputKind: _inputKind,
            Key: _key,
            MouseButton: _selectedMouseButton.Button,
            MouseX: ParseSignedInt(_mouseXText),
            MouseY: ParseSignedInt(_mouseYText),
            HoldDurationMs: HoldDurationMs,
            GapBeforeMs: EffectiveGapMs,
            PreserveOverlap: _preserveOverlap,
            OverlapOffsetFromPrevStartMs: _overlapOffsetFromPrevStartMs);
    }

    private void OnGapEdited()
    {
        _preserveOverlap = false;
        OnPropertyChanged(nameof(PreserveOverlap));

        var rawSec = ParseNonNegativeInt(_gapSecondsText);
        var rawMs = ParseNonNegativeInt(_gapMillisecondsText);
        var rawTotal = (rawSec * 1000L) + rawMs;
        IsGapClamped = rawTotal > MacroStepEditorService.MaxGapMs;

        OnPropertyChanged(nameof(EffectiveGapMs));
        OnPropertyChanged(nameof(GapStatusLabel));
        OnPropertyChanged(nameof(HasGapStatusLabel));
        Changed?.Invoke();
    }

    private static int ParseNonNegativeInt(string? text)
        => !string.IsNullOrWhiteSpace(text) && int.TryParse(text.Trim(), out var v) ? Math.Max(0, v) : 0;

    private static int ParseSignedInt(string? text)
        => !string.IsNullOrWhiteSpace(text) && int.TryParse(text.Trim(), out var v) ? v : 0;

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

public sealed class EditMacroViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IGlobalKeyboardHookService _keyboardHook;
    private EditableMacroStep? _capturingStep;
    private string? _validationMessage;
    private bool _disposed;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string MacroName { get; }
    public ObservableCollection<EditableMacroStep> Steps { get; } = new();

    public RelayCommand<EditableMacroStep> CaptureStepKeyCommand { get; }
    public RelayCommand CancelCaptureCommand { get; }

    public EditMacroViewModel(
        string macroName,
        IReadOnlyList<MacroEvent> events,
        IGlobalKeyboardHookService keyboardHook)
    {
        _keyboardHook = keyboardHook ?? throw new ArgumentNullException(nameof(keyboardHook));
        MacroName = string.IsNullOrWhiteSpace(macroName) ? "Macro" : macroName.Trim();

        var extracted = MacroStepEditorService.ExtractEditableSteps(events);
        for (var i = 0; i < extracted.Count; i++)
        {
            var stepVm = new EditableMacroStep(i + 1, extracted[i]);
            stepVm.Changed += OnStepChanged;
            Steps.Add(stepVm);
        }

        CaptureStepKeyCommand = new RelayCommand<EditableMacroStep>(BeginKeyCapture);
        CancelCaptureCommand = new RelayCommand(CancelCapture);
    }

    public string SummaryText
    {
        get
        {
            var built = MacroStepEditorService.BuildEventsFromSteps(Steps.Select(s => s.ToStepData()).ToList());
            var totalMs = built.Sum(e => Math.Max(0, e.DelayFromPreviousMs));
            return $"{Steps.Count} {(Steps.Count == 1 ? "input" : "inputs")} • Total {MacroDefinition.FormatDuration(totalMs)}";
        }
    }

    public bool IsCapturingAny => _capturingStep is not null;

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

    public (bool IsValid, List<MacroEvent> Events, string? ErrorMessage) ValidateAndBuildEvents()
    {
        CancelCapture();

        foreach (var step in Steps)
        {
            if (step.InputKind == MacroInputKind.Keyboard && step.Key is null)
            {
                var msg = $"Step #{step.StepNumber} is set to Keyboard but has no key assigned.";
                ValidationMessage = msg;
                return (false, new List<MacroEvent>(), msg);
            }
        }

        var built = MacroStepEditorService.BuildEventsFromSteps(Steps.Select(s => s.ToStepData()).ToList());
        if (built.Count == 0)
        {
            const string msg = "A macro must contain at least one input step.";
            ValidationMessage = msg;
            return (false, new List<MacroEvent>(), msg);
        }

        ValidationMessage = null;
        return (true, built, null);
    }

    private void BeginKeyCapture(EditableMacroStep? step)
    {
        if (step is null || _disposed)
        {
            return;
        }

        CancelCapture();
        step.InputKind = MacroInputKind.Keyboard;
        step.IsCapturingKey = true;
        _capturingStep = step;
        OnPropertyChanged(nameof(IsCapturingAny));
        ValidationMessage = null;

        _keyboardHook.StartCapture(captured =>
        {
            if (_disposed)
            {
                return;
            }

            if (_capturingStep is not null)
            {
                _capturingStep.Key = captured;
                _capturingStep.IsCapturingKey = false;
                _capturingStep = null;
                OnPropertyChanged(nameof(IsCapturingAny));
            }
        });
    }

    private void CancelCapture()
    {
        if (_capturingStep is not null)
        {
            _capturingStep.IsCapturingKey = false;
            _capturingStep = null;
            OnPropertyChanged(nameof(IsCapturingAny));
        }

        _keyboardHook.CancelCapture();
    }

    private void OnStepChanged()
    {
        OnPropertyChanged(nameof(SummaryText));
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
        CancelCapture();
        foreach (var step in Steps)
        {
            step.Changed -= OnStepChanged;
        }
    }
}
