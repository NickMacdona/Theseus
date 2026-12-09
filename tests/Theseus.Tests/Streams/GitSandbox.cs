using System.Diagnostics;
using Theseus.Core.Streams;

namespace Theseus.Tests.Streams;

/// <summary>
/// Throwaway repositories under the temp folder: bare origins, clones of them, and a worktrees
/// folder. Git runs windowless and with a global configuration of its own, so neither the machine's
/// settings nor its hooks reach these repositories.
/// </summary>
internal sealed class GitSandbox : IDisposable
{
    public GitSandbox()
    {
        Executable = GitLocator.Find(System.Environment.GetEnvironmentVariable("PATH"))
                     ?? throw new InconclusiveException("git is not on the path.");
        Root = Path.Combine(LongPath(Path.GetTempPath()), $"theseus-git-{Guid.NewGuid():N}");
        Origins = Path.Combine(Root, "origins");
        Clones = Path.Combine(Root, "clones");
        Worktrees = Path.Combine(Root, "worktrees");
        Directory.CreateDirectory(Origins);
        Directory.CreateDirectory(Clones);
        Directory.CreateDirectory(Worktrees);

        string config = Path.Combine(Root, "gitconfig");
        File.WriteAllText(config, """
            [user]
            	name = Sample Author
            	email = sample@example.invalid
            [init]
            	defaultBranch = main
            [commit]
            	gpgsign = false
            [core]
            	autocrlf = false
            """);

        Environment = new Dictionary<string, string>
        {
            ["GIT_CONFIG_GLOBAL"] = config,
            ["GIT_CONFIG_NOSYSTEM"] = "1",
        };
        Runner = new GitRunner(Executable, environment: Environment);
    }

    public string Executable { get; }

    public string Root { get; }

    public string Origins { get; }

    public string Clones { get; }

    public string Worktrees { get; }

    public IReadOnlyDictionary<string, string> Environment { get; }

    public GitRunner Runner { get; }

    /// <summary>A bare origin with one commit on main, and a clone of it under <see cref="Clones"/>.</summary>
    public string CreateRepo(string name)
    {
        string origin = OriginOf(name);
        Git(Root, "init", "--bare", "-b", "main", origin);

        string clone = Path.Combine(Clones, name);
        Git(Root, "clone", origin, clone);
        Commit(clone, "readme.txt", "first");
        Git(clone, "push", "-u", "origin", "main");

        return clone;
    }

    public string OriginOf(string name) => Path.Combine(Origins, name + ".git");

    /// <summary>A second clone of the same origin, as another machine would have.</summary>
    public string Elsewhere(string name)
    {
        string other = Path.Combine(Root, "elsewhere", name);
        Git(Root, "clone", OriginOf(name), other);

        return other;
    }

    public string Commit(string repository, string file, string text)
    {
        File.WriteAllText(Path.Combine(repository, file), text);
        Git(repository, "add", "--", file);
        Git(repository, "commit", "-m", $"Change {file}");

        return Head(repository);
    }

    public string Head(string repository) => Git(repository, "rev-parse", "HEAD").Trim();

    public string Head(string repository, string reference) => Git(repository, "rev-parse", reference).Trim();

    public string CurrentBranch(string repository) => Git(repository, "symbolic-ref", "--short", "HEAD").Trim();

    /// <summary>Runs git windowless in the sandbox's configuration and returns its output.</summary>
    /// <exception cref="AssertionException">Git failed.</exception>
    public string Git(string workingDirectory, params string[] arguments)
    {
        (int exit, string output, string error) = TryGit(workingDirectory, arguments);

        if (exit != 0)
        {
            Assert.Fail($"git {string.Join(' ', arguments)} failed in {workingDirectory} ({exit}): {error}");
        }

        return output;
    }

    public (int Exit, string Output, string Error) TryGit(string workingDirectory, params string[] arguments)
    {
        ProcessStartInfo start = new()
        {
            FileName = Executable,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (KeyValuePair<string, string> variable in Environment)
        {
            start.Environment[variable.Key] = variable.Value;
        }

        start.Environment["GIT_TERMINAL_PROMPT"] = "0";

        using Process process = Process.Start(start)!;
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(60_000))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"git {string.Join(' ', arguments)} did not finish in a minute.");
        }

        return (process.ExitCode, output.Result, error.Result);
    }

    /// <summary>
    /// The temp folder can be named in its short 8.3 form, which git expands when it records a
    /// worktree's path; the long form keeps the paths the tests compare in one spelling.
    /// </summary>
    public static string LongPath(string path)
    {
        System.Text.StringBuilder buffer = new(1024);
        uint length = GetLongPathName(path, buffer, (uint)buffer.Capacity);

        return length == 0 || length > buffer.Capacity ? path : buffer.ToString();
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathName(string shortPath, System.Text.StringBuilder longPath, uint bufferLength);

    public void Dispose()
    {
        if (!Directory.Exists(Root))
        {
            return;
        }

        foreach (string file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Root, recursive: true);
    }
}
