using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using PhysicalAI.Climber;
using PhysicalAI.Demo;
using PhysicalAI.Learning;
using PhysicalAI.Structures;
using Unity.InferenceEngine;
using Unity.MLAgents.Policies;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Final demo (editor Play only): the C2 seed-2026 final policy (Climb-8000057.onnx, deterministic inference) on frozen confirmation
// structures. Arenas are built exactly like ClimbTrainingBuilder.Generate (two-step document, PrepareEnvironment, shared physics
// material, AttachAgent); only BehaviorParameters switch to InferenceOnly with the model. Each arena cycles the demo pool in order.
// Selection rule (docs/FINAL_DEMO.md): per set, feasible structures that c2_s2026 climbed 20/20 in the one-shot confirmation run,
// tallest first (totalHeight, then levels), then id; 5 Standard + 5 Hard, interleaved. These are successes picked for display, not a sample.
public static class DemoPolicyBuilder
{
    public const string ScenePath="Assets/Scenes/DemoPolicy.unity",PoolPath="structures/demo-final/pools.json";
    public const string ModelPath="Assets/Models/DemoPolicy/C2-s2026-Climb-8000057.onnx",ModelSha256="bb08ab192e15bb80e01344672b408ac7b5590cc194064d7a21a2e73cc21f0134";
    const string TwoStepPath="structures/curriculum-v1/two-step.json",TwoStepSha256="efebb82860fc628de4f047c2ea082ddfb3ab1f3b7c641396acc85a59563665d7";
    const int Arenas=4;const float Spacing=14; // ClimbTraining spacing
    // sha256 as frozen in the confirmation pools (same text hash as ClimbCurriculum.Load).
    static readonly (string id,string sha256)[] Structures={
        ("confirm-stack2-standard-300097","765c1087da15f58561638ba38a411bdf1ff9add72cea9e1afdfa3bd8f59f164c"),
        ("confirm-stack2-hard-300147","92c3c6ede6b24d70945b11fa389934b4aaf93aa22c28f4d07d268ce1355def20"),
        ("confirm-stack2-standard-300158","432196d690e9cb9bb17d7bb0d79a0574bbe520ecbfc2310f59d1dbcf3f873db2"),
        ("confirm-stack2-hard-300484","e71309bd3dbcd4761689d8d67f6a1cdf642ab335570ee558e1c71c45e24eb1d4"),
        ("confirm-stack2-standard-300174","fccab9f9bb8881bdff3381c26405d0d30d03359e6edced6fefcff526fae2c2ee"),
        ("confirm-stack2-hard-300300","ea916cd9e4544a22d34b763d660c42d4416fe54c6a6545cef9a8f6ffe41854e5"),
        ("confirm-stack2-standard-300257","3cd7f0ddb96d0130dc186bdc89531dac5256138a78c2d354901f0385ab05a1f0"),
        ("confirm-stack2-hard-300368","f9618c94edecd283d89698808f7f1e77b62d7e0f479b2d966bd2ffb1b2b47f9e"),
        ("confirm-stack2-standard-300121","e5670417a638988c4d9075992e5aaff0b96701eadce01b9aa6aa22f274c5df38"),
        ("confirm-stack2-hard-300038","bab3b62d9b6709c39291b62cd824f3ca7411af3406c7de09886ea5ec9b0bd55c")};

    static string Sha256(byte[] data){using(var h=SHA256.Create())return string.Concat(h.ComputeHash(data).Select(b=>b.ToString("x2")));}
    static string TextSha256(string path) => Sha256(Encoding.UTF8.GetBytes(File.ReadAllText(path)));
    static ClimbCurriculumEntry Entry(string id,string path,string sha256)
    {
        if(TextSha256(path)!=sha256)throw new InvalidDataException($"{path} differs from its frozen confirmation sha256");
        return new ClimbCurriculumEntry {id=id,path=path,sha256=sha256,cluster=id};
    }

    public static void WritePool()
    {
        var file=new ClimbCurriculumFile {
            version=1,root="../..",twoStepShare=0,
            rule="final demo display pool: c2_s2026 20/20 feasible confirmation structures, tallest first, 5 Standard + 5 Hard interleaved; not a sample",
            twoStep=Entry("smoke-stairs",TwoStepPath,TwoStepSha256),
            stages=new[] {new ClimbCurriculumStage {name="demo",pool="demo",
                structures=Structures.Select(s=>Entry(s.id,"structures/box-stacks-v3-confirm/"+s.id+".json",s.sha256)).ToArray()}},
            validation=new ClimbCurriculumEntry[0]};
        Directory.CreateDirectory(Path.GetDirectoryName(PoolPath));
        File.WriteAllText(PoolPath,JsonUtility.ToJson(file,true)+"\n");
        var check=ClimbCurriculum.Load(PoolPath); // same checks the scene runs on Play: sha256 and the shared two-step start
        if(check.Stage(0).Count!=Structures.Length)throw new InvalidDataException("Demo pool reload mismatch");
    }

