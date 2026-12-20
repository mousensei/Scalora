<div align="center">

<img alt="Scalora" src="./assets/scalora-header.svg" width="280" />

**轻量、零依赖的 Windows 托盘工具 —— 一键瞬切主显示器 DPI 缩放比例**

[![Version](https://img.shields.io/badge/version-v1.0.0-111827?style=flat-square)](https://github.com/mousensei/Scalora/releases/tag/v1.0.0)
[![Size](https://img.shields.io/badge/size-~80%20KB%20单文件-059669?style=flat-square)](https://github.com/mousensei/Scalora/releases/latest/download/Scalora.exe)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-2563EB?style=flat-square)](#系统要求)
[![License](https://img.shields.io/badge/license-MIT-7C3AED?style=flat-square)](./LICENSE)

**[⬇️ 下载最新版 (`Scalora.exe`)](https://github.com/mousensei/Scalora/releases/latest/download/Scalora.exe)** · **[📋 发布说明 (v1.0.0)](https://github.com/mousensei/Scalora/releases/tag/v1.0.0)** · **[📦 所有版本](https://github.com/mousensei/Scalora/releases)** · **[English README](./README.en.md)**

</div>

---

## 为什么用 Scalora？

外接高分屏、开会投屏、写代码或玩老游戏时，临时切一次 Windows 缩放比例总要经历「打开设置 → 系统 → 屏幕 → 下拉找比例」四步折腾。

| 传统切换方式 | Scalora 的方式 |
| --- | --- |
| 每次都要打开 Windows 设置层层点选 | **左键托盘图标 1 秒瞬切**，或在桌面双击 `Scalora.exe` 直接切换 |
| 动辄几十 MB 的后台工具或需要装运行库 | **约 80 KB 单个 EXE**，直接调用系统内置 .NET Framework 4.x 与原生 Win32 `DisplayConfig` API |
| 界面老旧，不支持深色模式或高分屏发虚 | **Fluent 圆角浮窗卡片**，自适应系统深浅主题，支持 Per-Monitor DPI Awareness V2 |
| 无法配合脚本、快捷键或自动化流程 | 原生支持 **命令行参数**，可绑定快捷键、批处理或自动化工具单次切换 |

---

## 核心特性

- **极致轻巧、零依赖**：约 80 KB 独立可执行文件，无需安装任何额外运行库；采用配置内存缓存、局部重绘与 GDI+ 资源复用，后台常驻几乎零开销。
- **一键静默切换**：左键点击托盘图标（或再次启动 `Scalora.exe`）即可在「默认比例」与「目标比例」之间瞬间来回切换。
- **Fluent 浮窗面板**：右键托盘图标唤出自适应深浅主题的圆角面板，直观选择目标比例、修改默认比例或退出程序。
- **纯文本便携配置**：设置自动保存在同目录的 `scalora.cfg`（如 `default=150`、`target=125`），绿色便携不污染注册表。
- **命令行可控**：支持静默驻留托盘及临时单次切换指定比例，不覆盖托盘里保存的常用目标比例。

---

## 快速上手

1. 下载 [Scalora.exe](https://github.com/mousensei/Scalora/releases/latest/download/Scalora.exe)，放到任意目录即可（无需安装）。
2. 按需使用以下操作：

| 操作 | 效果 |
| --- | --- |
| **双击 `Scalora.exe`** | 启动托盘驻留并立即切换一次缩放；若已在后台运行，再次启动会通知现有实例切换 |
| **左键托盘图标** | 在「默认比例」与「目标比例」之间一键来回切换 |
| **右键托盘图标** | 打开 Fluent 浮窗面板，切换目标比例、修改默认比例或退出程序 |

---

## 命令行用法

在 `Scalora.exe` 所在目录打开 PowerShell 或终端：

```powershell
# 仅启动到系统托盘，保持当前缩放比例不变
.\Scalora.exe --tray

# 在默认比例与 125% 之间单次切换
.\Scalora.exe --scale 125
```

| 参数 | 简写 / 等价写法 | 说明 |
| --- | --- | --- |
| `--tray` | `-t` | 静默启动到系统托盘，不触发缩放切换 |
| `--scale <数值>` | `-s <数值>` 或直接写 `<数值>`（如 `.\Scalora.exe 125`） | 在默认比例与指定比例之间切换一次 |

> **说明**：例如默认与当前比例均为 `150%` 时，首次运行 `.\Scalora.exe 125` 会切到 `125%`，再次运行会切回 `150%`。命令行指定比例仅对本次生效，不会修改托盘中保存的目标比例。目标值必须是主显示器支持且不同于默认值的比例；未设置默认比例时，自动使用 Windows 推荐比例。

---

## 系统要求与源码编译

- **系统要求**：Windows 10 / Windows 11（已内置 .NET Framework 4.x）
- **从源码编译**：无需安装 Visual Studio 或 .NET SDK，直接运行仓库根目录的脚本，调用系统自带 `csc.exe` 即可编译：

```cmd
build.bat
```

---

## 开源协议

[MIT](./LICENSE) © 2026 mousensei
