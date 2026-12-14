using System;
using System.IO;
using System.Linq;
using PhysicalAI.Demo;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Media;
using UnityEditor.SceneManagement;
using UnityEngine;

// Backup demo video (docs/FINAL_DEMO.md). Same pattern as Session10ViewBuild:
//  Build   the committed DemoPolicy scene (DemoPolicyBuilder output: 4 arenas, C2 s2026 Climb-8000057.onnx, InferenceOnly, deterministic)
//          opened unchanged, one DemoVideoDirector object added, saved as a copy to Assets/Scenes/DemoVideo.unity and built to
//          Builds/DemoVideo/Climb.exe. DemoPolicy.unity itself is not saved.
//  Encode  JPEG frames written by the player (--demo-video=<folder>) to an H.264 mp4, 1920x1080, 30 fps. Folder and output come from
//          the environment variables DEMO_VIDEO_FRAMES and DEMO_VIDEO_OUTPUT (scripts/record_demo_video.ps1).
public static class DemoVideoBuild
{
    public const string Source="Assets/Scenes/DemoPolicy.unity",Copy="Assets/Scenes/DemoVideo.unity",Player="Builds/DemoVideo/Climb.exe";

    public static void Build()
    {
        var scene=EditorSceneManager.OpenScene(Source,OpenSceneMode.Single);
        if(UnityEngine.Object.FindObjectsByType<DemoPolicyArena>(FindObjectsSortMode.None).Length!=4)throw new BuildFailedException("DemoPolicy scene does not have 4 arenas");
        // A stale Library can leave MonoScripts unresolved: the player then runs without ClimberBody/ClimberGoal. Refuse to build.
        var missing=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Component>(true).Select(c=>(g,c))).Count(p=>p.c==null);
        if(missing!=0)throw new BuildFailedException($"DemoPolicy scene has {missing} missing scripts; reimport the project");
        new GameObject("DemoVideoDirector").AddComponent<DemoVideoDirector>();
        if(!EditorSceneManager.SaveScene(scene,Copy,true))throw new BuildFailedException("Could not save "+Copy);
        AssetDatabase.SaveAssets();Directory.CreateDirectory(Path.GetDirectoryName(Player));
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {scenes=new[] {Copy},target=BuildTarget.StandaloneWindows64,locationPathName=Player});
        if(report.summary.result!=BuildResult.Succeeded||report.summary.totalErrors!=0)throw new BuildFailedException("Demo video build failed");
        Debug.Log("DEMO_VIDEO_BUILD_OK");
    }

    public static void Encode()
    {
        string folder=Environment.GetEnvironmentVariable("DEMO_VIDEO_FRAMES"),output=Environment.GetEnvironmentVariable("DEMO_VIDEO_OUTPUT");
        if(string.IsNullOrEmpty(folder)||string.IsNullOrEmpty(output))throw new ArgumentException("Set DEMO_VIDEO_FRAMES and DEMO_VIDEO_OUTPUT");
        var files=Directory.GetFiles(folder,"frame_*.jpg").OrderBy(f=>f,StringComparer.Ordinal).ToArray();
        if(files.Length==0)throw new FileNotFoundException("No frames in "+folder);
        const int width=DemoVideoDirector.Width,height=DemoVideoDirector.Height;
        var attributes=new VideoTrackEncoderAttributes(new H264EncoderAttributes {gopSize=30,numConsecutiveBFrames=2,profile=VideoEncodingProfile.H264High})
            {frameRate=new MediaRational(DemoVideoDirector.Fps),width=width,height=height,targetBitRate=16000000,bitRateMode=VideoBitrateMode.High,includeAlpha=false};
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
        var load=new Texture2D(2,2);var frame=new Texture2D(width,height,TextureFormat.RGBA32,false);
        using(var encoder=new MediaEncoder(output,attributes))
            foreach(var file in files)
            {
                if(!load.LoadImage(File.ReadAllBytes(file))||load.width!=width||load.height!=height)throw new InvalidDataException("Bad frame "+file);
                frame.SetPixels32(load.GetPixels32());frame.Apply(false);encoder.AddFrame(frame);
            }
        Debug.Log($"DEMO_VIDEO_ENCODE_OK frames={files.Length} seconds={files.Length/(double)DemoVideoDirector.Fps:F2} output={output}");
    }
}
