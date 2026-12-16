$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    if (-not $env:DALAMUD_HOME) { throw "Set DALAMUD_HOME to the target host's Dalamud assembly directory." }
    $keyboundDotnet = if ($env:KEYBOUND_DOTNET) { $env:KEYBOUND_DOTNET } else { 'dotnet' }
    & $keyboundDotnet build KeyboundAuto.sln -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    foreach ($suite in @('Core', 'Input', 'Reading', 'Detection', 'Diagnostics', 'CapturePolicy', 'Observation', 'InputObservation', 'WordAutomation', 'Commit', 'WordFill', 'KeyChannel', 'AutoDuty', 'Layout', 'Memory')) {
        & $keyboundDotnet run --project "tests/KeyboundAuto.$suite.Tests/KeyboundAuto.$suite.Tests.csproj" -c Release --no-build
        if ($LASTEXITCODE -ne 0) { throw "$suite checks failed." }
    }
    New-Item -ItemType Directory -Force dist | Out-Null
    foreach ($file in @('KeyboundAuto.dll', 'KeyboundAuto.Core.dll', 'KeyboundAuto.json', 'KeyboundAuto.deps.json')) {
        Copy-Item "src/KeyboundAuto/bin/Release/$file" "dist/$file" -Force
    }
    New-Item -ItemType Directory -Force dist/images | Out-Null
    Copy-Item src/KeyboundAuto/bin/Release/images/icon.png dist/images/icon.png -Force
    Copy-Item src/KeyboundAuto/bin/Release/KeyboundAuto/latest.zip dist/KeyboundAuto-plugin.zip -Force
    Write-Output 'Build and offline checks passed. Game loading and input acceptance require real-client checks.'
} finally { Pop-Location }
