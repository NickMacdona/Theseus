namespace Theseus.Model.Method;

/// <summary>Reads a pipeline file of the method into its stages.</summary>
public sealed class PipelineReading
{
    /// <summary>The pipeline a file holds.</summary>
    /// <exception cref="MethodFormatException">The file is not in the shape a pipeline is written in.</exception>
    public MethodPipeline Read(MethodFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        YamlMap top = new YamlSubset(file.Text).Read();
        string name = top.Text("name") ?? throw new MethodFormatException(1, "it has no 'name:' line");
        List<PipelineStageText> stages = [];

        foreach (object? each in top.List("stages"))
        {
            stages.Add(Stage(each as YamlMap ?? throw new MethodFormatException(top.Line, "a stage that is not a list of names and values"), file.Path));
        }

        if (stages.Count == 0)
        {
            throw new MethodFormatException(top.Line, "it has no stages under 'stages:'");
        }

        return new MethodPipeline(name, top.Text("description") ?? OpeningComment(file.Text), top.Text("mode"), stages, new MethodSource(file.Path));
    }

    private static PipelineStageText Stage(YamlMap stage, string path)
    {
        string id = stage.Text("id") ?? throw new MethodFormatException(stage.Line, "a stage with no 'id:'");

        return new PipelineStageText(
            id,
            stage.Text("role"),
            stage.Text("when"),
            stage.Text("produces"),
            [.. stage.List("outputs").OfType<string>()],
            Gate(stage["gate"], stage.Line),
            stage.Text("skip"),
            stage.Text("independent_of"),
            new MethodSource(path, stage.Line));
    }

    private static StageGate Gate(object? gate, int line) => gate switch
    {
        null => StageGate.None,
        YamlMap map => new StageGate(map.Text("kind") ?? throw new MethodFormatException(map.Line, "a gate with no 'kind:'"),
            map.Text("who"), map.Text("passes_when")),
        _ => throw new MethodFormatException(line, "a gate that is not a list of names and values"),
    };

    private static string OpeningComment(string text) => string.Join(' ', text.ReplaceLineEndings("\n").Split('\n')
        .TakeWhile(line => line.StartsWith('#'))
        .Select(line => line.TrimStart('#').Trim())).Trim();
}
