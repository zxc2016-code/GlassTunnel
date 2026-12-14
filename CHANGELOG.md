# Changelog

本项目遵循 [Semantic Versioning](https://semver.org/)。

## [1.0.0-beta] - 2026-12-13

首个公开测试版（产品名从 Glass Monitor 更名为 **GlassTunnel**）。

### Added

- 液态玻璃 HUD：CPU / GPU / 内存 / 显存 / 帧率 / 1% Low / 网络 / 游戏时长，逐项开关与独立定位。
- 桌面采样 + 高斯模糊的真实玻璃背景（不依赖被 Win11 26200 禁用的 WPF DWM Acrylic）。
- Minecraft 工具箱：快捷目录、崩溃日志、快捷启动配置、Java 内存、独立时长。
- GlassTunnel 局域网组网（应用层星型 TCP 转发，可选 AES）。
- 内置多分片下载器、`.gtoolplugin` 配置化插件中心、稳定性自测。
- 预设 / 按键 HUD / 托盘 / 全局热键 / 多显示器 / 亮暗主题。
- GitHub Actions 构建 + `--ci` 确定性回归测试、Issue/PR 模板、发布脚本与 Inno Setup 安装包脚本。
- 自包含便携包（`-portable.zip`，免装 .NET 运行时）。
- 自动更新：GitHub Releases 检查、SHA256 校验、解压覆盖重启；启动时可自动检查。
- 代码签名脚本 `sign.ps1` 与 CI 可选签名步骤（证书需自行配置）。
- AI 助手：OpenAI 兼容对话、可选屏幕截图、Function Calling（打开链接/程序、聚焦窗口、键鼠输入），所有控制动作逐条确认；API Key 使用 DPAPI 本机加密。

### Changed

- 默认以标准权限启动；CPU 温度 / ETW 可在设置里按需“以管理员重启”。
- 程序名、窗口标题、数据目录、开机自启项、项目/命名空间/解决方案统一为 GlassTunnel；旧配置自动迁移。

### Fixed

- 修复旧版 GlassTunnel 启动/保存时 `Access to the path` 崩溃。
- 修复 MC 快捷目录在未安装游戏时创建假目录、日志读取未捕获异常。
- 修复 `java.exe` 误识别、MC 服务器地址带端口时 Ping 失败。
- 修复左侧工作台导航超出窗口后无法滚动。
- 修复入场动画结束后 `Storyboard.Remove` 把窗口 Opacity 还原为 0，导致界面发白/半透明。
- 玻璃背景降饱和 + 加深着色，避免桌面彩色图标透出造成文字看不清。
- 所有管理窗口统一为桌面采样液态玻璃（设置/MC/隧道/插件/下载器/自测/游戏/图表/日志/工具直达/AI）。

### Known limitations

- ETW 帧率为实验性，需要管理员，独占全屏不可覆盖。
- 组网隧道是应用层转发，不是 TUN/TAP 虚拟网卡。
- 插件不执行任意脚本；发布包暂未代码签名。

## [Unreleased]

- 计划：云母噪点纹理、隧道转发规则与拓扑、插件脚本进程级沙箱、自动更新。
