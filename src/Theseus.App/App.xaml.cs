using System.IO;
using System.Windows;
using Theseus.App.Composition;

namespace Theseus.App;

/// <summary>The application. What the window needs is built in <see cref="TheseusComposition"/> and nowhere else.</summary>
public partial class App : Application
{
    private StartupState? _startup;

    /// <summary>Where Theseus keeps the state the plan files have no room for.</summary>
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Theseus");

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _startup = new StartupState(this, DataDirectory);
        _startup.Begin(e);

        if (!_startup.Running)
        {
            return;
        }

        _startup.ShowSplash();

        try
        {
            new TheseusComposition(_startup).Start();
        }
        catch
        {
            _startup.CloseSplash();
            throw;
        }
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        _startup?.CloseSplash();
        _startup?.Stop();
        base.OnExit(e);
        _startup?.EndLog();
    }
}
