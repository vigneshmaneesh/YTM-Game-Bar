[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$taskProjectRoot = Split-Path -Parent $PSScriptRoot
$taskPolicy = Get-Content -Raw -LiteralPath (Join-Path $taskProjectRoot 'YouTubeMusicGameBar\PlaybackActivityPolicy.cs')
$taskTests = Get-Content -Raw -LiteralPath (Join-Path $taskProjectRoot 'tests\PlaybackActivityPolicyTests.cs')
Add-Type -TypeDefinition ($taskPolicy + [Environment]::NewLine + $taskTests)
$taskChecks = [YouTubeMusicGameBar.PlaybackActivityPolicyTests]::Run()
Write-Output "Playback lifetime: $taskChecks assertions passed (simulated long sessions and transitions)."
# Running this single node:test file directly avoids spawning a child process,
# which is also useful in restricted build shells.
& node (Join-Path $taskProjectRoot 'tests\playback-state.test.cjs')
if ($LASTEXITCODE -ne 0) { throw 'Playback-state JavaScript tests failed.' }
