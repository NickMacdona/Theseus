using System.ComponentModel;

namespace Theseus.ViewModels.Tests.Primitives;

/// <summary>A stand-in view model that reports a change when told to.</summary>
public sealed class ChangingOwner : INotifyPropertyChanged
{
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Reports that a property changed.</summary>
    public void Change(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
