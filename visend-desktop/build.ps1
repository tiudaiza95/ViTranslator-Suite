param(
    [switch]$SingleFile,
    [switch]$CreateShortcut
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

Write-Host "Building ViSendDesktop (Release)..." -ForegroundColor Cyan
dotnet build "$root\ViSendDesktop.sln" -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Running unit tests..." -ForegroundColor Cyan
dotnet run --project "$root\tests\ViSendDesktop.Tests" -c Release --no-build
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$exePath = Join-Path $root "src\ViSendDesktop\bin\Release\net8.0-windows\ViSendDesktop.exe"

if ($SingleFile) {
    $pubDir = Join-Path $root "publish\win-x64"
    Write-Host "Publishing portable single-file executable to $pubDir..." -ForegroundColor Cyan
    dotnet publish "$root\src\ViSendDesktop\ViSendDesktop.csproj" `
        -c Release -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -o $pubDir
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $exePath = Join-Path $pubDir "ViSendDesktop.exe"
    Write-Host "Done! Executable: $exePath" -ForegroundColor Green
}

if ($CreateShortcut) {
    $desktop = [Environment]::GetFolderPath('Desktop')
    $lnkPath = Join-Path $desktop "ViSend Desktop.lnk"
    $wsh = New-Object -ComObject WScript.Shell
    $sc = $wsh.CreateShortcut($lnkPath)
    $sc.TargetPath = $exePath
    $sc.WorkingDirectory = Split-Path -Parent $exePath
    $sc.Description = "ViSend Desktop - Gõ tiếng Việt tự dịch & gửi mọi ứng dụng Windows"
    $sc.IconLocation = "$exePath,0"
    $sc.Save()
    Write-Host "Desktop shortcut created: $lnkPath" -ForegroundColor Green
}
