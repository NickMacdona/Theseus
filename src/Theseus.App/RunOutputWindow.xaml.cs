using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Theseus.Model.Running;

namespace Theseus.App;

/// <summary>Follows a headless run's log, rendered one readable line per message, tool call and turn.</summary>
public partial class RunOutputWindow : Window
{
    private readonly string _log;
    private readonly DispatcherTimer _timer;
    private long _read;

    /// <summary>The title of the card whose run it follows, so time at this window is attended time on that card (7.3).</summary>
    public string CardTitle { get; private set; } = string.Empty;

    /// <summary>Opens the window on one run's log.</summary>
    public RunOutputWindow(string title, string log)
    {
        InitializeComponent();
        _log = log;
        CardTitle = title;
        Title = $"Output: {title}";
        Intro.Text = $"What {title}'s headless run has written, newest at the end. It is followed while the run goes.";
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Follow(), Dispatcher);
        Closed += (_, _) => _timer.Stop();
        Follow();
    }

    private void Follow()
    {
        string added;

        try
        {
            using FileStream stream = new FileStream(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            if (stream.Length <= _read)
            {
                return;
            }

            stream.Seek(_read, SeekOrigin.Begin);
            using StreamReader reader = new StreamReader(stream, Encoding.UTF8);
            added = reader.ReadToEnd();
        }
        catch (IOException)
        {
            return;
        }

        int complete = added.LastIndexOf('\n');

        if (complete < 0)
        {
            return;
        }

        _read += Encoding.UTF8.GetByteCount(added[..(complete + 1)]);

        List<string> lines = added[..complete].Split('\n').Select(RunOutputText.Render).OfType<string>().ToList();

        if (lines.Count == 0)
        {
            return;
        }

        Output.AppendText(string.Join(Environment.NewLine, lines) + Environment.NewLine);
        Output.ScrollToEnd();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
