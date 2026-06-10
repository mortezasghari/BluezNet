using Avalonia.Controls;
using BluezNet.Core;

namespace BluezNet.Gui;

/// <summary>
/// GUI implementation of <see cref="IPairingCallbacks"/>. Shows modal dialogs for
/// confirmation/passkey/PIN requests and informational dialogs for displayed
/// passkeys. Registered with <see cref="AgentCapability.KeyboardDisplay"/>.
/// </summary>
public sealed class GuiPairingCallbacks : IPairingCallbacks
{
    /// <summary>Set once the main window exists, so dialogs are parented correctly.</summary>
    public Window? Owner { get; set; }

    public async Task<string> RequestPinCodeAsync(string devicePath)
    {
        var pin = await Dialogs.PromptAsync(Owner, "Pairing", $"Enter the PIN for {Mac(devicePath)}:", numeric: false);
        return pin ?? string.Empty;
    }

    public async Task<uint> RequestPasskeyAsync(string devicePath)
    {
        var text = await Dialogs.PromptAsync(Owner, "Pairing", $"Enter the passkey for {Mac(devicePath)}:", numeric: true);
        return uint.TryParse(text, out var v) ? v : 0u;
    }

    public Task<bool> RequestConfirmationAsync(string devicePath, uint passkey)
        => Dialogs.ConfirmAsync(Owner, "Confirm pairing",
            $"Does {Mac(devicePath)} show this passkey?\n\n{passkey:D6}");

    public Task<bool> RequestAuthorizationAsync(string devicePath)
        => Dialogs.ConfirmAsync(Owner, "Authorize pairing", $"Allow pairing with {Mac(devicePath)}?");

    public Task<bool> AuthorizeServiceAsync(string devicePath, string uuid)
        => Dialogs.ConfirmAsync(Owner, "Authorize service",
            $"Allow {Mac(devicePath)} to use service\n{uuid}?");

    public Task DisplayPinCodeAsync(string devicePath, string pinCode)
        => Dialogs.InfoAsync(Owner, "Pairing", $"Type this PIN on {Mac(devicePath)}:\n\n{pinCode}");

    public Task DisplayPasskeyAsync(string devicePath, uint passkey, ushort entered)
        => Dialogs.InfoAsync(Owner, "Pairing", $"Passkey for {Mac(devicePath)}:\n\n{passkey:D6}");

    public void Cancel() { /* the open dialog's Close handler resolves the request */ }

    private static string Mac(string devicePath)
    {
        var i = devicePath.LastIndexOf("/dev_", StringComparison.Ordinal);
        return i < 0 ? devicePath : devicePath[(i + 5)..].Replace('_', ':');
    }
}