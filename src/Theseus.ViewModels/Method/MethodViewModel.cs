using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Theseus.Model.Method;
using Theseus.ViewModels.Ports;
using Theseus.ViewModels.Primitives;

namespace Theseus.ViewModels.Method;

/// <summary>
/// The Method window: the parts of the method on the left, the chosen part's page on the right. The method is read off
/// the window's thread, and read again whenever one of its files changes while the window is open.
/// </summary>
public sealed class MethodViewModel : INotifyPropertyChanged
{
    private readonly MethodFolder _folder;
    private readonly MethodReading _reading;
    private readonly MethodPages _pages = new();
    private readonly IMethodFolderEvents _events;
    private readonly IUiDispatcher _ui;
    private readonly IMethodDesktop _desktop;
    private readonly Func<Action, Task> _offThread;
    private readonly Action<string> _saveFolder;
    private MethodLocation? _location;
    private MethodPartViewModel? _selected;
    private bool _isOpen;
    private bool _isReading;
    private string? _trouble;
    private int _reads;

    /// <summary>Creates the window's model; nothing is read until it opens.</summary>
    /// <param name="folder">Finds the method.</param>
    /// <param name="reading">Reads it.</param>
    /// <param name="events">Says when its files change.</param>
    /// <param name="ui">Runs work on the window's thread.</param>
    /// <param name="desktop">Opens files and folders, and chooses a folder.</param>
    /// <param name="offThread">Runs a reading off the window's thread.</param>
    /// <param name="saveFolder">Saves a chosen method folder as the setting.</param>
    public MethodViewModel(MethodFolder folder, MethodReading reading, IMethodFolderEvents events, IUiDispatcher ui,
        IMethodDesktop desktop, Func<Action, Task> offThread, Action<string> saveFolder)
    {
        ArgumentNullException.ThrowIfNull(events);

        _folder = folder;
        _reading = reading;
        _events = events;
        _ui = ui;
        _desktop = desktop;
        _offThread = offThread;
        _saveFolder = saveFolder;

        OpenCommand = new Command(_ =>
        {
            IsOpen = true;
            Read();
        });
        CloseCommand = new Command(_ => IsOpen = false);
        RefreshCommand = new Command(_ => Read());
        OpenInEditorCommand = new Command(_ => OpenSource(), _ => _selected?.SourcePath is not null && _location is not null, this);
        ShowInFolderCommand = new Command(_ => ShowSourceFolder(), _ => _selected?.SourcePath is not null && _location is not null, this);
        OpenFolderCommand = new Command(_ => _desktop.Open(_location!.Folder), _ => _location is not null, this);
        ChooseFolderCommand = new Command(_ => ChooseFolder());

        _events.Changed += (_, _) => _ui.Post(() =>
        {
            if (IsOpen)
            {
                Read();
            }
        });
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The parts of the method, in the order of the list.</summary>
    public ObservableCollection<MethodPartViewModel> Parts { get; } = [];

    /// <summary>Opens the window and reads the method.</summary>
    public Command OpenCommand { get; }

    /// <summary>Closes the window.</summary>
    public Command CloseCommand { get; }

    /// <summary>Reads the method again.</summary>
    public Command RefreshCommand { get; }

    /// <summary>Opens the shown part's file in its editor.</summary>
    public Command OpenInEditorCommand { get; }

    /// <summary>Opens the folder the shown part's file is in.</summary>
    public Command ShowInFolderCommand { get; }

    /// <summary>Opens the method folder in Explorer.</summary>
    public Command OpenFolderCommand { get; }

    /// <summary>Asks for the method folder, and saves it as the setting.</summary>
    public Command ChooseFolderCommand { get; }

    /// <summary>Whether the window is showing.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        set => Set(ref _isOpen, value);
    }

    /// <summary>Whether the method is being read.</summary>
    public bool IsReading
    {
        get => _isReading;
        private set => Set(ref _isReading, value);
    }

    /// <summary>The part shown.</summary>
    public MethodPartViewModel? Selected
    {
        get => _selected;
        set => Set(ref _selected, value);
    }

