namespace Theseus.Model.Method;

/// <summary>Says when a method folder's files change, once a burst of changes has gone quiet.</summary>
public interface IMethodFolderEvents
{
    /// <summary>A file under the watched folder's <c>method/</c> or <c>plugin/</c> changed, was added, removed or renamed.</summary>
    event EventHandler? Changed;

    /// <summary>Watches a folder in place of any watched before; null or a folder that is not there watches nothing.</summary>
    void Watch(string? folder);
}
