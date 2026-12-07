using System.Runtime.InteropServices;

namespace LiteWall.Win32;

/// <summary>
/// Direct P/Invoke bindings for libmpv-2.dll (x64, Cdecl) with UTF-8 string marshaling.
/// </summary>
internal static class LibMpvInterop
{
    private const string LibraryName = "libmpv-2.dll";

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_create")]
    internal static extern IntPtr mpv_create();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_initialize")]
    internal static extern int mpv_initialize(IntPtr ctx);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_terminate_destroy")]
    internal static extern void mpv_terminate_destroy(IntPtr ctx);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_set_option_string")]
    internal static extern int mpv_set_option_string(
        IntPtr ctx,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string data);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_set_property_string")]
    internal static extern int mpv_set_property_string(
        IntPtr ctx,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string data);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_command")]
    internal static extern int mpv_command(IntPtr ctx, IntPtr args);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_error_string")]
    internal static extern IntPtr mpv_error_string(int error);

    /// <summary>
    /// Converts a libmpv error code to a managed string without freeing the static native buffer.
    /// </summary>
    internal static string GetErrorString(int error)
    {
        IntPtr ptr = mpv_error_string(error);
        return ptr == IntPtr.Zero ? $"Unknown mpv error ({error})" : Marshal.PtrToStringUTF8(ptr) ?? $"Unknown mpv error ({error})";
    }

    /// <summary>
    /// Invokes mpv_command with a NULL-terminated array of UTF-8 encoded string arguments.
    /// </summary>
    internal static int Command(IntPtr ctx, params string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        IntPtr[] nativeStrings = new IntPtr[args.Length + 1];
        IntPtr arrayPtr = IntPtr.Zero;

        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                nativeStrings[i] = Marshal.StringToCoTaskMemUTF8(args[i]);
            }

            nativeStrings[args.Length] = IntPtr.Zero;

            arrayPtr = Marshal.AllocCoTaskMem(nativeStrings.Length * IntPtr.Size);
            Marshal.Copy(nativeStrings, 0, arrayPtr, nativeStrings.Length);

            return mpv_command(ctx, arrayPtr);
        }
        finally
        {
            if (arrayPtr != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(arrayPtr);
            }

            for (int i = 0; i < args.Length; i++)
            {
                if (nativeStrings[i] != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(nativeStrings[i]);
                }
            }
        }
    }
}
