using System.Windows.Input;

namespace Theseus.App.ViewModels;

/// <summary>A project with items waiting for the owner, such as a spec to accept, on the Waiting for you tab.</summary>
/// <param name="Name">The project's folder name.</param>
/// <param name="Title">The project's title.</param>
/// <param name="Count">How many of its items wait for the owner.</param>
/// <param name="Open">Opens the project, where its items are answered.</param>
public sealed record WaitingProjectRow(string Name, string Title, int Count, ICommand? Open)
{
    /// <summary>"3 items wait for you".</summary>
    public string Text => Count == 1 ? "1 item waits for you" : $"{Count} items wait for you";
}
