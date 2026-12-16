# 回滚 IINACT —— 恢复安装补丁前的备份（Windows PowerShell）
$ErrorActionPreference = 'Stop'

$PluginVersion = '2.10.4.3'

$candidates = @(
    (Join-Path $env:APPDATA 'XIVLauncher\installedPlugins\IINACT'),
    (Join-Path $env:APPDATA 'XIVLauncherCN\installedPlugins\IINACT')
)
$root = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $root) { Write-Host '[失败] 找不到 IINACT 安装目录。' -ForegroundColor Red; exit 1 }

$target = Join-Path (Join-Path $root $PluginVersion) 'IINACT.dll'
$latest = Get-ChildItem "$target.bak-*" -ErrorAction SilentlyContinue |
          Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $latest) { Write-Host '[失败] 没有找到任何 IINACT.dll.bak-* 备份。' -ForegroundColor Red; exit 1 }

Write-Host "将用备份还原：`n   $($latest.FullName)"
$ans = Read-Host '确认吗？(y/N)'
if ($ans -notmatch '^[yY]') { Write-Host '已取消'; exit 0 }

Copy-Item $latest.FullName $target -Force
Write-Host '已还原：'
Get-Item $target | Format-List FullName, Length, LastWriteTime
Write-Host '回到游戏，在 Dalamud 插件列表里重新加载 IINACT 即可。'
