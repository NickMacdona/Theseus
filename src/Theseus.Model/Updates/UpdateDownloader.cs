using Theseus.Model.Diagnostics;

namespace Theseus.Model.Updates;

/// <summary>
/// Fetches a release's installer and checks it against the release's SHA256SUMS.txt and its Authenticode
/// signature before anything runs it. An installer that cannot be checked is refused rather than trusted: the MSI runs
/// elevated, so a damaged or substituted file is the one thing this must not hand to msiexec.
/// </summary>
public static class UpdateDownloader
{
    /// <summary>Downloads and verifies the installer into a folder, returning its path.</summary>
    /// <param name="signature">Whether the installer is signed by the expected publisher; a refused file is deleted.</param>
    /// <param name="progress">How far the installer's download has got, from 0 to 1, or null while its size is unknown.</param>
    /// <exception cref="InvalidDataException">
    /// The release has no checksum for it, the file does not match, or it is not signed by the expected publisher.
    /// </exception>
    public static async Task<string> FetchAsync(IReleaseFeed feed, AvailableRelease release, string directory,
        IInstallerSignature signature, CancellationToken cancellationToken, IProgress<double?>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(feed);
        ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(signature);

        if (release.Checksums is null)
        {
            throw new InvalidDataException($"Release {release.Version} carries no {GitHubReleaseFeed.ChecksumsAsset}, so its installer cannot be checked.");
        }

        string sums = System.Text.Encoding.ASCII.GetString(await feed.DownloadAsync(release.Checksums, cancellationToken));

        if (Sha256Sums.HashFor(sums, GitHubReleaseFeed.InstallerAsset) is not { } expected)
        {
            throw new InvalidDataException($"{GitHubReleaseFeed.ChecksumsAsset} for {release.Version} lists no {GitHubReleaseFeed.InstallerAsset}.");
        }

        byte[] installer = await feed.DownloadAsync(release.Installer, progress, cancellationToken);

        if (!Sha256Sums.Matches(installer, expected))
        {
            throw new InvalidDataException($"The downloaded installer for {release.Version} does not match its published SHA-256.");
        }

        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"Theseus-{release.Version}.msi");
        await File.WriteAllBytesAsync(path, installer, cancellationToken);

        if (signature.Refusal(path) is { } refusal)
        {
            File.Delete(path);
            TheseusLog.Warning("Refused the installer for Theseus {Version}: {Refusal}", release.Version, refusal);

            throw new InvalidDataException(refusal);
        }

        TheseusLog.Information("Downloaded and verified Theseus {Version} to {Path} (SHA-256 {Hash})",
            release.Version, path, expected);

        return path;
    }
}
