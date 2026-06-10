using System.ComponentModel;
using System.Runtime.CompilerServices;
using Tmds.DBus.Protocol;
using Tmds.DBus.SourceGenerator;

namespace BluezNet.Core;

/// <summary>
/// Wraps the resolved <c>org.bluez.Adapter1</c>: power, discovery and device
/// removal, plus an observable view of the adapter's own state. The object path
/// is resolved dynamically by <see cref="BluetoothService"/> (never hardcoded to
/// <c>hci0</c>).
/// </summary>
public sealed class AdapterController : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Connection _connection;
    private readonly OrgBluezAdapter1Proxy _adapter;
    private IDisposable? _propertyWatch;

    private bool _powered;
    private bool _discovering;
    private string _address = string.Empty;
    private string _name = string.Empty;

    internal AdapterController(Connection connection, ObjectPath path)
    {
        Path = path;
        _connection = connection;
        _adapter = new OrgBluezAdapter1Proxy(connection, BluezConstants.Service, path.ToString());
    }

    /// <summary>The adapter's D-Bus object path, e.g. <c>/org/bluez/hci0</c>.</summary>
    public ObjectPath Path { get; }

    public bool Powered { get => _powered; private set => Set(ref _powered, value); }
    public bool Discovering { get => _discovering; private set => Set(ref _discovering, value); }
    public string Address { get => _address; private set => Set(ref _address, value); }
    public string Name { get => _name; private set => Set(ref _name, value); }

    /// <summary>Loads the initial property snapshot and starts watching for changes.</summary>
    internal async Task InitializeAsync()
    {
        // Read properties individually (single-variant reads): robust regardless of the
        // many other Adapter1 properties the daemon exposes. See BluezPropertyWatch for
        // why we avoid the source generator's typed property parser.
        await BluezException.GuardAsync("read adapter properties", async () =>
        {
            Powered = await _adapter.GetPoweredPropertyAsync();
            Discovering = await _adapter.GetDiscoveringPropertyAsync();
            Address = await _adapter.GetAddressPropertyAsync();
            var alias = await _adapter.GetAliasPropertyAsync();
            Name = string.IsNullOrWhiteSpace(alias) ? await _adapter.GetNamePropertyAsync() : alias;
        });

        _propertyWatch = await BluezPropertyWatch.WatchAsync(
            _connection, Path.ToString(), BluezConstants.AdapterInterface, OnPropertiesChanged);
    }

    private void OnPropertiesChanged(Dictionary<string, VariantValue> changed, string[] invalidated)
    {
        if (changed.TryGetValue("Powered", out var powered)) Powered = powered.GetBool();
        if (changed.TryGetValue("Discovering", out var discovering)) Discovering = discovering.GetBool();
        if (changed.TryGetValue("Address", out var address)) Address = address.GetString();
        if (changed.TryGetValue("Alias", out var alias) && !string.IsNullOrWhiteSpace(alias.GetString()))
            Name = alias.GetString();
        else if (changed.TryGetValue("Name", out var name) && !string.IsNullOrWhiteSpace(name.GetString()))
            Name = name.GetString();
    }

    /// <summary>Powers the adapter on or off (Bluetooth radio).</summary>
    public Task SetPoweredAsync(bool powered)
        => BluezException.GuardAsync(powered ? "power on adapter" : "power off adapter",
            () => _adapter.SetPoweredPropertyAsync(powered));

    /// <summary>Ensures the radio is on; the supported alternative to touching the systemd unit.</summary>
    public async Task EnsurePoweredAsync()
    {
        if (!Powered)
            await SetPoweredAsync(true);
    }

    public Task StartDiscoveryAsync()
        => BluezException.GuardAsync("start discovery", _adapter.StartDiscoveryAsync);

    public Task StopDiscoveryAsync()
        => BluezException.GuardAsync("stop discovery", _adapter.StopDiscoveryAsync);

    /// <summary>Removes a device (and its pairing) from the adapter.</summary>
    public Task RemoveDeviceAsync(ObjectPath device)
        => BluezException.GuardAsync("remove device", () => _adapter.RemoveDeviceAsync(device));

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? prop = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
    }

    public ValueTask DisposeAsync()
    {
        _propertyWatch?.Dispose();
        return ValueTask.CompletedTask;
    }
}