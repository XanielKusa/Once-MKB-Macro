using System.Runtime.InteropServices;
using OnceMKBMacro.Interop;

namespace OnceMKBMacro.Tests;

public class NativeStructLayoutTests
{
    public void InputStructSize_MatchesWin32AbiSize()
    {
        var actualSize = Marshal.SizeOf<NativeMethods.INPUT>();
        var expectedSize = IntPtr.Size == 8 ? 40 : 28;
        TestAssert.Equal(expectedSize, actualSize);
    }
}
