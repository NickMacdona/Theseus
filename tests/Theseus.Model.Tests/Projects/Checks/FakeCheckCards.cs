using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.Tests.Projects.Checks;

/// <summary>The board's Review and Tests cards, remembering what was made, started, told and paused.</summary>
internal sealed class FakeCheckCards : ICheckCards
{
    public List<(WorkstreamRole Role, IReadOnlyList<string> Reach)> Made { get; } = [];

    public List<(string Key, string Brief)> Started { get; } = [];

    public List<(string Card, string Text, bool Start)> Told { get; } = [];

    public List<(string Card, string Reason)> Paused { get; } = [];

    public HashSet<string> Running { get; } = [];

    public string CardFor(CheckStepFacts step, WorkstreamRole role, IReadOnlyList<string> reach)
    {
        Made.Add((role, reach));

        return role == WorkstreamRole.Reviewer ? "review-card" : "tests-card";
    }

    public bool IsRunning(string key) => Running.Contains(key);

    public void Start(string key, string brief) => Started.Add((key, brief));

    public void Tell(string builder, string text, bool start) => Told.Add((builder, text, start));

    public void Pause(string builder, string reason) => Paused.Add((builder, reason));
}
