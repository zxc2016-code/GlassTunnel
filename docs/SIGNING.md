# Code signing / SmartScreen

GlassTunnel 目前**未附带代码签名证书**，所以 Windows SmartScreen 会提示“未知发布者”。
这不是程序行为问题，但确实影响下载信任度。下面是可落地的签名方案。

## 方案 A：Azure Trusted Signing（推荐，按量付费）

1. 在 Azure 创建 Trusted Signing Account + Certificate Profile（Individual/Organization）。
2. 安装 `TrustedSigning` 客户端或使用 `signtool` 的 `/dlib` 插件。
3. 在 GitHub Actions 里用 OIDC 联邦凭据调用，不把证书放进仓库。
4. 对 `GlassTunnel.exe`、`GlassTunnel.dll`、`GlassTunnel.Core.dll`、`GlassTunnel.Providers.dll` 依次签名。

优点：私钥托管、可审计、支持时间戳；SmartScreen 声誉会随下载量逐步积累。

## 方案 B：SignPath.io（开源项目可免费申请）

1. 在 SignPath 创建 project，关联 GitHub 仓库。
2. 用 SignPath GitHub Action 在 Release 工作流里提交签名请求。
3. 审核通过后自动回传已签名产物。

适合没有企业证书的开源项目，申请时说明“只读监控工具、MIT、无恶意行为”。

## 方案 C：传统 PFX / EV 证书

```powershell
$env:SIGNING_PFX_PATH = "C:\keys\glasstunnel.pfx"
$env:SIGNING_PFX_PASSWORD = "..."
.\sign.ps1 -Files artifacts\GlassTunnel\GlassTunnel.exe -RequireSignature
```

CI 可把 PFX 转 Base64 放入 `SIGNING_PFX_BASE64` secret：

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("glasstunnel.pfx")) | Set-Clipboard
```

EV 证书能更快建立 SmartScreen 声誉，但成本更高；普通 OV 证书需要累计下载量。

## GitHub Actions 接入

`.github/workflows/build.yml` 已预留签名步骤：只有配置了 `SIGNING_PFX_BASE64` 才会执行，
不会让 fork/PR 拿到证书。

```yaml
- name: Sign binaries
  if: env.SIGNING_PFX_BASE64 != ''
  env:
    SIGNING_PFX_BASE64: ${{ secrets.SIGNING_PFX_BASE64 }}
    SIGNING_PFX_PASSWORD: ${{ secrets.SIGNING_PFX_PASSWORD }}
  run: ./sign.ps1 -Files <exe/dll> -RequireSignature
```

## 校验未签名包

在证书就绪前，Release 里同时提供 SHA256；用户可：

```powershell
Get-FileHash .\GlassTunnel-1.0.0-beta-win-x64.zip -Algorithm SHA256
```

与 Release 说明里的值比对。
