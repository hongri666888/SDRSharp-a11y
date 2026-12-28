# SDR# 无障碍增强版（SDRSharp-a11y）

把 SDR#（Build 1632）改造成屏幕阅读器可以完整操作的收音机。

- 基线：SDR# Build 1632 公开源码（C# / WinForms，.NET Framework 4.6，x86）
- 受众：读屏用户，主用争渡读屏，兼容 NVDA、Narrator
- 范围：只改界面层——朗读文案、无障碍名称、键盘接管；DSP、FFT、设备收发、解调算法（`SDRSharp.Radio`）保持原样
- 当前版本：**v1.8.63**（见 `SDRSharp/Properties/AssemblyInfo.cs`）

## 上手

启动后先记三个键：

| 按键 | 作用 |
|---|---|
| `F1` | 朗读**当前位置**可用的按键（只念当前场景用得上的） |
| `Ctrl+Shift+F1` | 朗读完整键位清单（约 3800 字，日常用 F1 即可） |
| `F2` | 朗读状态总览；`Ctrl+F2` 朗读当前波段的模式详情 |

其它常用键（完整列表以软件内 F1 播报为准）：

| 按键 | 作用 |
|---|---|
| `F6` / `F7` | 频谱读屏 / 瀑布读屏 开关 |
| `F9` / `Ctrl+F9` | 巡听当前波段 / 循环巡听 |
| `Ctrl+Shift+Space` | 开始 / 停止接收 |
| `Ctrl+Shift+6` | 扫描结果重启后保留 |
| `Ctrl+Shift+7` / `Ctrl+Shift+8` | 现场调整扫描门限 |

## 功能概览

- **分层语音帮助**：F1 场景化播报、Ctrl+Shift+F1 完整清单；状态、数值、结果每次都念，按键提示每次启动只念一次
- **频率播报**：按国际标准读法（数值与单位间加空格，多位小数逐位念）；调频输入支持波段名和解调后缀（如 `118.1AM`、`99.5FM`）
- **波段扫描与巡听**：扫描门限现场可调；扫描结果可持久化，重启后保留
- **收藏 / 收听日志 / 录音列表 / 信号列表**：浏览、排序、导出、导入
- **参数调整**：AGC、静噪、滤波器阶数与类型、解调开关（静音、立体声、同步检波、抗衰落）、PPM 校正、前端增益，全部可键盘操作并即时播报
- **前后端状态记忆**：按波段记忆调谐器 AGC 与射频增益，进波段 / 启动时恢复
- **语音通道**：争渡（`ZdsrSpeech.cs`）与 NVDA（`NvdaSpeech.cs`）
- **看门狗与稳定性**：有数据没声音 / 声音中断检测并提示；界面线程未处理异常写 `crash.txt` 并轮转，崩溃不再弹模态框

## 仓库结构

| 路径 | 说明 |
|---|---|
| `SDRSharp/` | 主程序。无障碍改动集中在 `SDRSharp/SDRSharp/MainForm.A11y*.cs`、`AccessibilityAnnouncer.cs`、`A11yTrackBar.cs`、`NvdaSpeech.cs`、`ZdsrSpeech.cs` 等 |
| `SDRSharp.Radio/` | 核心层：DSP、FFT、设备收发（未改动） |
| `SDRSharp.PanView/` | 频谱 / 瀑布显示控件 |
| `SDRSharp.Common/` | 公共接口（`ISharpControl` 等） |
| `SDRSharp.FrequencyEdit/` | 频率编辑控件（含频率朗读接口） |
| `SDRSharp.CollapsiblePanel/` | 可折叠面板控件 |
| `Core Includes/` | 运行期文件：设备驱动 DLL（`rtlsdr.dll`、`airspy.dll`、`hackrf.dll` 等）、频率表、插件配置 |
| `AGENTS.md` | 面向 AI 编码工具的项目规则与踩坑记录（供贡献者参考） |
| `SDRSharp.sln` | 解决方案（含各子工程） |

## 构建

环境：Windows + Visual Studio 2017 或更新版本（MSBuild）+ .NET Framework 4.6 开发包；目标平台 x86。

1. 打开 `SDRSharp.sln` 生成。生成顺序：`SDRSharp.Radio` → `PanView` → `Common` → `CollapsiblePanel` → `FrequencyEdit` → `SDRSharp`（sln 已含依赖，直接生成解决方案即可）。
2. 源码是 UTF-8 无 BOM，旧版编译器需要指定代码页：命令行生成加 `/p:CodePage=65001`，否则中文会编成乱码。
3. 生成后把 `Core Includes/` 里的所有文件复制到输出目录（`SDRSharp\bin\Debug\` 或 `SDRSharp\bin\Release\`）。
4. 运行 `SDRSharp.exe`。需要支持的 SDR 设备及驱动（RTL-SDR、Airspy、HackRF 等，驱动 DLL 已随 `Core Includes/` 提供）。

> 本仓库不包含构建产物（`bin/`、`obj/` 已在 `.gitignore` 中忽略），也没有预编译的 Release，需要自行按上面步骤构建。

## 许可与来源

- 基线源码来自 SDR# Build 1632 的公开源码快照（本仓库历史提交自 2018-03-24 起，原作者 `SDRSharpR`）。
- 仓库**未附带 LICENSE 文件**。SDR# 为 Airspy 的软件，版权归 Airspy 及原作者所有；使用、再分发前请自行确认上游授权条款。
- 2026 年起的无障碍适配改动由 `hongri666888` 维护。如需商用或再分发，请先开 Issue 沟通。

## 反馈与贡献

- Bug 反馈、功能建议：直接开 Issue，注明 SDR# 版本、读屏软件（争渡 / NVDA / Narrator）和复现按键。
- 提交代码：请先读 `AGENTS.md` 里的硬边界（只改界面层、不碰 `SDRSharp.Radio` 等），保持原有快捷键和功能不被破坏。

---

## English

**SDRSharp-a11y** is an accessibility fork of the SDR# Build 1632 source (C# WinForms, .NET Framework 4.6, x86) that makes the receiver fully operable with screen readers (ZDSR, NVDA, Narrator). Only the UI layer is modified: spoken prompts, accessible names, and keyboard handling; DSP, FFT, device I/O and demodulation (`SDRSharp.Radio`) are untouched. Current version: **v1.8.63**.

- Press `F1` for context-sensitive key help, `Ctrl+Shift+F1` for the full key list, `F2` for a status summary — all speech output is in Chinese.
- Build: open `SDRSharp.sln` in Visual Studio 2017+, build in order Radio → PanView → Common → CollapsiblePanel → FrequencyEdit → SDRSharp (add `/p:CodePage=65001` when building from the command line), then copy everything from `Core Includes/` into the output folder.
- No LICENSE file is included. SDR# is proprietary software by Airspy; check upstream terms before use or redistribution.
