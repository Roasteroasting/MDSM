using System;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;

namespace MDSM.Input;

// Reads UTF-8 clipboard text via MonoGame DesktopGL's bundled SDL2 library.
internal static class ClipboardInput
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr GetClipboardText();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SdlFree(IntPtr mem);

    private static bool _initialized;
    private static GetClipboardText _getText;
    private static SdlFree _free;
    internal static Func<string> OverrideProvider { get; set; }

    public static string ReadText()
    {
        if (OverrideProvider != null) return OverrideProvider() ?? "";
        EnsureInitialized();
        if (_getText == null) return "";
        IntPtr ptr = IntPtr.Zero;
        try
        {
            ptr = _getText();
            return ptr == IntPtr.Zero ? "" : (Marshal.PtrToStringUTF8(ptr) ?? "");
        }
        catch { return ""; }
        finally
        {
            if (ptr != IntPtr.Zero && _free != null)
            {
                try { _free(ptr); }
                catch { }
            }
        }
    }

    private static void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;
        try
        {
            string library = OperatingSystem.IsWindows() ? "SDL2.dll"
                : OperatingSystem.IsMacOS() ? "libSDL2-2.0.0.dylib" : "libSDL2-2.0.so.0";
            IntPtr handle = NativeLibrary.Load(library, typeof(Game).Assembly, DllImportSearchPath.SafeDirectories);
            _getText = Marshal.GetDelegateForFunctionPointer<GetClipboardText>(NativeLibrary.GetExport(handle, "SDL_GetClipboardText"));
            _free = Marshal.GetDelegateForFunctionPointer<SdlFree>(NativeLibrary.GetExport(handle, "SDL_free"));
        }
        catch
        {
            _getText = null;
            _free = null;
        }
    }
}
