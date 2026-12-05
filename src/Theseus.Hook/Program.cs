using Theseus.Model.Questions;
using Theseus.Model.Status;
using Theseus.Model.Stopping;

namespace Theseus.Hook;

internal sealed class Program
{
    private static int Main(string[] args)
    {
        string theseus = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Theseus");
        HookFolders folders = new(StopRequestRoot.Default, StopRequestRoot.Tells, PermissionPromptStore.DefaultRoot, OwnerQuestionRoot.Default,
            Path.Combine(theseus, "status-seen"), TheseusStatusFile.DefaultPath, Path.Combine(theseus, "logs", "hook-failures.log"));

        return new HookRun(folders, new HookFailureLog(folders.FailureLog, TimeSpan.FromMinutes(10)), () => DateTimeOffset.UtcNow)
            .Run(args, Console.OpenStandardInput, Console.Out, Console.Error);
    }
}
