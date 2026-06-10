using System.ComponentModel;
using Avalonia.Threading;
using BluezNet.Core;

namespace BluezNet.Gui.ViewModels;

/// <summary>
/// UI wrapper around a core <see cref="BluetoothDevice"/>. Its job is to marshal the
/// model's <see cref="INotifyPropertyChanged"/> notifications (which arrive on the
/// D-Bus signal thread) onto the Avalonia UI thread, and to expose the per-device
/// commands (Pair / Connect / Disconnect / Trust / Remove).
/// </summary>
public sealed class DeviceViewModel : ViewModelBase
{
    private readonly BluetoothService _service;
    private readonly Action<Exception> _onError;

    public DeviceViewModel(BluetoothDevice model, BluetoothService service, Action<Exception> onError)
    {
        Model = model;
        _service = service;
        _onError = onError;

        model.PropertyChanged += OnModelChanged;

        PairCommand = new AsyncRelayCommand(_ => _service.Devices.PairAndTrustAsync(Model.Path),
            _ => !Model.Paired, _onError);
        ConnectCommand = new AsyncRelayCommand(_ => _service.Devices.ConnectAsync(Model.Path),
            _ => !Model.Connected, _onError);
        DisconnectCommand = new AsyncRelayCommand(_ => _service.Devices.DisconnectAsync(Model.Path),
            _ => Model.Connected, _onError);
        TrustCommand = new AsyncRelayCommand(_ => _service.Devices.SetTrustedAsync(Model.Path, !Model.Trusted),
            onError: _onError);
        RemoveCommand = new AsyncRelayCommand(_ => _service.Adapter.RemoveDeviceAsync(Model.Path),
            _ => Model.Paired, _onError);
    }

    public BluetoothDevice Model { get; }

    public string Address => Model.Address;
    public string Name => Model.Name;
    public string RssiText => Model.Rssi is { } r ? $"{r} dBm" : "—";
    public string TrustLabel => Model.Trusted ? "Untrust" : "Trust";

    public string StateText
    {
        get
        {
            var flags = new List<string>();
            if (Model.Connected) flags.Add("Connected");
            if (Model.Paired) flags.Add("Paired");
            if (Model.Trusted) flags.Add("Trusted");
            if (Model.Blocked) flags.Add("Blocked");
            return flags.Count == 0 ? "Available" : string.Join(" · ", flags);
        }
    }

    public AsyncRelayCommand PairCommand { get; }
    public AsyncRelayCommand ConnectCommand { get; }
    public AsyncRelayCommand DisconnectCommand { get; }
    public AsyncRelayCommand TrustCommand { get; }
    public AsyncRelayCommand RemoveCommand { get; }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Re-raise on the UI thread so bindings update safely.
        Dispatcher.UIThread.Post(() =>
        {
            RaisePropertyChanged(nameof(Name));
            RaisePropertyChanged(nameof(Address));
            RaisePropertyChanged(nameof(RssiText));
            RaisePropertyChanged(nameof(StateText));
            RaisePropertyChanged(nameof(TrustLabel));
            PairCommand.RaiseCanExecuteChanged();
            ConnectCommand.RaiseCanExecuteChanged();
            DisconnectCommand.RaiseCanExecuteChanged();
            RemoveCommand.RaiseCanExecuteChanged();
        });
    }

    /// <summary>Stops listening to the model (called when the device is removed).</summary>
    public void Detach() => Model.PropertyChanged -= OnModelChanged;
}