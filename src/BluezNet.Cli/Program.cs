using BluezNet.Cli;
using BluezNet.Core;

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    PrintUsage();
    return 0;
}

var command = args[0].ToLowerInvariant();
var rest = args.Skip(1).ToArray();

// The agent must stay registered for the whole process, so we initialise the
// service once and tear it down on exit.
await using var service = new BluetoothService(new ConsolePairingCallbacks(), AgentCapability.KeyboardDisplay);

try
{
    await service.InitializeAsync();
}
catch (BluezException ex)
{
    Console.Error.WriteLine($"error: {ex.Message}");
    return 2;
}

try
{
    return command switch
    {
        "status" => await StatusAsync(service),
        "power" => await PowerAsync(service, rest),
        "scan" => await ScanAsync(service),
        "list" => ListDevices(service),
        "pair" => await DeviceOpAsync(service, rest, "pair", PairAsync),
        "connect" => await DeviceOpAsync(service, rest, "connect",
            (s, d) => s.Devices.ConnectAsync(d.Path)),
        "disconnect" => await DeviceOpAsync(service, rest, "disconnect",
            (s, d) => s.Devices.DisconnectAsync(d.Path)),
        "trust" => await DeviceOpAsync(service, rest, "trust",
            (s, d) => s.Devices.SetTrustedAsync(d.Path, true)),
        "remove" => await DeviceOpAsync(service, rest, "remove",
            (s, d) => s.Adapter.RemoveDeviceAsync(d.Path)),
        _ => Unknown(command),
    };
}
catch (BluezException ex)
{
    Console.Error.WriteLine($"error: {ex.Message}");
    return 1;
}

// ---- Commands -----------------------------------------------------------------------

static async Task<int> StatusAsync(BluetoothService service)
{
    var a = service.Adapter;
    Console.WriteLine($"Adapter:     {a.Path}");
    Console.WriteLine($"Name:        {a.Name}");
    Console.WriteLine($"Address:     {a.Address}");
    Console.WriteLine($"Powered:     {(a.Powered ? "yes" : "no")}");
    Console.WriteLine($"Discovering: {(a.Discovering ? "yes" : "no")}");
    await Task.CompletedTask;
    return 0;
}

static async Task<int> PowerAsync(BluetoothService service, string[] rest)
{
    if (rest.Length != 1 || rest[0] is not ("on" or "off"))
    {
        Console.Error.WriteLine("usage: blueznet power <on|off>");
        return 64;
    }

    await service.Adapter.SetPoweredAsync(rest[0] == "on");
    Console.WriteLine($"Adapter powered {rest[0]}.");
    return 0;
}

static async Task<int> ScanAsync(BluetoothService service)
{
    await service.Adapter.EnsurePoweredAsync();

    void OnAdded(BluetoothDevice d) => Console.WriteLine($"[+] {Format(d)}");
    void OnRemoved(BluetoothDevice d) => Console.WriteLine($"[-] {d.Address}  {d.Name}");
    void OnChanged(BluetoothDevice d) => Console.WriteLine($"[~] {Format(d)}");

    service.Devices.DeviceAdded += OnAdded;
    service.Devices.DeviceRemoved += OnRemoved;
    service.Devices.DeviceChanged += OnChanged;

    Console.WriteLine("Scanning… (press Ctrl+C to stop)\n");
    foreach (var d in service.Devices.Devices.OrderByDescending(d => d.Rssi ?? short.MinValue))
        Console.WriteLine($"[=] {Format(d)}");

    using var stop = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };

    await service.Adapter.StartDiscoveryAsync();
    try
    {
        await Task.Delay(Timeout.Infinite, stop.Token);
    }
    catch (TaskCanceledException) { /* Ctrl+C */ }
    finally
    {
        service.Devices.DeviceAdded -= OnAdded;
        service.Devices.DeviceRemoved -= OnRemoved;
        service.Devices.DeviceChanged -= OnChanged;
        try { await service.Adapter.StopDiscoveryAsync(); } catch (BluezException) { }
        Console.WriteLine("\nStopped scanning.");
    }
    return 0;
}

static int ListDevices(BluetoothService service)
{
    var devices = service.Devices.Devices
        .OrderByDescending(d => d.Connected)
        .ThenByDescending(d => d.Paired)
        .ThenByDescending(d => d.Rssi ?? short.MinValue)
        .ToList();

    if (devices.Count == 0)
    {
        Console.WriteLine("No devices known. Run 'blueznet scan' to discover devices.");
        return 0;
    }

    Console.WriteLine($"{"ADDRESS",-18} {"RSSI",5} {"STATE",-20} NAME");
    foreach (var d in devices)
        Console.WriteLine($"{d.Address,-18} {RssiText(d),5} {State(d),-20} {d.Name}");
    return 0;
}

static async Task<int> PairAsync(BluetoothService service, BluetoothDevice device)
{
    Console.WriteLine($"Pairing with {device.Name} ({device.Address})…");
    await service.Devices.PairAndTrustAsync(device.Path);
    Console.WriteLine("Paired and trusted (will auto-reconnect).");
    return 0;
}

// ---- Helpers ------------------------------------------------------------------------

static async Task<int> DeviceOpAsync(BluetoothService service, string[] rest, string verb,
    Func<BluetoothService, BluetoothDevice, Task> op)
{
    if (rest.Length != 1)
    {
        Console.Error.WriteLine($"usage: blueznet {verb} <MAC>");
        return 64;
    }

    var device = service.Devices.FindByAddress(rest[0]);
    if (device is null)
    {
        Console.Error.WriteLine(
            $"error: device {rest[0]} is not known. Run 'blueznet scan' first to discover it.");
        return 1;
    }

    await op(service, device);
    if (verb is not "pair") // PairAsync prints its own confirmation
        Console.WriteLine($"{Capitalize(verb)} succeeded for {device.Name} ({device.Address}).");
    return 0;
}

static int Unknown(string command)
{
    Console.Error.WriteLine($"error: unknown command '{command}'.\n");
    PrintUsage();
    return 64;
}

static string Format(BluetoothDevice d)
    => $"{d.Address}  {RssiText(d),5}  {State(d),-20} {d.Name}";

static string RssiText(BluetoothDevice d) => d.Rssi is { } r ? $"{r}" : "—";

static string State(BluetoothDevice d)
{
    var flags = new List<string>();
    if (d.Connected) flags.Add("connected");
    if (d.Paired) flags.Add("paired");
    if (d.Trusted) flags.Add("trusted");
    return flags.Count == 0 ? "—" : string.Join(",", flags);
}

static string Capitalize(string s) => char.ToUpperInvariant(s[0]) + s[1..];

static void PrintUsage()
{
    Console.WriteLine(
        """
        blueznet — a BlueZ 5 Bluetooth manager (D-Bus system bus)

        Usage:
          blueznet status               Show adapter status (powered, discovering, address)
          blueznet power <on|off>       Power the adapter on or off
          blueznet scan                 Discover devices live (Ctrl+C to stop)
          blueznet list                 List known/discovered devices
          blueznet pair <MAC>           Pair with a device (then trust it)
          blueznet connect <MAC>        Connect to a device
          blueznet disconnect <MAC>     Disconnect a device
          blueznet trust <MAC>          Mark a device trusted (auto-reconnect)
          blueznet remove <MAC>         Remove (unpair) a device

        MAC format: AA:BB:CC:DD:EE:FF (run 'scan' first so the device is known).
        """);
}