param(
    [string]$Version = "1.0.0-beta",
    [string]$Runtime = "win-x64",
    [switch]$Portable
)

$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot

try {
    $app = "src\GlassTunnel.App\GlassTunnel.App.csproj"
    $outRoot = Join-Path $PSScriptRoot "artifacts\publish"
    $framework = Join-Path $outRoot "framework"
    $portableDir = Join-Path $outRoot "portable"

    Remove-Item $outRoot -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force $framework | Out-Null

    Write-Host "== build framework-dependent ==" -ForegroundColor Cyan
    dotnet build GlassTunnel.sln -c Release --no-restore -m:1 -p:MSBuildEnableWorkloadResolver=false
    if ($LASTEXITCODE -ne 0) { throw "framework build failed" }

    $bin = Join-Path $PSScriptRoot "src\GlassTunnel.App\bin\Release\net10.0-windows"
    Copy-Item (Join-Path $bin "*") $framework -Recurse -Force
    # 不要带上 self-contained 的 win-x64 子目录，否则框架依赖包会膨胀到 70MB+
    Remove-Item (Join-Path $framework "win-x64") -Recurse -Force -ErrorAction SilentlyContinue
    Get-ChildItem $framework -Directory -Filter "*Data" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force

    $zips = @(
        @{ Dir = $framework; Name = "GlassTunnel-$Version-$Runtime.zip" }
    )

    if ($Portable) {
        Write-Host "== publish self-contained ==" -ForegroundColor Cyan
        New-Item -ItemType Directory -Force $portableDir | Out-Null
        dotnet publish $app -c Release -r $Runtime --self-contained true -o $portableDir
        if ($LASTEXITCODE -ne 0) {
            Write-Warning "self-contained publish failed (需要联网还原 runtime pack)，已跳过 portable 包"
        }
        else {
            $zips += @{ Dir = $portableDir; Name = "GlassTunnel-$Version-$Runtime-portable.zip" }
        }
    }

    foreach ($dir in @($framework, $portableDir)) {
        if (-not (Test-Path $dir)) { continue }
        Get-ChildItem $dir -Recurse -File -Filter *.pdb | Remove-Item -Force
        Get-ChildItem $dir -Recurse -Directory -Filter "*Data" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
    }

    foreach ($z in $zips) {
        $path = Join-Path $PSScriptRoot "artifacts\$($z.Name)"
        Remove-Item $path -Force -ErrorAction SilentlyContinue
        Compress-Archive -Path (Join-Path $z.Dir "*") -DestinationPath $path -CompressionLevel Optimal
        $hash = (Get-FileHash $path -Algorithm SHA256).Hash
        Write-Host "$($z.Name)  $([math]::Round((Get-Item $path).Length / 1MB, 2)) MB  SHA256=$hash"
    }

    Write-Host "== done ==" -ForegroundColor Green
    Write-Host "Installer input: artifacts\publish\framework (Inno Setup: installer\GlassTunnel.iss)"
}
finally {
    Pop-Location
}
