using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Threading;
using BluezNet.Core;

namespace BluezNet.Gui.ViewModels;

/// <summary>
/// Drives the main window: owns the <see cref="BluetoothService"/>, keeps an
/// observable list of devices in sync with the signal-driven core, mirrors adapter
/// status, and exposes the adapter-level commands (scan / power toggle / refresh).
/// All cross-thread updates from D-Bus signals are marshalled onto the UI thread.
/// </summary>
public sealed class MainWindowViewModel : ViewModelBase, IAsyncDisposable
{
    private readonly BluetoothService _service;
    private readonly Dictionary<string, DeviceViewModel> _byPath = new();

    private string _statusMessage = "Starting…";
    private bool _isReady;

    public MainWindowViewModel(BluetoothService service)
    {
        _service = service;

        ToggleScanCommand = new AsyncRelayCommand(_ => ToggleScanAsync(), _ => _isReady, ReportError);
        TogglePowerCommand = new AsyncRelayCommand(_ => TogglePowerAsync(), _ => _isReady, ReportError);
    }

    public ObservableCollection<DeviceViewModel> Devices { get; } = new();

    public AsyncRelayCommand ToggleScanCommand { get; }
    public AsyncRelayCommand TogglePowerCommand { get; }

    public string AdapterName => _isReady ? _service.Adapter.Name : "—";
    public string AdapterAddress => _isReady ? _service.Adapter.Address : "—";
    public bool IsPowered => _isReady && _service.Adapter.Powered;
    public bool IsDiscovering => _isReady && _service.Adapter.Discovering;
    public string PowerButtonText => IsPowered ? "Power off" : "Power on";
    public string ScanButtonText => IsDiscovering ? "Stop scan" : "Scan";

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    /// <summary>Connects to BlueZ and wires up live updates. Call once after the window opens.</summary>
    public async Task InitializeAsync()
    {
        try
        {
            await _service.InitializeAsync();
        }
        catch (BluezException ex)
        {
            StatusMessage = ex.Message;
            return;
        }

        _service.Adapter.PropertyChanged += OnAdapterChanged;
        _service.Devices.DeviceAdded += OnDeviceAdded;
        _service.Devices.DeviceRemoved += OnDeviceRemoved;

        foreach (var device in _service.Devices.Devices)
            AddDevice(device);

        _isReady = true;
        RaiseAdapterProperties();
        ToggleScanCommand.RaiseCanExecuteChanged();
        TogglePowerCommand.RaiseCanExecuteChanged();
        StatusMessage = "Ready.";
    }

    private async Task ToggleScanAsync()
    {
        if (_service.Adapter.Discovering)
        {
            await _service.Adapter.StopDiscoveryAsync();
            StatusMessage = "Stopped scanning.";
        }
        else
        {
            await _service.Adapter.EnsurePoweredAsync();
            await _service.Adapter.StartDiscoveryAsync();
            StatusMessage = "Scanning for devices…";
        }
    }

    private async Task TogglePowerAsync()
    {
        var target = !_service.Adapter.Powered;
        await _service.Adapter.SetPoweredAsync(target);
        StatusMessage = target ? "Adapter powered on." : "Adapter powered off.";
    }

    // ---- Signal handlers (arrive off the UI thread) ---------------------------------

    private void OnDeviceAdded(BluetoothDevice device)
        => Dispatcher.UIThread.Post(() => AddDevice(device));

    private void OnDeviceRemoved(BluetoothDevice device)
        => Dispatcher.UIThread.Post(() =>
        {
            var key = device.Path.ToString();
            if (_byPath.Remove(key, out var vm))
            {
                vm.Detach();
                Devices.Remove(vm);
            }
        });

    private void OnAdapterChanged(object? sender, PropertyChangedEventArgs e)
        => Dispatcher.UIThread.Post(RaiseAdapterProperties);

    private void AddDevice(BluetoothDevice device)
    {
        var key = device.Path.ToString();
        if (_byPath.ContainsKey(key)) return;
        var vm = new DeviceViewModel(device, _service, ReportError);
        _byPath[key] = vm;
        Devices.Add(vm);
    }

    private void RaiseAdapterProperties()
    {
        RaisePropertyChanged(nameof(AdapterName));
        RaisePropertyChanged(nameof(AdapterAddress));
        RaisePropertyChanged(nameof(IsPowered));
        RaisePropertyChanged(nameof(IsDiscovering));
        RaisePropertyChanged(nameof(PowerButtonText));
        RaisePropertyChanged(nameof(ScanButtonText));
    }

    private void ReportError(Exception ex)
    {
        var message = ex is BluezException bz ? bz.Message : ex.Message;
        Dispatcher.UIThread.Post(() => StatusMessage = message);
    }

    public async ValueTask DisposeAsync() => await _service.DisposeAsync();
}