using LiteWall.Core.Services;
using Xunit;

namespace LiteWall.Tests;

public sealed class LibraryServiceTests : IDisposable
{
    private readonly string _tempDir;

    public LibraryServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "LiteWall_LibraryTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup failures in temp folder
        }
    }

    [Fact]
    public void ScanFolder_FiltersToSupportedVideoExtensionsAndSortsByName()
    {
        File.WriteAllText(Path.Combine(_tempDir, "zebra.mp4"), "dummy");
        File.WriteAllText(Path.Combine(_tempDir, "alpha.MKV"), "dummy");
        File.WriteAllText(Path.Combine(_tempDir, "middle.webm"), "dummy");
        File.WriteAllText(Path.Combine(_tempDir, "notes.txt"), "ignore");
        File.WriteAllText(Path.Combine(_tempDir, "cover.jpg"), "ignore");

        var service = new LibraryService();

        var items = service.ScanFolder(_tempDir);

        Assert.Equal(3, items.Count);
        Assert.Equal("alpha.MKV", items[0].FileName);
        Assert.Equal("middle.webm", items[1].FileName);
        Assert.Equal("zebra.mp4", items[2].FileName);
    }

    [Fact]
    public void ScanFolder_WhenFolderMissing_ReturnsEmptyList()
    {
        var missingDir = Path.Combine(_tempDir, "does-not-exist");
        var service = new LibraryService();

        var items = service.ScanFolder(missingDir);

        Assert.NotNull(items);
        Assert.Empty(items);
    }

    [Fact]
    public void TryGetThumbnail_WhenFileUnsupportedOrMissing_ReturnsNullWithoutThrowing()
    {
        var txtPath = Path.Combine(_tempDir, "readme.txt");
        File.WriteAllText(txtPath, "hello");

        var emptyMkvPath = Path.Combine(_tempDir, "empty.mkv");
        File.WriteAllBytes(emptyMkvPath, Array.Empty<byte>());

        var missingPath = Path.Combine(_tempDir, "missing.mp4");

        var service = new LibraryService();

        using var missingThumb = service.TryGetThumbnail(missingPath, 240, 135);
        using var txtThumb = service.TryGetThumbnail(txtPath, 240, 135);
        using var emptyMkvThumb = service.TryGetThumbnail(emptyMkvPath, 240, 135);

        Assert.Null(missingThumb);
        Assert.Null(txtThumb);
        Assert.Null(emptyMkvThumb);
    }
}
