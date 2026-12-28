using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MDSM.Rendering;

// Captures the currently bound framebuffer's opaque color and depth attachments
// into reusable MonoGame Texture2D handles via glCopyTexSubImage2D without switching
// render targets (preserving DiscardContents targets) and with zero steady-state allocations.
internal sealed class GlSceneCapture : IDisposable
{
    private const uint GlTexture2D = 0x0DE1;
    private const uint GlTexture0 = 0x84C0;
    private const uint GlActiveTexture = 0x84E0;
    private const uint GlTextureBinding2D = 0x8069;
    private const uint GlDrawFramebufferBinding = 0x8CA6;
    private const uint GlReadFramebufferBinding = 0x8CAA;
    private const uint GlReadFramebuffer = 0x8CA8;
    private const uint GlDepthComponent24 = 0x81A6;
    private const uint GlDepthComponent = 0x1902;
    private const uint GlUnsignedInt = 0x1405;
    private const uint GlTextureMinFilter = 0x2801;
    private const uint GlTextureMagFilter = 0x2800;
    private const uint GlTextureWrapS = 0x2802;
    private const uint GlTextureWrapT = 0x2803;
    private const uint GlTextureCompareMode = 0x884C;
    private const int GlNearest = 0x2600;
    private const int GlClampToEdge = 0x812F;
    private const int GlNone = 0;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr SdlGlGetProcAddress([MarshalAs(UnmanagedType.LPUTF8Str)] string proc);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void GlGetIntegervDelegate(uint pname, out int data);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate uint GlGetErrorDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void GlBindFramebufferDelegate(uint target, int framebuffer);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void GlActiveTextureDelegate(uint texture);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void GlBindTextureDelegate(uint target, int texture);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void GlTexImage2DDelegate(uint target, int level, int internalformat, int width, int height, int border, uint format, uint type, IntPtr pixels);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void GlTexParameteriDelegate(uint target, uint pname, int param);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void GlCopyTexSubImage2DDelegate(uint target, int level, int xoffset, int yoffset, int x, int y, int width, int height);

    private static readonly FieldInfo GlTextureField =
        typeof(Texture).GetField("glTexture", BindingFlags.Instance | BindingFlags.NonPublic);

    private IntPtr _sdl;
    private GlGetIntegervDelegate _getIntegerv;
    private GlGetErrorDelegate _getError;
    private GlBindFramebufferDelegate _bindFramebuffer;
    private GlActiveTextureDelegate _activeTexture;
    private GlBindTextureDelegate _bindTexture;
    private GlTexImage2DDelegate _texImage2D;
    private GlTexParameteriDelegate _texParameteri;
    private GlCopyTexSubImage2DDelegate _copyTexSubImage2D;
    private bool _initialized;
    private bool _available;
    private bool _disposed;

    private Texture2D _colorTex;
    private Texture2D _depthTex;
    private int _colorGlId;
    private int _depthGlId;
    private int _width;
    private int _height;
    private bool _hdr;

    internal Texture2D ColorTexture => _colorTex;
    internal Texture2D DepthTexture => _depthTex;
    internal bool HasSceneColor { get; private set; }
    internal bool HasSceneDepth { get; private set; }
    internal float UvFlipY { get; private set; }

    internal void Capture(GraphicsDevice device, bool hdr)
    {
        HasSceneColor = false;
        HasSceneDepth = false;
        if (_disposed || device == null) return;
        if (!_initialized) Initialize();
        if (!_available) return;

        Viewport vp = device.Viewport;
        if (vp.Width <= 0 || vp.Height <= 0) return;

        _getIntegerv(GlActiveTexture, out int prevActiveTex);
        _getIntegerv(GlTextureBinding2D, out int prevTex2d);
        _getIntegerv(GlDrawFramebufferBinding, out int drawFbo);
        _getIntegerv(GlReadFramebufferBinding, out int prevReadFbo);

        EnsureTextures(device, vp.Width, vp.Height, hdr);
        if (_colorGlId <= 0 || _depthGlId <= 0) return;

        try
        {
            if (prevReadFbo != drawFbo)
                _bindFramebuffer(GlReadFramebuffer, drawFbo);

            _activeTexture(GlTexture0);

            for (int i = 0; i < 8 && _getError() != 0; i++) { }

            _bindTexture(GlTexture2D, _colorGlId);
            _copyTexSubImage2D(GlTexture2D, 0, 0, 0, vp.X, vp.Y, vp.Width, vp.Height);
            HasSceneColor = _getError() == 0;

            _bindTexture(GlTexture2D, _depthGlId);
            _copyTexSubImage2D(GlTexture2D, 0, 0, 0, vp.X, vp.Y, vp.Width, vp.Height);
            HasSceneDepth = _getError() == 0;

            UvFlipY = drawFbo == 0 ? 1f : 0f;
        }
        finally
        {
            _bindTexture(GlTexture2D, prevTex2d);
            _activeTexture((uint)prevActiveTex);
            if (prevReadFbo != drawFbo)
                _bindFramebuffer(GlReadFramebuffer, prevReadFbo);
        }
    }

