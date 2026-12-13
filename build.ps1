param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',

    [switch]$Probe,
    [switch]$Publish,
    [switch]$Run
)

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot

try {
    Write-Host "== restore ==" -ForegroundColor Cyan
    dotnet restore GlassMonitor.sln
    if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed" }

    Write-Host "== build ($Configuration) ==" -ForegroundColor Cyan
    dotnet build GlassMonitor.sln -c $Configuration --no-restore
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

    if ($Probe) {
        Write-Host "== probe ==" -ForegroundColor Cyan
        dotnet run --project tools\GlassMonitor.Probe\GlassMonitor.Probe.csproj -c $Configuration --no-build
        if ($LASTEXITCODE -ne 0) { throw "probe failed" }
    }

    if ($Publish) {
        Write-Host "== publish framework-dependent ==" -ForegroundColor Cyan
        dotnet publish src\GlassMonitor.App\GlassMonitor.App.csproj `
            -c Release -r win-x64 --self-contained false `
            -p:PublishSingleFile=false `
            -o artifacts\GlassMonitor
        # For a portable build (bundled .NET runtime):
        #   dotnet publish src\GlassMonitor.App\GlassMonitor.App.csproj -c Release -r win-x64 --self-contained true -o artifacts\GlassMonitor-portable
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
    }

    if ($Run) {
        $exe = Join-Path $PSScriptRoot "src\GlassMonitor.App\bin\$Configuration\net10.0-windows\GlassMonitor.exe"
        if (-not (Test-Path $exe)) { throw "Build output not found: $exe" }
        Write-Host "== run (UAC required) ==" -ForegroundColor Cyan
        Start-Process -FilePath $exe -Verb RunAs
    }

    Write-Host "== done ==" -ForegroundColor Green
}
finally {
    Pop-Location
}
