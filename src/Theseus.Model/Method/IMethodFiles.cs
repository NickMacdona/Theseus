namespace Theseus.Model.Method;

/// <summary>Reads the files of a method folder: <c>method/</c> and the parts of <c>plugin/</c> the method names.</summary>
public interface IMethodFiles
{
    /// <summary>The method's files under <paramref name="folder"/>, in path order; empty when it holds none.</summary>
    IReadOnlyList<MethodFile> Read(string folder);
}
