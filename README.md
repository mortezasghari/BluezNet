# BluezNet

A Linux Bluetooth manager written in C# for **Arch Linux**, talking directly to
**BlueZ 5** over the **D-Bus system bus** (`org.bluez`). It ships a CLI and an
Avalonia GUI built on a shared, signal-driven core, and both compile to
**Native AOT** binaries (no .NET runtime needed at install time). No `bluetoothctl`,
no shelling out, no faked functionality — every operation is a real D-Bus call.

- Scan (start/stop discovery) with live device add/remove/RSSI updates
- Pair (with a registered pairing **Agent** so authenticated devices work),
  Trust, Connect, Disconnect, Remove
- Adapter control: power on/off, discovery state, address — adapter resolved
  dynamically (never hardcoded to `hci0`)

## Why these technology choices

- **`Tmds.DBus.Protocol` + `Tmds.DBus.SourceGenerator`**, *not* the reflection-based
  `Tmds.DBus`. The reflection proxies generate code with `Reflection.Emit` at
  runtime, which Native AOT/trimming forbid (`IsDynamicCodeSupported == false`), so
  they throw `PlatformNotSupportedException` under AOT. The source generator emits
  the proxies at compile time from D-Bus introspection XML, with zero runtime
  reflection — so the whole stack is AOT/trim safe.
- **Versions are pinned to `Tmds.DBus.Protocol` 0.21.3 + `Tmds.DBus.SourceGenerator`
  0.0.22.** These two are API-compatible (both use the `Connection` type), and 0.21.3
  is exactly what Avalonia 11.3 pulls in transitively — so the GUI has a single,
  conflict-free Protocol version. (Protocol 0.90+ renamed `Connection` →
  `DBusConnection`, which the published generator 0.0.22 does not target.)
- **BlueZ 5 D-Bus surface only.** BlueZ 5 removed `org.bluez.Manager1`; this app uses
  `org.freedesktop.DBus.ObjectManager` on `/` to enumerate and watch
  adapters/devices, `org.bluez.Adapter1` / `org.bluez.Device1` for control,
  `org.freedesktop.DBus.Properties` for property get/set/watch, and
  `org.bluez.Agent1` + `org.bluez.AgentManager1` for pairing.
- **Avalonia** for the GUI (the only GUI framework used), with compiled bindings so
  it works under AOT.

### Two implementation notes worth knowing

- **Property *changes* are parsed generically, not with the generated typed parser.**
  The source generator's typed `PropertiesChanged`/`GetAll` reader has no
  "skip unknown property" path, so it corrupts on real BlueZ signals, which carry
  many properties we don't model (`ManufacturerData`, `UUIDs`, `Class`, …). Instead
  `BluezPropertyWatch` reads the `a{sv}` payload into a generic `VariantValue` map
  (robust to anything the daemon sends); generated proxies are still used for
  methods and single-property `Get`/`Set`. Adapter properties are likewise read
  individually rather than via `GetAll`.
- **The pairing agent is hand-written** as an `IMethodHandler` (not a generated
  handler) so it can reply `org.bluez.Error.Rejected` precisely when the user
  declines — the generated handler dispatch can't express that cleanly.

## Project layout

```
BluezNet.slnx
src/
  BluezNet.Core/            # Bluetooth core layer (UI-agnostic, AOT-safe)
    DBusXml/                # D-Bus introspection XML -> generated proxies
      org.bluez.Adapter1.xml
      org.bluez.Device1.xml
      org.freedesktop.DBus.ObjectManager.xml
      org.bluez.AgentManager1.xml
    BluetoothService.cs     # owns the system-bus connection + ObjectManager + agent
    AdapterController.cs     # wraps Adapter1 (power, discovery, remove)
    DeviceManager.cs        # live observable device collection + device ops
    PairingAgent.cs         # org.bluez.Agent1 implementation (IMethodHandler)
    BluezPropertyWatch.cs   # robust generic PropertiesChanged subscription
    BluetoothDevice.cs      # observable device model
    IPairingCallbacks.cs    # how the app answers pairing prompts
    BluezConstants.cs       # well-known names / paths
    BluezException.cs       # D-Bus error -> friendly message mapping
  BluezNet.Cli/             # `blueznet` command-line tool (Native AOT)
  BluezNet.Gui/             # `blueznet-gui` Avalonia app (Native AOT)
packaging/
  PKGBUILD                  # makepkg -si  (Native AOT, self-contained)
  blueznet.desktop
  blueznet.svg
```

### Architecture notes

- `BluetoothService.InitializeAsync()` **subscribes to ObjectManager signals before**
  calling `GetManagedObjects()`, then reconciles — so devices discovered in the race
  window are never lost (adds are de-duplicated by object path).
- Each device gets its own `PropertiesChanged` watch for live RSSI / connection /
  pairing updates; `InterfacesRemoved` drops devices that disappear after a scan.
