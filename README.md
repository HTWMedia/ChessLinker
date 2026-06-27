# XiangqiLinker / 象棋链接器

[English](#english) | [中文](#中文)

---

<a name="english"></a>

# XiangqiLinker

Vision-based Chinese Chess (Xiangqi) automation tool. Uses YOLOv11 object detection to recognize pieces on the board and a UCCI-compatible engine for move analysis, enabling automated play on any website or application.

## Features

- **Board detection** — YOLOv11 ONNX model recognizes pieces from screen captures
- **Auto-play** — Detects opponent moves, sends them to the engine, and automatically clicks the engine's response
- **Advisor mode** — Runs in the background, shows engine suggestions without auto-clicking
- **Repetition detection** — Detects perpetual check (长将) and other repetitive patterns; lets you intervene with a manual move
- **Restart on error** — Automatically retries, or press R/Q to control the program
- **Background capture** — Uses `PrintWindow` for sites that don't require foreground (`--back`)
- **Configurable** — Mouse speed, scan interval, animation detection via `config.json`

## Prerequisites

- Windows 10/11
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- A UCCI-compatible Xiangqi engine (e.g., [Pikafish](https://github.com/PikaCat-OuO/Pikafish))
- YOLOv11 ONNX model file at `model/yolov11.onnx`

## Usage

```bash
dotnet run -- [options] [engine_path]
```

### Options

| Option | Description |
|--------|-------------|
| `--auto` | Auto-play mode: engine plays its side, autoclicks on the website |
| `--advisor` | Advisor mode: prints engine suggestions only, no clicking |
| `--back` | Background screen capture mode (PrintWindow) |
| `--hwnd <handle>` | Directly specify the target window handle (skips selection) |

Default engine path: `pikafish-bmi2.exe`

### Examples

```bash
# Advisor mode (suggestions only)
dotnet run -- --advisor

# Auto-play with a custom engine
dotnet run -- pikafish-bmi2.exe --auto

# Background capture + advisor
dotnet run -- --back --advisor
```

### Runtime keys

| Key | Action |
|-----|--------|
| `Q` | Quit the program immediately |
| `R` | Restart the scan loop (re-detect board) |
| `M` | Manually enter move coordinates (when repetition is detected) |

When a repetitive pattern (e.g., perpetual check) is detected, the program pauses and asks for input:
- `R` — resume auto-play (clear history, make the move anyway)
- `M` — enter coordinates manually (format: `x1 y1 x2 y2`)
- `Q` — quit

### Manual move coordinates

When prompted for manual input, enter screen coordinates (pixel positions on the screen):

```
x1 y1 x2 y2
```

For example: `850 420 950 580`

## Configuration

`config.json` in the project root:

```json
{
  "LinkScanTime": 100,
  "MouseClickDelay": 50,
  "MouseMoveDelay": 30,
  "LinkBackMode": false,
  "LinkAnimation": true
}
```

| Field | Description |
|-------|-------------|
| `LinkScanTime` | Scan interval in ms (lower = more responsive) |
| `MouseClickDelay` | Delay after mouse click in ms |
| `MouseMoveDelay` | Delay after mouse move in ms |
| `LinkBackMode` | Use background capture by default |
| `LinkAnimation` | Enable animation-aware board change detection |

## Project Structure

```
XiangqiLinker/
├── AI/                    # YOLOv11 model integration
│   ├── AIModel.cs
│   └── IAIModel.cs
├── Core/                  # Interfaces and core types
│   ├── GraphLinker.cs
│   ├── LinkerCallback.cs
│   └── LinkerConfig.cs
├── Linker/                # Main scanning and board logic
│   └── AbstractGraphLinker.cs
├── Platform/              # OS-specific implementations
│   └── WindowsGraphLinker.cs
├── Engine/                # Engine integration
│   └── EngineIntegration.cs
├── Examples/              # Console entry point
│   └── Example.cs
├── model/                 # ONNX model files
└── config.json
```

## Acknowledgments

- [Pikafish](https://github.com/PikaCat-OuO/Pikafish) — UCCI Xiangqi engine
- [YOLOv11](https://github.com/ultralytics/ultralytics) — Object detection model
- [ONNX Runtime](https://onnxruntime.ai/) — Model inference

---

<a name="中文"></a>

# 象棋链接器 (XiangqiLinker)

基于视觉的中国象棋自动化工具。使用 YOLOv11 目标检测模型识别棋盘上的棋子，接入 UCCI 兼容引擎分析局面，可在任意网站或应用中实现自动走棋。

## 功能

- **棋盘识别** — YOLOv11 ONNX 模型通过屏幕截图识别棋子
- **自动对弈** — 检测对手走棋、传入引擎分析、自动点击引擎应着
- **顾问模式** — 后台运行，仅打印引擎建议，不自动点击
- **重复走法检测** — 检测长将等禁止着法，允许用户干预或手动走棋
- **异常重启** — 自动重试扫描，可按 R/Q 键控制
- **后台截图** — 使用 `PrintWindow` 抓取不支持前台的网站 (`--back`)
- **可配置** — 鼠标速度、扫描间隔、动画检测等通过 `config.json` 配置

## 环境要求

- Windows 10/11
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- UCCI 兼容的中国象棋引擎（如 [Pikafish](https://github.com/PikaCat-OuO/Pikafish)）
- YOLOv11 ONNX 模型文件放置于 `model/yolov11.onnx`

## 使用方法

```bash
dotnet run -- [参数] [引擎路径]
```

### 参数

| 参数 | 说明 |
|------|------|
| `--auto` | 自动对弈模式：引擎走棋并自动点击网站 |
| `--advisor` | 顾问模式：仅打印引擎建议，不自动点击 |
| `--back` | 后台截图模式 (PrintWindow) |
| `--hwnd <句柄>` | 直接指定目标窗口句柄（跳过选择） |

默认引擎路径: `pikafish-bmi2.exe`

### 示例

```bash
# 顾问模式（仅显示建议）
dotnet run -- --advisor

# 自动对弈模式，自定引擎
dotnet run -- pikafish-bmi2.exe --auto

# 后台截图 + 顾问模式
dotnet run -- --back --advisor
```

### 运行时按键

| 按键 | 功能 |
|------|------|
| `Q` | 立即退出程序 |
| `R` | 重启扫描循环（重新识别棋盘） |
| `M` | 手动输入走棋坐标（检测到重复走法时） |

当程序检测到重复走法（如长将）时，会暂停并提示：
- `R` — 继续自动对弈（清空历史，执意走出该步）
- `M` — 手动走棋（格式：`x1 y1 x2 y2`，填写屏幕像素坐标）
- `Q` — 退出

### 手动走棋坐标

按 M 后输入屏幕上四个像素坐标（棋子的像素位置）：

```
x1 y1 x2 y2
```

例如：`850 420 950 580` 表示从 (850, 420) 点击拖拽到 (950, 580)

## 配置文件

项目根目录下的 `config.json`：

```json
{
  "LinkScanTime": 100,
  "MouseClickDelay": 50,
  "MouseMoveDelay": 30,
  "LinkBackMode": false,
  "LinkAnimation": true
}
```

| 字段 | 说明 |
|------|------|
| `LinkScanTime` | 扫描间隔（毫秒），越小响应越快 |
| `MouseClickDelay` | 鼠标点击后延迟（毫秒） |
| `MouseMoveDelay` | 鼠标移动后延迟（毫秒） |
| `LinkBackMode` | 默认使用后台截图 |
| `LinkAnimation` | 启用动画检测（识别棋盘变化时更准确） |

## 项目结构

```
XiangqiLinker/
├── AI/                    # YOLOv11 模型集成
│   ├── AIModel.cs
│   └── IAIModel.cs
├── Core/                  # 接口与核心类型
│   ├── GraphLinker.cs
│   ├── LinkerCallback.cs
│   └── LinkerConfig.cs
├── Linker/                # 扫描与棋盘逻辑
│   └── AbstractGraphLinker.cs
├── Platform/              # 平台相关实现
│   └── WindowsGraphLinker.cs
├── Engine/                # 引擎集成
│   └── EngineIntegration.cs
├── Examples/              # 控制台入口
│   └── Example.cs
├── model/                 # ONNX 模型文件
└── config.json
```

## 致谢

- [Pikafish](https://github.com/PikaCat-OuO/Pikafish) — UCCI 中国象棋引擎
- [YOLOv11](https://github.com/ultralytics/ultralytics) — 目标检测模型
- [ONNX Runtime](https://onnxruntime.ai/) — 模型推理引擎
