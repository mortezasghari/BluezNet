namespace BluezNet.Core;

/// <summary>
/// Negotiated IO capability advertised to BlueZ when registering the agent.
/// Governs which <c>org.bluez.Agent1</c> callbacks the daemon will invoke.
/// </summary>
public enum AgentCapability
{
    /// <summary>Auto-confirms "just works" pairings; ideal for headless use and most headphones.</summary>
    NoInputNoOutput,
    DisplayOnly,
    DisplayYesNo,
    KeyboardOnly,
    /// <summary>Full interactive capability — prompt the user for PIN/passkey/confirmation.</summary>
    KeyboardDisplay,
}

/// <summary>
/// How the application supplies pairing answers. The CLI prompts on the console;
/// the GUI shows dialogs; a headless host can auto-confirm. The
/// <see cref="PairingAgent"/> delegates every BlueZ callback to this interface so
/// the core stays UI-agnostic.
/// </summary>
public interface IPairingCallbacks
{
    /// <summary>Provide a legacy PIN code for the given device.</summary>
    Task<string> RequestPinCodeAsync(string devicePath);

    /// <summary>Provide a numeric passkey (0–999999) for the given device.</summary>
    Task<uint> RequestPasskeyAsync(string devicePath);

    /// <summary>
    /// Confirm that the displayed passkey matches the one on the remote device.
    /// Return <c>true</c> to accept, <c>false</c> to reject.
    /// </summary>
    Task<bool> RequestConfirmationAsync(string devicePath, uint passkey);

    /// <summary>Authorize an incoming "just works" pairing. Return <c>true</c> to accept.</summary>
    Task<bool> RequestAuthorizationAsync(string devicePath);

    /// <summary>Authorize a service (UUID) on a paired device. Return <c>true</c> to accept.</summary>
    Task<bool> AuthorizeServiceAsync(string devicePath, string uuid);

    /// <summary>Show a PIN the user must type on the remote device.</summary>
    Task DisplayPinCodeAsync(string devicePath, string pinCode);

    /// <summary>Show a passkey; <paramref name="entered"/> reports remote typing progress.</summary>
    Task DisplayPasskeyAsync(string devicePath, uint passkey, ushort entered);

    /// <summary>The pending request was cancelled by the remote/daemon.</summary>
    void Cancel();
}