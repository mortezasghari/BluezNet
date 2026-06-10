using Tmds.DBus.Protocol;

namespace BluezNet.Core;

/// <summary>
/// A BlueZ/D-Bus failure translated into an application-level message.
/// <see cref="ErrorName"/> preserves the original D-Bus error name so callers
/// can branch on it; <see cref="Message"/> is safe to show to a user.
/// </summary>
public sealed class BluezException : Exception
{
    /// <summary>The original D-Bus error name, e.g. <c>org.bluez.Error.AuthenticationFailed</c>.</summary>
    public string ErrorName { get; }

    public BluezException(string errorName, string message, Exception? inner = null)
        : base(message, inner)
    {
        ErrorName = errorName;
    }

    /// <summary>
    /// Runs a D-Bus operation and rethrows any <see cref="DBusException"/> as a
    /// <see cref="BluezException"/> carrying a human-friendly message.
    /// </summary>
    /// <param name="action">A short verb describing the operation, e.g. "pair" or "connect".</param>
    public static async Task GuardAsync(string action, Func<Task> operation)
    {
        try
        {
            await operation().ConfigureAwait(false);
        }
        catch (DBusException ex)
        {
            throw Translate(action, ex);
        }
    }

    /// <inheritdoc cref="GuardAsync(string,System.Func{System.Threading.Tasks.Task})"/>
    public static async Task<T> GuardAsync<T>(string action, Func<Task<T>> operation)
    {
        try
        {
            return await operation().ConfigureAwait(false);
        }
        catch (DBusException ex)
        {
            throw Translate(action, ex);
        }
    }

    /// <summary>Maps a raw <see cref="DBusException"/> to a friendly <see cref="BluezException"/>.</summary>
    public static BluezException Translate(string action, DBusException ex)
    {
        var name = ex.ErrorName ?? "org.freedesktop.DBus.Error.Failed";
        var detail = string.IsNullOrWhiteSpace(ex.ErrorMessage) ? ex.Message : ex.ErrorMessage;

        string message = name switch
        {
            "org.bluez.Error.DoesNotExist" or
            "org.freedesktop.DBus.Error.UnknownObject" =>
                $"Cannot {action}: device or object not found.",

            "org.bluez.Error.NotReady" =>
                $"Cannot {action}: the adapter is not ready. Is it powered on?",

            "org.bluez.Error.Failed" when detail.Contains("not powered", StringComparison.OrdinalIgnoreCase) =>
                $"Cannot {action}: the adapter is not powered on.",

            "org.bluez.Error.AuthenticationTimeout" =>
                $"Cannot {action}: pairing timed out. Put the device in pairing mode and try again.",

            "org.bluez.Error.AuthenticationFailed" =>
                $"Cannot {action}: authentication failed (wrong PIN/passkey or the device refused).",

            "org.bluez.Error.AuthenticationRejected" =>
                $"Cannot {action}: the device rejected the pairing request.",

            "org.bluez.Error.AuthenticationCanceled" =>
                $"Cannot {action}: pairing was cancelled.",

            "org.bluez.Error.InProgress" =>
                $"Cannot {action}: the device is busy (an operation is already in progress).",

            "org.bluez.Error.AlreadyExists" =>
                $"Already done: the device is already paired.",

            "org.bluez.Error.AlreadyConnected" =>
                $"Already done: the device is already connected.",

            "org.bluez.Error.NotConnected" =>
                $"Cannot {action}: the device is not connected.",

            "org.bluez.Error.NotAvailable" =>
                $"Cannot {action}: the device is not available / out of range.",

            "org.bluez.Error.NotSupported" =>
                $"Cannot {action}: the operation is not supported by this device.",

            "org.freedesktop.DBus.Error.AccessDenied" =>
                $"Cannot {action}: access denied. This operation may be gated by polkit — " +
                "try again as an authorised user or adjust the polkit rules.",

            "org.freedesktop.DBus.Error.ServiceUnknown" or
            "org.freedesktop.DBus.Error.NameHasNoOwner" =>
                "The BlueZ daemon is unreachable. Is bluetooth.service running? " +
                "(sudo systemctl enable --now bluetooth.service)",

            _ => $"Cannot {action}: {detail} ({name}).",
        };

        return new BluezException(name, message, ex);
    }
}