using System.Windows;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Features;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Notes;
using Theseus.Core.Persistence;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;
using Theseus.Core.Settings;

namespace Theseus.App.Features.Notes;

/// <summary>Notes between cards: the tools sessions use to send and read them, and the drawer section the owner uses.</summary>
internal sealed class NotesModule : IFeatureModule
{
    public const int SectionOrder = 10;

    public string Name => "Notes";

    public void Register(FeatureRegistry registry)
    {
        TheseusPaths paths = registry.Service<TheseusPaths>();
        ISystemClock clock = registry.Service<ISystemClock>();
        ISessionMailbox mailbox = registry.Service<ISessionMailbox>();
        ICardLog log = registry.Service<ICardLog>();
        IRefreshRequests refresh = registry.Service<IRefreshRequests>();
        PlanWorkstreams workstreams = new(registry.Service<IPlanStore>(), new BoardStore(paths.BoardFile), registry.Service<ISettingsStore>());
        SessionRegistryReader sessions = new(paths.SessionsDirectory, new ProcessProbe());

        ICardDirectory directory = new BoardCardDirectory(workstreams.Read, () => sessions.Read().Live);
        NoteSender sender = new(mailbox, registry.Service<MessageKinds>(), log, paths.CardsRoot, () => clock.UtcNow);
        NoteHistory history = new(log, mailbox);

        registry.Add(NoteMessages.Info);

        foreach (IMcpTool tool in NoteTools.Create(directory, sender, history, refresh))
        {
            registry.Add(tool);
        }

        NoteThread thread = new(directory, history);
        NotesSectionViewModel section = new(thread,
            (key, text, cancellationToken) => sender.SendAsync(null, new NoteCard(key, key, string.Empty, null, false, null,
                CardSessionState.None), text, cancellationToken),
            refresh);
        DetailDrawerViewModel drawer = registry.Service<DetailDrawerViewModel>();

        drawer.PropertyChanged += async (_, change) =>
        {
            if (change.PropertyName == nameof(DetailDrawerViewModel.Key))
            {
                await section.ShowAsync(drawer.Key);
            }
        };

        registry.Add<IRefreshParticipant>(new NotesParticipant(thread, section));
        registry.Add<ResourceDictionary>(new NotesResources());
        registry.Add(new DrawerSectionRegistration("Notes", SectionOrder, section));
    }
}
