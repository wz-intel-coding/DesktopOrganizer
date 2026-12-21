# 发布 Desktop Organizer win-x64 自包含版本（Release），供 Inno Setup 打包使用
param(
    [string]$Runtime = 'win-x64',
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\DesktopOrganizer.App\DesktopOrganizer.App.csproj'
$outputDir = Join-Path $root "src\DesktopOrganizer.App\bin\$Configuration\net10.0-windows\$Runtime\publish"

dotnet publish $project -c $Configuration -r $Runtime --self-contained true -o $outputDir
if ($LASTEXITCODE -ne 0) {
    throw 'dotnet publish 失败'
}

Write-Host "发布完成：$outputDir"
Write-Host '下一步：使用 Inno Setup 6 编译 installer\DesktopOrganizer.iss 生成安装包。'
