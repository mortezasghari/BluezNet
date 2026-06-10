namespace BluezNet.Core;

/// <summary>
/// Well-known D-Bus names, object paths and interface names for the BlueZ 5 stack.
/// BlueZ 5 removed <c>org.bluez.Manager1</c>; adapters and devices are discovered
/// exclusively through <c>org.freedesktop.DBus.ObjectManager</c> on the root object.
/// </summary>
public static class BluezConstants
{
    /// <summary>The system-bus service name owned by the BlueZ daemon.</summary>
    public const string Service = "org.bluez";

    /// <summary>Root object that implements <c>org.freedesktop.DBus.ObjectManager</c>.</summary>
    public const string RootPath = "/";

    /// <summary>Object that implements <c>org.bluez.AgentManager1</c>.</summary>
    public const string AgentManagerPath = "/org/bluez";

    // Interface names (used to recognise objects returned by GetManagedObjects()).
    public const string AdapterInterface = "org.bluez.Adapter1";
    public const string DeviceInterface = "org.bluez.Device1";
    public const string AgentManagerInterface = "org.bluez.AgentManager1";
    public const string AgentInterface = "org.bluez.Agent1";
}