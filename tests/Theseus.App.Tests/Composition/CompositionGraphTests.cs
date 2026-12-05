using System.IO;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.Composition;
using Theseus.App.ViewModels;
using Theseus.Model.Diagnostics;
using Theseus.Model.Settings;

namespace Theseus.Tests.Composition;

/// <summary>
/// Every object the feature modules register can be built, so a missing registration fails here rather than when
/// Theseus starts (VSC-01). Built over a temporary folder, with no window, nothing started and no timer pumped.
/// </summary>
[Apartment(ApartmentState.STA)]
public sealed class CompositionGraphTests
{
    private string _root = string.Empty;

    [SetUp]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-composition-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Test]
    public async Task EveryRegisteredService_CanBeBuilt()
    {
        StartupState startup = StartupOver(_root);
        IServiceCollection services = new TheseusComposition(startup).Services();
        await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
        List<string> failed = [];

        foreach (ServiceDescriptor descriptor in services)
        {
            try
            {
                if (provider.GetService(descriptor.ServiceType) is null)
                {
                    failed.Add($"{descriptor.ServiceType.Name}: null");
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                failed.Add($"{descriptor.ServiceType.Name}: {exception.Message}");
            }
        }

        Assert.That(failed, Is.Empty, "a second store over one data file is refused by DataFiles.Claim (CORE-16, RUN-18, VSC-09)");
        Assert.That(startup.Files.Claimed, Is.SupersetOf(new[] { "board.json", "settings.json", "run-ledger.jsonl", "runs.jsonl",
            "attention-gaps.jsonl", "attention-methods.jsonl", "links.json", "locks.json" }));
    }

    [Test]
    public void EachServiceType_IsRegisteredOnce()
    {
        IServiceCollection services = new TheseusComposition(StartupOver(_root)).Services();

        IEnumerable<string> twice = services.GroupBy(descriptor => descriptor.ServiceType)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key.Name);

        Assert.That(twice, Is.Empty, "A second registration silently replaces the first");
    }

    private static StartupState StartupOver(string root)
    {
        StepLog stepLog = new((_, _) => { }, (_, _) => { });
        ShellFolders folders = new(root, root, Sub(root, "claude"), Path.Combine(root, "claude.json"), Sub(root, "stops"),
            Sub(root, "tells"), Sub(root, "questions"), Sub(root, "prompts"), Sub(root, "projects"), Sub(root, "holdouts"),
            Path.Combine(root, "claude-settings.json"));

        return new StartupState(null, Dispatcher.CurrentDispatcher, root, folders, new StepTimer(TimeProvider.System, stepLog), stepLog)
        {
            Current = TheseusSettings.Default with { PlanDirectory = Sub(root, "plans") },
            LauncherPath = Path.Combine(root, "Theseus.Launcher.exe"),
        };
    }

    private static string Sub(string root, string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
}
