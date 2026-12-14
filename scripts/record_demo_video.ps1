param([string]$UnityPath,[string]$Output='results/demo-video/demo_policy_1080p.mp4',[switch]$SkipBuild)
# Backup demo video (Assets/Editor/DemoVideoBuild.cs, Assets/Scripts/Demo/DemoVideoDirector.cs). Close the Unity editor of THIS worktree first.
#   1. batchmode DemoVideoBuild.Build: DemoPolicy scene + DemoVideoDirector -> Builds/DemoVideo/Climb.exe
#   2. copy the demo pool and its structures next to the player (DemoPolicyArena reads <player folder>/structures/demo-final/pools.json;
#      ClimbCurriculum.Load re-checks every sha256)
#   3. run the player once through the guarded runner; it writes 1920x1080 JPEG frames at 30 fps of game time and quits by itself
#   4. batchmode DemoVideoBuild.Encode: frames -> H.264 mp4
. "$PSScriptRoot/unity_common.ps1"
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$snapshots=@{}
foreach($relative in @('ProjectSettings/ProjectSettings.asset','ProjectSettings/EditorBuildSettings.asset','ProjectSettings/SceneTemplateSettings.json')) {
 $path=Join-Path $root $relative
 $snapshots[$path]=if(Test-Path -LiteralPath $path){[IO.File]::ReadAllBytes($path)}else{$null}
}
# Batchmode runs (build and encode) may rewrite these files (e.g. package config objects); they are restored at the end.
try {
 if(-not $SkipBuild){$null=Invoke-ReachUnity -UnityPath $UnityPath -LogName 'demo-video-build.log' -ExecuteMethod 'DemoVideoBuild.Build'}
$player=Join-Path $root 'Builds/DemoVideo/Climb.exe'
if(-not(Test-Path -LiteralPath $player)){throw "Player missing: $player"}

# Structures next to the player (byte copies; the pool's root "../.." resolves to the player folder).
$pool=Get-Content -LiteralPath (Join-Path $root 'structures/demo-final/pools.json') -Raw | ConvertFrom-Json
$files=@('structures/demo-final/pools.json',$pool.twoStep.path)+@($pool.stages[0].structures | ForEach-Object {$_.path})
foreach($relative in $files){
 $target=Join-Path (Split-Path -Parent $player) $relative
 New-Item -ItemType Directory -Force (Split-Path -Parent $target) | Out-Null
 Copy-Item -LiteralPath (Join-Path $root $relative) -Destination $target -Force
}

$stamp=Get-Date -Format 'yyyyMMdd-HHmmss'
$frames=Join-Path $root "results/demo-video/frames-$stamp"
$log=Join-Path $root "results/demo-video/player-$stamp.log"
New-Item -ItemType Directory -Force $frames | Out-Null
$arguments="-screen-fullscreen 0 -screen-width 640 -screen-height 360 -logFile `"$log`" `"--demo-video=$frames`""
$process=Start-GuardedProcess -FilePath $player -ArgumentList $arguments -LogPath $log
$done=Join-Path $frames 'done.json'
if(-not(Test-Path -LiteralPath $done)){throw "Player ended without done.json (exit $($process.ExitCode)); log $log"}
Write-Host "Player: $(Get-Content -LiteralPath $done -Raw)"

$env:DEMO_VIDEO_FRAMES=$frames
$env:DEMO_VIDEO_OUTPUT=if([IO.Path]::IsPathRooted($Output)){$Output}else{Join-Path $root $Output}
$null=Invoke-ReachUnity -UnityPath $UnityPath -LogName 'demo-video-encode.log' -ExecuteMethod 'DemoVideoBuild.Encode'
Select-String -LiteralPath (Join-Path $root 'results/demo-video-encode.log') -Pattern 'DEMO_VIDEO_ENCODE_OK' | Select-Object -First 1 | ForEach-Object {Write-Host $_.Line}
Write-Host "Video: $($env:DEMO_VIDEO_OUTPUT)  frames: $frames  shots: $(Join-Path $frames 'shots.csv')"
} finally {
 foreach($path in $snapshots.Keys){if($null -ne $snapshots[$path]){[IO.File]::WriteAllBytes($path,[byte[]]$snapshots[$path])}elseif(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
}
