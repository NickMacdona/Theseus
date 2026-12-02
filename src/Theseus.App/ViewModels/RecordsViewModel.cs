using System.IO;
using System.Windows.Input;
using Theseus.Model.Projects;
using Theseus.ViewModels.Primitives;

namespace Theseus.App.ViewModels;

/// <summary>
/// The Records window of a piece of work (Nigel, 2026-11-22): its documents one row per stage, each with
/// its purpose in plain words and its state, and the chosen one shown formatted. The folder itself is a small link at the
/// foot, one click further: Theseus's own screen first, the raw file second.
/// </summary>
public sealed class RecordsViewModel : ObservableObject
{
    private RecordEntry? _selected;
    private string _text = string.Empty;
    private bool _isSource;

    /// <summary>Opens the records of a piece, the given stage's document chosen when there is one.</summary>
    public RecordsViewModel(PieceOfWork piece, string? stage, Action<string> openPath)
    {
        ArgumentNullException.ThrowIfNull(piece);
        ArgumentNullException.ThrowIfNull(openPath);

        Title = $"Records of {piece.Title}";
        Entries = PieceRecords.For(piece);
        NoneText = PieceRecords.NoneText(piece);
        var folder = piece.RecordsFolder;
        OpenFolderCommand = new Command(_ => openPath(folder!), _ => folder is not null && Directory.Exists(folder), this);
        OpenInEditorCommand = new Command(_ => openPath(_selected!.File!), _ => _selected?.HasFile == true, this);
        PreviewCommand = new Command(_ => IsSource = false);
        SourceCommand = new Command(_ => IsSource = true);
        Selected = Entries.FirstOrDefault(entry => entry.Stage == stage && entry.HasFile) ?? Entries.FirstOrDefault(entry => entry.HasFile);
    }

    /// <summary>
    /// Shows one document on its own, such as a proposal's brief: Theseus's own Markdown view rather than whatever editor
    /// the file type opens in (Nigel, 2026-11-22).
    /// </summary>
    public RecordsViewModel(string title, RecordEntry document, Action<string> openPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(openPath);

        Title = title;
        Entries = [document];
        var folder = document.File is { } file ? Path.GetDirectoryName(file) : null;
        OpenFolderCommand = new Command(_ => openPath(folder!), _ => folder is not null && Directory.Exists(folder), this);
        OpenInEditorCommand = new Command(_ => openPath(_selected!.File!), _ => _selected?.HasFile == true, this);
        PreviewCommand = new Command(_ => IsSource = false);
        SourceCommand = new Command(_ => IsSource = true);
        Selected = document;
    }

    /// <summary>"Records of &lt;piece title&gt;".</summary>
    public string Title { get; }

    /// <summary>Its rows, in stage order.</summary>
    public IReadOnlyList<RecordEntry> Entries { get; }

    /// <summary>What it says when there is nothing to show, or null.</summary>
    public string? NoneText { get; }

    /// <summary>Whether it has something to say instead of documents.</summary>
    public bool HasNone => NoneText is not null;

    /// <summary>The row whose document is shown.</summary>
    public RecordEntry? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                Text = Read(value);
            }
        }
    }

    /// <summary>The shown document's Markdown, rendered by the window.</summary>
    public string Text
    {
        get => _text;
        private set => Set(ref _text, value);
    }

    /// <summary>Whether the document shows as its Markdown source rather than drawn.</summary>
    public bool IsSource
    {
        get => _isSource;
        set
        {
            if (Set(ref _isSource, value))
            {
                Raise(nameof(IsPreview));
            }
        }
    }

    /// <summary>Whether it is drawn.</summary>
    public bool IsPreview => !_isSource;

    /// <summary>Shows it drawn.</summary>
    public ICommand PreviewCommand { get; }

    /// <summary>Shows its Markdown.</summary>
    public ICommand SourceCommand { get; }

    /// <summary>The small link at the foot: the folder in Explorer.</summary>
    public ICommand OpenFolderCommand { get; }

    /// <summary>The shown document in the editor.</summary>
    public ICommand OpenInEditorCommand { get; }

    private static string Read(RecordEntry? entry)
    {
        if (entry?.File is not { } file)
        {
            return entry is null ? string.Empty : $"{entry.Stage}: nothing written yet.";
        }

        try
        {
            return File.ReadAllText(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"{entry.Stage}: its document could not be read ({exception.Message}).";
        }
    }
}
