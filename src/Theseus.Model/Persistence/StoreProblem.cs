namespace Theseus.Model.Persistence;

/// <summary>One store whose file could not be read or written, as the board's notice shows it.</summary>
/// <param name="File">The store's file, which offers the ways out.</param>
/// <param name="Kind">Whether it could not be read or could not be saved.</param>
/// <param name="Detail">What happened, in plain words.</param>
public sealed record StoreProblem(GuardedFile File, StoreProblemKind Kind, string Detail);
