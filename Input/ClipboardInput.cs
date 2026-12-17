using System;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Xna.Framework;

namespace MDSM.Input;

// Reads UTF-8 clipboard text via MonoGame DesktopGL's bundled SDL2 library.
internal static class ClipboardInput
{
    public const int MaximumReadBytes = 4096;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int HasClipboardText();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr GetClipboardText();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SdlFree(IntPtr mem);

    private static bool _initialized;
    private static HasClipboardText _hasText;
    private static GetClipboardText _getText;
    private static SdlFree _free;
    internal static Func<string> OverrideProvider { get; set; }

    public static string ReadText()
    {
        if (OverrideProvider != null)
        {
            string overridden = OverrideProvider() ?? "";
            return overridden.Length > MaximumReadBytes ? overridden[..MaximumReadBytes] : overridden;
        }
        EnsureInitialized();
        if (_getText == null) return "";
        IntPtr ptr = IntPtr.Zero;
        try
        {
            if (_hasText != null && _hasText() == 0) return "";
            ptr = _getText();
            if (ptr == IntPtr.Zero) return "";
            return ReadBoundedUtf8(ptr, MaximumReadBytes);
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

    private static string ReadBoundedUtf8(IntPtr ptr, int maxBytes)
    {
        int length = 0;
        while (length < maxBytes && Marshal.ReadByte(ptr, length) != 0) length++;
        if (length == 0) return "";
        // Avoid slicing in the middle of a multi-byte UTF-8 character if truncated at maxBytes.
        if (length == maxBytes)
        {
            while (length > 0 && (Marshal.ReadByte(ptr, length - 1) & 0xC0) == 0x80) length--;
            if (length > 0 && (Marshal.ReadByte(ptr, length - 1) & 0x80) != 0) length--;
        }
        if (length == 0) return "";
        byte[] bytes = new byte[length];
        Marshal.Copy(ptr, bytes, 0, length);
        return Encoding.UTF8.GetString(bytes);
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
            if (NativeLibrary.TryGetExport(handle, "SDL_HasClipboardText", out IntPtr hasExport))
                _hasText = Marshal.GetDelegateForFunctionPointer<HasClipboardText>(hasExport);
            _getText = Marshal.GetDelegateForFunctionPointer<GetClipboardText>(NativeLibrary.GetExport(handle, "SDL_GetClipboardText"));
            _free = Marshal.GetDelegateForFunctionPointer<SdlFree>(NativeLibrary.GetExport(handle, "SDL_free"));
        }
        catch
        {
            _hasText = null;
            _getText = null;
            _free = null;
        }
    }
}
