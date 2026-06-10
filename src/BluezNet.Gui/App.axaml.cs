using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BluezNet.Core;
using BluezNet.Gui.ViewModels;
using BluezNet.Gui.Views;

namespace BluezNet.Gui;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var pairing = new GuiPairingCallbacks();
            var service = new BluetoothService(pairing, AgentCapability.KeyboardDisplay);
            var viewModel = new MainWindowViewModel(service);

            var window = new MainWindow { DataContext = viewModel };
            pairing.Owner = window;            // dialogs are parented to the main window
            desktop.MainWindow = window;

            // Tear down the D-Bus connection / agent on exit.
            desktop.ShutdownRequested += async (_, _) => await viewModel.DisposeAsync();

            // Connect to BlueZ after the window is shown so errors surface in the UI.
            window.Opened += async (_, _) => await viewModel.InitializeAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}