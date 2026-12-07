using System.Drawing;
using Plum.Core.Models;

namespace Plum.Core.Interfaces;

public interface ILibraryService
{
    IReadOnlyList<VideoItem> ScanFolder(string folderPath);
    Bitmap? TryGetThumbnail(string filePath, int width, int height);
}
