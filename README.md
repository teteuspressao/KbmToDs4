# KbmToDs4 — Keyboard & Mouse → Virtual DualShock 4

<p align="center"><img src="docs/icon.png" width="128" alt="KbmToDs4 icon"></p>

**KbmToDs4** turns your keyboard and mouse into a **virtual DualShock 4 controller** (via the ViGEmBus driver), so you can play games and use apps that only accept a gamepad.

- Strict **1:1 mapping**: every key or button drives exactly one controller input.
- A dedicated **mouse → right stick engine** with smooth 360° aim.
- A **Desktop / Controller mode toggle** that locks and hides the cursor while you play.
- Low latency: native Win32 hooks, Raw Input, and a high-resolution report thread running at up to 1000 Hz.

<p align="center"><img src="docs/screenshot.png" width="860" alt="KbmToDs4 v2 with the 3D controller"></p>

### Made for offline and single-player games
KbmToDs4 is designed for **offline / single-player games**, emulators and apps that only accept a controller. That is where it is meant to be used.

> [!WARNING]
> **Online games: use at your own risk.**
> KbmToDs4 has **not been tested in online games**. Many online games and anti-cheat systems forbid input-conversion tools, virtual controllers or global input hooks, and using them may get your account **suspended or banned**.
> The author takes **no responsibility** for bans, lost progress, or any other damage caused by using this software. Check each game's rules before using it. The software is provided "as is", without warranty of any kind (see [LICENSE](LICENSE)).

---

