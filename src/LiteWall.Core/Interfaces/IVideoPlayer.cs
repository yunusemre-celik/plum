using LiteWall.Core.Models;

namespace LiteWall.Core.Interfaces;

public interface IVideoPlayer : IDisposable
{
    bool IsPaused { get; }
    void Load(string filePath);
    void SetPaused(bool paused);
    void SetMuted(bool muted);
    void SetVolume(int volume);
    void SetScaleMode(ScaleMode mode);
}

public interface IVideoPlayerFactory
{
    IVideoPlayer Create(IntPtr windowHandle);
}
