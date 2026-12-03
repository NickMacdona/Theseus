namespace Theseus.Model.Persistence;

/// <summary>
/// A file's length and last write time: for an append-only file, two equal stamps mean nothing was written between
/// them, so what was read at the first can be used again.
/// </summary>
/// <param name="Length">The length in bytes, or -1 when the file is not there.</param>
/// <param name="LastWriteUtc">When it was last written.</param>
public readonly record struct FileStamp(long Length, DateTime LastWriteUtc);
