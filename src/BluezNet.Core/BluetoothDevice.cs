using System.ComponentModel;
using System.Runtime.CompilerServices;
using Tmds.DBus.Protocol;

namespace BluezNet.Core;

/// <summary>
/// Observable view of a single <c>org.bluez.Device1</c>. The instance is kept
/// alive for the lifetime of the device object and mutated in place as BlueZ
/// emits <c>PropertiesChanged</c> signals, so UI bindings update in real time.
/// </summary>
public sealed class BluetoothDevice : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _address = string.Empty;
    private short? _rssi;
    private bool _paired;
    private bool _connected;
    private bool _trusted;
    private bool _blocked;

    public BluetoothDevice(ObjectPath path)
    {
        Path = path;
    }

    /// <summary>The D-Bus object path, e.g. <c>/org/bluez/hci0/dev_AA_BB_CC_DD_EE_FF</c>.</summary>
    public ObjectPath Path { get; }

    /// <summary>Best available display name (alias, then name, then address).</summary>
    public string Name { get => _name; set => Set(ref _name, value); }

    /// <summary>MAC address, e.g. <c>AA:BB:CC:DD:EE:FF</c>.</summary>
    public string Address { get => _address; set => Set(ref _address, value); }

    /// <summary>Signal strength in dBm, or <c>null</c> when not currently observable.</summary>
    public short? Rssi { get => _rssi; set => Set(ref _rssi, value); }

    public bool Paired { get => _paired; set => Set(ref _paired, value); }
    public bool Connected { get => _connected; set => Set(ref _connected, value); }
    public bool Trusted { get => _trusted; set => Set(ref _trusted, value); }
    public bool Blocked { get => _blocked; set => Set(ref _blocked, value); }

    /// <summary>
    /// Applies a property set: a full snapshot from ObjectManager (on discovery /
    /// enumeration) or a partial update from a <c>PropertiesChanged</c> signal.
    /// Values arrive as D-Bus variants; properties not present are left untouched.
    /// </summary>
    internal void Apply(IReadOnlyDictionary<string, VariantValue> props)
    {
        if (props.TryGetValue("Address", out var addr)) Address = addr.GetString();

        // Only recompute the display name when alias/name actually changed, so a
        // partial update (e.g. an RSSI-only signal) never clobbers a good name.
        var hasAlias = props.TryGetValue("Alias", out var a);
        var hasName = props.TryGetValue("Name", out var n);
        if (hasAlias || hasName)
            Name = ResolveName(hasAlias ? a.GetString() : null, hasName ? n.GetString() : null, Address);

        if (props.TryGetValue("RSSI", out var r)) Rssi = r.GetInt16();
        if (props.TryGetValue("Paired", out var p)) Paired = p.GetBool();
        if (props.TryGetValue("Connected", out var c)) Connected = c.GetBool();
        if (props.TryGetValue("Trusted", out var t)) Trusted = t.GetBool();
        if (props.TryGetValue("Blocked", out var b)) Blocked = b.GetBool();
    }

    /// <summary>Picks the best display name: alias (if meaningful), then name, then address.</summary>
    internal static string ResolveName(string? alias, string? name, string address)
    {
        if (!string.IsNullOrWhiteSpace(alias) && alias != address) return alias;
        if (!string.IsNullOrWhiteSpace(name)) return name;
        if (!string.IsNullOrWhiteSpace(alias)) return alias;
        return string.IsNullOrWhiteSpace(address) ? "(unknown)" : address;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? prop = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
    }
}