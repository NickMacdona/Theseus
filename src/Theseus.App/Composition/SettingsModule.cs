using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using Theseus.App.ViewModels;
using Theseus.Model.Trust;

namespace Theseus.App.Composition;

/// <summary>Settings: asking before auto mode's environment is written, and keeping the base folders trusted.</summary>
public sealed class SettingsModule(StartupState startup)
{
    /// <summary>Asks before auto mode's environment is written.</summary>
    public void WireAutoMode(IServiceProvider services)
    {
        if (services.GetRequiredService<ShellViewModel>().Settings.AutoMode is { } autoMode)
        {
            autoMode.ConfirmChange = change =>
                new QuestionWindow("Write auto mode's environment?", change, "_Write environment") { Owner = startup.ActiveWindow }.Ask() == true;
        }
    }

    /// <summary>Lets the owner choose a base folder, and keeps the base folders trusted in Claude Code.</summary>
    public void WireFolderTrust(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();

        if (shell.Settings.FolderTrust is { } trust)
        {
            trust.ChooseFolder = () =>
            {
                OpenFolderDialog dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a base folder to keep trusted" };

                return dialog.ShowDialog(startup.ActiveWindow) == true ? dialog.FolderName : null;
            };

            // An install that had a projects or worktrees folder gets the base folders' defaults once, and is told (1.3f).
            bool upgraded = trust.SetDefaultsOnUpgrade();
            BaseTrustOutcome kept = trust.Keep();

            if (upgraded)
            {
                shell.Warn($"Theseus now keeps your base folders trusted in Claude Code, so sessions under them are not asked: {trust.Folders.Replace(Environment.NewLine, ", ")}. To take that back, Options › Folders › Undo.");
            }
            else if (kept.Failure is { } failure)
            {
                shell.Warn($"Folder trust: {failure}");
            }
        }
    }
}
