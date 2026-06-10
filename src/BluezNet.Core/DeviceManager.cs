using System.Collections.Concurrent;
using Tmds.DBus.Protocol;
using Tmds.DBus.SourceGenerator;

namespace BluezNet.Core;

/// <summary>
/// Maintains a live, observable collection of <see cref="BluetoothDevice"/>s driven
/// by ObjectManager (<c>InterfacesAdded</c>/<c>InterfacesRemoved</c>) and per-device
/// <c>PropertiesChanged</c> signals, and wraps the per-device operations
/// (pair / connect / disconnect / trust).
///
/// Mutations are serialised under a lock; change notifications are raised as events
/// so the CLI and GUI can react (the GUI marshals them onto the UI thread).
/// </summary>
public sealed class DeviceManager : IAsyncDisposable
{
    private readonly Connection _connection;
    private readonly object _gate = new();
    private readonly ConcurrentDictionary<ObjectPath, BluetoothDevice> _devices = new();
    private readonly Dictionary<ObjectPath, IDisposable> _deviceWatches = new();

    internal DeviceManager(Connection connection)
    {
        _connection = connection;
    }

    /// <summary>Raised when a device first appears (discovery or enumeration).</summary>
    public event Action<BluetoothDevice>? DeviceAdded;

    /// <summary>Raised when a device disappears (dropped off after a scan or removed).</summary>
    public event Action<BluetoothDevice>? DeviceRemoved;

    /// <summary>Raised after any property of a device changes.</summary>
    public event Action<BluetoothDevice>? DeviceChanged;

    /// <summary>Current snapshot of all known devices.</summary>
    public IReadOnlyCollection<BluetoothDevice> Devices => _devices.Values.ToList();

    /// <summary>Looks up a device by MAC address (case-insensitive), or <c>null</c>.</summary>
    public BluetoothDevice? FindByAddress(string mac)
        => _devices.Values.FirstOrDefault(d =>
            string.Equals(d.Address, mac, StringComparison.OrdinalIgnoreCase));

    // ---- Signal handling (called by BluetoothService) -------------------------------

    /// <summary>
    /// Processes a single object's interface set: if it carries <c>org.bluez.Device1</c>,
    /// the device is added (or updated) and a per-device property watch is established.
    /// </summary>
    internal void OnInterfacesAdded(ObjectPath path, Dictionary<string, Dictionary<string, VariantValue>> interfaces)
    {
        if (!interfaces.TryGetValue(BluezConstants.DeviceInterface, out var props))
            return;

        bool isNew;
        BluetoothDevice device;
        lock (_gate)
        {
            isNew = !_devices.TryGetValue(path, out device!);
            if (isNew)
            {
                device = new BluetoothDevice(path);
                _devices[path] = device;
            }
            device!.Apply(props);
        }

        if (isNew)
        {
            // Watch this device's own PropertiesChanged for RSSI/Connected/Paired updates.
            _ = WatchDeviceAsync(path, device);
            DeviceAdded?.Invoke(device);
        }
        else
        {
            DeviceChanged?.Invoke(device);
        }
    }

    /// <summary>Removes a device when its <c>org.bluez.Device1</c> interface goes away.</summary>
    internal void OnInterfacesRemoved(ObjectPath path, string[] interfaces)
    {
        if (!interfaces.Contains(BluezConstants.DeviceInterface))
            return;

        BluetoothDevice? device;
        lock (_gate)
        {
            if (!_devices.TryRemove(path, out device))
                return;
            if (_deviceWatches.Remove(path, out var watch))
                watch.Dispose();
        }

        if (device is not null)
            DeviceRemoved?.Invoke(device);
    }

    private async Task WatchDeviceAsync(ObjectPath path, BluetoothDevice device)
    {
        try
        {
            var watch = await BluezPropertyWatch.WatchAsync(_connection, path.ToString(), BluezConstants.DeviceInterface,
                (changed, invalidated) =>
                {
                    device.Apply(changed);
                    // BlueZ clears RSSI (e.g. out of range) via the invalidated list.
                    if (invalidated.Contains("RSSI")) device.Rssi = null;
                    DeviceChanged?.Invoke(device);
                });

            bool stillPresent;
            lock (_gate)
            {
                stillPresent = _devices.ContainsKey(path);
                if (stillPresent) _deviceWatches[path] = watch;
            }
            // The device was removed while we were subscribing — undo.
            if (!stillPresent) watch.Dispose();
        }
        catch (DBusException)
        {
            // Device vanished mid-subscription; nothing to watch.
        }
    }

    // ---- Device operations ----------------------------------------------------------

    private OrgBluezDevice1Proxy Proxy(ObjectPath path)
        => new(_connection, BluezConstants.Service, path.ToString());

    public Task PairAsync(ObjectPath path)
        => BluezException.GuardAsync("pair", () => Proxy(path).PairAsync());

    public Task CancelPairingAsync(ObjectPath path)
        => BluezException.GuardAsync("cancel pairing", () => Proxy(path).CancelPairingAsync());

    public Task ConnectAsync(ObjectPath path)
        => BluezException.GuardAsync("connect", () => Proxy(path).ConnectAsync());

    public Task DisconnectAsync(ObjectPath path)
        => BluezException.GuardAsync("disconnect", () => Proxy(path).DisconnectAsync());

    /// <summary>Sets the device's <c>Trusted</c> flag so BlueZ auto-reconnects it.</summary>
    public Task SetTrustedAsync(ObjectPath path, bool trusted)
        => BluezException.GuardAsync("trust", () => Proxy(path).SetTrustedPropertyAsync(trusted));

    /// <summary>
    /// Pairs, then trusts the device so it reconnects automatically afterwards —
    /// the recommended flow for headsets/keyboards.
    /// </summary>
    public async Task PairAndTrustAsync(ObjectPath path)
    {
        await PairAsync(path);
        await SetTrustedAsync(path, true);
    }

    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            foreach (var w in _deviceWatches.Values) w.Dispose();
            _deviceWatches.Clear();
        }
        return ValueTask.CompletedTask;
    }
}