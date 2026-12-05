namespace Theseus.Model.Updates;

/// <summary>Whether a downloaded installer is signed by the publisher Theseus expects, checked before it runs elevated.</summary>
public interface IInstallerSignature
{
    /// <summary>Why the file at this path must not be installed, in plain words, or null when its signature is good.</summary>
    string? Refusal(string path);
}
