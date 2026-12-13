# Contributing

感谢愿意一起改进 GlassTunnel。请先读下面的边界与流程。

## 只读边界（硬性）

以下改动不会被合并：

- 超频、电压、功耗墙、风扇强制调速等硬件写入；
- 游戏注入、内存修改、透视、自动瞄准、绕过反作弊；
- 网络攻击、未授权访问、破解。

HUD / 监控 / 工具箱 / 联机辅助可以继续做，但必须保持“只读 + 用户主动”。

## 开发环境

- Windows 10/11 x64
- .NET 10 SDK
- 可选：Inno Setup 6（编译安装包）

```powershell
dotnet restore
dotnet build GlassMonitor.sln -c Debug
dotnet run --project src/GlassMonitor.App
```

## 测试

```powershell
tools\GlassMonitor.Probe\bin\Debug\net10.0\GlassMonitor.Probe.exe --selftest
tools\GlassMonitor.Probe\bin\Debug\net10.0\GlassMonitor.Probe.exe --phase2test
tools\GlassMonitor.Probe\bin\Debug\net10.0\GlassMonitor.Probe.exe --tunneltest
```

硬件相关测试在无 GPU / 无管理员 / 沙箱环境可能部分跳过，请在 PR 里注明。

## 提交 PR

1. 从 `main` 开分支，提交信息用 `feat:` / `fix:` / `docs:` / `chore:` 前缀；
2. 只改必要的文件，不提交 `bin/obj/.tools/artifacts`；
3. 涉及界面时附截图（玻璃/HUD 改动请说明是真实采样还是纯色）；
4. 在 PR 模板里确认只读边界。

## 代码风格

- C# 14 / nullable enabled / 4 空格；
- WPF UI 文案用中文，代码注释简短；
- 新功能优先放进对应 Service，避免把逻辑堆进 `MainWindow.xaml.cs`；
- 新增设置项必须做 JSON 兼容与默认值处理（`SettingsService.Normalize`）。
