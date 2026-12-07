namespace LiteWall.Core.Models;

public sealed record VideoItem(
    string FilePath,
    string FileName,
    string Extension,
    long FileSizeBytes);
