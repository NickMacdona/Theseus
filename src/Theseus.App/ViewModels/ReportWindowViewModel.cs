using System.IO;
using Theseus.Model.Markdown;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// The Report window: a report drawn as Markdown, read off the window's thread. Accept is offered only once the user has
/// scrolled to its end; Send back needs his reason, which goes to the card as its next instruction.
/// </summary>
public sealed class ReportWindowViewModel : ObservableObject
{
    private readonly Func<string, string?> _accept;
    private readonly Func<string, string, SendBackOutcome> _sendBack;
    private readonly Action<string> _openInEditor;
    private IReadOnlyList<MarkdownBlock> _blocks = [];
    private bool _isLoaded;
    private bool _hasReadToEnd;
    private bool _isDecided;
    private bool _isSendingBack;
    private string _reason = string.Empty;
    private string _notice = string.Empty;
    private bool _namesNoCriteria;
    private int _diagramsWaiting;

    /// <summary>Creates the window's model.</summary>
    /// <param name="report">The report.</param>
    /// <param name="accept">Accepts the report by its link; why not, or null when accepted.</param>
    /// <param name="sendBack">Sends the report back by its link with the user's reason; what was done, for the notice.</param>
    /// <param name="openInEditor">Opens a file in its editor.</param>
    public ReportWindowViewModel(ReportToRead report, Func<string, string?> accept, Func<string, string, SendBackOutcome> sendBack, Action<string> openInEditor)
    {
        Report = report ?? throw new ArgumentNullException(nameof(report));
        _accept = accept;
        _sendBack = sendBack;
        _openInEditor = openInEditor;
        AcceptCommand = new Command(_ => Accept(), _ => CanAccept, this);
        AskSendBackCommand = new Command(_ => IsSendingBack = true, _ => CanDecide && !_isSendingBack, this);
        SendBackCommand = new Command(_ => SendBack(), _ => _isSendingBack && CanDecide && !string.IsNullOrWhiteSpace(_reason), this);
        CancelSendBackCommand = new Command(_ =>
        {
            IsSendingBack = false;
            Reason = string.Empty;
        }, _ => _isSendingBack, this);
        OpenInEditorCommand = new Command(_ => _openInEditor(report.Document), _ => File.Exists(report.Document), this);
        SaveAsPdfCommand = new Theseus.ViewModels.Primitives.AsyncCommand(_ => SavePdfAsync(), failed => Notice = $"The PDF was not saved: {failed.Message}",
            _ => SaveAsPdf is not null && _isLoaded, this);
    }

    /// <summary>Saves the document as PDF beside it and returns the PDF's path; null where the window offers no PDF.</summary>
    public Func<Task<string>>? SaveAsPdf { get; init; }

    /// <summary>Whether Save as PDF is offered.</summary>
    public bool HasSaveAsPdf => SaveAsPdf is not null;

    /// <summary>Saves the document as PDF.</summary>
    public Theseus.ViewModels.Primitives.AsyncCommand SaveAsPdfCommand { get; }

    /// <summary>The report shown.</summary>
    public ReportToRead Report { get; }

    /// <summary>The window's title: the card's name.</summary>
    public string Title => Report.CardTitle;

    /// <summary>The report's full path, to be copied.</summary>
    public string Path => Report.Document;

    /// <summary>The report's blocks once read; empty until then.</summary>
    public IReadOnlyList<MarkdownBlock> Blocks => _blocks;

    /// <summary>Each step's review and tests, above an objective's finished report.</summary>
    public string Checks => string.Join(Environment.NewLine, Report.Checks);

    /// <summary>Whether there are checks to show.</summary>
    public bool HasChecks => Report.Checks.Count > 0;

    /// <summary>Said before Accept when accepting would tick nothing, since its <c>Delivers:</c> line names no criterion.</summary>
    public const string NoCriteriaWarning = "This report names no criteria, so accepting it ticks nothing.";

    /// <summary>Whether it is an objective's finished report whose <c>Delivers:</c> line names no criterion.</summary>
    public bool NamesNoCriteria
    {
        get => _namesNoCriteria;
        private set => Set(ref _namesNoCriteria, value);
    }

    /// <summary>Whether the report has been read from disk.</summary>
    public bool IsLoaded
    {
        get => _isLoaded;
        private set => Set(ref _isLoaded, value);
    }

