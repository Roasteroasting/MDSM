using System;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;

namespace MDSM.Rendering;

// Caps OpenGL GPU command-queue depth to 1 frame in flight via GL_ARB_sync fences
// (OpenGL 3.2 core). Allows full CPU/GPU pipelining while preventing uncapped SwapBuffers
// loops from flooding the driver queue and starving Windows DWM.
internal sealed class GlFramePacer : IDisposable
{
    private const uint GlSyncGpuCommandsComplete = 0x9117;
    private const uint GlSyncFlushCommandsBit = 0x00000001;
    private const ulong WaitTimeoutNanoseconds = 500_000_000UL;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr SdlGlGetProcAddress([MarshalAs(UnmanagedType.LPUTF8Str)] string proc);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr GlFenceSyncDelegate(uint condition, uint flags);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate uint GlClientWaitSyncDelegate(IntPtr sync, uint flags, ulong timeout);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void GlDeleteSyncDelegate(IntPtr sync);

    private IntPtr _sdl;
    private GlFenceSyncDelegate _fenceSync;
    private GlClientWaitSyncDelegate _clientWaitSync;
    private GlDeleteSyncDelegate _deleteSync;
    private IntPtr _previousFence;
    private bool _initialized;
    private bool _disposed;

    internal bool Available { get; private set; }

    internal void EndFrame()
    {
        if (_disposed) return;
        if (!_initialized) Initialize();
        if (!Available) return;

        // Place a fence for the frame just submitted, then wait for the *previous*
        // frame's fence so the GPU stays busy on frame N while CPU prepares N+1,
        // never letting more than 1 frame pile up in the OpenGL command queue.
        IntPtr current = _fenceSync(GlSyncGpuCommandsComplete, 0);
        if (_previousFence != IntPtr.Zero)
        {
            _clientWaitSync(_previousFence, GlSyncFlushCommandsBit, WaitTimeoutNanoseconds);
            _deleteSync(_previousFence);
            _previousFence = IntPtr.Zero;
        }
        _previousFence = current;
    }

    private void Initialize()
    {
        _initialized = true;
        try
        {
            string library = OperatingSystem.IsWindows() ? "SDL2.dll"
                : OperatingSystem.IsMacOS() ? "libSDL2-2.0.0.dylib" : "libSDL2-2.0.so.0";
            if (!NativeLibrary.TryLoad(library, typeof(Game).Assembly, DllImportSearchPath.SafeDirectories, out _sdl))
                return;
            if (!NativeLibrary.TryGetExport(_sdl, "SDL_GL_GetProcAddress", out IntPtr getProcPtr))
                return;

            var getProc = Marshal.GetDelegateForFunctionPointer<SdlGlGetProcAddress>(getProcPtr);
            IntPtr fencePtr = getProc("glFenceSync");
            IntPtr waitPtr = getProc("glClientWaitSync");
            IntPtr deletePtr = getProc("glDeleteSync");
            if (fencePtr == IntPtr.Zero || waitPtr == IntPtr.Zero || deletePtr == IntPtr.Zero)
                return;

            _fenceSync = Marshal.GetDelegateForFunctionPointer<GlFenceSyncDelegate>(fencePtr);
            _clientWaitSync = Marshal.GetDelegateForFunctionPointer<GlClientWaitSyncDelegate>(waitPtr);
            _deleteSync = Marshal.GetDelegateForFunctionPointer<GlDeleteSyncDelegate>(deletePtr);
            Available = true;
        }
        catch
        {
            Available = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_previousFence != IntPtr.Zero && _deleteSync != null)
        {
            try { _deleteSync(_previousFence); } catch { }
            _previousFence = IntPtr.Zero;
        }
        Available = false;
        if (_sdl != IntPtr.Zero)
        {
            NativeLibrary.Free(_sdl);
            _sdl = IntPtr.Zero;
        }
    }
}
