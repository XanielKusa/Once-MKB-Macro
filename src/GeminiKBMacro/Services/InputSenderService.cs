using System.Runtime.InteropServices;
using GeminiKBMacro.Interop;
using GeminiKBMacro.Models;

namespace GeminiKBMacro.Services;

/// <summary>
/// Sends keyboard scan-code events and mouse button/cursor events via Win32 SendInput,
/// tracking held keys and mouse buttons so they can always be cleanly released.
/// </summary>
public sealed class InputSenderService : IInputSenderService
{
    /// <summary>
    /// Signature tag placed on dwExtraInfo so our own global hooks ignore injected inputs.
    /// </summary>
    public static readonly UIntPtr InjectedExtraInfo = new(0x474B4D01);

    private readonly object _sync = new();
    private readonly Dictionary<(ushort ScanCode, bool IsExtended), KeyBinding> _heldKeys = new();
    private readonly HashSet<MouseButtonKind> _heldMouseButtons = new();

    public void SendKeyDown(KeyBinding key)
    {
        ArgumentNullException.ThrowIfNull(key);

        SendScanCodeEvent(key, isKeyUp: false);

        lock (_sync)
        {
            _heldKeys[(key.ScanCode, key.IsExtended)] = key;
        }
    }

    public void SendKeyUp(KeyBinding key)
    {
        ArgumentNullException.ThrowIfNull(key);

        SendScanCodeEvent(key, isKeyUp: true);

        lock (_sync)
        {
            _heldKeys.Remove((key.ScanCode, key.IsExtended));
        }
    }

    public void SendMouseDown(MouseButtonKind button)
    {
        SendMouseButtonEvent(button, isButtonUp: false);

        lock (_sync)
        {
            _heldMouseButtons.Add(button);
        }
    }

    public void SendMouseUp(MouseButtonKind button)
    {
        SendMouseButtonEvent(button, isButtonUp: true);

        lock (_sync)
        {
            _heldMouseButtons.Remove(button);
        }
    }

    public void MoveCursor(int x, int y)
    {
        _ = NativeMethods.SetCursorPos(x, y);
    }

    public void ReleaseAllHeldKeys()
    {
        List<KeyBinding> keySnapshot;
        List<MouseButtonKind> mouseSnapshot;

        lock (_sync)
        {
            keySnapshot = _heldKeys.Count > 0 ? new List<KeyBinding>(_heldKeys.Values) : new List<KeyBinding>();
            mouseSnapshot = _heldMouseButtons.Count > 0 ? new List<MouseButtonKind>(_heldMouseButtons) : new List<MouseButtonKind>();
            _heldKeys.Clear();
            _heldMouseButtons.Clear();
        }

        foreach (var key in keySnapshot)
        {
            SendScanCodeEvent(key, isKeyUp: true);
        }

        foreach (var button in mouseSnapshot)
        {
            SendMouseButtonEvent(button, isButtonUp: true);
        }
    }

    private static void SendScanCodeEvent(KeyBinding key, bool isKeyUp)
    {
        uint flags;
        ushort wVk = 0;
        ushort wScan = key.ScanCode;

        if (wScan != 0)
        {
            flags = NativeMethods.KEYEVENTF_SCANCODE;
            if (key.IsExtended)
            {
                flags |= NativeMethods.KEYEVENTF_EXTENDEDKEY;
            }
        }
        else
        {
            wVk = key.VirtualKey;
            flags = key.IsExtended ? NativeMethods.KEYEVENTF_EXTENDEDKEY : 0;
        }

        if (isKeyUp)
        {
            flags |= NativeMethods.KEYEVENTF_KEYUP;
        }

        var inputs = new[]
        {
            new NativeMethods.INPUT
            {
                Type = NativeMethods.INPUT_KEYBOARD,
                Union = new NativeMethods.INPUTUNION
                {
                    ki = new NativeMethods.KEYBDINPUT
                    {
                        wVk = wVk,
                        wScan = wScan,
                        dwFlags = flags,
                        time = 0,
                        dwExtraInfo = InjectedExtraInfo
                    }
                }
            }
        };

        _ = NativeMethods.SendInput(1, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    private static void SendMouseButtonEvent(MouseButtonKind button, bool isButtonUp)
    {
        uint flags;
        uint mouseData = 0;

        switch (button)
        {
            case MouseButtonKind.Left:
                flags = isButtonUp ? NativeMethods.MOUSEEVENTF_LEFTUP : NativeMethods.MOUSEEVENTF_LEFTDOWN;
                break;
            case MouseButtonKind.Right:
                flags = isButtonUp ? NativeMethods.MOUSEEVENTF_RIGHTUP : NativeMethods.MOUSEEVENTF_RIGHTDOWN;
                break;
            case MouseButtonKind.Middle:
                flags = isButtonUp ? NativeMethods.MOUSEEVENTF_MIDDLEUP : NativeMethods.MOUSEEVENTF_MIDDLEDOWN;
                break;
            case MouseButtonKind.XButton1:
                flags = isButtonUp ? NativeMethods.MOUSEEVENTF_XUP : NativeMethods.MOUSEEVENTF_XDOWN;
                mouseData = NativeMethods.XBUTTON1;
                break;
            case MouseButtonKind.XButton2:
                flags = isButtonUp ? NativeMethods.MOUSEEVENTF_XUP : NativeMethods.MOUSEEVENTF_XDOWN;
                mouseData = NativeMethods.XBUTTON2;
                break;
            default:
                return;
        }

        var inputs = new[]
        {
            new NativeMethods.INPUT
            {
                Type = NativeMethods.INPUT_MOUSE,
                Union = new NativeMethods.INPUTUNION
                {
                    mi = new NativeMethods.MOUSEINPUT
                    {
                        dx = 0,
                        dy = 0,
                        mouseData = mouseData,
                        dwFlags = flags,
                        time = 0,
                        dwExtraInfo = InjectedExtraInfo
                    }
                }
            }
        };

        _ = NativeMethods.SendInput(1, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
    }
}
