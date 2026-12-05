namespace Theseus.Model.Worktrees;

/// <summary>Coding steps' scratch worktrees, one per building card, each a detached copy of the step's own code.</summary>
public interface IScratchWorktrees
{
    /// <summary>Whether the step has a scratch worktree now.</summary>
    bool Exists(string builder);

    /// <summary>Makes the step's scratch worktree afresh from <paramref name="code"/>, its own git worktree; why it could not, or null.</summary>
    string? Make(string builder, string code);

    /// <summary>Removes the step's scratch worktree, if there is one, and what its repository still records of it.</summary>
    void Remove(string builder);

    /// <summary>Removes every scratch worktree but those <paramref name="keep"/> names, then the folder itself when it is empty.</summary>
    void RemoveAllBut(Func<string, bool> keep);
}