    /// <summary>Whether a method folder was found.</summary>
    public bool HasFolder => _location is not null;

    /// <summary>The window's top line: where the method is read from.</summary>
    public string FolderText => _location is { } location
        ? (_trouble is null ? $"Method folder: {location.Said}" : $"Method folder: {location.Folder}. {_trouble}")
        : "Theseus does not know where your method is. Choose the folder that holds method and plugin, such as your clone of Theseus, or install the agentic-factory plugin.";

    /// <summary>Shows the page a <c>theseus-method:</c> address names, or opens the file a <c>theseus-file:</c> one names.</summary>
    /// <returns>Whether the address was one of the screen's.</returns>
    public bool Follow(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);

        string rest = Uri.UnescapeDataString(address.OriginalString[(address.Scheme.Length + 1)..]);

        if (address.Scheme == MethodPage.Scheme)
        {
            Selected = Parts.FirstOrDefault(part => part.Id == rest) ?? Selected;

            return true;
        }

        if (address.Scheme == MethodPage.FileScheme && _location is not null)
        {
            _desktop.Open(FullPath(rest));

            return true;
        }

        return false;
    }

    /// <summary>Reads the method now and waits for it, for a test or a measure.</summary>
    public void ReadNow()
    {
        MethodLocation? location = _folder.Find();
        if (location is null)
        {
            ShowNoFolder();

            return;
        }

        MethodBook book = _reading.Read(location.Folder);
        Show(location, book, _pages.Of(book));
    }

    private void Read()
    {
        MethodLocation? location = _folder.Find();
        _events.Watch(location?.Folder);

        if (location is null)
        {
            ShowNoFolder();

            return;
        }

        int read = ++_reads;
        IsReading = true;
        _offThread(() =>
        {
            MethodBook book;
            IReadOnlyList<MethodPage> pages;

            try
            {
                book = _reading.Read(location.Folder);
                pages = _pages.Of(book);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ui.Post(() =>
                {
                    if (read == _reads)
                    {
                        Fail(location, exception.Message);
                    }
                });

                return;
            }

            _ui.Post(() =>
            {
                if (read == _reads)
                {
                    Show(location, book, pages);
                }
            });
        });
    }

    private void ShowNoFolder()
    {
        _location = null;
        _trouble = null;
        Parts.Clear();
        Selected = null;
        IsReading = false;
        Raise(nameof(HasFolder));
        Raise(nameof(FolderText));
    }

    private void Fail(MethodLocation location, string reason)
    {
        _location = location;
        _trouble = $"It could not be read: {reason} Press F5 to read it again.";
        IsReading = false;
        Raise(nameof(HasFolder));
        Raise(nameof(FolderText));
    }

    private void Show(MethodLocation location, MethodBook book, IReadOnlyList<MethodPage> pages)
    {
        string? shown = Selected?.Id;
        _location = location;
        _trouble = book.Files.Count == 0
            ? "It holds no method: Theseus looks there for a method folder and a plugin folder. Choose the folder that holds them."
            : null;
        Parts.Clear();

        foreach (MethodPage page in pages)
        {
            Parts.Add(new MethodPartViewModel(page));
        }

        Selected = Parts.FirstOrDefault(part => part.Id == shown) ?? Parts.FirstOrDefault();
        IsReading = false;
        Raise(nameof(HasFolder));
        Raise(nameof(FolderText));
    }

    private void OpenSource() => _desktop.Open(FullPath(_selected!.SourcePath!));

    private void ShowSourceFolder()
    {
        string path = FullPath(_selected!.SourcePath!);
        _desktop.Open(Path.HasExtension(path) ? Path.GetDirectoryName(path)! : path);
    }

    private void ChooseFolder()
    {
        if (_desktop.ChooseFolder("Choose the folder that holds method and plugin", _location?.Folder ?? string.Empty) is { } chosen)
        {
            _saveFolder(chosen);
            Read();
        }
    }

    private string FullPath(string relative) => Path.Combine(_location!.Folder, relative.Replace('/', Path.DirectorySeparatorChar));

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            Raise(name);
        }
    }

    private void Raise(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
