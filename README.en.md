<div align="center">

<img alt="Scalora" src="./assets/scalora-header.svg" width="280" />

**Lightweight, Zero-Dependency Windows Tray Utility for One-Click Primary Display DPI Scale Switching**

[![Version](https://img.shields.io/badge/version-v1.0.0-111827?style=flat-square)](https://github.com/mousensei/Scalora/releases/tag/v1.0.0)
[![Size](https://img.shields.io/badge/size-~80%20KB%20Single%20EXE-059669?style=flat-square)](https://github.com/mousensei/Scalora/releases/latest/download/Scalora.exe)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-2563EB?style=flat-square)](#requirements--build-from-source)
[![License](https://img.shields.io/badge/license-MIT-7C3AED?style=flat-square)](./LICENSE)

**[⬇️ Download Latest (`Scalora.exe`)](https://github.com/mousensei/Scalora/releases/latest/download/Scalora.exe)** · **[📋 Release Notes (v1.0.0)](https://github.com/mousensei/Scalora/releases/tag/v1.0.0)** · **[📦 All Releases](https://github.com/mousensei/Scalora/releases)** · **[简体中文 README](./README.md)**

</div>

---

## Why Scalora?

Switching Windows DPI scaling for screen sharing, coding, or legacy apps usually means digging through *Settings → System → Display → Scale* every single time.

| Default Windows Workflow | With Scalora |
| --- | --- |
| Click through multiple Settings screens every time | **1-click toggle** from the system tray (or re-launch `Scalora.exe`) |
| Heavy utilities or extra runtimes to install | **~80 KB single executable** using built-in .NET Framework 4.x & native Win32 `DisplayConfig` APIs |
| Dated UI that looks blurry on HiDPI displays | **Fluent rounded flyout card** with system dark/light theme support & Per-Monitor DPI Awareness V2 |
| Hard to trigger from hotkeys or scripts | **Native CLI flags** for silent tray startup and one-shot scale toggling |

---

## Key Features

- **Tiny & Zero-Dependency**: ~80 KB standalone `.exe` requiring no extra runtimes. Uses timestamp-cached config, dirty-rect partial repainting, and cached GDI+ resources for a minimal footprint.
- **Instant One-Click Toggle**: Left-click the tray icon (or launch `Scalora.exe` again) to toggle between your default and target DPI scales immediately.
- **Fluent Flyout Panel**: Right-click the tray icon to open a dark/light-aware flyout card to switch scales, update your default scale, or exit.
- **Portable Plain-Text Config**: Automatically saves settings in `scalora.cfg` next to `Scalora.exe` (e.g., `default=150`, `target=125`).
- **Scriptable CLI**: Start silently in the tray or run one-shot scale toggles without overwriting your saved tray target.

---

## Quick Start

1. Download [Scalora.exe](https://github.com/mousensei/Scalora/releases/latest/download/Scalora.exe) — no installation required.
2. Control scaling effortlessly:

| Action | Behavior |
| --- | --- |
| **Launch `Scalora.exe`** | Starts in the tray and toggles scale immediately (or signals the running instance to toggle) |
| **Left-click tray icon** | Toggle between default and target scale |
| **Right-click tray icon** | Open the Fluent flyout card to pick/configure scales or exit |

---

## CLI Usage

Run from PowerShell or Command Prompt in the folder containing `Scalora.exe`:

```powershell
# Start silently in the system tray without changing the current scale
.\Scalora.exe --tray

# Toggle once between the default scale and 125%
.\Scalora.exe --scale 125
```

| Flag | Shorthand | Description |
| --- | --- | --- |
| `--tray` | `-t` | Launch into the system tray and keep the current scale |
| `--scale <value>` | `-s <value>` or bare `<value>` (e.g., `.\Scalora.exe 125`) | Toggle once between default scale and `<value>%` |

> **Note**: If both your default and current scale are `150%`, running `.\Scalora.exe 125` switches to `125%`, and running it again returns to `150%`. CLI overrides leave your saved tray target untouched. Target values must be supported by your primary display and differ from the default (Windows' recommended scale is used if no default is set).

---

## Requirements & Build from Source

- **Requirements**: Windows 10 / Windows 11 (with built-in .NET Framework 4.x)
- **Build from Source**: No Visual Studio or .NET SDK needed — run the included script to compile with Windows' built-in `csc.exe`:

```cmd
build.bat
```

---

## License

[MIT](./LICENSE) © 2026 mousensei
