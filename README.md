# Monitor Tool

A small Windows desktop tool that remembers your monitor setup and lets you switch
between the common arrangements with one click:

- **Extend** - every display gets its own part of the desktop.
- **Duplicate** - two or more displays show the same picture (mirroring).
- **Disconnect** - switch a display off without unplugging it.
- **Enable** - switch a display back on, including displays that were powered off.

The tool remembers monitors that are *not* currently connected, so a display that is
switched off (or unplugged) still shows up in the list and can be re-targeted later.
When you power such a display back on it can join a mirrored group again.

---

## GitHub repository

The folder [`github/`](github) is a self contained replica of this project that is
laid out the way a public GitHub repository would be: source, `README.md` with the
build instructions, `.gitignore`, an MIT `LICENSE` and a GitHub Action
(`.github/workflows/build.yml`) that builds the solution and publishes the three
single file executables as workflow artifacts.

Copy that folder somewhere, `git init`, add a remote and push - it is ready to go.

---

## Requirements

| | |
|---|---|
| OS | Windows 10 / 11 (x64, x86 or arm64) |
| SDK | .NET 10 SDK (built and tested with 10.0.400) |
| Runtime | .NET 10 Desktop Runtime, not needed for the published single file build |

No third party NuGet packages are used, so the solution restores and builds offline.

## Build and run

```powershell
# Build everything
dotnet build MonitorTool.slnx

# Run the app
dotnet run --project src\MonitorTool\MonitorTool.csproj

# Or run the built executable directly
src\MonitorTool\bin\Debug\net10.0-windows\MonitorTool.exe
```

The application is a normal WinForms window (`Monitor Tool`), it needs no elevation and
it does not install anything.

### Single file build

`publish.ps1` publishes a self contained executable that runs on any PC, no .NET
runtime needed:

```powershell
# One architecture (default win-x64)
powershell -ExecutionPolicy Bypass -File publish.ps1

# All three architectures at once
powershell -ExecutionPolicy Bypass -File publish.ps1 -All
```

| Parameter | Meaning |
|---|---|
| `-Rid <rid>` | Target runtime, e.g. `win-x64`, `win-arm64`, `win-x86`. |
| `-All` | Publishes `win-x64`, `win-arm64` and `win-x86`. |
| `-Configuration <cfg>` | `Release` (default) or `Debug`. |
| `-OutputRoot <dir>` | Where the folders are written, `dist` by default. |

The result is one `.exe` per architecture, nothing else is needed next to it:

```
dist\win-x64\MonitorTool.exe     49.6 MB
dist\win-arm64\MonitorTool.exe   48.4 MB
dist\win-x86\MonitorTool.exe     46.2 MB
```

The executable understands two switches that are handy for a quick check without
opening the window:

```powershell
.\dist\win-x64\MonitorTool.exe --dump     # prints the current display state
.\dist\win-x64\MonitorTool.exe --help     # prints the usage text
```

---

## Using the app

The window has two lists and a row of buttons.

### Displays list

Shows every monitor the machine knows about, including the ones that are currently off.

| Column | Meaning |
|---|---|
| Monitor | Model name, e.g. `LG 27UP850` |
| State | `In use`, `Connected` (plugged in but off the desktop) or `Not connected` (remembered, unplugged) |
| Resolution | Current or native resolution |
| Hz | Refresh rate the monitor runs at, e.g. `144 Hz`, `59.9 Hz`, `-` when it is not on the desktop |
| Position | Top left corner inside the virtual desktop |
| Port | The output the monitor is plugged into, `DVI 2`, `DisplayPort 1`, ... |

The columns always fill the width of the table, they are scaled down when the window
gets too narrow, so no empty strip is left next to the last column. The window opens
at 1160x700 and can be resized down to 900x560.

### Actions

| Button | What it does |
|---|---|
| **Duplicate selected** | Select two or more displays and press the button (or double click a row) to mirror them. |
| **Extend all** | Removes all mirroring, so every display becomes an independent part of the desktop again. |
| **Disconnect** | Switches the selected displays off. They stay in the list and keep their saved position. |
| **Enable** | Switches the selected displays back on at their saved position. |
| **Save current layout** | Captures the arrangement that is on screen right now and stores it under a name. |
| **Apply layout** | Switches to a saved layout. |
| **Edit** | Opens a saved layout and lets you tick which displays take part in it. Every entry shows the resolution and the refresh rate of the display. |
| **Delete** | Removes a saved layout. |

### Typical workflow

1. Arrange the displays the way you like it in Windows (Settings -> System -> Display).
2. Press **Save current layout** and give it a name, e.g. `Desk`.
3. Move a display, or disable it in Windows, and press **Save current layout** again,
   e.g. as `Presentation`.
4. From now on **Apply layout** switches between both arrangements, no matter whether the
   display is currently on or off.

---

## Where the layouts are stored

```
%LOCALAPPDATA%\MonitorTool\Profiles
```

For example `C:\Users\<you>\AppData\Local\MonitorTool\Profiles\Desk.json`.

