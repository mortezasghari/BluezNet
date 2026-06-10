using Tmds.DBus.Protocol;
using Tmds.DBus.SourceGenerator;

namespace BluezNet.Core;

/// <summary>
/// Subscribes to <c>org.freedesktop.DBus.Properties.PropertiesChanged</c> for a given
/// object + interface, parsing the payload generically into a
/// <see cref="VariantValue"/> map. This is deliberately used instead of the source
/// generator's typed property watcher: BlueZ emits many properties we don't model
/// (ManufacturerData, UUIDs, Class, …) and the generated typed parser has no
/// "skip unknown" path, so it corrupts on real-world signals. Reading generically is
/// robust to any property the daemon sends.
/// </summary>
internal static class BluezPropertyWatch
{
    /// <param name="onChanged">Receives (changed properties, invalidated property names).</param>
    public static ValueTask<IDisposable> WatchAsync(Connection connection, string path, string @interface,
        Action<Dictionary<string, VariantValue>, string[]> onChanged)
    {
        var rule = new MatchRule
        {
            Type = MessageType.Signal,
            Sender = BluezConstants.Service,
            Path = path,
            Interface = "org.freedesktop.DBus.Properties",
            Member = "PropertiesChanged",
            Arg0 = @interface,
        };

        return SignalHelper.WatchSignalAsync(connection, rule, Read,
            (ex, value) =>
            {
                if (ex is null) onChanged(value.Changed, value.Invalidated);
            },
            emitOnCapturedContext: false);

        static (Dictionary<string, VariantValue> Changed, string[] Invalidated) Read(Message message, object? _)
        {
            var reader = message.GetBodyReader();
            reader.ReadString(); // the interface name whose properties changed
            var changed = reader.ReadDictionaryOfStringToVariantValue();
            var invalidated = reader.ReadArrayOfString();
            return (changed, invalidated);
        }
    }
}