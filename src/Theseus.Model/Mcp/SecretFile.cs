using System.Security.Cryptography;

namespace Theseus.Model.Mcp;

/// <summary>
/// A random secret kept in a file in Theseus's data folder, which only the Windows user can read. The file is the
/// boundary: a web page, another user or a service on the machine cannot read it.
/// </summary>
public sealed class SecretFile
{
    private const int Length = 32;

    private readonly string _path;

    /// <summary>Creates the file's reader and writer.</summary>
    public SecretFile(string path) => _path = path;

    /// <summary>The key in the file, or a new one written there when it is missing or unreadable.</summary>
    public byte[] ReadOrCreate()
    {
        try
        {
            byte[] key = Convert.FromHexString(File.ReadAllText(_path).Trim());

            if (key.Length == Length)
            {
                return key;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException)
        {
            // Missing or damaged: a new key means sessions launched before it need a restart, which is all it costs.
        }

        byte[] created = RandomNumberGenerator.GetBytes(Length);
        Write(Convert.ToHexStringLower(created));

        return created;
    }

    /// <summary>Writes a new secret over the old one and returns it.</summary>
    public string Renew()
    {
        string secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(Length));
        Write(secret);

        return secret;
    }

    private void Write(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, text);
    }
}
