using System.Diagnostics;
using System.Windows;
using NUnit.Framework.Interfaces;

namespace Theseus.Tests.Windows;

/// <summary>
/// Fails any test during which WPF traced a binding error not already on the known list, so a binding to a property that
/// does not exist fails the window test that showed it instead of drawing nothing. Applied to the whole test assembly;
/// tests do not run in parallel, so the errors traced between one test's start and end are that test's.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Method)]
public sealed class FailOnBindingErrorsAttribute : Attribute, ITestAction
{
    private static readonly Lazy<BindingErrorListener> Shared = new(Install);

    private static readonly Lazy<KnownBindingErrors> Known =
        new(() => new KnownBindingErrors(Path.Combine(new Architecture.SourceTree().TestProject("Theseus.App.Tests"), "Windows", "KnownBindingErrors.txt")));

    /// <summary>The one listener every test shares, for a test of the listener to read and drain.</summary>
    public static BindingErrorListener Listener => Shared.Value;

    /// <inheritdoc />
    public ActionTargets Targets => ActionTargets.Test;

    /// <inheritdoc />
    public void BeforeTest(ITest test) => Listener.Take();

    /// <inheritdoc />
    public void AfterTest(ITest test)
    {
        IReadOnlyList<string> errors = [.. Listener.Take().Where(error => !Known.Value.Contains(error))];

        if (errors.Count > 0)
        {
            Assert.Fail($"WPF reported {errors.Count} binding error(s) not on KnownBindingErrors.txt:{Environment.NewLine}{string.Join(Environment.NewLine, errors)}");
        }
    }

    private static BindingErrorListener Install()
    {
        BindingErrorListener listener = new();

        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        PresentationTraceSources.DataBindingSource.Listeners.Add(listener);

        return listener;
    }
}
