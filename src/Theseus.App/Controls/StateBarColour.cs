using Theseus.Model.Projects;

namespace Theseus.App.Controls;

/// <summary>The colour of a status bar: the resource key the state colour dictionaries give it.</summary>
/// <param name="Mark">What the bar shows.</param>
public sealed record StateBarColour(RollupMark Mark)
{
    /// <summary>The brush's resource key: Done quiet, Under way and Waiting for you in their chip colours, the rest grey.</summary>
    public string Key => Mark switch
    {
        RollupMark.Done => "StateDoneQuietBrush",
        RollupMark.UnderWay => "StateBusyBrush",
        RollupMark.WaitingForYou => "StateWaitingBrush",
        _ => "StateToDoBrush",
    };
}
