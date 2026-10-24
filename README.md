# Monitor Tool

A small Windows desktop tool that remembers your monitor setup and switches between
the common arrangements with one click.

<!-- Screenshots go here -->

| What it does | |
|---|---|
| **Extend** | Every display gets its own part of the desktop. |
| **Duplicate** | Two or more displays show the same picture (mirroring). |
| **Disconnect** | Switch a display off without unplugging it. |
| **Enable** | Switch a display back on, including displays that were powered off. |
| **Layouts** | Save the arrangement on screen and switch back to it later. |

The tool remembers monitors that are *not* currently connected, so a display that is
switched off (or unplugged) still shows up in the list and can be re-targeted later.
When you power such a display back on it can join a mirrored group again.

Everything is done through the Windows Display Configuration API, there is no
registry patching, no driver specific hack and no service. The tool needs no
elevation and installs nothing.

---

## Table of contents

- [Download](#download)
- [Build from source](#build-from-source)
- [Publish a single file executable](#publish-a-single-file-executable)
- [Using the app](#using-the-app)
- [Where the layouts are stored](#where-the-layouts-are-stored)
- [How it works](#how-it-works)
- [Project layout](#project-layout)
- [MonitorProbe (test harness)](#monitorprobe-test-harness)
- [Notes and limitations](#notes-and-limitations)
- [License](#license)

---

## Download

Grab the `.exe` for your architecture from the [Releases](../../releases) page and
run it. There is nothing to install, the .NET runtime is inside the file.

| File | Runs on |
|---|---|
| `MonitorTool-win-x64.exe` | Windows 10 / 11 on Intel or AMD processors |
| `MonitorTool-win-arm64.exe` | Windows 11 on ARM (Snapdragon, etc.) |
| `MonitorTool-win-x86.exe` | 32 bit Windows |

> The first start of a single file build unpacks a few megabytes into the temp
> folder, so it takes a second longer than the following starts.
>
> The file is not code signed, so SmartScreen may complain once. Click
> **More info** → **Run anyway**.

Requirements: Windows 10 version 1607 or newer, or Windows 11. Windows 7 and 8.1
are not supported by the .NET runtime the app is built on.

---

## Build from source

### Prerequisites

* Windows 10 / 11
* The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

No third party NuGet packages are used, so the solution restores and builds
offline once the SDK is installed.

### Build and run

```powershell
git clone https://github.com/LordPotato9/Monitor-Profiles.git
cd Monitor-Profiles

# Build everything
dotnet build MonitorTool.slnx

# Run the app
dotnet run --project src\MonitorTool\MonitorTool.csproj

# Or run the built executable directly
src\MonitorTool\bin\Debug\net10.0-windows\MonitorTool.exe
```

The application is a normal WinForms window (`Monitor Tool`).

### The two switches

```powershell
MonitorTool.exe --dump     # prints the detected displays and exits
MonitorTool.exe --help     # prints the usage text
```

`--dump` is the quickest way to see what the tool makes of a machine, it prints the
same information the window shows:

```
Monitor Tool 1.0.0.0
active=3 connected=4 remembered=2

  LG 27UP850           In use         DisplayPort 1    2560x1440 - 144 Hz - at 0, 0
  Samsung Odyssey G5   In use         DisplayPort 2    1920x1080 - 165 Hz - at -1920, 0
  ASUS TUF VG249Q      Connected      HDMI 1           not part of the desktop
```

---

## Publish a single file executable

`publish.ps1` builds one self contained `.exe` per architecture. It contains the
runtime, so the result runs on a PC without .NET.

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

The result is one `.exe` per architecture and nothing else next to it:

```
dist\win-x64\MonitorTool.exe     49.6 MB
dist\win-arm64\MonitorTool.exe   48.4 MB
dist\win-x86\MonitorTool.exe     46.2 MB
```

The script fails the build if anything but the executable ends up in the output
folder, so the result is always a single file you can mail or drop on a USB stick.

The same three executables are built by the GitHub Action in
`.github/workflows/build.yml`, they can be downloaded from the run summary.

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

1. Arrange the displays the way you like it in Windows (Settings → System → Display).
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

The folder is created when the app starts, a fresh machine starts with an empty list.

A layout is tied to the identity of the monitors it contains
(`DISPLAY\{MFG}\{INSTANCE}`), so copying a layout file to a different machine does
not bring the arrangement over - the monitors simply do not match.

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

---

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
| `clone` | Mirrors the first two active displays. |
| `extend` | Removes mirroring from every display. |
| `set <i>=<x>,<y>` | Moves display `<i>` to the given position. |
| `drop [index]` | Disconnects a display (index optional). |
| `enable` | Enables the first idle display. |
| `reset` | Restores a simple reference arrangement (the first two displays side by side). |
| `restore <name>` | Applies a saved layout from the profile folder. |
| `u-sim` | Runs the complete user flow with assertions and prints PASS/FAIL per check. |

`u-sim` puts the machine back into the arrangement it found when it finishes, so it
can be run without leaving the machine in a different state. It also covers the tricky
part of the mirroring: a display that is switched off can be switched on again next to
a mirrored group, which is the case where Windows hands out a new target id.

```
  setup: 3 active displays
    [PASS] duplicate succeeded  (3 displays enabled.)
    [PASS] all displays are still on the desktop
    ...
    [PASS] a layout with a clone group can be applied  (3 displays enabled.)
    [PASS] a display can be switched on next to a clone group  (4 displays enabled.)
    [PASS] the switched on display joined the desktop

    ALL CHECKS PASSED
```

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
* Windows 7 and 8.1 are not supported, the .NET runtime the app is built on does not
  run on them.
* The executable is not code signed.

---

## License

MIT, see [LICENSE](LICENSE).