Every layout is a separate JSON file, so a single damaged file can never take all of
them down. The files are plain text and can be inspected or copied to another machine.

---

## How it works

Everything is done through the Windows **Display Configuration API**
(`QueryDisplayConfig` / `SetDisplayConfig`), which is the only API that can describe
mirroring properly.

* A monitor is identified by its PnP instance key (`DISPLAY\{MFG}\{INSTANCE}`), which is
  stable across topology changes. The display name is resolved from
  `HKLM\SYSTEM\CurrentControlSet\Enum\DISPLAY`.
* Displays that are currently off are found in the same registry key, which is how the
  tool can show monitors that are powered off.
* Windows keeps **one device instance per output**, not per monitor. A monitor that was
  plugged into a different output before therefore leaves a second instance behind, and
  the same model shows up twice. The list shows such a record only once and names the
  other output in the tooltip of the row.
* Mirroring is expressed as *one source driving two targets*. The mode table is rebuilt
  from scratch for every change and contains only the entries that the submitted paths
  actually reference - Windows rejects the request (error 87) otherwise.
* A mirrored group is driven at the resolution of its *smallest* member, so a 1080p
  panel can be mirrored with a 1440p or 4K panel. The picture is scaled down by
  Windows, the refresh rate of every panel is kept.
* Windows hands out a temporary id for a monitor that is part of a mirrored group and
  only accepts it while the group stays exactly the same. The tool therefore submits
  the stable id of the target, which is taken from the `UID<id>` part of the monitor
  instance (`DISPLAY\{MFG}\{INSTANCE}`).
* The virtual desktop is normalised so that it starts at `(0,0)` and is tiled without
  holes; a layout that overlaps falls back to an automatic side-by-side arrangement.
* Exactly one source has to sit at `(0,0)`, the one of the primary display. Windows
  refuses the request (error 87) when two or none of them are at that spot.
* All calls use the legacy (non virtual-aware) mode, which is the mode that display
  drivers expect in the desktop configuration they are given.
* Applying a layout submits inactive paths for the connected monitors that should stay
  off and saves the result with `SDC_SAVE_TO_DATABASE`. That is what makes the layout
  survive a restart and keeps Windows from turning a disconnected monitor back on when
  it wakes up or a fullscreen game changes the display mode.

Set the environment variable `MONITORTOOL_DEBUG=1` to dump every path and mode that is
submitted to Windows.

---

## Project layout

```
MonitorTool.slnx
publish.ps1                   single file self contained build
src\MonitorTool.Core\        Core library (no UI)
    Core\DisplayService.cs     capture + apply engine
    Core\LayoutBuilder.cs      the layout transformations the buttons use
    Core\MonitorIdentity.cs    stable monitor identity + model name
    Core\MonitorRegistry.cs    remembers monitors that are not connected
    Core\ProfileStore.cs       JSON storage of the saved layouts
    Models\                    MonitorInfo, DisplayProfile, VideoSignalData
    Native\                    DisplayConfig / GDI interop
src\MonitorTool\             WinForms application
    UI\MainForm.cs             main window
    UI\Dialogs.cs              save / edit dialogs
    UI\Theme.cs                dark theme
    app.ico                    application icon
tools\MonitorProbe\          Console test harness
```

## MonitorProbe (test harness)

`MonitorProbe` drives the same core code from the command line. It is useful to check
what Windows currently reports and to reproduce a problem without the GUI.

```powershell
dotnet run --project tools\MonitorProbe\MonitorProbe.csproj -- dump
dotnet run --project tools\MonitorProbe\MonitorProbe.csproj -- u-sim
```

| Command | Effect |
|---|---|
| `dump` | Prints the current display state. |
| `db` | Prints the display configuration saved in Windows' database. |
| `clone` | Mirrors the first two active displays. |
| `extend` | Removes mirroring from every display. |
| `set <i>=<x>,<y>` | Moves display `<i>` to the given position. |
| `drop [index]` | Disconnects a display (index optional). |
| `enable` | Enables the first idle display. |
| `reset` | Restores a simple reference arrangement (the first two displays of the desktop side by side, everything else off). |
| `restore <name>` | Applies a saved layout from the profile folder and prints the result. |
| `u-sim` | Runs the complete user flow with assertions and prints PASS/FAIL per check. |

`u-sim` puts the machine back into the reference arrangement when it finishes, so it can
be run without leaving the machine in a different state. It also covers the tricky part
of the mirroring: a display that is switched off can be switched on again next to a
mirrored group, which is the case where Windows hands out a new target id.

---

## Notes and limitations

* The tool changes the display configuration of the running session. Some drivers refuse
  to change a mode while a full screen application is running.
* Rotated layouts and mixed refresh rates are preserved when a layout is saved, but the
  tool always asks for the mode Windows reports as active.
* Only the source that drives a display is stored per monitor. A display that is
  switched off uses the preferred mode of its target when it is enabled again.
* A mirrored group needs a single source, so the two panels of a group always show the
  same picture at the resolution of the smaller panel.
