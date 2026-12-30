using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.ViewModels;

public sealed record MacroMouseActionOption(MacroStepKind Kind, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed record ScrollDirectionOption(bool IsHorizontal, int Sign, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed class EditableMacroStep : INotifyPropertyChanged
{
    public static IReadOnlyList<MacroMouseActionOption> MouseActionOptions { get; } =
    [
        new MacroMouseActionOption(MacroStepKind.MouseClick, "Click"),
        new MacroMouseActionOption(MacroStepKind.MouseDoubleClick, "Double-Click"),
        new MacroMouseActionOption(MacroStepKind.MouseDrag, "Drag"),
        new MacroMouseActionOption(MacroStepKind.MouseMove, "Move / Path"),
        new MacroMouseActionOption(MacroStepKind.MouseScroll, "Scroll")
    ];

    public static IReadOnlyList<ScrollDirectionOption> ScrollDirections { get; } =
    [
        new ScrollDirectionOption(false, 1, "Scroll Up"),
        new ScrollDirectionOption(false, -1, "Scroll Down"),
        new ScrollDirectionOption(true, -1, "Scroll Left"),
        new ScrollDirectionOption(true, 1, "Scroll Right")
    ];

    private int _stepNumber;
    private int _totalSteps;
    private MacroStepKind _stepKind;
    private KeyBinding? _key;
    private MouseButtonOption _selectedMouseButton;
    private MacroMouseActionOption _selectedMouseAction;
    private ScrollDirectionOption _selectedScrollDirection;
    private string _scrollNotchesText;
    private string _mouseXText;
    private string _mouseYText;
    private string _endMouseXText;
    private string _endMouseYText;
    private string _holdDurationText;
    private string _gapSecondsText;
    private string _gapMillisecondsText;
    private bool _isWindowRelative;
    private bool _isGapClamped;
    private bool _isCapturingKey;
    private bool _preserveOverlap;
    private long _overlapOffsetFromPrevStartMs;
    private readonly long _doubleClickInnerGapMs;
    private readonly IReadOnlyList<MacroMoveWaypoint>? _pathWaypoints;
    private bool _isInitializing;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? Changed;

    public IReadOnlyList<MouseButtonOption> AvailableMouseButtons => MouseButtonLabels.All;
    public IReadOnlyList<MacroMouseActionOption> AvailableMouseActions => MouseActionOptions;
    public IReadOnlyList<ScrollDirectionOption> AvailableScrollDirections => ScrollDirections;

    public EditableMacroStep(int stepNumber, MacroStepData data)
    {
        _isInitializing = true;
        _stepNumber = stepNumber;
        _totalSteps = stepNumber;
        _stepKind = data.EffectiveStepKind;
        _key = data.Key;
        _selectedMouseButton = MouseButtonLabels.All.FirstOrDefault(o => o.Button == (data.MouseButton ?? MouseButtonKind.Left))
            ?? MouseButtonLabels.All[0];
        _selectedMouseAction = MouseActionOptions.FirstOrDefault(o => o.Kind == _stepKind)
            ?? MouseActionOptions[0];

        var sign = data.ScrollDelta > 0 ? 1 : -1;
        _selectedScrollDirection = ScrollDirections.FirstOrDefault(d => d.IsHorizontal == data.IsHorizontalScroll && d.Sign == sign)
            ?? ScrollDirections[1];
        var notches = data.ScrollDelta == 0
            ? 1
            : Math.Max(1, Math.Abs(data.ScrollDelta) / MacroStepEditorService.DefaultWheelNotchDelta);
        _scrollNotchesText = notches.ToString();

        _mouseXText = data.MouseX.ToString();
        _mouseYText = data.MouseY.ToString();
        _endMouseXText = (data.EndMouseX ?? data.MouseX).ToString();
        _endMouseYText = (data.EndMouseY ?? data.MouseY).ToString();
        _holdDurationText = Math.Max(_stepKind is MacroStepKind.MouseScroll or MacroStepKind.MouseMove ? 0L : 1L, data.HoldDurationMs).ToString();
        _isWindowRelative = data.IsWindowRelative;
        _preserveOverlap = data.PreserveOverlap;
        _overlapOffsetFromPrevStartMs = data.OverlapOffsetFromPrevStartMs;
        _doubleClickInnerGapMs = data.DoubleClickInnerGapMs > 0 ? data.DoubleClickInnerGapMs : 60;
        _pathWaypoints = data.PathWaypoints;

        var (sec, ms) = MacroStepEditorService.SplitGapMs(data.GapBeforeMs);
        _gapSecondsText = sec.ToString();
        _gapMillisecondsText = ms.ToString();
        _isInitializing = false;
    }

    public int StepNumber
    {
        get => _stepNumber;
        private set
        {
            if (SetField(ref _stepNumber, value))
            {
                OnPropertyChanged(nameof(CanEditGap));
                OnPropertyChanged(nameof(CanMoveUp));
            }
        }
    }

    public bool CanEditGap => _stepNumber > 1;
    public bool CanMoveUp => _stepNumber > 1;
    public bool CanMoveDown => _stepNumber < _totalSteps;

    public void UpdatePosition(int stepNumber, int totalSteps)
    {
        _totalSteps = totalSteps;
        StepNumber = stepNumber;
        OnPropertyChanged(nameof(CanMoveDown));
    }

    public void ClearOverlap()
    {
        if (_preserveOverlap)
        {
            _preserveOverlap = false;
            _overlapOffsetFromPrevStartMs = 0;
            OnPropertyChanged(nameof(PreserveOverlap));
            OnPropertyChanged(nameof(GapStatusLabel));
            OnPropertyChanged(nameof(HasGapStatusLabel));
        }
    }

    public MacroStepKind StepKind
    {
        get => _stepKind;
        set
        {
            if (SetField(ref _stepKind, value))
            {
                var actionMatch = MouseActionOptions.FirstOrDefault(o => o.Kind == value);
                if (actionMatch is not null && !Equals(_selectedMouseAction, actionMatch))
                {
                    _selectedMouseAction = actionMatch;
                    OnPropertyChanged(nameof(SelectedMouseAction));
                }

                OnPropertyChanged(nameof(InputKind));
                OnPropertyChanged(nameof(IsKeyboard));
                OnPropertyChanged(nameof(IsMouse));
                OnPropertyChanged(nameof(ShowMouseButton));
                OnPropertyChanged(nameof(ShowEndCoords));
                OnPropertyChanged(nameof(ShowScrollControls));
                OnPropertyChanged(nameof(ShowHoldEditor));
                OnPropertyChanged(nameof(ShowPathBadge));
                OnPropertyChanged(nameof(CoordPrefixLabel));
                OnPropertyChanged(nameof(HoldDurationLabel));
                Changed?.Invoke();
            }
        }
    }

    public MacroInputKind InputKind
    {
        get => _stepKind == MacroStepKind.KeyPress ? MacroInputKind.Keyboard : MacroInputKind.Mouse;
        set => StepKind = value == MacroInputKind.Keyboard ? MacroStepKind.KeyPress : MacroStepKind.MouseClick;
    }

    public bool IsKeyboard
    {
        get => _stepKind == MacroStepKind.KeyPress;
        set
        {
            if (value) StepKind = MacroStepKind.KeyPress;
        }
    }

    public bool IsMouse
    {
        get => _stepKind != MacroStepKind.KeyPress;
        set
        {
            if (value && _stepKind == MacroStepKind.KeyPress) StepKind = MacroStepKind.MouseClick;
        }
    }

    public bool ShowMouseButton => _stepKind is MacroStepKind.MouseClick or MacroStepKind.MouseDoubleClick or MacroStepKind.MouseDrag;
    public bool ShowEndCoords => _stepKind == MacroStepKind.MouseDrag;
    public bool ShowScrollControls => _stepKind == MacroStepKind.MouseScroll;
    public bool ShowHoldEditor => _stepKind is MacroStepKind.KeyPress or MacroStepKind.MouseClick or MacroStepKind.MouseDoubleClick or MacroStepKind.MouseDrag;
    public bool ShowPathBadge => _pathWaypoints is { Count: > 1 } && _stepKind is MacroStepKind.MouseMove or MacroStepKind.MouseDrag;
    public string PathBadgeText => _pathWaypoints is { Count: > 1 } ? $"{_pathWaypoints.Count} pts" : string.Empty;
    public string CoordPrefixLabel => _stepKind == MacroStepKind.MouseDrag ? "Start X" : "X";

    public MacroMouseActionOption SelectedMouseAction
    {
        get => _selectedMouseAction;
        set
        {
            if (value is not null && SetField(ref _selectedMouseAction, value))
            {
                StepKind = value.Kind;
            }
        }
    }

    public ScrollDirectionOption SelectedScrollDirection
    {
        get => _selectedScrollDirection;
        set
        {
            if (value is not null && SetField(ref _selectedScrollDirection, value))
            {
                Changed?.Invoke();
            }
        }
    }

    public string ScrollNotchesText
    {
        get => _scrollNotchesText;
        set
        {
            if (SetField(ref _scrollNotchesText, value))
            {
                Changed?.Invoke();
            }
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

    public string EndMouseXText
    {
        get => _endMouseXText;
        set
        {
            if (SetField(ref _endMouseXText, value))
            {
                Changed?.Invoke();
            }
        }
    }

    public string EndMouseYText
    {
        get => _endMouseYText;
        set
        {
            if (SetField(ref _endMouseYText, value))
            {
                Changed?.Invoke();
            }
        }
    }

    public bool IsWindowRelative
    {
        get => _isWindowRelative;
        set
        {
            if (SetField(ref _isWindowRelative, value))
            {
                Changed?.Invoke();
            }
        }
    }

    public string HoldDurationText
    {
        get => _holdDurationText;
        set
        {
            if (SetField(ref _holdDurationText, value))
            {
                OnPropertyChanged(nameof(HoldDurationMs));
                OnPropertyChanged(nameof(HoldDurationLabel));
                Changed?.Invoke();
            }
        }
    }

    public long HoldDurationMs => Math.Max(
        _stepKind is MacroStepKind.MouseScroll or MacroStepKind.MouseMove ? 0L : 1L,
        ParseNonNegativeInt(_holdDurationText));

    public string HoldDurationLabel => _stepKind == MacroStepKind.MouseMove
        ? $"Path {HoldDurationMs} ms"
        : $"Held {HoldDurationMs} ms";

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
        var notches = Math.Clamp(ParseNonNegativeInt(_scrollNotchesText), 1, 20);
        var scrollDelta = _selectedScrollDirection.Sign * notches * MacroStepEditorService.DefaultWheelNotchDelta;

        return new MacroStepData(
            InputKind: InputKind,
            Key: _key,
            MouseButton: _selectedMouseButton.Button,
            MouseX: ParseSignedInt(_mouseXText),
            MouseY: ParseSignedInt(_mouseYText),
            HoldDurationMs: HoldDurationMs,
            GapBeforeMs: EffectiveGapMs,
            PreserveOverlap: _preserveOverlap,
            OverlapOffsetFromPrevStartMs: _overlapOffsetFromPrevStartMs,
            ExplicitStepKind: _stepKind,
            EndMouseX: _stepKind == MacroStepKind.MouseDrag ? ParseSignedInt(_endMouseXText) : null,
            EndMouseY: _stepKind == MacroStepKind.MouseDrag ? ParseSignedInt(_endMouseYText) : null,
            ScrollDelta: _stepKind == MacroStepKind.MouseScroll ? scrollDelta : 0,
            IsHorizontalScroll: _stepKind == MacroStepKind.MouseScroll && _selectedScrollDirection.IsHorizontal,
            IsWindowRelative: _isWindowRelative,
            DoubleClickInnerGapMs: _doubleClickInnerGapMs,
            PathWaypoints: _pathWaypoints);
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
    public RelayCommand<EditableMacroStep> MoveStepUpCommand { get; }
    public RelayCommand<EditableMacroStep> MoveStepDownCommand { get; }
    public RelayCommand<EditableMacroStep> DeleteStepCommand { get; }
    public RelayCommand<string> AddStepCommand { get; }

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

        RenumberSteps();

        CaptureStepKeyCommand = new RelayCommand<EditableMacroStep>(BeginKeyCapture);
        CancelCaptureCommand = new RelayCommand(CancelCapture);
        MoveStepUpCommand = new RelayCommand<EditableMacroStep>(MoveStepUp);
        MoveStepDownCommand = new RelayCommand<EditableMacroStep>(MoveStepDown);
        DeleteStepCommand = new RelayCommand<EditableMacroStep>(DeleteStep);
        AddStepCommand = new RelayCommand<string>(AddStep);
    }

    public string SummaryText
    {
        get
        {
            var built = MacroStepEditorService.BuildEventsFromSteps(Steps.Select(s => s.ToStepData()).ToList());
            var totalMs = built.Sum(e => Math.Max(0, e.DelayFromPreviousMs));
            return $"{Steps.Count} {(Steps.Count == 1 ? "step" : "steps")} • Total {MacroDefinition.FormatDuration(totalMs)}";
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
            if (step.StepKind == MacroStepKind.KeyPress && step.Key is null)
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

    public void MoveStepUp(EditableMacroStep? step)
    {
        if (step is null)
        {
            return;
        }

        var idx = Steps.IndexOf(step);
        if (idx <= 0)
        {
            return;
        }

        CancelCapture();
        step.ClearOverlap();
        Steps[idx - 1].ClearOverlap();
        Steps.Move(idx, idx - 1);
        RenumberSteps();
        OnPropertyChanged(nameof(SummaryText));
    }

    public void MoveStepDown(EditableMacroStep? step)
    {
        if (step is null)
        {
            return;
        }

        var idx = Steps.IndexOf(step);
        if (idx < 0 || idx >= Steps.Count - 1)
        {
            return;
        }

        CancelCapture();
        step.ClearOverlap();
        Steps[idx + 1].ClearOverlap();
        Steps.Move(idx, idx + 1);
        RenumberSteps();
        OnPropertyChanged(nameof(SummaryText));
    }

    public void DeleteStep(EditableMacroStep? step)
    {
        if (step is null)
        {
            return;
        }

        CancelCapture();
        var idx = Steps.IndexOf(step);
        if (idx < 0)
        {
            return;
        }

        step.Changed -= OnStepChanged;
        Steps.RemoveAt(idx);
        if (idx < Steps.Count)
        {
            Steps[idx].ClearOverlap();
        }

        RenumberSteps();
        ValidationMessage = null;
        OnPropertyChanged(nameof(SummaryText));
    }

    public void AddStep(string? kindKey)
    {
        CancelCapture();

        MacroStepData data = kindKey switch
        {
            "Click" => new MacroStepData(MacroInputKind.Mouse, null, MouseButtonKind.Left, 0, 0, 40, Steps.Count == 0 ? 0 : 150, ExplicitStepKind: MacroStepKind.MouseClick),
            "Drag" => new MacroStepData(MacroInputKind.Mouse, null, MouseButtonKind.Left, 0, 0, 250, Steps.Count == 0 ? 0 : 150, ExplicitStepKind: MacroStepKind.MouseDrag, EndMouseX: 200, EndMouseY: 200),
            "Move" => new MacroStepData(MacroInputKind.Mouse, null, null, 0, 0, 0, Steps.Count == 0 ? 0 : 100, ExplicitStepKind: MacroStepKind.MouseMove),
            "Scroll" => new MacroStepData(MacroInputKind.Mouse, null, null, 0, 0, 0, Steps.Count == 0 ? 0 : 150, ExplicitStepKind: MacroStepKind.MouseScroll, ScrollDelta: -MacroStepEditorService.DefaultWheelNotchDelta),
            _ => new MacroStepData(MacroInputKind.Keyboard, KeyBindingFactory.DefaultTargetKey, null, 0, 0, 50, Steps.Count == 0 ? 0 : 150, ExplicitStepKind: MacroStepKind.KeyPress)
        };

        var stepVm = new EditableMacroStep(Steps.Count + 1, data);
        stepVm.Changed += OnStepChanged;
        Steps.Add(stepVm);
        RenumberSteps();
        ValidationMessage = null;
        OnPropertyChanged(nameof(SummaryText));
    }

    private void RenumberSteps()
    {
        var total = Steps.Count;
        for (var i = 0; i < total; i++)
        {
            Steps[i].UpdatePosition(i + 1, total);
        }
    }

    private void BeginKeyCapture(EditableMacroStep? step)
    {
        if (step is null || _disposed)
        {
            return;
        }

        CancelCapture();
        step.StepKind = MacroStepKind.KeyPress;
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
