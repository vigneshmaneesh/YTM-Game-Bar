[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$taskProjectRoot = Split-Path -Parent $PSScriptRoot
# Separate files (not one concatenated string) so each may carry its own using directives.
$taskSources = @(
    'YouTubeMusicGameBar\PlaybackActivityPolicy.cs',
    'YouTubeMusicGameBar\MobileUserAgent.cs',
    'YouTubeMusicGameBar\MusicOrigin.cs',
    'YouTubeMusicGameBar\NowPlayingTracker.cs',
    'YouTubeMusicGameBar\QuickLinks.cs',
    'tests\PlaybackActivityPolicyTests.cs',
    'tests\MobileUserAgentTests.cs',
    'tests\MusicOriginTests.cs',
    'tests\NowPlayingTrackerTests.cs',
    'tests\QuickLinksTests.cs'
) | ForEach-Object { Join-Path $taskProjectRoot $_ }
Add-Type -Path $taskSources
$taskChecks = [YouTubeMusicGameBar.PlaybackActivityPolicyTests]::Run()
Write-Output "Playback lifetime: $taskChecks assertions passed (simulated long sessions and transitions)."
$taskChecks = [YouTubeMusicGameBar.MobileUserAgentTests]::Run()
Write-Output "Mobile user agent: $taskChecks assertions passed."
$taskChecks = [YouTubeMusicGameBar.MusicOriginTests]::Run()
Write-Output "Music origin: $taskChecks assertions passed."
$taskChecks = [YouTubeMusicGameBar.NowPlayingTrackerTests]::Run()
Write-Output "Now-playing notice: $taskChecks assertions passed."
$taskChecks = [YouTubeMusicGameBar.QuickLinksTests]::Run()
Write-Output "Quick links: $taskChecks assertions passed."
# Running this single node:test file directly avoids spawning a child process,
# which is also useful in restricted build shells.
& node (Join-Path $taskProjectRoot 'tests\playback-state.test.cjs')
if ($LASTEXITCODE -ne 0) { throw 'Playback-state JavaScript tests failed.' }
