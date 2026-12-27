# 一键构建：生成图标 -> 发布自包含单文件 -> 编译安装包
# 用法：powershell -ExecutionPolicy Bypass -File .\build.ps1
param(
    [switch]$SkipIcon,
    [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location -LiteralPath $root

if (-not $SkipIcon) {
    python tools\make_icon.py
    if ($LASTEXITCODE -ne 0) { throw "生成图标失败" }
    Copy-Item -LiteralPath "assets\app.ico" -Destination "src\CopyDetector\Assets\app.ico" -Force
}

$publishDir = Join-Path $root "build\publish"
$distDir = Join-Path $root "dist"
New-Item -ItemType Directory -Force -Path $publishDir, $distDir | Out-Null

dotnet publish "src\CopyDetector\CopyDetector.csproj" `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish 失败" }

$version = "Simple"
Copy-Item -LiteralPath (Join-Path $publishDir "CopyDetector.exe") -Destination (Join-Path $distDir "CopyDetector.exe") -Force
Copy-Item -LiteralPath (Join-Path $publishDir "CopyDetector.exe") -Destination (Join-Path $distDir "CopyDetector-$version.exe") -Force

if (-not $SkipInstaller) {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe"
    )
    $iscc = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $iscc) { throw "未找到 ISCC.exe，请先安装 Inno Setup 6 或使用 -SkipInstaller" }
    & $iscc "installer\CopyDetector.iss"
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup 编译失败" }
}

Get-ChildItem -LiteralPath $distDir | Select-Object Name, Length, LastWriteTime
