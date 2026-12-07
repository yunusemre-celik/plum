using System.Windows.Forms;
using LiteWall.Core.Interfaces;

namespace LiteWall.Win32;

public sealed class MonitorHostWindow : NativeWindow, IMonitorHostWindow
{
    private readonly IntPtr _parentHandle;
    private readonly IntPtr _insertAfterHandle;
    private readonly Action<MonitorHostWindow>? _onDisposed;
    private bool _disposed;

    internal MonitorHostWindow(
        IntPtr parentHandle,
        IntPtr insertAfterHandle,
        int x,
        int y,
        int width,
        int height,
        Action<MonitorHostWindow>? onDisposed = null)
    {
        _parentHandle = parentHandle;
        _insertAfterHandle = insertAfterHandle;
        _onDisposed = onDisposed;

        var createParams = new CreateParams
        {
            Caption = string.Empty,
            Parent = parentHandle,
            X = x,
            Y = y,
            Width = width,
            Height = height,
            Style = (parentHandle != IntPtr.Zero ? NativeMethods.WS_CHILD : NativeMethods.WS_POPUP)
                | NativeMethods.WS_VISIBLE
                | NativeMethods.WS_CLIPSIBLINGS
                | NativeMethods.WS_CLIPCHILDREN,
            ExStyle = NativeMethods.WS_EX_NOACTIVATE
                | NativeMethods.WS_EX_TOOLWINDOW
                | NativeMethods.WS_EX_NOPARENTNOTIFY,
        };

        CreateHandle(createParams);
        ApplyBounds(x, y, width, height);
    }

    public void UpdateBounds(int x, int y, int width, int height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        int clientX = x;
        int clientY = y;
        if (_parentHandle != IntPtr.Zero && NativeMethods.GetWindowRect(_parentHandle, out var parentRect))
        {
            clientX = x - parentRect.Left;
            clientY = y - parentRect.Top;
        }

        ApplyBounds(clientX, clientY, width, height);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }

        _onDisposed?.Invoke(this);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_ERASEBKGND)
        {
            if (Handle != IntPtr.Zero && NativeMethods.GetClientRect(Handle, out var rect))
            {
                IntPtr blackBrush = NativeMethods.GetStockObject(NativeMethods.BLACK_BRUSH);
                NativeMethods.FillRect(m.WParam, ref rect, blackBrush);
                m.Result = new IntPtr(1);
                return;
            }
        }
        else if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            m.Result = new IntPtr(NativeMethods.MA_NOACTIVATE);
            return;
        }

        base.WndProc(ref m);
    }

    private void ApplyBounds(int x, int y, int width, int height)
    {
        if (Handle == IntPtr.Zero || !NativeMethods.IsWindow(Handle))
        {
            return;
        }

        uint flags = NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW;
        IntPtr insertAfter = _insertAfterHandle;

        if (insertAfter == IntPtr.Zero || !NativeMethods.IsWindow(insertAfter))
        {
            insertAfter = IntPtr.Zero;
            flags |= NativeMethods.SWP_NOZORDER;
        }

        NativeMethods.SetWindowPos(Handle, insertAfter, x, y, width, height, flags);
    }
}