## Table of contents
1. [Features](#features)
2. [Requirements](#requirements)
3. [Installation](#installation)
4. [Quick start](#quick-start)
5. [Default mapping](#default-mapping)
6. [Settings explained](#settings-explained)
7. [Hiding physical controllers (HidHide)](#hiding-physical-controllers-hidhide)
8. [Compatibility notes](#compatibility-notes)
9. [Building from source](#building-from-source)
10. [Project structure](#project-structure)
11. [Troubleshooting](#troubleshooting)
12. [Support the project](#support-the-project)
13. [License & credits](#license--credits)

---

## Features

| Feature | Details |
|---|---|
| Virtual DualShock 4 | Appears to Windows as a standard DS4 (VID 054C / PID 05C4) through ViGEmBus |
| 1:1 mapping editor | Turn the 3D controller with the mouse, click a button on it, then press a key, mouse button or scroll. Duplicates are blocked and conflicts are highlighted |
| Mouse → right stick | Separate X/Y sensitivity, anti-deadzone (0–100%), Linear / Exponential / S-curve response, smoothing, exact return to center |
| Sub-step precision | Movement smaller than one stick step is saved and sent on the next reports, so slow aim is not lost to rounding |
| Overflow carry | Movement above 100% stick can be kept for a few milliseconds and delivered right after, instead of being dropped |
| 360° aim | Mouse direction is computed over a short time window, so the stick moves at any angle (not just 8 directions) |
| Desktop / Controller toggle | One key switches modes. In Controller mode the cursor is locked to the game window and hidden |
| Emergency key | `Pause/Break` always exits Controller mode and frees the cursor |
| Profiles | A profiles tab to load, save, import and delete JSON profiles, and to choose the default one. The last session is saved automatically |
| Live view | The on-screen controller lights up as you press, with stick position, axis values and loop rate |
| HidHide integration | Optionally hides your *physical* controllers so games only see one controller |
| Dark UI | Clean dark-themed interface |

## Requirements
- Windows 10 or 11 (x64)
- **[ViGEmBus driver](https://github.com/nefarius/ViGEmBus/releases)** (required; the app installs it for you)
- *Optional:* **[HidHide](https://github.com/nefarius/HidHide/releases)**, only if you want to hide physical controllers (the app can install it too)

The release `.exe` is self-contained, so you do **not** need to install .NET.

## Installation
1. Go to the [Releases](../../releases) page of this repository and download one of these:
   - **`KbmToDs4.exe`**: just the app. Download it and double-click.
   - **`KbmToDs4-vX.Y.Z.zip`**: the app plus ready-made profiles (the default one and *Max precision*), this README and the license. Extract it anywhere and run `KbmToDs4.exe`.
2. Keep the app in its own folder, because it creates a `profiles` folder next to itself.
3. Open it. If a driver is missing, a **setup screen** appears:
   - **ViGEmBus** is required. The app only opens after it is installed.
   - **HidHide** is optional. It is offered the first time you open the app.
   - Click **Install**, accept the Windows permission prompt and follow the installer. Restart Windows if asked.

Setup downloads the official installers from the author's GitHub releases and checks their SHA-256 before opening them. To see the screen again, run `KbmToDs4.exe --setup`. If you have no internet on that PC, install [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) by hand.

> ViGEmBus is no longer developed by its author, but its last version still works on Windows 10/11.

## Quick start
1. Open KbmToDs4 and then your game.
2. Focus the game window and press the **toggle key** (default `'`, the quotes key; the app finds it on your keyboard layout, including ABNT2; configurable in the UI).
3. The cursor is locked to the center of the game window and hidden. Mapped keys now drive the controller.
4. Press the toggle key again, or `Pause/Break`, to go back to the desktop.

- In Controller mode, **mapped** keys are not passed to Windows. **Unmapped** keys still work normally.
- The toggle key is always consumed by the app. If you need that key for typing, choose another toggle key in the UI.

## Default mapping

| Keyboard / Mouse | DualShock 4 |
|---|---|
| Mouse movement | Right stick |
| W / A / S / D | Left stick |
| C | R3 |
| Left click / Right click | R2 / L2 |
| Space | Cross |
| Mouse 5 | Circle |
| Arrow Left / Right / Up | D-pad Left / Right / Up |
| B | D-pad Down |
| Tab | Touchpad click |

The other buttons start empty. The *Max precision* profile maps every button.

### 1:1 rule
- Each physical input drives **one** controller input, and each controller input is driven by **one** physical input.
- To reassign an occupied slot, press **Clear** first. If you try to use an input that is already assigned, the slot that owns it is highlighted in red.
- Mouse movement can only drive the right stick.
- The toggle and emergency keys cannot be mapped.
- No macros, no turbo, and no reading of game memory.

## Settings explained

| Setting | What it does | Tip |
|---|---|---|
| **Sensitivity X / Y** | Multiplies horizontal or vertical mouse speed | Start at 1.0 and tune per game |
| **Speed for 100%** | Mouse speed (counts/s) that gives full stick deflection | Lower it to reach full deflection with smaller movements |
| **Anti-deadzone** | Minimum stick deflection as soon as the mouse moves (0–100%) | Match the game's inner deadzone (often 10–25%). At **100%** the stick always goes to full deflection in the mouse's direction |
| **Curve** | Linear, Exponential (`r^exp`) or S-curve (`3r² − 2r³`) | Linear is the most mouse-like. An exponent below 1 can offset a game's own exponential curve |
| **Smoothing** | Exponential smoothing, frame-rate independent | 0% = rawest and fastest |
| **Window** | Moving average (ms) of the mouse speed. It never gets shorter than your mouse's own report interval | About 1000 ÷ game FPS is the smoothest. Lower = less delay (default 6 ms) |
| **Overflow carry** | How much movement above 100% is kept and delivered right after (ms) | 0 = drop it (default 22 ms) |
| **Sub-step precision** | Keeps movement smaller than one stick step | Leave it on |
| **Poll rate** | How often the controller report is sent (60–1000 Hz) | 1000 Hz gives the lowest latency |
| **Invert Y** | Inverts vertical aim | |

**Presets:** the app starts with *Perfect Profile (Default)*, saved as `profiles/perfil_perfeito_padrao.json` (sensitivity 0.52, 3643 counts/s, anti-deadzone 6%, smoothing 5%). `profiles/max_precision.json` has no smoothing and no anti-deadzone. Profiles from v1 still load, but the aim will feel different, because the engine changed.

## Hiding physical controllers (HidHide)
If a physical controller is also connected (for example a DualSense), some games see **two** controllers. If you have [HidHide](https://github.com/nefarius/HidHide/releases) installed:

1. Tick **"Hide physical controllers (HidHide)"** in the Settings tab.
2. The app hides every physical gaming device and turns on HidHide's device hiding. The **virtual DS4 is never hidden**.
3. When you untick the option or close the app, everything that the app hid is restored. If the app crashes, the hidden devices are restored on the next start.

**Notes:**
- Do **not** add your game to HidHide's *Applications* list. Programs on that list can still see the hidden controllers.
- The HidHide CLI must be available at its default install path. If it is not found, the option shows *"HidHide not installed"*.

## Compatibility notes

**DS4Windows**
- You do **not** need DS4Windows to use KbmToDs4.
- If DS4Windows is running, it may treat the virtual DS4 as a real one and create *another* virtual controller, which duplicates your input. Close DS4Windows while using KbmToDs4.

**Steam Input**
- With *PlayStation Configuration Support* enabled, Steam may remap the virtual DS4. If inputs are duplicated or swapped, disable Steam Input for that game.

**Administrator games (UIPI)**
- Low-level hooks cannot see input sent to windows that run as administrator unless KbmToDs4 is also elevated. If your game or launcher runs as admin, run KbmToDs4 as admin too.

**Anti-cheat**
- Global hooks and virtual drivers may be flagged by anti-cheat software or forbidden by a game's terms of service. **KbmToDs4 is intended for offline / single-player games. It has not been tested in online games, and using it there is entirely at your own risk.**

## Building from source
Building requires the **[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)**.

To build:

```powershell
dotnet build src\KbmToDs4 -c Release
```

To run:

```powershell
dotnet run -c Release --project src\KbmToDs4
```

To publish a single self-contained `.exe` (the same as the release build):

```powershell
dotnet publish src\KbmToDs4 -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o publish
```

NuGet dependencies: [`Nefarius.ViGEm.Client`](https://www.nuget.org/packages/Nefarius.ViGEm.Client) and [`HelixToolkit.Wpf.SharpDX`](https://www.nuget.org/packages/HelixToolkit.Wpf.SharpDX).

## Project structure
```
src/KbmToDs4/
├── Core/                 Ds4Control, PhysicalInput, KeyboardLayout, MappingTable, Native (P/Invoke)
├── InputHook/            WH_KEYBOARD_LL + WH_MOUSE_LL + Raw Input on a dedicated thread
├── VirtualController/    ViGEm DS4 wrapper, report builder, null fallback
├── MappingValidator/     1:1 bijection, conflict detection, defaults
├── MouseToStickEngine/   Sensitivity, curves, anti-deadzone, smoothing, sub-step precision, overflow carry
├── ConfigManager/        Profile model + atomic JSON load/save
├── Engine/               ControllerEngine (report loop), CursorLock, HidHideManager, DriverSetup
├── Assets/               App icon and the 3D controller model
├── Gui/                  MainForm, SetupForm, ControllerView, ControllerModel (3D), ControllerMesh, Widgets, DarkTheme
└── Program.cs            Single instance, cursor safety on exit/crash
```

### Threads
| Thread | Priority | Job |
|---|---|---|
| `InputHook` | Highest | Message loop for low-level hooks and `WM_INPUT`. Callbacks only do lock-free updates on `InputState` |
| `ReportLoop` | Highest | High-resolution waitable timer → build report → submit only on change (100 ms keep-alive) |
| UI | Normal | WinForms, with WPF for the 3D controller. Reads a snapshot at ~30 Hz for diagnostics |

### Profiles
Profiles are JSON files in `profiles/` next to the `.exe`. The current state is saved automatically on exit. Example mapping:

```json
"Mapping": {
  "LeftStickUp": "Key:W",
  "RightStickMouse": "Mouse:Move",
  "R2": "Mouse:Left",
  "R1": "Wheel:Up",
  "Triangle": "Mouse:X1"
}
```

If a hand-edited profile contains invalid or duplicate entries, they are **dropped with a warning** when it is loaded, so the 1:1 rule always holds.

## Troubleshooting

| Problem | Fix |
|---|---|
| "Virtual DS4 MISSING" | Restart Windows, then run `KbmToDs4.exe --setup` |
| The toggle key does nothing | Click **Change** next to *Toggle* and press the key you want |
| Game sees two controllers | Close DS4Windows, disable Steam Input, or use the HidHide option |
| Keys don't reach the game | Run KbmToDs4 as administrator if the game runs as admin |
| Cursor stays hidden after a forced kill | Reopen the app and click **Release cursor**, or log off and back on |
| Aim feels sluggish | Lower smoothing, raise poll rate, lower "Speed for 100%" |
| Aim keeps moving after you stop | Lower "Overflow carry", "Window" and "Smoothing" |

## Support the project
If KbmToDs4 is useful to you, you can support its development:

- 💖 **[Sponsor on GitHub](https://github.com/sponsors/teteuspressao)**. You can also use the **Sponsor** button at the top of this repository.

Stars ⭐, bug reports and pull requests are also very welcome!

## License & credits
**Created by [teteuspressao](https://github.com/teteuspressao).**

KbmToDs4 is open source under the **[MIT License](LICENSE)**. You may use, modify and redistribute it, including in your own projects, **as long as you keep the copyright notice and give credit to the original author**. If you fork or redistribute it, please link back to this repository.

Third-party components:
- [ViGEmBus](https://github.com/nefarius/ViGEmBus) and [ViGEm.Client](https://github.com/nefarius/ViGEm.NET) by Nefarius Software Solutions
- [HidHide](https://github.com/nefarius/HidHide) by Nefarius Software Solutions (optional)
- [Helix Toolkit](https://github.com/helix-toolkit/helix-toolkit) (MIT) draws the 3D controller
- 3D controller based on ["Playstation 5 Dualsense"](https://sketchfab.com/3d-models/playstation-5-dualsense-878c1f882808477ab81c2fe86d5a3936) by [AHarmlessPotato](https://sketchfab.com/AHarmlessPotato), licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Changes: split by button, brand logo and name removed, textures resized. These files are **not** covered by the MIT License

*DualShock, DualSense and PlayStation are trademarks of Sony Interactive Entertainment. This project is not affiliated with or endorsed by Sony.*
