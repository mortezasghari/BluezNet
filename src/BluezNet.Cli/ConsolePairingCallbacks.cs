using BluezNet.Core;

namespace BluezNet.Cli;

/// <summary>
/// Interactive console implementation of <see cref="IPairingCallbacks"/>.
/// Paired with <see cref="AgentCapability.KeyboardDisplay"/> so BlueZ can ask us
/// to display or enter PINs/passkeys. Console reads are pushed off the D-Bus
/// callback thread so the bus keeps pumping.
/// </summary>
public sealed class ConsolePairingCallbacks : IPairingCallbacks
{
    private readonly object _ioGate = new();

    public Task<string> RequestPinCodeAsync(string devicePath)
        => PromptAsync($"Enter PIN code for {Short(devicePath)}: ", line =>
            string.IsNullOrWhiteSpace(line) ? "0000" : line.Trim());

    public Task<uint> RequestPasskeyAsync(string devicePath)
        => PromptAsync($"Enter passkey (0-999999) for {Short(devicePath)}: ", line =>
            uint.TryParse(line, out var v) ? v : 0u);

    public Task<bool> RequestConfirmationAsync(string devicePath, uint passkey)
        => PromptAsync($"Confirm passkey {passkey:D6} for {Short(devicePath)} [Y/n]: ", YesNo);

    public Task<bool> RequestAuthorizationAsync(string devicePath)
        => PromptAsync($"Authorize pairing with {Short(devicePath)} [Y/n]: ", YesNo);

    public Task<bool> AuthorizeServiceAsync(string devicePath, string uuid)
        => PromptAsync($"Authorize service {uuid} on {Short(devicePath)} [Y/n]: ", YesNo);

    public Task DisplayPinCodeAsync(string devicePath, string pinCode)
    {
        WriteLine($"==> Type this PIN on {Short(devicePath)}: {pinCode}");
        return Task.CompletedTask;
    }

    public Task DisplayPasskeyAsync(string devicePath, uint passkey, ushort entered)
    {
        WriteLine($"==> Passkey for {Short(devicePath)}: {passkey:D6} (entered {entered} digits)");
        return Task.CompletedTask;
    }

    public void Cancel() => WriteLine("==> Pairing request cancelled by the device.");

    private Task<T> PromptAsync<T>(string prompt, Func<string, T> parse) => Task.Run(() =>
    {
        lock (_ioGate)
        {
            Console.Write(prompt);
            return parse(Console.ReadLine() ?? string.Empty);
        }
    });

    private void WriteLine(string text)
    {
        lock (_ioGate) Console.WriteLine(text);
    }

    private static bool YesNo(string line)
        => string.IsNullOrWhiteSpace(line) || line.Trim().StartsWith('y') || line.Trim().StartsWith('Y');

    // Render the trailing dev_XX_XX... segment as a MAC for readability.
    private static string Short(string devicePath)
    {
        var i = devicePath.LastIndexOf("/dev_", StringComparison.Ordinal);
        return i < 0 ? devicePath : devicePath[(i + 5)..].Replace('_', ':');
    }
}