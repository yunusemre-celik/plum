using LiteWall.Core.Interfaces;

namespace LiteWall.Win32;

/// <summary>
/// Creates <see cref="LibMpvPlayer"/> instances bound to native monitor host windows.
/// </summary>
public sealed class LibMpvPlayerFactory : IVideoPlayerFactory
{
    public IVideoPlayer Create(IntPtr windowHandle)
    {
        return new LibMpvPlayer(windowHandle);
    }
}
