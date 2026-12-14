using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

// Robustness evaluation player (docs/PERTURBATION_EVAL.md): the committed ClimbTraining scene, as for the C2 player, built into a new
// folder so every earlier player stays byte-identical. Perturbations are environment parameters (ClimberAgentPerturbation.cs), off by default.
public static class ClimbPerturbBuild
{
    public static void Build(){BuildTo("Builds/ClimbPerturb");}
    // Diagnostic (docs/PERTURBATION_EVAL.md §4): the same scene path into the folder given by -perturbBuildOutput=<folder>, e.g. after
    // temporarily restoring an earlier ClimbTraining.unity, so the evaluated player in Builds/ClimbPerturb is never overwritten.
    public static void BuildDiagnostic()
    {
        string folder=null;
        foreach(string arg in Environment.GetCommandLineArgs())if(arg.StartsWith("-perturbBuildOutput="))folder=arg.Substring("-perturbBuildOutput=".Length);
        if(string.IsNullOrEmpty(folder)||folder.TrimEnd('/','\\').EndsWith("Builds/ClimbPerturb"))throw new ArgumentException("-perturbBuildOutput=<new folder> required");
        BuildTo(folder);
    }
    static void BuildTo(string folder)
    {
        Directory.CreateDirectory(folder);
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {scenes=new[] {"Assets/Scenes/ClimbTraining.unity"},target=BuildTarget.StandaloneWindows64,locationPathName=folder+"/Climb.exe"});
        if(report.summary.result!=BuildResult.Succeeded||report.summary.totalErrors!=0)throw new BuildFailedException("Climb perturbation build failed");
        UnityEngine.Debug.Log("CLIMB_PERTURB_BUILD_OK "+folder);
    }
}
