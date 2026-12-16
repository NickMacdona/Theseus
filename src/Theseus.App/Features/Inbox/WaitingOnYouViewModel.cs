using Theseus.App.ViewModels;
using Theseus.Core.Inbox;

namespace Theseus.App.Features.Inbox;

/// <summary>The toolbar's count of what is waiting on the owner, the same number the Inbox tab shows. Hidden at zero.</summary>
public sealed class WaitingOnYouViewModel : ObservableObject
{
    private readonly InboxPanelViewModel _panel;
    private int _count;

    public WaitingOnYouViewModel(InboxPanelViewModel panel, Action openInbox)
    {
        ArgumentNullException.ThrowIfNull(panel);
        ArgumentNullException.ThrowIfNull(openInbox);

        _panel = panel;
        _count = panel.OpenCount;
        OpenCommand = new RelayCommand(_ => openInbox());
        panel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(InboxPanelViewModel.OpenCount))
            {
                Count = _panel.OpenCount;
            }
        };
    }

    public RelayCommand OpenCommand { get; }

    public string ToolTip => "Open the Inbox in the side area";

    public int Count
    {
        get => _count;
        private set
        {
            if (Set(ref _count, value))
            {
                Raise(nameof(Text));
                Raise(nameof(IsVisible));
            }
        }
    }

    public string Text => OwnerNoticeText.Waiting(_count);

    public bool IsVisible => _count > 0;
}
