namespace Theseus.Model.Proposals;

/// <summary>
/// The project a proposing card is in, as <see cref="ProposalCheck"/> needs it (1.4c, Nigel, 2026-11-29): a project card's
/// brief belongs in the project's records folder, and a branch off the project's primary branch is authorised by the
/// owner's grant, so neither is worth a warning there.
/// </summary>
/// <param name="RecordsFolder">The project home's <c>work</c> folder, holding one records folder per card.</param>
/// <param name="GrantedPrimary">
/// The primary branch the owner granted the project's branch rules for, or null when he has granted none.
/// </param>
public sealed record ProposalProject(string RecordsFolder, string? GrantedPrimary);
