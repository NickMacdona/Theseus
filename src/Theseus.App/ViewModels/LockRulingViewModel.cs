namespace Theseus.App.ViewModels;

/// <summary>A ruling on a resource, made by the arbiter or by the owner, with the owner's overturn.</summary>
public sealed class LockRulingViewModel
{
    public LockRulingViewModel(string name, string text, Action<string> overturn)
    {
        Name = name;
        Text = text;
        OverturnCommand = new Command(_ => overturn(Name));
    }

    public string Name { get; }

    public string Text { get; }

    public Command OverturnCommand { get; }
}
