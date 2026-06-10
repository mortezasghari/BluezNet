using Tmds.DBus.Protocol;
using Tmds.DBus.SourceGenerator;

namespace BluezNet.Core;

/// <summary>
/// Top-level entry point to the BlueZ stack. Owns the <b>system-bus</b> connection,
/// the root ObjectManager subscription and the exported pairing agent. Resolves the
/// adapter dynamically (no hardcoded <c>hci0</c>) and exposes an
/// <see cref="AdapterController"/> and <see cref="DeviceManager"/>.
///
/// Lifecycle: construct, <see cref="InitializeAsync"/>, use, then
/// <see cref="DisposeAsync"/>. After initialisation read <c>Devices.Devices</c> for
/// the current list and subscribe to the manager's events for live updates.
/// </summary>
public sealed class BluetoothService : IAsyncDisposable
{
    private readonly IPairingCallbacks _pairingCallbacks;
    private readonly AgentCapability _capability;

    private Connection? _connection;
    private IDisposable? _addedWatch;
    private IDisposable? _removedWatch;
    private bool _agentRegistered;

    public BluetoothService(IPairingCallbacks pairingCallbacks,
        AgentCapability capability = AgentCapability.KeyboardDisplay)
    {
        _pairingCallbacks = pairingCallbacks;
        _capability = capability;
    }

    /// <summary>The resolved adapter. Valid only after <see cref="InitializeAsync"/>.</summary>
    public AdapterController Adapter { get; private set; } = null!;

    /// <summary>The live device collection. Valid only after <see cref="InitializeAsync"/>.</summary>
    public DeviceManager Devices { get; private set; } = null!;

    /// <summary>
    /// Connects to the system bus, subscribes to ObjectManager signals <b>before</b>
    /// enumerating (to avoid missing devices), registers the pairing agent, resolves
    /// the adapter and seeds the device collection.
    /// </summary>
    public async Task InitializeAsync()
    {
        try
        {
            _connection = new Connection(Address.System!);
            await _connection.ConnectAsync();
        }
        catch (Exception ex)
        {
            throw new BluezException("org.freedesktop.DBus.Error.NoServer",
                "Could not connect to the D-Bus system bus. Is dbus running?", ex);
        }

        Devices = new DeviceManager(_connection);
        var objectManager = new OrgFreedesktopDBusObjectManagerProxy(
            _connection, BluezConstants.Service, BluezConstants.RootPath);

        // 1) Subscribe FIRST so nothing discovered between now and the enumeration is lost.
        _addedWatch = await objectManager.WatchInterfacesAddedAsync((ex, e) =>
        {
            if (ex is null) Devices.OnInterfacesAdded(e.Object, e.Interfaces);
        });
        _removedWatch = await objectManager.WatchInterfacesRemovedAsync((ex, e) =>
        {
            if (ex is null) Devices.OnInterfacesRemoved(e.Object, e.Interfaces);
        });

        // 2) Export and register the pairing agent so authenticated pairings can complete.
        _connection.AddMethodHandler(new PairingAgent(_pairingCallbacks));

        // 3) Enumerate everything and reconcile with what the signals may already have added.
        var managed = await BluezException.GuardAsync("enumerate BlueZ objects",
            () => objectManager.GetManagedObjectsAsync());

        ObjectPath? adapterPath = null;
        foreach (var (path, interfaces) in managed)
        {
            if (adapterPath is null && interfaces.ContainsKey(BluezConstants.AdapterInterface))
                adapterPath = path;

            if (interfaces.ContainsKey(BluezConstants.DeviceInterface))
                Devices.OnInterfacesAdded(path, interfaces);
        }

        if (adapterPath is null)
            throw new BluezException("org.bluez.Error.NoAdapter",
                "No Bluetooth adapter was found. Is a controller plugged in and is " +
                "bluetooth.service running? (sudo systemctl enable --now bluetooth.service)");

        Adapter = new AdapterController(_connection, adapterPath.Value);
        await Adapter.InitializeAsync();

        // 4) Make our agent the system default for pairing requests.
        await RegisterAgentAsync();
    }

    private async Task RegisterAgentAsync()
    {
        var agentManager = new OrgBluezAgentManager1Proxy(
            _connection!, BluezConstants.Service, BluezConstants.AgentManagerPath);
        var agentPath = new ObjectPath(PairingAgent.AgentPath);

        await BluezException.GuardAsync("register pairing agent", async () =>
        {
            await agentManager.RegisterAgentAsync(agentPath, _capability.ToString());
            await agentManager.RequestDefaultAgentAsync(agentPath);
        });
        _agentRegistered = true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_agentRegistered && _connection is not null)
        {
            try
            {
                var agentManager = new OrgBluezAgentManager1Proxy(
                    _connection, BluezConstants.Service, BluezConstants.AgentManagerPath);
                await agentManager.UnregisterAgentAsync(new ObjectPath(PairingAgent.AgentPath));
            }
            catch { /* daemon may already be gone */ }
        }

        _connection?.RemoveMethodHandler(PairingAgent.AgentPath);
        _addedWatch?.Dispose();
        _removedWatch?.Dispose();
        if (Devices is not null) await Devices.DisposeAsync();
        if (Adapter is not null) await Adapter.DisposeAsync();
        _connection?.Dispose();
    }
}