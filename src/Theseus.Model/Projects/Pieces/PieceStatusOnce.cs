namespace Theseus.Model.Projects;

/// <summary>
/// A piece's status, worked out on the first read and kept for that piece. A copy made with <c>with</c> shares this
/// object but is a different piece, so it works out its own. It takes no part in a piece's equality.
/// </summary>
public sealed class PieceStatusOnce
{
    private Worked? _worked;

    /// <summary>The piece's status, worked out once.</summary>
    public PieceStatus For(PieceOfWork piece)
    {
        Worked? worked = _worked;

        if (worked is null || !ReferenceEquals(worked.Piece, piece))
        {
            worked = new Worked(piece, PieceStatus.For(piece));
            _worked = worked;
        }

        return worked.Status;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is PieceStatusOnce;

    /// <inheritdoc />
    public override int GetHashCode() => 0;

    private sealed record Worked(PieceOfWork Piece, PieceStatus Status);
}
