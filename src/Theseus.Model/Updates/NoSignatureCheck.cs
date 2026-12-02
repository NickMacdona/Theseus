namespace Theseus.Model.Updates;

/// <summary>
/// Accepts every installer, so an update is checked against its release's checksum only. Releases are not signed yet,
/// so the signature check refused every update; it is off until CI signs them, and <see cref="AuthenticodeSignature"/>
/// is kept to take this one's place then (Nigel, 2026-12-02).
/// </summary>
public sealed class NoSignatureCheck : IInstallerSignature
{
    /// <inheritdoc />
    public string? Refusal(string path) => null;
}
