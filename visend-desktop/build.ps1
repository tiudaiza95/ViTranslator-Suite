param(
    [switch]$SingleFile
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

Write-Host "Building ViSendDesktop (Release)..." -ForegroundColor Cyan
dotnet build "$root\ViSendDesktop.sln" -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Running unit tests..." -ForegroundColor Cyan
dotnet run --project "$root\tests\ViSendDesktop.Tests" -c Release --no-build
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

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
    Write-Host "Done! Executable: $pubDir\ViSendDesktop.exe" -ForegroundColor Green
}
