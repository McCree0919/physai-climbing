param([string]$UnityPath)
# Robustness evaluation player (ClimbPerturbBuild.Build -> Builds/ClimbPerturb), then its file hashes -> results/climb-perturb/player-sha256.txt.
. "$PSScriptRoot/unity_common.ps1"
$root=Split-Path -Parent $PSScriptRoot
$snapshots=@{}
foreach($relative in @('ProjectSettings/ProjectSettings.asset','ProjectSettings/EditorBuildSettings.asset','ProjectSettings/SceneTemplateSettings.json')) {
 $path=Join-Path $root $relative
 $snapshots[$path]=if(Test-Path -LiteralPath $path){[IO.File]::ReadAllBytes($path)}else{$null}
}
try {$null=Invoke-ReachUnity -UnityPath $UnityPath -LogName 'climb-perturb-build.log' -ExecuteMethod 'ClimbPerturbBuild.Build'}
finally {
 foreach($path in $snapshots.Keys){if($null -ne $snapshots[$path]){[IO.File]::WriteAllBytes($path,[byte[]]$snapshots[$path])}elseif(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
}
$build=Join-Path $root 'Builds/ClimbPerturb';$out=Join-Path $root 'results/climb-perturb';New-Item -ItemType Directory -Force -Path $out|Out-Null
$lines=Get-ChildItem -LiteralPath $build -Recurse -File|Sort-Object FullName|ForEach-Object{"$((Get-FileHash -Algorithm SHA256 -LiteralPath $_.FullName).Hash.ToLower()) *$($_.FullName.Substring($build.Length+1).Replace('\','/'))"}
[IO.File]::WriteAllText((Join-Path $out 'player-sha256.txt'),($lines -join "`n")+"`n")
Write-Host "player manifest: $($lines.Count) files -> results/climb-perturb/player-sha256.txt"
