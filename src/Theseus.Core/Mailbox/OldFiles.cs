namespace Theseus.Core.Mailbox;

internal static class OldFiles
{
    public static int Delete(string directory, DateTimeOffset now, TimeSpan retention)
    {
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        int deleted = 0;

        foreach (string path in Directory.EnumerateFiles(directory))
        {
            if (now - File.GetLastWriteTimeUtc(path) > retention)
            {
                File.Delete(path);
                deleted++;
            }
        }

        return deleted;
    }
}
