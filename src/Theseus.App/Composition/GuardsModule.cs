using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.ViewModels;
using Theseus.Model.Diagnostics;
using Theseus.Model.Guards;
using Theseus.Model.Settings;

namespace Theseus.App.Composition;

/// <summary>Guards: asking before a guard's hook entry is written, and the setup check's notice.</summary>
public sealed class GuardsModule(StartupState startup)
{
    /// <summary>Owned by the active window: both are asked from Options, and one owned by the main window sat behind it (A6).</summary>
    public void WireConfirms(IServiceProvider services)
    {
        foreach (GuardViewModel guard in services.GetRequiredService<ShellViewModel>().Settings.Guards)
        {
            guard.ConfirmChange = change =>
                new QuestionWindow($"Add the {guard.Name}'s hook entry?", change, "_Add hook entry") { Owner = startup.ActiveWindow }.Ask() == true;
        }
    }

    /// <summary>Said once for each set of guards to set up, and again when it changes, such as an update bringing a newer guard.</summary>
    public void SayNotice(IServiceProvider services)
    {
        if (Notice(services.GetRequiredService<SettingsStore>()) is { } guardNotice)
        {
            startup.Warning("{Warning}", guardNotice);
            services.GetRequiredService<ShellViewModel>().Warn(guardNotice);
        }
    }

    /// <summary>
    /// The machine setup check's notice of any guard missing, out of date or not run, or null; recorded as given, so the
    /// same findings are said once (guards-ship-with-theseus brief step 2). Read only: a guard is written only from Options.
    /// </summary>
    private static string? Notice(SettingsStore settings)
    {
        try
        {
            IReadOnlyList<GuardFinding> findings = GuardSetupCheck.ForUser().Findings();
            string? notice = GuardSetupCheck.Notice(findings, settings.Read().GuardNoticeFor);

            if (notice is not null)
            {
                settings.Write(settings.Read() with { GuardNoticeFor = GuardSetupCheck.Signature(findings) });
            }

            return notice;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
