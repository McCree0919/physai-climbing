param([ValidateSet('BatchBuild','SmokeTest')][string]$Method='BatchBuild',[string]$UnityPath)
# Final demo scene (Assets/Editor/DemoPolicyBuilder.cs, docs/FINAL_DEMO.md) in batchmode. Close the Unity editor first.
#   BatchBuild  write structures/demo-final/pools.json (sha256-checked) and regenerate Assets/Scenes/DemoPolicy.unity
#   SmokeTest   PlayMode test Demo.PlayModeTests: inference model on every arena, pool order, at least one goal reached
. "$PSScriptRoot/unity_common.ps1"
$root=Split-Path -Parent $PSScriptRoot
$snapshots=@{}
foreach($relative in @('ProjectSettings/ProjectSettings.asset','ProjectSettings/EditorBuildSettings.asset','ProjectSettings/SceneTemplateSettings.json')) {
 $path=Join-Path $root $relative
 $snapshots[$path]=if(Test-Path -LiteralPath $path){[IO.File]::ReadAllBytes($path)}else{$null}
}
try {
 if($Method -eq 'BatchBuild'){$null=Invoke-ReachUnity -UnityPath $UnityPath -LogName 'demo-policy-build.log' -ExecuteMethod 'DemoPolicyBuilder.BatchBuild'}
 else {
  if(-not $UnityPath){$UnityPath=Join-Path $env:ProgramFiles 'Unity/Hub/Editor/6000.3.24f1/Editor/Unity.exe'}
  New-Item -ItemType Directory -Force (Join-Path $root 'results') | Out-Null
  $output=Join-Path $root 'results/demo-policy-tests.xml';$log=Join-Path $root 'results/demo-policy-tests.log'
  if(Test-Path -LiteralPath $output){Remove-Item -LiteralPath $output}
  $arguments="-batchmode -nographics -projectPath `"$root`" -runTests -testPlatform PlayMode -assemblyNames Demo.PlayModeTests -testResults `"$output`" -logFile `"$log`""
  $process=Start-GuardedProcess -FilePath $UnityPath -ArgumentList $arguments -LogPath $log
  if(-not(Test-Path -LiteralPath $output)){throw "No test results: $log"}
  [xml]$results=Get-Content -LiteralPath $output -Raw;$run=$results.'test-run'
  if($process.ExitCode -ne 0 -or [int]$run.failed -ne 0 -or [int]$run.passed -ne 1){throw "Demo test failed: passed $($run.passed), failed $($run.failed), total $($run.total); log $log"}
  Select-String -LiteralPath $log -Pattern 'DEMO_POLICY_SMOKE' | Select-Object -First 1 | ForEach-Object {Write-Host $_.Line}
  Write-Host "PASS: demo policy scene smoke test"
 }
} finally {
 foreach($path in $snapshots.Keys){if($null -ne $snapshots[$path]){[IO.File]::WriteAllBytes($path,[byte[]]$snapshots[$path])}elseif(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
}