    [MenuItem("Tools/Demo/Build DemoPolicy Scene (C2 s2026 inference)")]
    public static void Build()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(!Application.isBatchMode&&!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        if(Sha256(File.ReadAllBytes(ModelPath))!=ModelSha256)throw new InvalidDataException(ModelPath+" is not the C2 s2026 final model");
        var model=AssetDatabase.LoadAssetAtPath<ModelAsset>(ModelPath);
        if(model==null)throw new InvalidDataException("ONNX import failed: "+ModelPath);
        var physics=AssetDatabase.LoadAssetAtPath<PhysicsMaterial>("Assets/Materials/StaticStructurePhysics.physicMaterial");
        if(physics==null)throw new InvalidDataException("Missing Assets/Materials/StaticStructurePhysics.physicMaterial");
        WritePool();
        Material Load(string name){var m=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Demo/"+name+".mat");if(m==null)throw new InvalidDataException("Missing demo material "+name);return m;}
        Material torso=Load("DemoTorso"),left=Load("DemoHandLeft"),right=Load("DemoHandRight"),gripped=Load("DemoHandGripped"),
            structure=Load("DemoStructure"),edge=Load("DemoGraspableEdge"),ground=Load("DemoGround"),goal=Load("DemoGoal");

        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        new GameObject("ClimbAcademyClock").AddComponent<ClimbAcademyClock>();
        var font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        int stride=(Structures.Length+Arenas-1)/Arenas;
        for(int i=0;i<Arenas;i++)
        {
            var position=new Vector3(0,0,i*Spacing); // a column along z: the side camera (from +x) sees no other arena behind the followed one
            var body=StaticStructureLoader.Load(BoxStackGenerator.Smoke(true),position,Quaternion.identity);
            body.name="PolicyArena_"+i;ClimbTrainingBuilder.PrepareEnvironment(body);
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
                    case "ground":case "Ground":r.sharedMaterial=ground;r.enabled=false;break;
                    default:r.sharedMaterial=structure;break;
                }
            }
            if(leftHand==null||rightHand==null)throw new InvalidDataException("Arena hands not found");
            body.gameObject.AddComponent<DemoHandColors>().Configure(body,leftHand,rightHand,left,right,gripped);

            var visuals=new GameObject("PolicyArena_"+i+"_Visuals").transform;visuals.position=position;
            var text=new GameObject("Label");text.transform.SetParent(visuals,false);text.transform.localPosition=new Vector3(0,3.4f,1);
            var mesh=text.AddComponent<TextMesh>();mesh.font=font;mesh.fontSize=64;mesh.characterSize=.025f;mesh.anchor=TextAnchor.MiddleCenter;mesh.alignment=TextAlignment.Center;mesh.color=Color.white;
            text.GetComponent<MeshRenderer>().sharedMaterial=font.material;text.AddComponent<DemoBillboard>();
            body.gameObject.AddComponent<DemoPolicyArena>().Configure(agent,body,visuals,mesh,i*stride,structure,edge,goal,ground);
        }
        var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);floor.name="DemoVisual_Floor";Object.DestroyImmediate(floor.GetComponent<Collider>());
        floor.transform.position=new Vector3(0,0,2+(Arenas-1)*Spacing*.5f);floor.transform.localScale=new Vector3(3,1,((Arenas-1)*Spacing+16)/10f);
        var fr=floor.GetComponent<Renderer>();fr.sharedMaterial=ground;fr.shadowCastingMode=ShadowCastingMode.Off;

        var cam=new GameObject("Camera",typeof(Camera),typeof(AudioListener));cam.tag="MainCamera";
        cam.transform.position=new Vector3(5,2.5f,-3);cam.transform.LookAt(new Vector3(0,1.2f,1));cam.AddComponent<DemoCamera>(); // starts in Follow, arena 0
        var light=new GameObject("Light").AddComponent<Light>();light.type=LightType.Directional;light.transform.rotation=Quaternion.Euler(50,-30,0);
        light.shadows=LightShadows.Soft;light.shadowStrength=.75f;light.intensity=1.1f; // DemoVisuals.Lighting
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.42f,.44f,.48f);
        var view=cam.GetComponent<Camera>();view.clearFlags=CameraClearFlags.SolidColor;view.backgroundColor=new Color(.07f,.08f,.1f);
        var hud=new GameObject("DemoHud").AddComponent<DemoHud>();hud.Visible=false;
        hud.Heading="PHYSICAL AI CLIMBING  |  learned policy C2 seed 2026 (deterministic inference)  |  confirmation structures";
        EditorSceneManager.SaveScene(scene,ScenePath);AssetDatabase.SaveAssets();
        Debug.Log($"DEMO_POLICY_BUILT arenas={Arenas} structures={Structures.Length} model={ModelSha256.Substring(0,8)} pool={PoolPath}");
    }
    public static void BatchBuild(){Build();}
}
