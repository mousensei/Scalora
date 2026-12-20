# Scalora

轻量、零依赖的 Windows 主显示器 DPI 缩放一键切换工具。  
A lightweight, zero-dependency Windows tray utility for one-click primary display DPI scale switching.

**[⬇️ 下载最新版 / Download Latest (`Scalora.exe`)](https://github.com/mousensei/Scalora/releases/latest/download/Scalora.exe)** · **[📦 所有版本 / All Releases](https://github.com/mousensei/Scalora/releases)**

---

## 中文说明

### 特性
- **单文件、零依赖**：约 80 KB 独立可执行文件，直接调用 Windows 自带 .NET Framework 4.x 与原生 Win32 `DisplayConfig` API，无需安装额外运行库。
- **一键静默切换**：左键点击托盘图标（或再次双击 `Scalora.exe`）即可在「默认缩放」与「目标缩放」之间瞬时切换。
- **Fluent 浮窗面板**：右键点击托盘图标打开自适应深色/浅色主题的圆角卡片，支持快速切换或自定义默认比例与目标比例。
- **高 DPI 感知与低开销**：支持 Per-Monitor DPI Awareness V2、配置内存缓存、局部重绘与 GDI+ 资源复用，常驻轻巧流畅。
- **支持命令行调用**：可配合快捷键、批处理或自动化脚本快速切换指定缩放比例。

### 快速开始
1. 前往 [Releases](https://github.com/mousensei/Scalora/releases/latest) 下载 `Scalora.exe`。
2. 直接双击运行（无需安装）：
   - **双击 `Scalora.exe`**：启动托盘驻留并立即切换一次缩放；若已在后台运行，再次启动会通知现有实例切换。
   - **左键托盘图标**：在默认比例与目标比例间一键切换。
   - **右键托盘图标**：打开浮窗面板，自由选择目标比例 / 修改默认比例 / 退出程序。
3. 配置文件会自动保存在程序同目录的 `scalora.cfg` 中（纯文本，示例：`default=150`、`target=125`）。

### 命令行用法
在 `Scalora.exe` 所在目录打开 PowerShell，按需选择一条命令运行。

```powershell
# 仅启动到系统托盘，保留当前缩放比例
.\Scalora.exe --tray

# 在默认比例与 125% 之间切换一次
.\Scalora.exe --scale 125
```

`--tray` 可简写为 `-t`。`--scale 125` 也可写成 `-s 125` 或直接写 `125`。

例如，默认比例和当前比例都是 150% 时，第一次运行 `.\Scalora.exe --scale 125` 会切到 125%，再运行一次会回到 150%。命令行指定的比例只对本次切换生效，不会改写托盘里保存的目标比例。

目标比例必须是主显示器支持的值，且与默认比例不同。未设置默认比例时，Scalora 使用 Windows 推荐的比例。

### 系统要求
- Windows 10 / Windows 11（已内置 .NET Framework 4.x）

### 从源码编译
无需安装 Visual Studio 或 .NET SDK，直接运行仓库中的编译脚本即可使用系统自带的 `csc.exe` 构建：

```cmd
build.bat
```

---

## English

### Features
- **Single-file & zero-dependency**: ~80 KB standalone executable built against Windows' built-in .NET Framework 4.x and native Win32 `DisplayConfig` APIs — no extra runtime installation required.
- **One-click instant toggle**: Left-click the system tray icon (or re-launch `Scalora.exe`) to toggle immediately between your default and target DPI scales.
- **Fluent flyout card**: Right-click the tray icon for a dark/light system-theme-aware flyout to pick a target scale or change your default scale.
- **High-DPI & lightweight**: Per-Monitor DPI Aware V2, timestamp-cached config, dirty-rect partial repainting, and cached GDI+ resources for a minimal footprint.
- **CLI support**: Scriptable one-shot scale toggling and silent tray startup.

### Quick Start
1. Download `Scalora.exe` from [Releases](https://github.com/mousensei/Scalora/releases/latest).
2. Run `Scalora.exe` directly — no installation needed:
   - **Launch `Scalora.exe`**: Starts in the tray and toggles scale immediately (or signals the running instance to toggle).
   - **Left-click tray icon**: Toggle between default and target scale.
   - **Right-click tray icon**: Open the flyout card to switch/configure scales or exit.
3. Settings are stored automatically in `scalora.cfg` next to `Scalora.exe` (e.g., `default=150`, `target=125`).

### CLI Usage
Open PowerShell in the folder containing `Scalora.exe` and run one of these commands.

```powershell
# Start in the tray and keep the current scale
.\Scalora.exe --tray

# Toggle once between the default scale and 125%
.\Scalora.exe --scale 125
```

Use `-t` for `--tray`. You can also write `--scale 125` as `-s 125` or just `125`.

If your default and current scales are both 150%, running `.\Scalora.exe --scale 125` switches to 125%. Run it again to return to 150%. The command leaves the target saved in the tray settings unchanged.

Choose a scale your primary display supports that differs from the default. If you haven't set a default, Scalora uses the scale Windows recommends.

### Requirements
- Windows 10 / Windows 11 (with built-in .NET Framework 4.x)

### Build from Source
No Visual Studio or .NET SDK needed — simply run the included script to compile with Windows' built-in `csc.exe`:

```cmd
build.bat
```

---

## License

[MIT](LICENSE) © 2026 mousensei
