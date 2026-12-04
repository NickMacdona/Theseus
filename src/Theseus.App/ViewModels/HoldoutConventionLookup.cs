using Theseus.Model.Links;

namespace Theseus.App.ViewModels;

/// <summary>
/// The holdout conventions of the projects on the board at one refresh, each found once however often it is asked, from
/// inputs taken on the window's thread: safe to ask from another thread.
/// </summary>
public sealed class HoldoutConventionLookup
{
    private readonly IReadOnlyDictionary<string, HoldoutConventionInput> _inputs;
    private readonly Dictionary<string, HoldoutConventionFound> _found = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    /// <summary>A lookup over each project's inputs.</summary>
    public HoldoutConventionLookup(IReadOnlyDictionary<string, HoldoutConventionInput> inputs) =>
        _inputs = new Dictionary<string, HoldoutConventionInput>(inputs, StringComparer.OrdinalIgnoreCase);

    /// <summary>A project's convention; none for a project it was given no inputs for.</summary>
    public HoldoutConvention Of(string project)
    {
        lock (_gate)
        {
            if (_found.TryGetValue(project, out HoldoutConventionFound? found))
            {
                return found.Convention;
            }
        }

        if (!_inputs.TryGetValue(project, out HoldoutConventionInput? input))
        {
            return HoldoutConvention.None;
        }

        HoldoutConventionFound now = input.Find();

        lock (_gate)
        {
            _found[project] = now;
        }

        return now.Convention;
    }

    /// <summary>Each convention found so far, with its project's inputs.</summary>
    public IReadOnlyList<(string Project, HoldoutConventionInput Input, HoldoutConventionFound Found)> Found
    {
        get
        {
            lock (_gate)
            {
                return [.. _found.Select(pair => (pair.Key, _inputs[pair.Key], pair.Value))];
            }
        }
    }
}
