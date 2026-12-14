param([ValidateSet('SelfTest','BatchCreateScene','BatchRebuildManifest')][string]$Method='SelfTest',[string]$UnityPath)
# Human structure builder (Assets/Editor/HumanStructureTool.cs, docs/HUMAN_STRUCTURES_GUIDE.md) in batchmode:
#   SelfTest             snapping, checks, save/load and manifest in a scratch scene and Temp/ (writes no repository file)
#   BatchCreateScene     regenerate Assets/Scenes/HumanStructureBuilder.unity and Assets/Materials/HumanBuild
#   BatchRebuildManifest re-check every structures/human-v1/*.json and write structures/human-v1/manifest.json
. "$PSScriptRoot/unity_common.ps1"
$root=Split-Path -Parent $PSScriptRoot
$snapshots=@{}
foreach($relative in @('ProjectSettings/ProjectSettings.asset','ProjectSettings/EditorBuildSettings.asset','ProjectSettings/SceneTemplateSettings.json')) {
 $path=Join-Path $root $relative
 $snapshots[$path]=if(Test-Path -LiteralPath $path){[IO.File]::ReadAllBytes($path)}else{$null}
}
try {$null=Invoke-ReachUnity -UnityPath $UnityPath -LogName "human-$Method.log" -ExecuteMethod "HumanStructureTool.$Method"}
finally {
 foreach($path in $snapshots.Keys){if($null -ne $snapshots[$path]){[IO.File]::WriteAllBytes($path,[byte[]]$snapshots[$path])}elseif(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
}
