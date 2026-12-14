param(
    [Parameter(Mandatory = $true)][string[]]$Files,
    [string]$PfxPath = $env:SIGNING_PFX_PATH,
    [string]$PfxPassword = $env:SIGNING_PFX_PASSWORD,
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [switch]$RequireSignature
)

$ErrorActionPreference = "Stop"

function Find-SignTool {
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $roots = @("${env:ProgramFiles(x86)}\Windows Kits\10\bin", "$env:ProgramFiles\Windows Kits\10\bin")
    foreach ($root in $roots) {
        if (-not (Test-Path $root)) { continue }
        $hit = Get-ChildItem $root -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($hit) { return $hit.FullName }
    }
    return $null
}

$signTool = Find-SignTool
if (-not $signTool) {
    Write-Warning "signtool.exe not found (install Windows SDK Signing Tools)."
    if ($RequireSignature) { throw "signtool not available" }
    exit 0
}

$tempPfx = $null
try {
    if (-not $PfxPath -and $env:SIGNING_PFX_BASE64) {
        $tempPfx = Join-Path ([IO.Path]::GetTempPath()) ("glasstunnel-sign-" + [guid]::NewGuid().ToString("N") + ".pfx")
        [IO.File]::WriteAllBytes($tempPfx, [Convert]::FromBase64String($env:SIGNING_PFX_BASE64))
        $PfxPath = $tempPfx
    }

    if (-not $PfxPath -or -not (Test-Path $PfxPath)) {
        Write-Warning "No code-signing certificate configured (SIGNING_PFX_PATH / SIGNING_PFX_BASE64)."
        if ($RequireSignature) { throw "no signing certificate" }
        exit 0
    }

    foreach ($file in $Files) {
        if (-not (Test-Path $file)) { throw "file not found: $file" }
        & $signTool sign /fd SHA256 /tr $TimestampUrl /td SHA256 /f $PfxPath /p $PfxPassword $file
        if ($LASTEXITCODE -ne 0) { throw "sign failed: $file" }
        & $signTool verify /pa /v $file
        if ($LASTEXITCODE -ne 0) { throw "verify failed: $file" }
        Write-Host "signed + verified: $file" -ForegroundColor Green
    }
}
finally {
    if ($tempPfx -and (Test-Path $tempPfx)) {
        Remove-Item $tempPfx -Force -ErrorAction SilentlyContinue
    }
}
