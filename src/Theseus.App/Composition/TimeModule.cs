using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Attention;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Locks;
using Theseus.Model.Persistence;
using Theseus.Model.Sessions;

namespace Theseus.App.Composition;

/// <summary>
/// Time: the sampled attention, the work log sessions write through start_work, the ledger of headless runs, the
/// sampler that stamps each line with its piece, and the Time window that reads them all.
/// </summary>
public sealed class TimeModule(StartupState startup, ProjectsModule projects)
{
    /// <summary>Registers time's objects.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton(provider => new Theseus.Model.Attention.AttentionLog(
            startup.Files.Claim("attention.jsonl")));
        services.AddSingleton(provider => new Theseus.Model.Attention.WorkLog(
            startup.Files.Claim("work.jsonl")));
        services.AddSingleton(provider => new Theseus.Model.Running.RunLedger(
            startup.Files.Claim("run-ledger.jsonl")));
        services.AddSingleton(provider => new JsonLinesLog<Theseus.Model.Attention.AttentionGap>(
            startup.Files.Claim("attention-gaps.jsonl")));
        services.AddSingleton(provider => new JsonLinesLog<Theseus.Model.Attention.MethodBreak>(
            startup.Files.Claim("attention-methods.jsonl")));
    }

    /// <summary>Machine time as reported: the sampled intervals with the ledger's headless runs merged in, overlaps removed (7.3).</summary>
    public IReadOnlyList<Theseus.Model.Attention.AttentionInterval> Measured(IServiceProvider services) =>
        Theseus.Model.Reporting.Time.MachineTime.Merge(services.GetRequiredService<Theseus.Model.Attention.AttentionLog>().Read(),
            services.GetRequiredService<Theseus.Model.Running.RunLedger>().Read());

    /// <summary>Gives the stand-up the links and the work log.</summary>
    public void WireStandup(IServiceProvider services)
    {
        services.GetRequiredService<ShellViewModel>().UseStandupRecords(services.GetRequiredService<LinkBook>(),
            services.GetRequiredService<Theseus.Model.Attention.WorkLog>());
        services.GetRequiredService<Theseus.Model.Running.RunLedger>();
    }

    /// <summary>
    /// 7.3, all time recorded against the piece it was spent on: the sampler, now seeing Theseus's own windows and every
    /// busy session, stamping each line and checkpointing what is open; the dated method break; lock waits taken out of
    /// machine time; and starts nobody stopped, stopped once their card has been idle for eight hours.
    /// </summary>
    public void WireRecording(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();
        RunLog runs = services.GetRequiredService<RunLog>();
        Theseus.Model.Attention.AttentionLog attention = services.GetRequiredService<Theseus.Model.Attention.AttentionLog>();
        Theseus.Model.Projects.StageReportBook stageReports = services.GetRequiredService<Theseus.Model.Projects.StageReportBook>();
        Theseus.Model.Projects.PieceEvents pieceEvents = services.GetRequiredService<Theseus.Model.Projects.PieceEvents>();
        Theseus.Model.Mcp.McpHandler mcp = services.GetRequiredService<Theseus.Model.Mcp.McpHandler>();
        Theseus.Model.Attention.WorkLog workLog = services.GetRequiredService<Theseus.Model.Attention.WorkLog>();
        LockHistory lockHistory = services.GetRequiredService<LockHistory>();

        IReadOnlyList<MethodBreak> breaks = Theseus.Model.Attention.MethodBreaks.Ensure(
            services.GetRequiredService<JsonLinesLog<Theseus.Model.Attention.MethodBreak>>(),
            DateTimeOffset.UtcNow);
        mcp.MethodBreaksRecorded = () => breaks;
        mcp.LockWaits = () => Theseus.Model.Attention.LockWaits.From(lockHistory.Read(), [.. (shell.Snapshots?.Current.Cards ?? []).Select(card => card.Workstream)]);

        Theseus.Model.Attention.AttentionStamp StampOf(Workstream card) =>
            new(card.Project ?? shell.MemberOf(card.Key)?.Project, projects.PieceOf(services, card.Key),
                stageReports.NowAtOf(card.Key)?.Stage?.ToString());

        AttentionSampler sampler = new(
            () => [.. shell.Board.Cards.Select(card => card.Workstream)],
            new SessionRegistryReader(SessionRegistryReader.DefaultDirectory, new ProcessProbe()),
            attention,
            new Theseus.Model.Attention.AttentionCheckpoint(startup.Files.Claim("attention-open.json")),
            services.GetRequiredService<JsonLinesLog<Theseus.Model.Attention.AttentionGap>>(),
            Theseus.Model.Attention.SessionCards.Over(runs.FilePath, runs.Read),
            handle => AttentionSampler.FocusOf(handle, shell.AttentionFocus),
            StampOf);
        startup.Attention = sampler;
        sampler.Sampled += cards => pieceEvents.Watch([.. cards, .. shell.Board.ArchivedWorkstreams]);
        sampler.Start();

        startup.StaleStarts = new Timer(_ =>
        {
            try
            {
                IReadOnlyList<WorkMark> due = Theseus.Model.Attention.StaleStarts.Due(workLog.Read(), Measured(services), DateTimeOffset.UtcNow);

                foreach (WorkMark stop in due)
                {
                    workLog.Append(stop);
                    startup.Information("Stopped {Card}'s start of work, idle since {Since} ({Summary})", stop.Workstream, stop.At,
                        stop.Summary);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                startup.Warning(exception, "The check for starts nobody stopped could not run");
            }
        }, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10));
    }

    /// <summary>7.4: the Time window reads every time record, read only, on each refresh. Nothing is written back.</summary>
    public void WireTimeWindow(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();
        RunLog runs = services.GetRequiredService<RunLog>();
        Theseus.Model.Attention.WorkLog workLog = services.GetRequiredService<Theseus.Model.Attention.WorkLog>();
        LockHistory lockHistory = services.GetRequiredService<LockHistory>();
        Theseus.Model.Running.RunLedger ledger = services.GetRequiredService<Theseus.Model.Running.RunLedger>();
        JsonLinesLog<Theseus.Model.Attention.AttentionGap> gaps = services.GetRequiredService<JsonLinesLog<Theseus.Model.Attention.AttentionGap>>();
        JsonLinesLog<Theseus.Model.Attention.MethodBreak> methods = services.GetRequiredService<JsonLinesLog<Theseus.Model.Attention.MethodBreak>>();

        shell.TimeSource = range =>
        {
            IReadOnlyList<Workstream> cards = [.. shell.Board.Cards.Select(card => card.Workstream), .. shell.Board.ArchivedWorkstreams];
            DateTimeOffset now = DateTimeOffset.Now;

            return new Theseus.Model.Reporting.Time.TimeData(
                Theseus.Model.Reporting.Time.TimeFactBuilder.Build(
                    Measured(services), workLog.Read(), Theseus.Model.Attention.LockWaits.From(lockHistory.Read(), cards), cards, shell.MemberOf,
                    TimeZoneInfo.Local, now),
                Theseus.Model.Reporting.Time.RunFactBuilder.Build(ledger.Read(), cards, TimeZoneInfo.Local),
                Theseus.Model.Reporting.Time.OpenTimeBuilder.For(range.First, range.Last, runs.Read(), cards,
                    sessionId => shell.Sessions.Snapshot.WithSessionId(sessionId).Count > 0, now),
                gaps.Read(),
                methods.Read());
        };
    }
}
