using Theseus.App.ViewModels;

namespace Theseus.App.Features.Board;

/// <summary>What the live sessions panel binds to, under the names the shell gives the same things.</summary>
public sealed record LiveSessionsPanelViewModel(SessionsViewModel Sessions, RelayCommand ToggleSessionsPanelCommand);
