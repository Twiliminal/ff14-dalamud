# IINACT MobDataRefresh 卡死修复 —— 安装脚本（Windows PowerShell）
# 用法： 右键 -> 使用 PowerShell 运行，或在 PowerShell 里执行：
#         powershell -ExecutionPolicy Bypass -File .\install.ps1
$ErrorActionPreference = 'Stop'

$PluginVersion = '2.10.4.3'
$ExpectedSha   = '4D31DE99949171DA8C7E51E3DF85B8BAF6D67B711DE621C91A5AE65AA553801'

$Here   = Split-Path -Parent $MyInvocation.MyCommand.Path
$NewDll = Join-Path $Here 'IINACT.dll'

function Fail($msg) { Write-Host "`n[失败] $msg" -ForegroundColor Red; exit 1 }

if (-not (Test-Path $NewDll)) { Fail '当前目录里找不到 IINACT.dll，请把整个压缩包解压后再运行。' }

Write-Host '== 1/5 校验补丁文件 =='
$actual = (Get-FileHash -Algorithm SHA256 $NewDll).Hash
if ($actual -ne $ExpectedSha) { Fail 'IINACT.dll 校验和不匹配，压缩包可能损坏或被改动。' }
Write-Host '   sha256 OK'

Write-Host '== 2/5 定位 IINACT 安装目录 =='
$candidates = @(
    (Join-Path $env:APPDATA 'XIVLauncher\installedPlugins\IINACT'),
    (Join-Path $env:APPDATA 'XIVLauncherCN\installedPlugins\IINACT')
)
$root = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $root) { Fail '找不到 IINACT 安装目录。请先确认 IINACT 已经装过。' }
Write-Host "   $root"

$targetDir = Join-Path $root $PluginVersion
$target    = Join-Path $targetDir 'IINACT.dll'

if (-not (Test-Path $targetDir)) {
    Write-Host "`n[失败] 没有找到 $PluginVersion 这个版本目录。当前已安装的版本有：" -ForegroundColor Red
    Get-ChildItem $root -Directory | ForEach-Object { Write-Host "   $($_.Name)" }
    Fail "本补丁只对应 $PluginVersion（国服分支 MeowZWR/IINACT）。版本不符请不要硬装。"
}
if (-not (Test-Path $target)) { Fail "$target 不存在，IINACT 可能没装完整。" }

Write-Host '== 3/5 备份原文件 =='
$backup = "$target.bak-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
Copy-Item $target $backup
Write-Host "   $backup"

Write-Host '== 4/5 替换 =='
$tmp = Join-Path $targetDir '.IINACT.dll.new'
Copy-Item $NewDll $tmp -Force
Move-Item $tmp $target -Force
Write-Host '   完成'

Write-Host '== 5/5 结果 =='
Get-Item $target | Format-List FullName, Length, LastWriteTime

Write-Host @'

下一步：
  1. 回到游戏，在 Dalamud 插件列表里找到 IINACT，点「重新加载」。
     不用重启游戏，但如果正在跑自动任务，最好等这一轮结束再重载。
  2. 生效后 dalamud.log 里不应该再出现
     [HITCH] Long IINACT.FfxivActPluginWrapper::MobDataRefresh detected, ...ms

要回滚就运行： powershell -ExecutionPolicy Bypass -File .\restore.ps1
'@
