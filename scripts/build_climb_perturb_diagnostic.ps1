param([string]$SceneCommit='fd02d3f',[string]$UnityPath)
# Default-behaviour diagnostic (docs/PERTURBATION_EVAL.md §4): perturbation code + the ClimbTraining.unity of $SceneCommit (the scene the
# confirmation player was built with), built into Builds/ClimbPerturbScene-<commit>. The committed scene is restored afterwards.
. "$PSScriptRoot/unity_common.ps1"
$root=Split-Path -Parent $PSScriptRoot
if(-not $UnityPath){$UnityPath=Join-Path $env:ProgramFiles 'Unity/Hub/Editor/6000.3.24f1/Editor/Unity.exe'}
$scene=Join-Path $root 'Assets/Scenes/ClimbTraining.unity'
if(git -C $root status --porcelain -- Assets/Scenes/ClimbTraining.unity){throw 'ClimbTraining.unity has local changes; restore it first'}
$folder="Builds/ClimbPerturbScene-$SceneCommit";$log=Join-Path $root "results/climb-perturb-scene-$SceneCommit-build.log"
$snapshots=@{}
foreach($relative in @('ProjectSettings/ProjectSettings.asset','ProjectSettings/EditorBuildSettings.asset','ProjectSettings/SceneTemplateSettings.json')) {
 $path=Join-Path $root $relative
 $snapshots[$path]=if(Test-Path -LiteralPath $path){[IO.File]::ReadAllBytes($path)}else{$null}
}
try {
 cmd /c "git -C `"$root`" show ${SceneCommit}:Assets/Scenes/ClimbTraining.unity > `"$scene`""
 $arguments="-batchmode -nographics -quit -projectPath `"$root`" -logFile `"$log`" -executeMethod ClimbPerturbBuild.BuildDiagnostic -perturbBuildOutput=$folder"
 $process=Start-GuardedProcess -FilePath $UnityPath -ArgumentList $arguments -LogPath $log
 $errors=@(Select-String -LiteralPath $log -Pattern 'error CS\d+','BuildFailedException','Scripts have compiler errors')
 if($process.ExitCode -ne 0 -or $errors.Count -gt 0 -or -not (Select-String -LiteralPath $log -Pattern 'CLIMB_PERTURB_BUILD_OK' -Quiet)){$errors|ForEach-Object{Write-Host $_.Line};throw "Diagnostic build failed: $log"}
} finally {
 git -C $root checkout -- Assets/Scenes/ClimbTraining.unity
 foreach($path in $snapshots.Keys){if($null -ne $snapshots[$path]){[IO.File]::WriteAllBytes($path,[byte[]]$snapshots[$path])}elseif(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
}
$build=Join-Path $root $folder;$out=Join-Path $root "results/climb-perturb-scene-$SceneCommit";New-Item -ItemType Directory -Force -Path $out|Out-Null
$lines=Get-ChildItem -LiteralPath $build -Recurse -File|Sort-Object FullName|ForEach-Object{"$((Get-FileHash -Algorithm SHA256 -LiteralPath $_.FullName).Hash.ToLower()) *$($_.FullName.Substring($build.Length+1).Replace('\','/'))"}
[IO.File]::WriteAllText((Join-Path $out 'player-sha256.txt'),($lines -join "`n")+"`n")
Write-Host "DIAGNOSTIC_BUILD_OK $folder ($($lines.Count) files)"
