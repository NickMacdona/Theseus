using System.ComponentModel;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.Method;
using Theseus.App.Platform.Dispatching;
using Theseus.App.ViewModels;
using Theseus.Infrastructure.Persistence.Method;
using Theseus.Model.Instructions;
using Theseus.Model.Method;
using Theseus.Model.Settings;
using Theseus.ViewModels.Method;
using Theseus.ViewModels.Primitives;

namespace Theseus.App.Composition;

/// <summary>
/// The Method window: the method read from the folder Options names, or the installed plugin's, opened from File, Method
/// or Ctrl+Shift+M through the command kept in the application's resources under <see cref="OpenKey"/>.
/// </summary>
public sealed class MethodModule(StartupState startup)
{
    /// <summary>The application resource holding the command that opens the Method window.</summary>
    public const string OpenKey = "OpenMethodWindow";

    private const string PluginName = "agentic-factory";

    private MethodWindow? _window;

    /// <summary>Builds the window's model and puts its open command where the main window finds it.</summary>
    public void Wire(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();
        SettingsStore settings = services.GetRequiredService<SettingsStore>();
        MethodFolderWatcher watcher = new MethodFolderWatcher(TimeSpan.FromMilliseconds(400));

        MethodViewModel model = new MethodViewModel(
            new MethodFolder(() => settings.Read().MethodFolder,
                () => InstalledPlugins.Read(startup.Folders.ClaudeConfig).FirstOrDefault(plugin => plugin.Name == PluginName)?.InstallPath),
            new MethodReading(new MethodFolderFiles()),
            watcher,
            new WpfUiDispatcher(startup.Dispatcher),
            new MethodDesktop(shell.OpenFile, () => (Window?)_window ?? startup.App?.MainWindow),
            work => Task.Run(work),
            chosen => settings.Write(settings.Read() with { MethodFolder = chosen }));

        model.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName == nameof(MethodViewModel.IsOpen) && !model.IsOpen)
            {
                _window?.Close();
            }
        };

        startup.App?.Resources[OpenKey] = new Command(_ => Open(model, settings));
    }

    private void Open(MethodViewModel model, SettingsStore settings)
    {
        model.OpenCommand.Execute(null);

        if (_window is not null)
        {
            _window.Activate();

            return;
        }

        _window = new MethodWindow(model, settings.Read().MethodWindow,
            placement => settings.Write(settings.Read() with { MethodWindow = placement }))
        {
            Owner = startup.App?.MainWindow,
        };
        _window.Closed += (_, _) =>
        {
            _window = null;
            model.IsOpen = false;
        };
        _window.Show();
    }
}