    /// <summary>Whether the user has had the report's end on screen; a report that fits counts as read once shown.</summary>
    public bool HasReadToEnd
    {
        get => _hasReadToEnd;
        set
        {
            if (Set(ref _hasReadToEnd, _hasReadToEnd || value))
            {
                Raise(nameof(FootLine));
            }
        }
    }

    /// <summary>
    /// How many of the report's diagrams are not yet drawn or shown as code. While any are, its end does not count as
    /// reached, since a drawn diagram moves the end.
    /// </summary>
    public int DiagramsWaiting
    {
        get => _diagramsWaiting;
        set
        {
            if (Set(ref _diagramsWaiting, Math.Max(0, value)))
            {
                Raise(nameof(FootLine));
                Raise(nameof(CanAccept));
            }
        }
    }

    /// <summary>Whether Accept and Send back are offered: the user decides this report, and has not yet.</summary>
    public bool CanDecide => Report.IsDecidedHere && !_isDecided;

    /// <summary>Whether Accept can be pressed: offered, read to the end, and not sending it back.</summary>
    public bool CanAccept => CanDecide && _isLoaded && _hasReadToEnd && _diagramsWaiting == 0 && !_isSendingBack;

    /// <summary>The line at the foot: why Accept waits, or who decides this report.</summary>
    public string FootLine => !Report.IsDecidedHere
        ? Report.Gate!
        : _isDecided || (_hasReadToEnd && _diagramsWaiting == 0)
            ? string.Empty
            : _diagramsWaiting > 0
                ? "Accept waits for the diagrams to draw"
                : "Scroll to the end to accept";

    /// <summary>Whether the reason box shows.</summary>
    public bool IsSendingBack
    {
        get => _isSendingBack;
        private set => Set(ref _isSendingBack, value);
    }

    /// <summary>Why the user sends it back; required, and given to the card.</summary>
    public string Reason
    {
        get => _reason;
        set => Set(ref _reason, value ?? string.Empty);
    }

    /// <summary>What was done, or why not.</summary>
    public string Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    /// <summary>Accepts the report.</summary>
    public Command AcceptCommand { get; }

    /// <summary>Shows the reason box.</summary>
    public Command AskSendBackCommand { get; }

    /// <summary>Sends the report back with the reason.</summary>
    public Command SendBackCommand { get; }

    /// <summary>Puts the reason box away.</summary>
    public Command CancelSendBackCommand { get; }

    /// <summary>Opens the report in its editor.</summary>
    public Command OpenInEditorCommand { get; }

    /// <summary>Reads and parses the report off the calling thread, then shows it.</summary>
    /// <param name="read">Reads a file's text; null when it cannot be read.</param>
    public async Task LoadAsync(Func<string, string?> read)
    {
        ArgumentNullException.ThrowIfNull(read);

        string path = Report.Document;
        (IReadOnlyList<MarkdownBlock> blocks, bool namesNone) = await Task.Run(() =>
        {
            string? text = read(path);

            return (MarkdownParser.Blocks(text ?? $"*The report cannot be read: {path}*"),
                text is not null && new DeliveredCriteria(text).Criteria.Count == 0);
        }).ConfigureAwait(true);
        _blocks = blocks;
        NamesNoCriteria = Report.TicksCriteria && namesNone;
        IsLoaded = true;
        Raise(nameof(Blocks));
        Raise(nameof(CanAccept));
    }

    private async Task SavePdfAsync()
    {
        Notice = "Saving as PDF…";

        try
        {
            string path = await SaveAsPdf!().ConfigureAwait(true);
            Notice = $"Saved as PDF: {path}";
        }
        catch (PdfPrintingUnavailableException refused)
        {
            Notice = $"The PDF was not saved: {refused.Message}";
        }
    }

    private void Accept()
    {
        if (_accept(Report.LinkId) is { } refusal)
        {
            Notice = refusal;

            return;
        }

        Decided("Accepted.");
    }

    private void SendBack()
    {
        SendBackOutcome outcome = _sendBack(Report.LinkId, _reason.Trim());
        IsSendingBack = false;

        if (outcome.Refusal is { } refusal)
        {
            Notice = refusal;

            return;
        }

        Decided($"Sent back. {outcome.Told}");
    }

    private void Decided(string notice)
    {
        _isDecided = true;
        Notice = notice;
        Raise(nameof(CanDecide));
        Raise(nameof(CanAccept));
        Raise(nameof(FootLine));
    }
}
