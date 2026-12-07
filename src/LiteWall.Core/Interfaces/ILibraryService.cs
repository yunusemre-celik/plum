using System.Drawing;
using LiteWall.Core.Models;

namespace LiteWall.Core.Interfaces;

public interface ILibraryService
{
    IReadOnlyList<VideoItem> ScanFolder(string folderPath);
    Bitmap? TryGetThumbnail(string filePath, int width, int height);
}
