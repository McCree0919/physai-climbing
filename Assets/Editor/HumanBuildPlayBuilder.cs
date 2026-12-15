using System.IO;
using System.Linq;
using System.Security.Cryptography;
using PhysicalAI.Climber;
using PhysicalAI.Demo;
using PhysicalAI.HumanBuildPlay;
using PhysicalAI.Learning;
using PhysicalAI.Structures;
using PhysicalAI.WarehouseKit;
using Unity.InferenceEngine;
using Unity.MLAgents.Policies;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Generates Assets/Scenes/HumanBuildPlay.unity, the in-game structure builder (docs/HUMAN_BUILD_PLAY_GUIDE.md): the build area of the editor
// tool's builder scene (ground, arena outline, start pose, goal preview, same box materials), a ghost box, the camera and the controller, and
// one AI arena for the try-out built exactly like DemoPolicyBuilder (two-step document, PrepareEnvironment, shared physics material,
// AttachAgent, C2 seed-2026 final model, deterministic inference, evaluation environment parameters). The arena is saved inactive at the
// origin, so the AI climbs the structure where it was built; the Academy clock is paused by the controller until the first try-out.
// Warehouse look (docs/FINAL_LOOK.md, visual only): warehouse environment, arena boundary tape and start area, crate / pallet box visuals,
// a charging station on the top box, the robot visual at the start and on the try-out body; colliders and physics are unchanged.
public static class HumanBuildPlayBuilder
{
    public const string ScenePath="Assets/Scenes/HumanBuildPlay.unity",MaterialFolder="Assets/Materials/HumanBuildPlay",MeshAsset="Assets/WarehouseKit/Meshes/HumanBuildPlayMeshes.asset";