    private void EnsureTextures(GraphicsDevice device, int width, int height, bool hdr)
    {
        if (_colorTex != null && !_colorTex.IsDisposed && _depthTex != null && !_depthTex.IsDisposed
            && _width == width && _height == height && _hdr == hdr)
            return;

        _colorTex?.Dispose();
        _depthTex?.Dispose();
        _colorTex = null;
        _depthTex = null;
        _colorGlId = 0;
        _depthGlId = 0;
        _width = width;
        _height = height;
        _hdr = hdr;

        _colorTex = new Texture2D(device, width, height, false, hdr ? SurfaceFormat.HalfVector4 : SurfaceFormat.Color);
        _colorGlId = Convert.ToInt32(GlTextureField.GetValue(_colorTex));

        _depthTex = new Texture2D(device, width, height, false, SurfaceFormat.Single);
        _depthGlId = Convert.ToInt32(GlTextureField.GetValue(_depthTex));

        if (_depthGlId <= 0) return;

        _getIntegerv(GlActiveTexture, out int prevActiveTex);
        _getIntegerv(GlTextureBinding2D, out int prevTex2d);
        try
        {
            _activeTexture(GlTexture0);
            _bindTexture(GlTexture2D, _depthGlId);
            _texImage2D(GlTexture2D, 0, (int)GlDepthComponent24, width, height, 0, GlDepthComponent, GlUnsignedInt, IntPtr.Zero);
            _texParameteri(GlTexture2D, GlTextureMinFilter, GlNearest);
            _texParameteri(GlTexture2D, GlTextureMagFilter, GlNearest);
            _texParameteri(GlTexture2D, GlTextureWrapS, GlClampToEdge);
            _texParameteri(GlTexture2D, GlTextureWrapT, GlClampToEdge);
            _texParameteri(GlTexture2D, GlTextureCompareMode, GlNone);
        }
        finally
        {
            _bindTexture(GlTexture2D, prevTex2d);
            _activeTexture((uint)prevActiveTex);
        }
    }

    private void Initialize()
    {
        _initialized = true;
        if (GlTextureField == null) return;
        try
        {
            string library = OperatingSystem.IsWindows() ? "SDL2.dll"
                : OperatingSystem.IsMacOS() ? "libSDL2-2.0.0.dylib" : "libSDL2-2.0.so.0";
            if (!NativeLibrary.TryLoad(library, typeof(Game).Assembly, DllImportSearchPath.SafeDirectories, out _sdl))
                return;
            if (!NativeLibrary.TryGetExport(_sdl, "SDL_GL_GetProcAddress", out IntPtr getProcPtr))
                return;

            var getProc = Marshal.GetDelegateForFunctionPointer<SdlGlGetProcAddress>(getProcPtr);
            IntPtr pGetInt = getProc("glGetIntegerv");
            IntPtr pGetErr = getProc("glGetError");
            IntPtr pBindFb = getProc("glBindFramebuffer");
            IntPtr pActiveTex = getProc("glActiveTexture");
            IntPtr pBindTex = getProc("glBindTexture");
            IntPtr pTexImage = getProc("glTexImage2D");
            IntPtr pTexParam = getProc("glTexParameteri");
            IntPtr pCopySub = getProc("glCopyTexSubImage2D");
            if (pGetInt == IntPtr.Zero || pGetErr == IntPtr.Zero || pBindFb == IntPtr.Zero || pActiveTex == IntPtr.Zero
                || pBindTex == IntPtr.Zero || pTexImage == IntPtr.Zero || pTexParam == IntPtr.Zero || pCopySub == IntPtr.Zero)
                return;

            _getIntegerv = Marshal.GetDelegateForFunctionPointer<GlGetIntegervDelegate>(pGetInt);
            _getError = Marshal.GetDelegateForFunctionPointer<GlGetErrorDelegate>(pGetErr);
            _bindFramebuffer = Marshal.GetDelegateForFunctionPointer<GlBindFramebufferDelegate>(pBindFb);
            _activeTexture = Marshal.GetDelegateForFunctionPointer<GlActiveTextureDelegate>(pActiveTex);
            _bindTexture = Marshal.GetDelegateForFunctionPointer<GlBindTextureDelegate>(pBindTex);
            _texImage2D = Marshal.GetDelegateForFunctionPointer<GlTexImage2DDelegate>(pTexImage);
            _texParameteri = Marshal.GetDelegateForFunctionPointer<GlTexParameteriDelegate>(pTexParam);
            _copyTexSubImage2D = Marshal.GetDelegateForFunctionPointer<GlCopyTexSubImage2DDelegate>(pCopySub);
            _available = true;
        }
        catch
        {
            _available = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _available = false;
        HasSceneColor = false;
        HasSceneDepth = false;
        _colorTex?.Dispose();
        _depthTex?.Dispose();
        _colorTex = null;
        _depthTex = null;
        _colorGlId = 0;
        _depthGlId = 0;
        if (_sdl != IntPtr.Zero)
        {
            NativeLibrary.Free(_sdl);
            _sdl = IntPtr.Zero;
        }
    }
}
