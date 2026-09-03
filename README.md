# Monitor Profiles

A simple Windows app that saves and instantly restores multi-monitor setups
(which monitors are on, duplicated, extended, resolution, position, rotation).

![screenshot](Screenshot.png)

## Download

Grab `MonitorProfiles.exe` from the
[Releases](../../releases) page. Single file, no installation.

## Usage

1. Arrange your monitors in *Windows Settings - Display* the way you want.
2. Open the app, type a name, click *Save Current Setup*.
3. Repeat for every configuration you need.
4. Select a profile and click *Apply* (or double click it) to switch instantly.

## Command line

Apply a profile without opening the GUI - handy for desktop shortcuts or hotkeys:

    MonitorProfiles.exe "Profile Name"

Profiles are stored in `%AppData%\MonitorProfiles\profiles.json`.

## How it works

The app uses the Windows *CCD API* (`QueryDisplayConfig` / `SetDisplayConfig`),
the same API Windows uses internally for display settings.

- *Save* captures the full display topology (paths + modes) and records each
  monitor's unique device path, so profiles survive reboots even if Windows
  renumbers the adapters.
- *Apply* remaps the saved monitor identities to the currently connected
  monitors and calls `SetDisplayConfig` with `SDC_APPLY | SDC_SAVE_DB`, so the
  change is instant and persists like a change made through Settings.

## Limitations

- Profiles only work on the PC and monitors they were saved on.
- If a monitor in a profile is physically unplugged, applying fails.

## Build from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

    dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true

Output: `bin\Release\net10.0-windows\win-x64\publish\MonitorProfiles.exe`

## License

MIT