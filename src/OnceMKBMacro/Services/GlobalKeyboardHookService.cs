using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using OnceMKBMacro.Interop;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Installs a low-level Windows keyboard hook (WH_KEYBOARD_LL) for global hotkeys
/// and layout-independent key capture while ignoring self-injected SendInput events.
/// </summary>
public sealed class GlobalKeyboardHookService : IGlobalKeyboardHookService
{
    private readonly Dispatcher _dispatcher;
    private readonly NativeMethods.LowLevelKeyboardProc _hookDelegate;
    private readonly HashSet<ulong> _pressedPhysicalKeys = new();
    private readonly object _stateLock = new();

    private IntPtr _hookHandle = IntPtr.Zero;
    private KeyBinding _triggerHotkey = KeyBindingFactory.DefaultTriggerHotkey;
    private KeyBinding _emergencyStopHotkey = KeyBindingFactory.DefaultEmergencyStopHotkey;
    private KeyBinding? _recordToggleHotkey;
    private KeyBinding? _recordPauseHotkey;
    private List<KeyBinding> _customHotkeys = new();
    private Action<KeyBinding>? _captureCallback;
    private bool _isRecording;
    private bool _disposed;

    public event Action? TriggerPressed;
    public event Action? EmergencyStopPressed;
    public event Action? RecordTogglePressed;
    public event Action? RecordPausePressed;
    public event Action<KeyBinding>? CustomHotkeyPressed;
    public event Action<KeyBinding, bool, long>? PhysicalKeyEvent;