- The core raises plain events; the **CLI** prints them and the **GUI** marshals them
  onto the Avalonia UI thread (`Dispatcher.UIThread`).
- After a successful pair the device is also **trusted** so BlueZ auto-reconnects.

## Prerequisites

```bash
# BlueZ + the .NET SDK (build only) + D-Bus
sudo pacman -S --needed bluez bluez-utils dbus dotnet-sdk

# The daemon must be running (this app never starts/stops it itself):
sudo systemctl enable --now bluetooth.service
```

If the radio is soft-blocked, unblock it (the app can power the adapter on, but it
cannot override an rfkill block):

```bash
rfkill list
rfkill unblock bluetooth
```

## Build & run from source

```bash
dotnet build BluezNet.slnx

# CLI
dotnet run --project src/BluezNet.Cli -- status
dotnet run --project src/BluezNet.Cli -- scan

# GUI
dotnet run --project src/BluezNet.Gui
```

> Note: both app projects set `PublishAot=true`, so even `dotnet run` runs with
> dynamic code disabled (`IsDynamicCodeSupported == false`) to catch AOT
> incompatibilities early.

### Native AOT publish

Produces standalone native binaries (no .NET runtime required to run them):

```bash
dotnet publish src/BluezNet.Cli -c Release -r linux-x64 -o out/cli   # ~3 MB binary
dotnet publish src/BluezNet.Gui -c Release -r linux-x64 -o out/gui   # ~18 MB + bundled Skia/HarfBuzz
./out/cli/blueznet status
```

AOT publishing needs the system C toolchain (the `base-devel` group on Arch).

## CLI usage

```
blueznet status               Show adapter status (powered, discovering, address)
blueznet power <on|off>       Power the adapter on or off
blueznet scan                 Discover devices live (Ctrl+C to stop)
blueznet list                 List known/discovered devices
blueznet pair <MAC>           Pair with a device (then trust it)
blueznet connect <MAC>        Connect to a device
blueznet disconnect <MAC>     Disconnect a device
blueznet trust <MAC>          Mark a device trusted (auto-reconnect)
blueznet remove <MAC>         Remove (unpair) a device
```

Typical flow for a new headset:

```bash
blueznet power on
blueznet scan                 # note the MAC of your device, then Ctrl+C
blueznet pair AA:BB:CC:DD:EE:FF
blueznet connect AA:BB:CC:DD:EE:FF
```

`pair`, `connect`, etc. operate on devices BlueZ already knows about, so run `scan`
first to discover a new device. The CLI registers a `KeyboardDisplay` agent and will
prompt on the console for passkey confirmation / PIN entry.

## GUI

`blueznet-gui` shows adapter status and a live device list with per-device
**Connect / Disconnect / Pair / Trust / Remove** buttons and **Scan** / **Power**
controls. Pairing prompts (confirm passkey, enter PIN/passkey) appear as modal
dialogs from the registered `KeyboardDisplay` agent.

## Error handling

BlueZ/D-Bus errors are mapped to readable messages (shown on the CLI's stderr and the
GUI's status bar), including:

| D-Bus error | Meaning |
|---|---|
| `org.bluez.Error.DoesNotExist` / `UnknownObject` | device/object not found |
| `org.bluez.Error.AuthenticationTimeout` | pairing timed out — re-enter pairing mode |
| `org.bluez.Error.AuthenticationFailed` / `AuthenticationRejected` | wrong PIN/passkey or device refused |
| `org.bluez.Error.InProgress` | device busy |
| `org.bluez.Error.AlreadyExists` / `AlreadyConnected` | already paired / connected |
| `org.bluez.Error.NotReady` / "not powered" | adapter is off |
| `org.freedesktop.DBus.Error.AccessDenied` | gated by polkit — see below |
| `ServiceUnknown` / `NameHasNoOwner` | BlueZ daemon unreachable (is the service running?) |

### polkit / AccessDenied

Some privileged operations on the system bus may be gated by polkit. On a normal
desktop session the logged-in user is usually permitted; if you hit `AccessDenied`,
run as an authorised user or add a polkit rule for `org.bluez`. The app surfaces this
clearly instead of crashing.

## Packaging (Arch Linux)

The package builds **Native AOT** binaries, so there is **no `dotnet-runtime`
runtime dependency**. To build and install locally:

```bash
git commit -am "build"        # makepkg packages committed content
cd packaging
makepkg -si
```

This installs `/usr/bin/blueznet` (CLI), `/usr/bin/blueznet-gui` (GUI), a `.desktop`
entry and an icon. Runtime dependencies: `bluez`, `bluez-utils`, plus `fontconfig` /
`libx11` / `icu` for the GUI.

> Note: `yay -S blueznet` does **not** work — that only applies after the package is
> published to the AUR under a registered, non-colliding name. Use `makepkg -si` as
> above.

## License

MIT.