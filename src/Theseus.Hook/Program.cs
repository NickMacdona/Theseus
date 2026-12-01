using Theseus.Core.Questions;
using Theseus.Core.Status;
using Theseus.Core.Stopping;
using Theseus.Hook;

string theseus = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Theseus");
HookFolders folders = new(StopRequestRoot.Default, StopRequestRoot.Tells, PermissionPromptStore.DefaultRoot, OwnerQuestionRoot.Default,
    Path.Combine(theseus, "status-seen"), TheseusStatusFile.DefaultPath, Path.Combine(theseus, "logs", "hook-failures.log"));

using Stream standardInput = Console.OpenStandardInput();

return new HookRun(folders, new HookFailureLog(folders.FailureLog, TimeSpan.FromMinutes(10)), () => DateTimeOffset.UtcNow)
    .Run(args, standardInput, Console.Out, Console.Error);