    public GlobalKeyboardHookService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        // Root delegate in an instance field so GC cannot collect it while hooked.
        _hookDelegate = HookCallback;
    }

    public void Install()
    {
        if (_disposed || _hookHandle != IntPtr.Zero)
        {
            return;
        }

        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        var moduleHandle = NativeMethods.GetModuleHandleW(curModule?.ModuleName);

        _hookHandle = NativeMethods.SetWindowsHookExW(
            NativeMethods.WH_KEYBOARD_LL,
            _hookDelegate,
            moduleHandle,
            0);
    }

    public void UpdateHotkeys(KeyBinding triggerHotkey, KeyBinding emergencyStopHotkey)
    {
        lock (_stateLock)
        {
            _triggerHotkey = triggerHotkey ?? throw new ArgumentNullException(nameof(triggerHotkey));
            _emergencyStopHotkey = emergencyStopHotkey ?? throw new ArgumentNullException(nameof(emergencyStopHotkey));
        }
    }

    public void UpdateRecordingHotkeys(KeyBinding? recordToggleHotkey, KeyBinding? recordPauseHotkey)
    {
        lock (_stateLock)
        {
            _recordToggleHotkey = recordToggleHotkey;
            _recordPauseHotkey = recordPauseHotkey;
        }
    }

    public void UpdateCustomHotkeys(IEnumerable<KeyBinding> customHotkeys)
    {
        ArgumentNullException.ThrowIfNull(customHotkeys);

        var deduped = new List<KeyBinding>();
        foreach (var key in customHotkeys)
        {
            if (key is null)
            {
                continue;
            }

            if (!deduped.Any(existing => existing.MatchesPhysicalKey(key)))
            {
                deduped.Add(key);
            }
        }

        lock (_stateLock)
        {
            _customHotkeys = deduped;
        }
    }

    public void StartCapture(Action<KeyBinding> onCaptured)
    {
        ArgumentNullException.ThrowIfNull(onCaptured);
        lock (_stateLock)
        {
            _captureCallback = onCaptured;
        }
    }

    public void CancelCapture()
    {
        lock (_stateLock)
        {
            _captureCallback = null;
        }
    }

    public void SetRecordingActive(bool isRecording)
    {
        lock (_stateLock)
        {
            _isRecording = isRecording;
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
        {
            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        var msg = wParam.ToInt32();
        var isKeyDown = msg is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN;
        var isKeyUp = msg is NativeMethods.WM_KEYUP or NativeMethods.WM_SYSKEYUP;

        if (!isKeyDown && !isKeyUp)
        {
            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        var hookStruct = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);

        // Ignore software-injected events (including our own SendInput calls).
        if ((hookStruct.flags & NativeMethods.LLKHF_INJECTED) != 0 ||
            hookStruct.dwExtraInfo == InputSenderService.InjectedExtraInfo)
        {
            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        // Ignore invalid/packet virtual keys.
        if (hookStruct.vkCode is 0 or 0xFF or 0xE7)
        {
            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        var isExtended = (hookStruct.flags & NativeMethods.LLKHF_EXTENDED) != 0;
        var physicalKeyToken = BuildPhysicalKeyToken(hookStruct.vkCode, hookStruct.scanCode, isExtended);
        var nowTicks = Stopwatch.GetTimestamp();

        if (isKeyUp)
        {
            bool shouldEmitKeyUp;
            KeyBinding triggerUp;
            KeyBinding emergencyUp;
            KeyBinding? recordToggleUp;
            KeyBinding? recordPauseUp;

            lock (_stateLock)
            {
                _pressedPhysicalKeys.Remove(physicalKeyToken);
                shouldEmitKeyUp = _isRecording && _captureCallback is null;
                triggerUp = _triggerHotkey;
                emergencyUp = _emergencyStopHotkey;
                recordToggleUp = _recordToggleHotkey;
                recordPauseUp = _recordPauseHotkey;
            }

            if (shouldEmitKeyUp &&
                !triggerUp.Matches(hookStruct.vkCode, hookStruct.scanCode, isExtended) &&
                !emergencyUp.Matches(hookStruct.vkCode, hookStruct.scanCode, isExtended) &&
                (recordToggleUp is null || !recordToggleUp.Matches(hookStruct.vkCode, hookStruct.scanCode, isExtended)) &&
                (recordPauseUp is null || !recordPauseUp.Matches(hookStruct.vkCode, hookStruct.scanCode, isExtended)))
            {
                var key = KeyBindingFactory.FromHookEvent(hookStruct.vkCode, hookStruct.scanCode, hookStruct.flags);
                PhysicalKeyEvent?.Invoke(key, false, nowTicks);
            }

            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        // Key-down handling: suppress OS auto-repeat toggles while held.
        Action<KeyBinding>? captureCallback = null;
        bool isFirstPress;
        bool isRecording;
        KeyBinding trigger;
        KeyBinding emergencyStop;
        KeyBinding? recordToggle;
        KeyBinding? recordPause;
        KeyBinding? matchedCustomHotkey = null;

        lock (_stateLock)
        {
            isFirstPress = _pressedPhysicalKeys.Add(physicalKeyToken);
            if (!isFirstPress)
            {
                // If capturing, still swallow repeats of a held key, otherwise pass through.
                return _captureCallback is not null
                    ? new IntPtr(1)
                    : NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
            }

            if (_captureCallback is not null)
            {
                captureCallback = _captureCallback;
                _captureCallback = null;
            }

            isRecording = _isRecording;
            trigger = _triggerHotkey;
            emergencyStop = _emergencyStopHotkey;
            recordToggle = _recordToggleHotkey;
            recordPause = _recordPauseHotkey;

            if (captureCallback is null && !isRecording)
            {
                foreach (var custom in _customHotkeys)
                {
                    if (custom.Matches(hookStruct.vkCode, hookStruct.scanCode, isExtended))
                    {
                        matchedCustomHotkey = custom;
                        break;
                    }
                }
            }
        }

        if (captureCallback is not null)
        {
            var captured = KeyBindingFactory.FromHookEvent(hookStruct.vkCode, hookStruct.scanCode, hookStruct.flags);
            _dispatcher.BeginInvoke(() => captureCallback(captured));
            // Swallow this key-down so it doesn't click focused WPF buttons or type into inputs.
            return new IntPtr(1);
        }

        if (emergencyStop.Matches(hookStruct.vkCode, hookStruct.scanCode, isExtended))
        {
            _dispatcher.BeginInvoke(() => EmergencyStopPressed?.Invoke());
        }
        else if (isRecording && recordPause is not null && recordPause.Matches(hookStruct.vkCode, hookStruct.scanCode, isExtended))
        {
            _dispatcher.BeginInvoke(() => RecordPausePressed?.Invoke());
        }
        else if (recordToggle is not null && recordToggle.Matches(hookStruct.vkCode, hookStruct.scanCode, isExtended))
        {
            _dispatcher.BeginInvoke(() => RecordTogglePressed?.Invoke());
        }
        else if (trigger.Matches(hookStruct.vkCode, hookStruct.scanCode, isExtended))
        {
            _dispatcher.BeginInvoke(() => TriggerPressed?.Invoke());
        }
        else if (!isRecording && matchedCustomHotkey is not null)
        {
            _dispatcher.BeginInvoke(() => CustomHotkeyPressed?.Invoke(matchedCustomHotkey));
        }
        else if (isRecording)
        {
            var key = KeyBindingFactory.FromHookEvent(hookStruct.vkCode, hookStruct.scanCode, hookStruct.flags);
            PhysicalKeyEvent?.Invoke(key, true, nowTicks);
        }

        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private static ulong BuildPhysicalKeyToken(uint vkCode, uint scanCode, bool isExtended)
    {
        var sc = scanCode & 0xFF;
        if (sc != 0)
        {
            return (1UL << 32) | (isExtended ? (1UL << 16) : 0UL) | sc;
        }

        return vkCode & 0xFFFF;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_hookHandle != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
    }
}
