namespace Theseus.Model.Method;

/// <summary>Finds the method: the folder the setting names, else the installed agentic-factory plugin's.</summary>
/// <param name="setting">The Method folder setting; empty when not set.</param>
/// <param name="plugin">The installed plugin's folder, or null when it is not installed.</param>
public sealed class MethodFolder(Func<string> setting, Func<string?> plugin)
{
    /// <summary>Where the method is, or null when neither says.</summary>
    public MethodLocation? Find()
    {
        string chosen = setting().Trim();

        if (chosen.Length > 0)
        {
            return new MethodLocation(chosen, false);
        }

        return plugin() is { Length: > 0 } installed ? new MethodLocation(installed, true) : null;
    }
}
