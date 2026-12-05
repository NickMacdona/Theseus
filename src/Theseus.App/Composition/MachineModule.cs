using Microsoft.Extensions.DependencyInjection;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Usage;

namespace Theseus.App.Composition;

/// <summary>The machine: Claude usage against its limits, and the processor and memory the sessions use.</summary>
public sealed class MachineModule(StartupState startup)
{
    /// <summary>
    /// The version presented to the usage endpoint. It refuses requests that do not identify as
    /// Claude Code, so this is required rather than cosmetic.
    /// </summary>
    private const string ClaudeCodeVersion = "2.1.246";

    /// <summary>Registers the machine's objects.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton(_ => new UsageViewModel(
            new OAuthUsageClient(new CredentialFileSource(), new SystemClock(), ClaudeCodeVersion),
            new UsagePollSchedule(new SystemClock()),
            new SystemClock()));
        services.AddSingleton(provider =>
        {
            ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();

            return new ResourcesViewModel(
                () => [.. shell.Board.Cards],
                sessionId => shell.Sessions.Find(sessionId)?.Pid,
                startup.Current.CoreClamp);
        });
    }

    /// <summary>Gives the shell its usage and resources panels.</summary>
    public void Wire(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();

        startup.Usage = services.GetRequiredService<UsageViewModel>();
        shell.Usage = startup.Usage;

        startup.Resources = services.GetRequiredService<ResourcesViewModel>();
        shell.Resources = startup.Resources;
    }
}
