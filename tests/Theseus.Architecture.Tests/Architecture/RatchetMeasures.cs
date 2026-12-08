using System.Text.RegularExpressions;

namespace Theseus.Tests.Architecture;

/// <summary>
/// The numbers the architecture plan tracks until each reaches its target, counted from the source as it is. Each is
/// a plain text count over the code with comments removed: exact enough to see a number move, and simple enough that
/// anyone can check a count by searching the files.
/// </summary>
public sealed partial class RatchetMeasures
{
    /// <summary>Counts every measure over the repository.</summary>
    public RatchetMeasures(SourceTree source)
    {
        SortedDictionary<string, int> counts = new(StringComparer.Ordinal);
        List<CSharpCode> everything = [];

        foreach (string project in source.Projects)
        {
            string name = Path.GetFileName(project);
            IReadOnlyList<CSharpCode> files = new ProjectSources(project).Files;

            everything.AddRange(files);
            counts[$"static classes hiding a dependency, {name}"] = files.Sum(file => StaticClasses(file, Kind.HidesADependency));
            counts[$"static classes, other, {name}"] = files.Sum(file => StaticClasses(file, Kind.Other));
            counts[$"static classes, P/Invoke, {name}"] = files.Sum(file => StaticClasses(file, Kind.PInvoke));
            counts[$"non-private static methods, {name}"] = files.Sum(file => Members(file).Count(member => member.Method));
            counts[$"static mutable fields and settable properties, {name}"] = files.Sum(file => Members(file).Count(member => member.MutableField));
            counts[$"extension methods, {name}"] = files.Sum(file => ExtensionMethod().Count(file.Code));

            string suppressions = Path.Combine(project, "BannedApiSuppressions.editorconfig");

            if (File.Exists(suppressions))
            {
                counts[$"banned-API suppressions, {name}"] = File.ReadLines(suppressions).Count(line => line.StartsWith('['));
            }
        }

        string model = Path.Combine(source.Core, "Theseus.Model.csproj");

        if (File.Exists(model))
        {
            counts["package references, Theseus.Model"] = RuntimePackage().Count(File.ReadAllText(model));
        }

        // The shell is one class cut into partials, so it is measured as one: the lines inside its class bodies, and one
        // file however many partials call the log.
        List<CSharpCode> shell = [.. everything.Where(file => Path.GetFileName(file.Path).StartsWith("ShellViewModel", StringComparison.Ordinal))];
        counts["lines in ShellViewModel*.cs"] = shell.Sum(file => ClassBodyLines(file.Text));
        counts["Refresh() call sites"] = everything.Sum(file => RefreshCall().Count(file.Code));
        counts["files calling TheseusLog"] = everything
            .Where(file => !shell.Contains(file))
            .Count(file => Path.GetFileName(file.Path) != "TheseusLog.cs" && TheseusLogCall().IsMatch(file.Code))
            + (shell.Any(file => TheseusLogCall().IsMatch(file.Code)) ? 1 : 0);
        counts["Process.Start calls"] = everything.Sum(file => ProcessStart().Count(file.Code));
        counts["files of classes split into partials"] = everything
            .SelectMany(file => PartialType().Matches(file.Code)
                .Select(match => (Type: $"{FileNamespace().Match(file.Code).Value}.{match.Groups["name"].Value}", file.Path)))
            .Distinct()
            .GroupBy(declaration => declaration.Type, StringComparer.Ordinal)
            .Where(type => type.Count() > 1)
            .Sum(type => type.Count());
        counts["Theseus.Model namespaces in a cycle"] = new NamespaceGraph(source.Core, "Theseus.Model").InCycles().Count;

        Counts = counts;
    }

    private enum Kind
    {
        HidesADependency,
        Other,
        PInvoke,
    }

    /// <summary>Each measure by name, in name order.</summary>
    public IReadOnlyDictionary<string, int> Counts { get; }

    private static int ClassBodyLines(string text)
    {
        string[] lines = text.Split('\n');
        int open = Array.FindIndex(lines, line => line.TrimEnd() == "{");
        int close = Array.FindLastIndex(lines, line => line.TrimEnd() == "}");

        return open < 0 || close <= open ? lines.Length : close - open - 1;
    }

