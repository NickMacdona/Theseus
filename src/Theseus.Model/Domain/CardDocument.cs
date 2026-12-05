namespace Theseus.Model.Domain;

/// <summary>
/// The one mapping between a card and what is stored for it: its plan file, which the sessions write, and its entry in
/// the board's file, which the board writes. The plan file wins on the fields it owns, because a session that has just
/// written one knows more about the work than yesterday's board does.
/// </summary>
public sealed class CardDocument
{
    /// <summary>The card a plan and its board entry describe; with no entry, the card a new plan starts as.</summary>
    public Workstream Read(string key, SessionPlan plan, WorkstreamSidecar? sidecar)
    {
        ArgumentNullException.ThrowIfNull(plan);

        return new Workstream(
            Key: key,
            Title: plan.Title,
            ColorHex: plan.Color,
            ColorIsManual: sidecar?.ColorIsManual ?? true,
            WorkingDirectory: plan.Cwd,
            AddDirectories: plan.AddDirs,
            Prompt: plan.Prompt,
            BoardOrder: sidecar?.Order ?? plan.Order,
            Column: sidecar?.Column ?? string.Empty,
            IsBlocked: sidecar?.IsBlocked ?? false,
            ReopenTomorrow: sidecar?.ReopenTomorrow ?? true,
            IsArchived: sidecar?.IsArchived ?? false,
            LastSessionId: plan.ResumeSessionId ?? sidecar?.LastSessionId,
            JiraKeys: JiraKeySelection.Visible(
                plan.JiraKeys, plan.Prompt, sidecar?.JiraKeys, sidecar?.RemovedJiraKeys),
            StatusDocumentPath: sidecar?.StatusDocumentPath,
            PlanWrittenUtc: WorkstreamAssembler.ParseWrittenAt(plan.WrittenAt))
        {
            RemovedJiraKeys = sidecar?.RemovedJiraKeys ?? [],
            WindowGroup = sidecar?.WindowGroup,
            Area = sidecar?.Area,
            EveryStartPrompt = sidecar?.EveryStartPrompt,
            Role = sidecar?.Role ?? WorkstreamRole.None,
            ChecksFor = sidecar?.ChecksFor,
            Tags = sidecar?.Tags ?? [],
            RunMode = sidecar?.RunMode,
            Breaker = sidecar?.Breaker,
            BreakerResetUtc = sidecar?.BreakerResetUtc,
        }.WithHold(sidecar is { IsPaused: true } ? new CardHold(sidecar.PausedBy, sidecar.PauseReason, sidecar.PausedUtc) : null);
    }

    /// <summary>
    /// The board's entry for a card, in the stage and with the keys the board shows it with, kept on top of the entry
    /// already stored for it when there is one, so what only the entry holds survives.
    /// </summary>
    public WorkstreamSidecar Write(
        Workstream card, string column, IReadOnlyList<string> jiraKeys, WorkstreamSidecar? stored, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(jiraKeys);

        WorkstreamSidecar entry = stored ?? new WorkstreamSidecar(card.Key, column, card.IsBlocked, card.IsArchived,
            card.ColorIsManual, card.ReopenTomorrow, jiraKeys, card.StatusDocumentPath, card.LastSessionId, now, now);

        return entry with
        {
            Column = column,
            ColorIsManual = card.ColorIsManual,
            IsBlocked = card.IsBlocked,
            IsArchived = card.IsArchived,
            IsPaused = card.IsPaused,
            PausedBy = card.PausedBy,
            PauseReason = card.PauseReason,
            PausedUtc = card.PausedUtc,
            ReopenTomorrow = card.ReopenTomorrow,
            JiraKeys = jiraKeys,
            RemovedJiraKeys = card.RemovedJiraKeys,
            WindowGroup = card.WindowGroup,
            Area = card.Area,
            StatusDocumentPath = card.StatusDocumentPath,
            LastSessionId = card.LastSessionId,
            EveryStartPrompt = card.EveryStartPrompt,
            Role = card.Role,
            ChecksFor = card.ChecksFor,
            Tags = card.Tags,
            RunMode = card.RunMode,
            Breaker = card.Breaker,
            BreakerResetUtc = card.BreakerResetUtc,
            Order = card.BoardOrder,
            UpdatedUtc = now,
        };
    }
}
