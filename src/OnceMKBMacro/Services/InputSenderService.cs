using System.Runtime.InteropServices;
using OnceMKBMacro.Interop;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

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

        lock (_sync)
        {
            _heldKeys[(key.ScanCode, key.IsExtended)] = key;
        }

        SendScanCodeEvent(key, isKeyUp: false);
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
        lock (_sync)
        {
            _heldMouseButtons.Add(button);
        }

        SendMouseButtonEvent(button, isButtonUp: false);
    }

    public void SendMouseUp(MouseButtonKind button)
    {
        SendMouseButtonEvent(button, isButtonUp: true);

        lock (_sync)
        {
            _heldMouseButtons.Remove(button);
        }
    }

    public void SendMouseWheel(int delta, bool isHorizontal = false)
    {
        if (delta == 0)
        {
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
                        mouseData = unchecked((uint)delta),
                        dwFlags = isHorizontal ? NativeMethods.MOUSEEVENTF_HWHEEL : NativeMethods.MOUSEEVENTF_WHEEL,
                        time = 0,
                        dwExtraInfo = InjectedExtraInfo
                    }
                }
            }
        };

        _ = NativeMethods.SendInput(1, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    public void MoveCursor(int x, int y)
    {
        var vLeft = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        var vTop = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        var vWidth = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
        var vHeight = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

        if (vWidth > 1 && vHeight > 1)
        {
            var (dx, dy) = ToVirtualDesktopAbsolute(x, y, vLeft, vTop, vWidth, vHeight);
            var inputs = new[]
            {
                new NativeMethods.INPUT
                {
                    Type = NativeMethods.INPUT_MOUSE,
                    Union = new NativeMethods.INPUTUNION
                    {
                        mi = new NativeMethods.MOUSEINPUT
                        {
                            dx = dx,
                            dy = dy,
                            mouseData = 0,
                            dwFlags = NativeMethods.MOUSEEVENTF_MOVE
                                    | NativeMethods.MOUSEEVENTF_ABSOLUTE
                                    | NativeMethods.MOUSEEVENTF_VIRTUALDESK,
                            time = 0,
                            dwExtraInfo = InjectedExtraInfo
                        }
                    }
                }
            };

            _ = NativeMethods.SendInput(1, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
        }

        _ = NativeMethods.SetCursorPos(x, y);
    }

    /// <summary>
    /// Converts physical virtual-desktop pixel coordinates to Win32 SendInput normalized [0..65535] coordinates.
    /// </summary>
    public static (int Dx, int Dy) ToVirtualDesktopAbsolute(int x, int y, int vLeft, int vTop, int vWidth, int vHeight)
    {
        var safeWidth = Math.Max(1, vWidth - 1);
        var safeHeight = Math.Max(1, vHeight - 1);

        var normX = ((double)(x - vLeft) * 65535.0) / safeWidth;
        var normY = ((double)(y - vTop) * 65535.0) / safeHeight;

        var dx = (int)Math.Clamp(Math.Round(normX), 0.0, 65535.0);
        var dy = (int)Math.Clamp(Math.Round(normY), 0.0, 65535.0);
        return (dx, dy);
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