    static Material MakeMaterial(string name,Color color,bool transparent)
    {
        Directory.CreateDirectory(MaterialFolder);string path=$"{MaterialFolder}/{name}.mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);bool create=m==null;if(create)m=new Material(Shader.Find("Standard"));
        m.color=color;m.SetFloat("_Glossiness",.1f);
        if(transparent)
        {
            m.SetFloat("_Mode",2);m.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);m.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite",0);m.DisableKeyword("_ALPHATEST_ON");m.EnableKeyword("_ALPHABLEND_ON");m.DisableKeyword("_ALPHAPREMULTIPLY_ON");m.renderQueue=3000;
            m.SetOverrideTag("RenderType","Transparent");
        }
        if(create)AssetDatabase.CreateAsset(m,path);else EditorUtility.SetDirty(m);
        return m;
    }
    static Material Existing(string path){var m=AssetDatabase.LoadAssetAtPath<Material>(path);if(m==null)throw new InvalidDataException("Missing material "+path);return m;}
    static GameObject Visual(PrimitiveType type,string name,Transform parent,Vector3 position,Vector3 scale,Material material)
    {
        var go=GameObject.CreatePrimitive(type);Object.DestroyImmediate(go.GetComponent<Collider>());go.name=name;go.transform.SetParent(parent,false);
        go.transform.position=position;go.transform.localScale=scale;var r=go.GetComponent<Renderer>();r.sharedMaterial=material;return go;
    }
    static string Sha256(byte[] data){using(var h=SHA256.Create())return string.Concat(h.ComputeHash(data).Select(b=>b.ToString("x2")));}

    [MenuItem("Tools/Human Structures/Regenerate In-Game Builder Scene (developer)",priority=201)]
    public static void Build()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(!Application.isBatchMode&&!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        if(Sha256(File.ReadAllBytes(DemoPolicyBuilder.ModelPath))!=DemoPolicyBuilder.ModelSha256)throw new InvalidDataException(DemoPolicyBuilder.ModelPath+" is not the C2 s2026 final model");
        var model=AssetDatabase.LoadAssetAtPath<ModelAsset>(DemoPolicyBuilder.ModelPath);if(model==null)throw new InvalidDataException("ONNX import failed: "+DemoPolicyBuilder.ModelPath);
        var physics=AssetDatabase.LoadAssetAtPath<PhysicsMaterial>("Assets/Materials/StaticStructurePhysics.physicMaterial");
        if(physics==null)throw new InvalidDataException("Missing Assets/Materials/StaticStructurePhysics.physicMaterial");

        // Build-area look: the editor tool's materials (Assets/Materials/HumanBuild), plus the ghost and the outline.
        string hb=HumanStructureTool.MaterialFolder+"/";
        var presets=new[] {Existing(hb+"Step.mat"),Existing(hb+"Tall.mat"),Existing(hb+"Wide.mat")};
        Material groundMat=Existing(hb+"Ground.mat"),startMat=Existing(hb+"StartPose.mat"),goalMat=Existing(hb+"Goal.mat");
        var ghostOk=MakeMaterial("GhostOk",new Color(.25f,.95f,.35f,.45f),true);var ghostBad=MakeMaterial("GhostBad",new Color(1f,.25f,.2f,.45f),true);
        var outline=MakeMaterial("Outline",new Color(.92f,.92f,.95f),false);var floorMat=MakeMaterial("Floor",new Color(.16f,.17f,.19f),false);
        Material Demo(string name)=>Existing("Assets/Materials/Demo/"+name+".mat");
        Material torso=Demo("DemoTorso"),left=Demo("DemoHandLeft"),right=Demo("DemoHandRight"),gripped=Demo("DemoHandGripped");
        var look=FinalLookBuilder.Look();FinalLookBuilder.Begin(MeshAsset);

        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var clockObject=new GameObject("ClimbAcademyClock");var clock=clockObject.AddComponent<ClimbAcademyClock>();clock.enabled=false;
        // Warehouse: floor at the arena ground level, back walls at x = -11 (behind the try-out side view) and z = 13 (behind the default
        // build view), dimmed racks along them, lamps, a key light and a spot light on the arena (no colliders anywhere).
        FinalLookBuilder.RenderSettingsWarehouse();
        FinalLookBuilder.Environment("Warehouse (decoration, no colliders)",Rect.MinMaxRect(-11,-16,24,13),-11,13,new[] {new Vector3(0,0,2)});

        // Build area (visual only, no colliders): boundary tape on the arena limits and the start area, the robot standing at the start.
        var layout=BoxStackGenerator.Empty("layout");
        var area=new GameObject("BuildArea (visual only)").transform;
        FinalLookBuilder.ArenaMarkings(Vector3.zero,"Arena markings").SetParent(area,true);
        var start=new GameObject("Start pose (keep-out)").transform;start.SetParent(area,false);
        Transform PoseAt(string n,Vector3 p){var t=new GameObject(n).transform;t.SetParent(start,false);t.localPosition=p;return t;}
        var startRobot=WarehouseRobotVisual.Create("Robot at the start (visual)",look.Robot,start);
        startRobot.Pose(PoseAt("Torso pose",layout.start.torso.Position),PoseAt("Left hand pose",layout.start.leftHand.Position),PoseAt("Right hand pose",layout.start.rightHand.Position),false,false);
        var goalPreview=Visual(PrimitiveType.Cube,"GoalPreview",area,new Vector3(0,1.6f,1.2f),new Vector3(.6f,.4f,.6f),goalMat);goalPreview.SetActive(false);
        var buildCharger=WarehouseKitBuilder.Charger(area,new Vector3(0,1,1.2f),new Vector2(1.2f,1.2f));buildCharger.name="Charging station (goal preview, visual only)";buildCharger.gameObject.SetActive(false);
        goalPreview.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
        var boxes=new GameObject("Boxes (built in Play mode)").transform;
        var ghost=Visual(PrimitiveType.Cube,"Ghost",null,Vector3.zero,Vector3.one,ghostOk);ghost.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;ghost.SetActive(false);

        // AI arena: identical to a DemoPolicy arena, at the origin, saved inactive.
        var body=StaticStructureLoader.Load(BoxStackGenerator.Smoke(true),Vector3.zero,Quaternion.identity);
        body.name="AIArena";ClimbTrainingBuilder.PrepareEnvironment(body);
        foreach(var c in body.GetComponentsInChildren<Collider>())c.sharedMaterial=physics;
        var resources=body.GetComponent<StructureResources>();foreach(var m in resources.Materials)Object.DestroyImmediate(m);resources.Materials.Clear();
        var agent=ClimbTrainingBuilder.AttachAgent(body);
        var behavior=body.GetComponent<BehaviorParameters>();
        behavior.Model=model;behavior.BehaviorType=BehaviorType.InferenceOnly;behavior.DeterministicInference=true;behavior.InferenceDevice=InferenceDevice.Burst;
        agent.CurriculumStage=0;agent.HeightRewardScale=.2f;agent.HeightRewardCap=.2f; // the evaluation's environment parameters
        Renderer leftHand=null,rightHand=null;
        foreach(Transform child in body.transform)
        {
            var r=child.GetComponent<Renderer>();if(r==null)continue;
            switch(child.name)
            {
                case "Torso":r.sharedMaterial=torso;break;
                case "LeftHand":r.sharedMaterial=left;leftHand=r;break;
                case "RightHand":r.sharedMaterial=right;rightHand=r;break;
                case "ground":case "Ground":r.enabled=false;break;
                default:r.sharedMaterial=presets[0];break;
            }
        }
        if(leftHand==null||rightHand==null)throw new InvalidDataException("Arena hands not found");
        body.gameObject.AddComponent<DemoHandColors>().Configure(body,leftHand,rightHand,left,right,gripped);
        var (torsoRenderer,_,_)=FinalLookBuilder.BodyRenderers(body);
        var dresser=FinalLookBuilder.DressArena(body,look,torsoRenderer,leftHand,rightHand,"AIArena");dresser.SetVisible(false); // shown during try-outs
        body.gameObject.SetActive(false);

        var cam=new GameObject("Camera",typeof(Camera),typeof(AudioListener));cam.tag="MainCamera";
        var view=cam.GetComponent<Camera>();view.clearFlags=CameraClearFlags.SolidColor;view.backgroundColor=FinalLookBuilder.Fog;
        var orbit=cam.AddComponent<HumanBuildCamera>();orbit.FollowDistance=3.8f; // closer try-out follow view (was 6.5 m)
        var controller=new GameObject("HumanBuildPlay").AddComponent<HumanBuildPlayMode>();
        controller.Configure(orbit,boxes,goalPreview.transform,ghost,start.gameObject,presets,ghostOk,ghostBad,agent,clock);
        controller.ConfigureLook(look,dresser,buildCharger);
        EditorSceneManager.SaveScene(scene,ScenePath);AssetDatabase.SaveAssets();FinalLookBuilder.End();
        Debug.Log($"HUMAN_BUILD_PLAY_BUILT {ScenePath} model={DemoPolicyBuilder.ModelSha256.Substring(0,8)}");
    }
    public static void BatchBuild(){Build();}
}