    private static int StaticClasses(CSharpCode file, Kind kind)
    {
        int classes = StaticClass().Count(file.Code);
        Kind found = PInvoke().IsMatch(file.Code) ? Kind.PInvoke
            : HiddenDependency().IsMatch(file.Code) ? Kind.HidesADependency
            : Kind.Other;

        return found == kind ? classes : 0;
    }

    private static IEnumerable<(bool Method, bool MutableField)> Members(CSharpCode file)
    {
        foreach (Match match in StaticMember().Matches(file.Code))
        {
            string[] modifiers = match.Groups["modifiers"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string rest = match.Groups["rest"].Value;

            if (!modifiers.Contains("static") || TypeOrOperator().IsMatch(rest))
            {
                continue;
            }

            int stop = rest.IndexOfAny(['=', ';', '{']);
            string head = stop < 0 ? rest : rest[..stop];
            bool exposed = modifiers.Any(modifier => modifier is "public" or "internal" or "protected");
            bool method = MethodHead().IsMatch(head);
            bool field = !method && stop >= 0 && rest[stop] != '{' && !rest[stop..].StartsWith("=>", StringComparison.Ordinal)
                         && !modifiers.Contains("readonly") && !modifiers.Contains("const");
            bool settable = !method && stop >= 0 && rest[stop] == '{' && SetAccessor().IsMatch(rest[stop..]);

            yield return (method && exposed, field || settable);
        }
    }

    [GeneratedRegex(@"\bstatic\s+(?:partial\s+)?class\s+\w+")]
    private static partial Regex StaticClass();

    [GeneratedRegex(@"\[\s*(?:DllImport|LibraryImport)\b")]
    private static partial Regex PInvoke();

    [GeneratedRegex(@"(?<![\w.])(?:File|Directory|FileInfo|DirectoryInfo|FileStream|Process|TheseusLog|Registry)\s*\.|\bnew\s+(?:FileInfo|DirectoryInfo|FileStream|StreamReader|StreamWriter|Process|ProcessStartInfo|FileSystemWatcher)\b|\bDateTime(?:Offset)?\.(?:Utc)?Now\b|\bTimeZoneInfo\.Local\b|\bEnvironment\.(?:GetFolderPath|GetEnvironmentVariable|SetEnvironmentVariable|ProcessId|CurrentDirectory|MachineName|UserName|TickCount)")]
    private static partial Regex HiddenDependency();

    [GeneratedRegex(@"^[ \t]*(?:\[[^\]\r\n]*\][ \t]*)*(?<modifiers>(?:(?:public|internal|protected|private|static|async|unsafe|extern|partial|new|override|virtual|sealed|abstract|readonly|const|volatile|required)\s+)+)(?<rest>[^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex StaticMember();

    [GeneratedRegex(@"^(?:class|record|struct|interface|enum|event|delegate|implicit|explicit)\b|\boperator\b")]
    private static partial Regex TypeOrOperator();

    [GeneratedRegex(@"\b\w+\s*(?:<[^()]*>)?\s*\(")]
    private static partial Regex MethodHead();

    [GeneratedRegex(@"\b(?:set|init)\s*[;{]")]
    private static partial Regex SetAccessor();

    [GeneratedRegex(@"\bstatic\b[^;{=\r\n]*\(\s*this\s+")]
    private static partial Regex ExtensionMethod();

    [GeneratedRegex(@"(?<!\bvoid\s+)(?<![\w])Refresh\(\)")]
    private static partial Regex RefreshCall();

    [GeneratedRegex(@"\bTheseusLog\.")]
    private static partial Regex TheseusLogCall();

    [GeneratedRegex(@"^[ \t]*(?:\[[^\]\r\n]*\][ \t]*)*(?:(?:public|internal|file|sealed|static|abstract|readonly|ref|unsafe)\s+)*partial\s+(?:record\s+(?:class|struct)|class|record|struct|interface)\s+(?<name>\w+)", RegexOptions.Multiline)]
    private static partial Regex PartialType();

    [GeneratedRegex(@"(?<=^namespace\s+)[\w.]+", RegexOptions.Multiline)]
    private static partial Regex FileNamespace();

    [GeneratedRegex(@"\bProcess\.Start\(")]
    private static partial Regex ProcessStart();

    [GeneratedRegex(@"<PackageReference\b(?![^>]*PrivateAssets=""all"")[^>]*>")]
    private static partial Regex RuntimePackage();
}
