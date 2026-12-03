using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Running;
using Theseus.Model.Settings;

namespace Theseus.App.Composition;

/// <summary>
/// Headless runs: the runner, its ledger and logs, the faces it keeps current, and what a run's
/// end, a breaker's trip or a refused queued start tells the board.
/// </summary>
public sealed class RunsModule(StartupState startup)
{
    /// <summary>Gives the launcher and the shell the headless runner, and ticks it every two seconds.</summary>
    public void Wire(IServiceProvider services)
    {
        if (startup.Launcher is not { } launcher)
        {
            return;
        }

        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();
        SettingsStore settings = services.GetRequiredService<SettingsStore>();
        Theseus.Model.Mcp.McpHandler mcp = services.GetRequiredService<Theseus.Model.Mcp.McpHandler>();

        // The one instance the Time window and the MCP tools read too: a second over the same file lost lines (RUN-18).
        Theseus.Model.Running.RunLedger runLedger = services.GetRequiredService<Theseus.Model.Running.RunLedger>();
        HeadlessRunner runner = new Theseus.Model.Running.HeadlessRunner(
            runLedger,
            settings.Read,
            new SystemClock(),
            (request, line, exited) => Theseus.Model.Running.HeadlessProcess.Start(request, line, exited),
            Path.Combine(startup.DataDirectory, "runs"))
        {
            Tripped = (key, trip) => startup.Dispatcher.BeginInvoke(() => shell.BreakerTripped(key, trip)),
            Refused = (_, detail) => startup.Dispatcher.BeginInvoke(() => shell.Say(detail)),
            Ended = _ => startup.Dispatcher.BeginInvoke(shell.RefreshInBackground),
        };

        launcher.Headless = runner;
        launcher.PieceFor = workstream => shell.CurrentPieceOf(workstream.Key);
        launcher.ForWorkOf = shell.UnnamedWorkFor;
        shell.RunLedger = runLedger;
        shell.Headless = runner;
        mcp.ToolCalled = runner.ToolCalled;
        shell.ShowRunOutput = (title, log) => new RunOutputWindow(title, log) { Owner = startup.ActiveWindow }.Show();

        // The dispatcher keeps a running timer alive.
        _ = new System.Windows.Threading.DispatcherTimer(TimeSpan.FromSeconds(2),
            System.Windows.Threading.DispatcherPriority.Background,
            (_, _) =>
            {
                runner.Tick();
                shell.SyncHeadless();
            },
            startup.Dispatcher);
    }
}
