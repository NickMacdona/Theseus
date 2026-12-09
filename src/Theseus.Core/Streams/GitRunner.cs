using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Theseus.Core.Streams;

/// <summary>Runs the git executable, windowless, with its output captured.</summary>
public sealed class GitRunner : IGitRunner
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan FetchTimeout = TimeSpan.FromMinutes(2);

    // Git must never stop to ask for credentials: no window is there to answer, so a prompt would
    // hang until the timeout, and a credential helper's own dialog would open on the desktop.
    // Optional locks are off so a refresh never takes the index lock under a working session.
    private static readonly IReadOnlyDictionary<string, string> Quiet = new Dictionary<string, string>
    {
        ["GIT_TERMINAL_PROMPT"] = "0",
        ["GCM_INTERACTIVE"] = "never",
        ["GIT_OPTIONAL_LOCKS"] = "0",
        ["LC_ALL"] = "C",
    };

    private readonly string _executable;
    private readonly TimeSpan _timeout;
    private readonly IReadOnlyDictionary<string, string> _environment;

    /// <param name="environment">Variables added to every git process, over the quiet ones.</param>
    public GitRunner(string executable, TimeSpan? timeout = null, IReadOnlyDictionary<string, string>? environment = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);

        _executable = executable;
        _timeout = timeout ?? DefaultTimeout;
        _environment = environment ?? new Dictionary<string, string>();
    }

    public async Task<string?> CurrentBranchAsync(string repository, CancellationToken cancellationToken)
    {
        GitResult result = await RunAsync(repository, GitCommands.CurrentBranch(), _timeout, cancellationToken).ConfigureAwait(false);

        return result.Succeeded ? result.StandardOutput.Trim() : null;
    }

    public async Task<WorktreeStatus> StatusAsync(string repository, CancellationToken cancellationToken)
    {
        GitResult result = Required(repository,
            await RunAsync(repository, GitCommands.Status(), _timeout, cancellationToken).ConfigureAwait(false));
        int changed = 0;
        int untracked = 0;

        foreach (string line in Lines(result.StandardOutput))
        {
            if (line.StartsWith("??", StringComparison.Ordinal))
            {
                untracked++;
            }
            else
            {
                changed++;
            }
        }

        return new WorktreeStatus(changed, untracked);
    }

    public async Task<AheadBehind?> AheadBehindAsync(string repository, CancellationToken cancellationToken)
    {
        GitResult upstream = await RunAsync(repository, GitCommands.Upstream(), _timeout, cancellationToken).ConfigureAwait(false);

        if (!upstream.Succeeded)
        {
            return null;
        }

        GitResult counts = Required(repository,
            await RunAsync(repository, GitCommands.AheadBehind(), _timeout, cancellationToken).ConfigureAwait(false));
        string[] parts = counts.StandardOutput.Split(['\t', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return parts.Length == 2 && int.TryParse(parts[0], out int ahead) && int.TryParse(parts[1], out int behind)
            ? new AheadBehind(ahead, behind)
            : throw new GitCommandException($"git rev-list in {repository} said '{counts.StandardOutput.Trim()}', not two counts.", counts);
    }

    public async Task<bool> BranchExistsLocallyAsync(string repository, string branch, CancellationToken cancellationToken) =>
        (await RunAsync(repository, GitCommands.BranchExistsLocally(branch), _timeout, cancellationToken).ConfigureAwait(false)).Succeeded;

    public async Task<bool> BranchExistsOnRemoteAsync(string repository, string branch, CancellationToken cancellationToken) =>
        (await RunAsync(repository, GitCommands.BranchExistsOnRemote(branch), _timeout, cancellationToken).ConfigureAwait(false)).Succeeded;

    public async Task<bool> IsValidBranchNameAsync(string repository, string branch, CancellationToken cancellationToken) =>
        !branch.StartsWith('-')
        && (await RunAsync(repository, GitCommands.CheckBranchName(branch), _timeout, cancellationToken).ConfigureAwait(false)).Succeeded;

    public async Task FetchBranchAsync(string repository, string branch, CancellationToken cancellationToken) =>
        Required(repository, await RunAsync(repository, GitCommands.FetchBranch(branch), FetchTimeout, cancellationToken).ConfigureAwait(false));

    public async Task AddWorktreeAsync(string repository, string path, WorktreeStart start, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(start);

        IReadOnlyList<string> arguments = start switch
        {
            WorktreeStart.ExistingBranch existing => GitCommands.AddWorktreeOnBranch(path, existing.Branch),
            WorktreeStart.TrackingRemote tracking => GitCommands.AddWorktreeTrackingRemote(path, tracking.Branch),
            WorktreeStart.NewFromTrunk fresh => GitCommands.AddWorktreeOnNewBranch(path, fresh.Branch, fresh.Trunk),
            _ => throw new ArgumentOutOfRangeException(nameof(start), start, "Unknown way to start a worktree."),
        };

        Required(repository, await RunAsync(repository, arguments, _timeout, cancellationToken).ConfigureAwait(false));
    }

    public async Task RemoveWorktreeAsync(string repository, string path, CancellationToken cancellationToken) =>
        Required(repository, await RunAsync(repository, GitCommands.RemoveWorktree(path), _timeout, cancellationToken).ConfigureAwait(false));

    public async Task<IReadOnlyList<WorktreeEntry>> ListWorktreesAsync(string repository, CancellationToken cancellationToken)
    {
        GitResult result = Required(repository,
            await RunAsync(repository, GitCommands.ListWorktrees(), _timeout, cancellationToken).ConfigureAwait(false));

        return ParseWorktrees(result.StandardOutput);
    }

    public async Task<string?> RemoteUrlAsync(string repository, CancellationToken cancellationToken)
    {
        GitResult result = await RunAsync(repository, GitCommands.RemoteUrl(), _timeout, cancellationToken).ConfigureAwait(false);

        return result.Succeeded && result.StandardOutput.Trim() is { Length: > 0 } url ? url : null;
    }

    public async Task<string?> DefaultTrunkAsync(string repository, IReadOnlyList<string> trunkNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trunkNames);

        foreach (string trunk in trunkNames)
        {
            if (await BranchExistsOnRemoteAsync(repository, trunk, cancellationToken).ConfigureAwait(false))
            {
                return trunk;
            }
        }

        return null;
    }

    public async Task<string> CloneOfAsync(string worktree, CancellationToken cancellationToken)
    {
        GitResult result = Required(worktree,
            await RunAsync(worktree, GitCommands.CommonDirectory(), _timeout, cancellationToken).ConfigureAwait(false));
        string common = Path.GetFullPath(result.StandardOutput.Trim());

        return Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(common))
               ?? throw new GitCommandException($"The git folder of {worktree} is {common}, which has no parent.", result);
    }

    public async Task<string?> WorkTreeRootAsync(string folder, CancellationToken cancellationToken)
    {
        GitResult result = await RunAsync(folder, GitCommands.WorkTreeRoot(), _timeout, cancellationToken).ConfigureAwait(false);

        return result.Succeeded && result.StandardOutput.Trim() is { Length: > 0 } root ? Path.GetFullPath(root) : null;
    }

    public Task<string?> HeadCommitAsync(string repository, CancellationToken cancellationToken) =>
        CommitAsync(repository, GitCommands.HeadCommit(), cancellationToken);

    public Task<string?> RemoteBranchCommitAsync(string repository, string branch, CancellationToken cancellationToken) =>
        CommitAsync(repository, GitCommands.RemoteBranchCommit(branch), cancellationToken);

    public Task<string?> MergeBaseAsync(string repository, string commit, string otherCommit, CancellationToken cancellationToken) =>
        CommitAsync(repository, GitCommands.MergeBase(commit, otherCommit), cancellationToken);

    public async Task<DateTimeOffset> CommitDateAsync(string repository, string commit, CancellationToken cancellationToken)
    {
        GitResult result = Required(repository,
            await RunAsync(repository, GitCommands.CommitDate(commit), _timeout, cancellationToken).ConfigureAwait(false));

        return DateTimeOffset.TryParse(result.StandardOutput.Trim(), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out DateTimeOffset date)
            ? date
            : throw new GitCommandException($"git log in {repository} said '{result.StandardOutput.Trim()}', not a date.", result);
    }

    public async Task<GitChangeList> ChangedFilesAsync(string repository, string fromCommit, string toCommit, CancellationToken cancellationToken)
    {
        GitResult names = Required(repository,
            await RunAsync(repository, GitCommands.ChangedFiles(fromCommit, toCommit), _timeout, cancellationToken).ConfigureAwait(false));
        GitResult counts = Required(repository,
            await RunAsync(repository, GitCommands.ChangedLineCounts(fromCommit, toCommit), _timeout, cancellationToken).ConfigureAwait(false));

        return new GitChangeList(names.StandardOutput, counts.StandardOutput, string.Empty);
    }

    public async Task<GitChangeList> UncommittedFilesAsync(string repository, CancellationToken cancellationToken)
    {
        GitResult names = Required(repository,
            await RunAsync(repository, GitCommands.UncommittedFiles(), _timeout, cancellationToken).ConfigureAwait(false));
        GitResult counts = Required(repository,
            await RunAsync(repository, GitCommands.UncommittedLineCounts(), _timeout, cancellationToken).ConfigureAwait(false));
        GitResult untracked = Required(repository,
            await RunAsync(repository, GitCommands.UntrackedFiles(), _timeout, cancellationToken).ConfigureAwait(false));

        return new GitChangeList(names.StandardOutput, counts.StandardOutput, untracked.StandardOutput);
    }

    public async Task<string> FileDiffAsync(
        string repository, string fromCommit, string toCommit, string file, string? oldFile, CancellationToken cancellationToken) =>
        Required(repository, await RunAsync(repository, GitCommands.FileDiff(fromCommit, toCommit, file, oldFile), _timeout, cancellationToken)
            .ConfigureAwait(false)).StandardOutput;

    public async Task<string> UncommittedFileDiffAsync(string repository, string file, string? oldFile, CancellationToken cancellationToken) =>
        Required(repository, await RunAsync(repository, GitCommands.UncommittedFileDiff(file, oldFile), _timeout, cancellationToken)
            .ConfigureAwait(false)).StandardOutput;

    public async Task<long?> FileSizeAsync(string repository, string commit, string file, CancellationToken cancellationToken)
    {
        GitResult result = await RunAsync(repository, GitCommands.FileSize(commit, file), _timeout, cancellationToken).ConfigureAwait(false);

        return result.Succeeded && long.TryParse(result.StandardOutput.Trim(), out long size) ? size : null;
    }

    public async Task<string?> FileContentAsync(string repository, string commit, string file, CancellationToken cancellationToken)
    {
        GitResult result = await RunAsync(repository, GitCommands.FileContent(commit, file), _timeout, cancellationToken).ConfigureAwait(false);

        return result.Succeeded ? result.StandardOutput : null;
    }

    /// <summary>Parses <c>git worktree list --porcelain</c>.</summary>
    public static IReadOnlyList<WorktreeEntry> ParseWorktrees(string porcelain)
    {
        ArgumentNullException.ThrowIfNull(porcelain);

        List<WorktreeEntry> entries = [];
        string? path = null;
        string? branch = null;
        bool bare = false;

        foreach (string line in porcelain.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n'))
        {
            if (line.Length == 0)
            {
                Flush();

                continue;
            }

            if (line.StartsWith("worktree ", StringComparison.Ordinal))
            {
                Flush();
                path = Path.GetFullPath(line["worktree ".Length..]);
            }
            else if (line.StartsWith("branch ", StringComparison.Ordinal))
            {
                string reference = line["branch ".Length..];
                branch = reference.StartsWith("refs/heads/", StringComparison.Ordinal) ? reference["refs/heads/".Length..] : reference;
            }
            else if (line == "bare")
            {
                bare = true;
            }
        }

        Flush();

        return entries;

        void Flush()
        {
            if (path is not null)
            {
                entries.Add(new WorktreeEntry(path, branch, bare) { IsMain = entries.Count == 0 });
            }

            path = null;
            branch = null;
            bare = false;
        }
    }

    private async Task<string?> CommitAsync(string repository, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        GitResult result = await RunAsync(repository, arguments, _timeout, cancellationToken).ConfigureAwait(false);

        return result.Succeeded && result.StandardOutput.Trim() is { Length: > 0 } commit ? commit : null;
    }

    private static IEnumerable<string> Lines(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Length > 0);

    private static GitResult Required(string repository, GitResult result) =>
        result.Succeeded
            ? result
            : throw new GitCommandException($"git refused in {repository}: {result.Said}", result);

    private async Task<GitResult> RunAsync(
        string repository, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        ProcessStartInfo start = new()
        {
            FileName = _executable,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetTempPath(),
        };

        start.ArgumentList.Add("-C");
        start.ArgumentList.Add(repository);

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (KeyValuePair<string, string> variable in Quiet.Concat(_environment))
        {
            start.Environment[variable.Key] = variable.Value;
        }

        using Process process = new() { StartInfo = start };

        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            throw new GitNotFoundException($"git could not be started from '{_executable}': {exception.Message}", exception);
        }

        process.StandardInput.Close();

        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);

        Task<string> output = process.StandardOutput.ReadToEndAsync(limit.Token);
        Task<string> error = process.StandardError.ReadToEndAsync(limit.Token);

        try
        {
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);

            return new GitResult(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            Kill(process);

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new GitTimeoutException(
                $"git {string.Join(' ', arguments)} in {repository} did not finish within {timeout.TotalSeconds:0} seconds.");
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
    }
}
