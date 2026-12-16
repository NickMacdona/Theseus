using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Proposals;
using Theseus.Tests.Inbox;

namespace Theseus.Tests.Proposals;

/// <summary>Proposals over real stores in a temp folder, a clock the test moves and a host that makes cards in memory.</summary>
internal sealed class ProposalBed : IDisposable
{
    public const string Proposer = "errors-card";
    public const string ProposerTitle = "Review the errors";
    public const string ProposerSession = "a1a1a1a1-1111-4222-8333-444455556666";
    public const string Other = "other-card";

    public ProposalBed()
    {
        Root = Path.Combine(Path.GetTempPath(), $"theseus-proposals-{Guid.NewGuid():N}");
        CardsRoot = Path.Combine(Root, "cards");
        Work = Path.Combine(Root, "work");
        Directory.CreateDirectory(CardsRoot);
        Directory.CreateDirectory(Work);
        Brief = Path.Combine(Work, "brief.md");
        File.WriteAllText(Brief, "# The bug\nWhat is wrong and where.");

        Clock = new MovableClock(new DateTimeOffset(2030, 1, 2, 9, 0, 0, TimeSpan.Zero));
        Kinds = new MessageKinds();

        foreach (MessageKindInfo kind in ProposalText.Kinds)
        {
            Kinds.Register(kind);
        }

        Mailbox = new FileSessionMailbox(Path.Combine(Root, "mailbox"), Kinds);
        Data = new CardDataStore(CardsRoot);
        Log = new CardLog(CardsRoot);
        Store = new ProposalStore(Data, CardsRoot);
        Host = new FakeHost(this);
        Cards.Add(Card(Proposer, ProposerTitle, ProposerSession));
        Cards.Add(Card(Other, "Other work", null));
        Service = new ProposalService(Store, () => [.. Cards], Host, Log, Mailbox, Kinds, Clock, CardsRoot,
            card => Handovers.GetValueOrDefault(card.Key) ?? Path.Combine(card.WorkingDirectory, $"HANDOFF-{card.Key}.md"));
    }

    public string Root { get; }

    public string CardsRoot { get; }

    public string Work { get; }

    public string Brief { get; }

    public MovableClock Clock { get; }

    public MessageKinds Kinds { get; }

    public FileSessionMailbox Mailbox { get; }

    public CardDataStore Data { get; }

    public CardLog Log { get; }

    public ProposalStore Store { get; }

    public FakeHost Host { get; }

    public List<Workstream> Cards { get; } = [];

    public Dictionary<string, string> Handovers { get; } = new(StringComparer.OrdinalIgnoreCase);

    public ProposalService Service { get; }

    public Workstream Card(string key, string title, string? sessionId, bool archived = false) =>
        new(key, title, "#208DD7", false, Work, [Path.Combine(Root, "shared")], "Carry on.", 0, "Doing", false, false, archived,
            sessionId, [], null, DateTimeOffset.UnixEpoch)
        {
            Area = "Work",
        };

    public void Replace(Workstream card)
    {
        Cards.RemoveAll(known => known.Key == card.Key);
        Cards.Add(card);
    }

    public ProposalRequest Request(
        string? title = "Fix the null total",
        string? opening = "Fix the null total in the importer. Start with the brief.",
        string? brief = null,
        IReadOnlyList<string>? criteria = null,
        string? kind = "fresh",
        string? issue = null,
        bool wait = false,
        string? reportBack = null,
        string card = Proposer,
        bool noBrief = false,
        bool noCriteria = false) =>
        new(card, ProposerSession, title, opening, noBrief ? null : brief ?? Brief, noCriteria ? null : criteria ?? ["The importer test passes."],
            kind, issue, wait, reportBack);

    public async Task<Proposal> ProposeAsync(string title = "Fix the null total", string kind = "fresh", string card = Proposer,
        bool wait = false, string? reportBack = null, string? issue = null)
    {
        ProposalOutcome outcome = await Service.ProposeAsync(
            Request(title: title, kind: kind, card: card, wait: wait, reportBack: reportBack, issue: issue), CancellationToken.None);

        Assert.That(outcome.Refusal, Is.Null);

        return outcome.Proposal!;
    }

    /// <summary>Proposes from a card and approves it without starting, returning the made card's key.</summary>
    public async Task<string> ApprovedAsync(string title, string card = Proposer)
    {
        Proposal proposal = await ProposeAsync(title, card: card);
        ApprovalOutcome outcome = await Service.ApproveAsync(card, proposal.Id, new ApprovalChoices(StartNow: false), CancellationToken.None);

        Assert.That(outcome.Refusal, Is.Null);

        return outcome.Proposal!.MadeCardKey!;
    }

    public async Task<Proposal> StoredAsync(string id, string card = Proposer) =>
        (await Store.ReadAsync(card, CancellationToken.None)).Proposals.Single(proposal => proposal.Id == id);

    public async Task<IReadOnlyList<CardLogEntry>> LogAsync(string card = Proposer)
    {
        List<CardLogEntry> entries = [];

        await foreach (CardLogEntry entry in Log.ReadAsync(card, CancellationToken.None))
        {
            entries.Add(entry);
        }

        return entries;
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    /// <summary>Makes a card in memory the way the board would, and records every step asked of it.</summary>
    internal sealed class FakeHost(ProposalBed bed) : IProposalHost
    {
        public List<ProposedCard> Created { get; } = [];

        public List<(string Proposer, string Made)> Linked { get; } = [];

        public List<string> StartedFresh { get; } = [];

        public List<(string Proposer, string Made, string Opening)> StartedFork { get; } = [];

        /// <summary>The states of the proposer's proposals at the moment a card was asked for.</summary>
        public List<ProposalState> StatesAtCreation { get; } = [];

        public Exception? CreateFailure { get; set; }

        public string? LinkProblem { get; set; }

        public string? StartProblem { get; set; }

        public async Task<Workstream> CreateCardAsync(ProposedCard card, CancellationToken cancellationToken)
        {
            StatesAtCreation.AddRange((await bed.Store.ReadAsync(Proposer, cancellationToken)).Proposals.Select(proposal => proposal.State));

            if (CreateFailure is { } failure)
            {
                throw failure;
            }

            Created.Add(card);

            Workstream made = new(WorkstreamKey.Unique(card.Title, [.. bed.Cards.Select(known => known.Key)]), card.Title, "#3A7D44", false,
                card.WorkingDirectory, card.AddDirectories, card.Opening, 0, card.Stage ?? string.Empty, false, false, false, null,
                card.Issue is { } issue ? [issue] : [], null, bed.Clock.UtcNow)
            {
                Area = card.Area,
            };

            bed.Cards.Add(made);

            return made;
        }

        public Task<string?> LinkAsync(Proposal proposal, Workstream proposer, Workstream made, CancellationToken cancellationToken)
        {
            Linked.Add((proposer.Key, made.Key));

            return Task.FromResult(LinkProblem);
        }

        public Task<string?> StartFreshAsync(Workstream made, CancellationToken cancellationToken)
        {
            StartedFresh.Add(made.Key);

            return Task.FromResult(StartProblem);
        }

        public Task<string?> StartForkAsync(Workstream proposer, Workstream made, string opening, CancellationToken cancellationToken)
        {
            StartedFork.Add((proposer.Key, made.Key, opening));

            return Task.FromResult(StartProblem);
        }
    }
}
