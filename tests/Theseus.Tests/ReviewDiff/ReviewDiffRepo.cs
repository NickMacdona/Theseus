namespace Theseus.Tests.ReviewDiff;

internal static class ReviewDiffRepo
{
    /// <summary>Writes a file under a repository, making its folders, with the text exactly as given.</summary>
    public static void Write(string repository, string file, string text)
    {
        string path = Path.Combine(repository, file.Replace('/', Path.DirectorySeparatorChar));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
