# Runs HOMEBOUND's batch-mode tests (no window, no playtest): game rule tests + legacy save compatibility + save load paths.
# Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File Tools\run_tests.ps1
# Close the Unity editor for this project first (batch mode cannot open a project that is already open).
# Exit code 0 = all passed. Logs: Build\test_rules.log, Build\test_legacy.log, Build\test_load.log
# TestLoadPaths writes saves only to a temp folder (GameState.SaveDirOverride), never to the real save folder.
$ErrorActionPreference = 'Continue'
$root    = Split-Path -Parent $PSScriptRoot
$unityEx = 'C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Unity.exe'
$failures = 0

function Run-UnityTest([string]$method, [string]$logName) {
    $log = "$root\Build\$logName"
    if (Test-Path $log) { Remove-Item $log -Force }
    $unityArgs = @('-batchmode', '-quit', '-projectPath', $root, '-executeMethod', $method, '-logFile', $log)
    $p = Start-Process -FilePath $unityEx -ArgumentList $unityArgs -Wait -NoNewWindow -PassThru
    $lines = @()
    if (Test-Path $log) { $lines = @(Get-Content $log -Encoding UTF8 | Where-Object { $_ -match '^\[AutoPlayBuild\]' }) }
    $lines | ForEach-Object { Write-Output $_ }
    $compileErrors = @()
    if (Test-Path $log) { $compileErrors = @(Get-Content $log -Encoding UTF8 | Where-Object { $_ -match 'error CS\d+' } | Select-Object -Unique) }
    $compileErrors | ForEach-Object { Write-Output $_ }
    $failed = @($lines | Where-Object { $_ -match 'FAIL ' }).Count
    $ok = ($p.ExitCode -eq 0) -and ($failed -eq 0) -and ($lines.Count -gt 0) -and ($compileErrors.Count -eq 0)
    if ($ok) { Write-Output "[PASS] $method" } else { Write-Output "[FAIL] $method (exit code $($p.ExitCode), failed checks $failed)"; $script:failures++ }
}

Run-UnityTest 'AutoPlayBuild.TestRules' 'test_rules.log'
Run-UnityTest 'AutoPlayBuild.TestLegacySave' 'test_legacy.log'
Run-UnityTest 'AutoPlayBuild.TestLoadPaths' 'test_load.log'

Write-Output ''
if ($failures -eq 0) { Write-Output 'exit=0' } else { Write-Output ("exit=1 (failures: " + $failures + ")") }
exit ([int]($failures -ne 0))
