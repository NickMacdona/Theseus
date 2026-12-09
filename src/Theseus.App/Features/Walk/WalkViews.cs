using Theseus.Core.Locks;
using Theseus.Core.Walk;

namespace Theseus.App.Features.Walk;

/// <summary>A card in a stage whose locks it neither holds nor waits for. A record, so an unchanged badge leaves the card untouched.</summary>
public sealed record StageLocksBadge(string Text)
{
    public const string NotHeld = "stage locks not held";
}

/// <summary>The current pass's case counts on a card in a stage.</summary>
public sealed record CaseCountsBadge(string Text, bool AnyFailed)
{
    public static CaseCountsBadge? For(WalkPass? pass)
    {
        if (pass is null || pass.Cases.Count == 0)
        {
            return null;
        }

        CaseCounts counts = pass.Counts;

        return new CaseCountsBadge($"cases {counts.Text}", counts.Failed > 0);
    }
}

public sealed record WalkLockRow(string Name, string State)
{
    public string Line => $"{Name}: {State}";

    public static WalkLockRow From(StageLockView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        string holder = view.HolderKey is { } key ? $"; held by {LockText.Card(key, view.HolderTitle ?? key)}" : "; free";
        string state = view.Hold switch
        {
            StageLockHold.Held => "held by this card",
            StageLockHold.Waiting => $"this card is number {view.Position} in the waiting list{holder}",
            _ => $"not held by this card{holder}",
        };

        return new WalkLockRow(view.Name, state);
    }
}

/// <param name="Earlier">The case's earlier results, one per line, oldest first; empty when it has none.</param>
public sealed record WalkCaseRow(string Name, string Result, bool IsFailed, string Note, string Evidence, string When, string Earlier)
{
    public string Heading => $"{Name}: {Result}";

    public bool HasNote => Note.Length > 0;

    public bool HasEvidence => Evidence.Length > 0;

    public bool HasEarlier => Earlier.Length > 0;

    public static WalkCaseRow From(WalkCase walkCase, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(walkCase);

        return new WalkCaseRow(
            walkCase.Name,
            ResultName(walkCase.Latest.Result),
            walkCase.Latest.Result == CaseResult.Failed,
            walkCase.Latest.Note ?? string.Empty,
            walkCase.Latest.Evidence ?? string.Empty,
            LockText.When(walkCase.Latest.RecordedUtc, nowUtc, zone),
            string.Join(Environment.NewLine, walkCase.Earlier.Select(record =>
                $"{ResultName(record.Result)} at {LockText.When(record.RecordedUtc, nowUtc, zone)}{(record.Note is { } note ? $": {note}" : string.Empty)}")));
    }

    private static string ResultName(CaseResult result) => WalkService.ResultNames[(int)result];
}

/// <param name="Cases">One line per case: its name and result.</param>
public sealed record WalkPastPassRow(string Header, string Cases)
{
    public static WalkPastPassRow From(WalkPass pass, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(pass);

        string ended = pass.EndedUtc is { } end ? $" to {LockText.When(end, nowUtc, zone)}" : string.Empty;
        string counts = pass.Cases.Count == 0 ? "no cases" : pass.Counts.Text;

        return new WalkPastPassRow(
            $"{pass.Stage}, {LockText.When(pass.StartedUtc, nowUtc, zone)}{ended}: {counts}",
            string.Join(Environment.NewLine, pass.Cases.Select(item => $"{item.Name}: {WalkService.ResultNames[(int)item.Latest.Result]}")));
    }
}
