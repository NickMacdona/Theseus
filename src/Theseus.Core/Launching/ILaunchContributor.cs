namespace Theseus.Core.Launching;

/// <summary>Adds to a launch before it is composed: a variable, a hook, a directory, a fact for the opening.</summary>
public interface ILaunchContributor
{
    void Contribute(LaunchDraft draft);
}
