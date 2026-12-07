using System.Globalization;
using LiteWall.Core.Interfaces;
using LiteWall.Core.Models;

namespace LiteWall.Win32;

/// <summary>
/// Hardware-accelerated video player backed by libmpv-2.dll attached to a host HWND.
/// </summary>
public sealed class LibMpvPlayer : IVideoPlayer
{
    private readonly object _sync = new();
    private IntPtr _handle;
    private bool _disposed;
    private volatile bool _isPaused;

    public bool IsPaused => _isPaused;

    public LibMpvPlayer(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero)
        {
            throw new ArgumentException("Window handle cannot be zero.", nameof(windowHandle));
        }

        try
        {
            if (!TryCreateAndInitialize(windowHandle, "d3d11va", out _handle, out int firstError))
            {
                if (!TryCreateAndInitialize(windowHandle, "auto-safe", out _handle, out int fallbackError))
                {
                    throw new InvalidOperationException(
                        $"Failed to initialize libmpv with hwdec=d3d11va ({LibMpvInterop.GetErrorString(firstError)}) " +
                        $"and fallback hwdec=auto-safe ({LibMpvInterop.GetErrorString(fallbackError)}).");
                }
            }
        }
        catch (DllNotFoundException ex)
        {
            throw new InvalidOperationException(
                "libmpv-2.dll is missing. Ensure the x64 libmpv-2.dll is placed alongside the application executable (run scripts/fetch-libmpv.ps1).",
                ex);
        }
        catch (BadImageFormatException ex)
        {
            throw new InvalidOperationException(
                "libmpv-2.dll could not be loaded due to an architecture mismatch. Ensure the x64 build of libmpv-2.dll is installed.",
                ex);
        }
    }

    public void Load(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Video file path cannot be null or empty.", nameof(filePath));
        }

        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            int result = LibMpvInterop.Command(_handle, "loadfile", filePath, "replace");
            EnsureSuccess(result, "loadfile");
        }
    }

    public void SetPaused(bool paused)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            int result = LibMpvInterop.mpv_set_property_string(_handle, "pause", paused ? "yes" : "no");
            EnsureSuccess(result, "pause");
            _isPaused = paused;
        }
    }

    public void SetMuted(bool muted)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            int result = LibMpvInterop.mpv_set_property_string(_handle, "mute", muted ? "yes" : "no");
            EnsureSuccess(result, "mute");
        }
    }

    public void SetVolume(int volume)
    {
        int clamped = Math.Clamp(volume, 0, 100);

        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            int result = LibMpvInterop.mpv_set_property_string(
                _handle,
                "volume",
                clamped.ToString(CultureInfo.InvariantCulture));
            EnsureSuccess(result, "volume");
        }
    }

    public void SetScaleMode(ScaleMode mode)
    {
        string panscan = mode switch
        {
            ScaleMode.Fill => "1.0",
            ScaleMode.Fit => "0.0",
            _ => "1.0"
        };

        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            int result = LibMpvInterop.mpv_set_property_string(_handle, "panscan", panscan);
            EnsureSuccess(result, "panscan");
        }
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    ~LibMpvPlayer()
    {
        Dispose(disposing: false);
    }

    private void Dispose(bool disposing)
    {
        IntPtr handleToDestroy;

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            handleToDestroy = _handle;
            _handle = IntPtr.Zero;
        }

        if (handleToDestroy != IntPtr.Zero)
        {
            LibMpvInterop.mpv_terminate_destroy(handleToDestroy);
        }
    }

    private static bool TryCreateAndInitialize(
        IntPtr windowHandle,
        string hwdecMode,
        out IntPtr handle,
        out int errorCode)
    {
        handle = LibMpvInterop.mpv_create();
        if (handle == IntPtr.Zero)
        {
            throw new InvalidOperationException("Failed to create libmpv instance (mpv_create returned null).");
        }

        try
        {
            SetOption(handle, "wid", windowHandle.ToInt64().ToString(CultureInfo.InvariantCulture));
            errorCode = LibMpvInterop.mpv_set_option_string(handle, "hwdec", hwdecMode);
            if (errorCode < 0)
            {
                LibMpvInterop.mpv_terminate_destroy(handle);
                handle = IntPtr.Zero;
                return false;
            }
            SetOption(handle, "gpu-api", "d3d11");
            SetOption(handle, "vo", "gpu");
            SetOption(handle, "loop-file", "inf");
            SetOption(handle, "keep-open", "yes");
            SetOption(handle, "osc", "no");
            SetOption(handle, "osd-bar", "no");
            SetOption(handle, "input-default-bindings", "no");
            SetOption(handle, "sid", "no");
            SetOption(handle, "mute", "yes");
            SetOption(handle, "panscan", "1.0");
            SetOption(handle, "demuxer-max-bytes", "16MiB");
            SetOption(handle, "demuxer-max-back-bytes", "4MiB");

            errorCode = LibMpvInterop.mpv_initialize(handle);
            if (errorCode < 0)
            {
                LibMpvInterop.mpv_terminate_destroy(handle);
                handle = IntPtr.Zero;
                return false;
            }

            return true;
        }
        catch
        {
            if (handle != IntPtr.Zero)
            {
                LibMpvInterop.mpv_terminate_destroy(handle);
                handle = IntPtr.Zero;
            }

            throw;
        }
    }

    private static void SetOption(IntPtr handle, string name, string value)
    {
        int result = LibMpvInterop.mpv_set_option_string(handle, name, value);
        EnsureSuccess(result, $"option '{name}'");
    }

    private static void EnsureSuccess(int errorCode, string operation)
    {
        if (errorCode < 0)
        {
            throw new InvalidOperationException(
                $"libmpv operation '{operation}' failed: {LibMpvInterop.GetErrorString(errorCode)} ({errorCode}).");
        }
    }
}
