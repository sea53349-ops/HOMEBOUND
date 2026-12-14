# Pre-build / release gate for HOMEBOUND.
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\release_check.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\release_check.ps1 -Build            (development build)
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\release_check.ps1 -Build -Release   (release build, only when requested)
#   Add -KillRunning to stop a running HOMEBOUND.exe before checking (default: fail and ask to close it).
# Exit code 0 = every required check passed.
param(
    [switch]$Build,
    [switch]$Release,
    [switch]$KillRunning
)

$ErrorActionPreference = 'Continue'
$root    = Split-Path -Parent $PSScriptRoot
$unityEx = 'C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Unity.exe'
$u       = 'C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Data'
$buildLog = "$root\Build\build.log"
$symbolBackup = "$root\Build\HOMEBOUND_BackUpThisFolder_ButDontShipItWithYourGame"
$failures = 0

function Report([string]$name, [bool]$ok, [string]$detail) {
    if ($ok) { $tag = 'PASS' } else { $tag = 'FAIL'; $script:failures++ }
    Write-Output ("[{0}] {1}  {2}" -f $tag, $name, $detail)
}

# 1. Script compile check (Assets/Scripts via Roslyn)
$cc = (& powershell -NoProfile -ExecutionPolicy Bypass -File "$root\Tools\compile_check.ps1" 2>&1 | Select-Object -Last 1)
Report 'compile_check' ($cc -eq 'exit=0') "$cc"

# 2. Editor scripts (Assets/Editor/AutoPlayBuild.cs) are compiled by Unity itself during -Build;
#    a standalone Roslyn check cannot reference UnityEditor + UnityEngine without duplicate-type errors.

# 3. Running game process
$running = @(Get-Process -Name 'HOMEBOUND' -ErrorAction SilentlyContinue)
if ($running.Count -gt 0 -and $KillRunning) {
    $running | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2
    $running = @(Get-Process -Name 'HOMEBOUND' -ErrorAction SilentlyContinue)
}
Report 'game_not_running' ($running.Count -eq 0) ("running instances: " + $running.Count)

# 4. Debug.Log left unguarded in game scripts (warning only; Debug.LogWarning/LogError are allowed)
$unguarded = @(Select-String -Path "$root\Assets\Scripts\*.cs" -Pattern 'Debug\.Log\(' -ErrorAction SilentlyContinue |
    Where-Object { $_.Line -notmatch 'DevLog|isDebugBuild|AutoplayAllowed' })
Write-Output ("[INFO] unguarded Debug.Log calls in Assets/Scripts: " + $unguarded.Count)
foreach ($m in $unguarded) { Write-Output ("       " + $m.Filename + ":" + $m.LineNumber) }

# 5. Optional batch build and build-log checks
if ($Build) {
    if (Test-Path $buildLog) { Remove-Item $buildLog -Force }
    $method = 'AutoPlayBuild.Build'
    if ($Release) { $method = 'AutoPlayBuild.BuildRelease' }
    $unityArgs = @('-batchmode', '-quit', '-projectPath', $root, '-executeMethod', $method,
              '-buildTarget', 'Win64', '-logFile', $buildLog)
    Start-Process -FilePath $unityEx -ArgumentList $unityArgs -Wait -NoNewWindow
    $log = if (Test-Path $buildLog) { Get-Content $buildLog -Raw -Encoding UTF8 } else { '' }

    # Korean text is written as \u escapes so this file stays ASCII (Windows PowerShell 5.1 reads BOM-less files as ANSI)
    Report 'build_succeeded' ($log -match '\[AutoPlayBuild\][^\r\n]*: Succeeded') 'expected "[AutoPlayBuild] ... result: Succeeded" line'
    Report 'no_exception' ($log -notmatch 'NullReferenceException|\bException:') 'no Exception / NullReferenceException in build.log'
    Report 'no_missing_shader' ($log -notmatch '\uC154\uC774\uB354 \uC5C6\uC74C') 'no missing-shader warning in build.log'
    if ($Release) {
        Report 'symbol_backup_removed' (-not (Test-Path $symbolBackup)) 'release package has no symbol backup folder'
    }
}

Write-Output ''
if ($failures -eq 0) { Write-Output 'exit=0' } else { Write-Output ("exit=1 (failures: " + $failures + ")") }
exit ([int]($failures -ne 0))
