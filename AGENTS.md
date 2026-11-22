下面是直接复制到 `D:\SDRSharp-Source\AGENTS.md` 的内容，纯文本，复制即用。

```markdown
# SDR# 无障碍适配 · 项目规则

本文件给接手本项目的 AI 编码工具读。违反以下规则的改动一律不接受。

## 项目目标

把 SDR# Build 1632 改造成屏幕阅读器可完整操作的收音机。主用争渡读屏，兼容 NVDA 和 Narrator。当前版本 v1.3.1，已人工实测通过，已部署到 D:\SDRSharp。

## 目录分工

- D:\SDRSharp-Source 源码目录，只允许修改代码和工程文件。禁止在此生成测试脚本、日志、临时文件，禁止把 bin 和 obj 提交为改动。编译产生的 bin 和 obj 在实测通过后清理。
- D:\SDRSharp 部署与测试目录。编译产物放这里，人工实测也在这里。禁止在此修改源码。
- D:\SDRSharp-Source-Backup 备份目录。只在实测全部通过后备份源码目录的纯代码状态。实测未过不备份。

## 构建限制（最重要）

- 编译只能人工双击 D:\SDRSharp\P1_一键构建部署.bat。命令行调 MSBuild 或 cmd 会被本机安全策略拦截，不要反复尝试，尝试也必失败。
- 你的职责是改代码，改完后让人工双击脚本编译部署并实测。不要假装编译通过，不要凭推断说编译成功。
- MSBuild 输出目录是 D:\SDRSharp-Source\SDRSharp\bin\Debug\，不是 SDRSharp\SDRSharp\bin\Debug。csproj 里 OutputPath 是 ..\bin\Debug。
- 编译必须带 /p:CodePage=65001。无 BOM 的源文件在旧版 csc 下会按 GBK 解析，中文会被编成乱码。
- 批处理文件必须 GBK 编码加 CRLF 加无 BOM。中文编码敏感文件一律字节级读写，禁用 PowerShell Set-Content。

## 硬边界

- 只改界面层：朗读文案、无障碍名、键盘接管。
- 不碰 DSP、FFT、设备收发、解调算法、SDRSharp.Radio。
- FrontEnds 目录除已批准的三行改名 airspyhf_error 到 airspyhfError 外，不许有任何改动。
- 不破坏任何原有功能和快捷键。改动前先确认原版是否已占用该键。

## 已知的坑（都踩过，别再踩）

1. 读屏会在播报开始约 250ms 处掐断语音。方向键那种即时重复触发必须走延迟播报 A11y.PositionDelayMs，或用 AccessibleRole.SpinButton 角色。
2. KeyPreview 和 KeyDown 收不到方向键，焦点控件会先吃掉。要在控件之前截获，只能用 IMessageFilter.PreFilterMessage。
3. AccessibleRole.Text 会导致播报截断，必须用 SpinButton。
4. AssemblyVersion 元数据固定四个字段，写 1.2.6 会被补成 1.2.6.0，读的时候必须 .Version.ToString(3)。
5. 配置文件有两份：运行期 D:\SDRSharp\SDRSharp.exe.Config 程序会重写，源码模板 App.config。改开关要两份都改，否则重启不生效。
6. xcopy 保留源文件时间戳，exe 时间戳没变不等于没编译，要查 bin\Debug 里的产物时间和构建日志。
7. 备份通道只有 Focus 事件能出声，其他事件类型实测无效，不要再试别的。
8. 构建脚本会用模板 App.config 覆盖部署目录配置，2026-11-22 已加运行期配置保护。若需主动重置配置，删掉 D:\SDRSharp\SDRSharp.exe.Config 再构建。

## 版本规则

- 版本号只在人工实测通过后才升，一次只升一级，不跳号。
- 唯一位置 D:\SDRSharp-Source\SDRSharp\Properties\AssemblyInfo.cs 第 16 行 AssemblyFileVersion 和第 18 行 AssemblyVersion，两处同步，三段式，不写第四位。
- 启动标题读的是 MainForm.cs 里 _baseTitle，必须用 ToString(3)。

## 提示文案规则（用户定死，不许改）

1. 自动拼在状态后面的按哪个键说明，每次启动只念一次，走 OnceHint(key, hint)。
2. 状态、数值、结果反馈每次都念，这是盲人确认操作生效的唯一依据。
3. F1 主动求助，按一次念一次，不受限制。

## 工作方式

- 遇到改了没效果，先翻 D:\SDRSharp\P1_build.log 和 D:\SDRSharp\TestLogs\a11y_diag.log，看具体数字，不要急着改代码。
- 先定位根因再改，不要在没确证的情况下动手。
- 交接书完整工作记录在 D:\Program Files\WorkBuddy work\2026-11-21-09-08-15\SDRSharp无障碍适配_任务交接书_v1.3.1_20261122.md，需要背景时读它。
- 每次改动交付时说明改了哪些文件、每处改了什么、预期效果、人工该怎么验证。
