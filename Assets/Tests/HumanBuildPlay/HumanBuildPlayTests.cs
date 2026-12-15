using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PhysicalAI.HumanBuildPlay;
using PhysicalAI.Structures;
using Unity.MLAgents.Policies;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

// In-game builder (Assets/Scenes/HumanBuildPlay.unity): placement, rejected placements with reasons, undo, save through the editor tool's
// check and writer, the same JSON as the editor tool for the same boxes, an AI try-out on the training two-step, and the free-size mode
// (size keys and limits, mass, freeform folder and marker, standard JSON unchanged against committed fixtures).
public sealed class HumanBuildPlayTests
{
    const string EditorReference="Temp/humanbuildplay-editor-reference",Author="Same Json";
    static string Scratch(string name){string path="Temp/humanbuildplay-test-"+name;if(Directory.Exists(path))Directory.Delete(path,true);return path;}
    static void Near(Vector3 expected,Vector3 actual,string what)=>Assert.Less((expected-actual).magnitude,1e-4f,$"{what}: expected {expected:F4}, got {actual:F4}");

    // Raw (unsnapped) inputs given to both tools: preset, rotated, x, z. The editor tool receives them as AddBox positions (y is dropped).
    static readonly (string preset,bool rotated,float x,float z)[][] SameStructures={
        new[] {("Wide",true,.01f,.92f),("Step",false,0f,1.21f)}, // the training two-step
        new[] {("Wide",false,.31f,1.04f),("Step",false,.29f,1.27f),("Step",false,2.52f,3.03f)},
        new[] {("Step",false,.02f,.9f),("Step",true,.03f,1.11f)}};

    static HumanBuildModel Build((string preset,bool rotated,float x,float z)[] boxes)
    {
        var m=new HumanBuildModel();
        foreach(var b in boxes){var c=m.Evaluate(b.preset,b.rotated,b.x,b.z);Assert.IsTrue(c.Ok,$"{b.preset} at {b.x},{b.z}: {c.Reason}");Assert.IsTrue(m.Place(c));}
        return m;
    }

    [Test] public void PlacementSnapsToTheGridAndStacksOnTheHighestSurface()
    {
        var m=new HumanBuildModel();
        var lower=m.Evaluate("Wide",true,.01f,.92f);Assert.IsTrue(lower.Ok,lower.Reason);Near(new Vector3(0,.25f,.9f),lower.Box.Position,"rotated Wide on the ground");
        Assert.AreEqual(new Vector3(1.2f,.5f,1.8f),HumanBuildRules.Footprint("Wide",true));Assert.IsTrue(m.Place(lower));
        var upper=m.Evaluate("Step",false,0,1.21f);Assert.IsTrue(upper.Ok,upper.Reason);Near(new Vector3(0,.75f,1.2f),upper.Box.Position,"Step dropped onto the Wide");
        Assert.IsTrue(m.Place(upper));Assert.AreEqual(2,m.Count);Assert.AreEqual(1f,m.TopHeight,1e-5f);
        // Pointing at the side of a box puts the new box next to it, on the ground.
        var ray=new Ray(new Vector3(3,.2f,.9f),Vector3.left);Assert.IsTrue(m.Target(ray,"Step",false,out var beside));
        Near(new Vector3(1.2f,.25f,.9f),beside.Box.Position,"next to the +x face");Assert.IsTrue(beside.Ok,beside.Reason);
        // Pointing down at the top face stacks on the highest surface.
        Assert.IsTrue(m.Target(new Ray(new Vector3(0,5,1.2f),Vector3.down),"Step",false,out var onTop));Near(new Vector3(0,1.25f,1.2f),onTop.Box.Position,"on top");
    }

    [Test] public void InvalidPlacementsAreRejectedWithAReason()
    {
        var m=new HumanBuildModel();
        var outside=m.Evaluate("Step",false,5.8f,3);Assert.IsFalse(outside.Ok);StringAssert.Contains("Outside the arena",outside.Reason);
        var start=m.Evaluate("Step",false,0,-.6f);Assert.IsFalse(start.Ok);StringAssert.Contains("start area",start.Reason);
        Assert.IsTrue(m.Place(m.Evaluate("Step",false,0,1.5f)));
        var overhang=m.Evaluate("Step",false,0,2.4f);Assert.AreEqual(.75f,overhang.Box.Position.y,1e-5f);Assert.IsFalse(overhang.Ok);StringAssert.Contains("Unsupported",overhang.Reason);
        var bridged=m.Evaluate("Step",false,0,2.0f);Assert.IsTrue(bridged.Ok,"centre over the box below: "+bridged.Reason);
        // Interpenetration: a box forced into another (the drop never produces one) is refused, by the model and by the shared rules.
        var into=m.Validate(new HumanBoxSpec("x","Step",new Vector3(.3f,.25f,1.5f),false));Assert.IsFalse(into.Ok);StringAssert.Contains("overlaps",into.Reason);Assert.IsFalse(m.Place(into));
        var problems=HumanBuildRules.Problems(new[] {m.Boxes[0],into.Box});
        Assert.IsTrue(problems.Any(p=>p.kind==HumanPlacementProblem.Interpenetration&&p.box==0&&p.other==1));
        var floating=m.Validate(new HumanBoxSpec("y","Step",new Vector3(3,1.25f,3),false));Assert.IsFalse(floating.Ok);StringAssert.Contains("Unsupported",floating.Reason);
        Assert.AreEqual(1,m.Count,"rejected boxes are not placed");
    }

    [Test] public void UndoRevertsPlaceDeleteAndClear()
    {
        var m=Build(SameStructures[1]);var original=m.Boxes.ToArray();
        Assert.AreEqual("Remove the box on top first",m.Delete(0),"a box carrying another cannot be deleted");
        Assert.IsNull(m.Delete(2));Assert.AreEqual(2,m.Count);
        m.Clear();Assert.AreEqual(0,m.Count);
        Assert.IsTrue(m.Undo());CollectionAssert.AreEqual(original.Take(2).ToArray(),m.Boxes.ToArray(),"undo clear");
        Assert.IsTrue(m.Undo());CollectionAssert.AreEqual(original,m.Boxes.ToArray(),"undo delete restores the box at its index");
        Assert.IsTrue(m.Undo());Assert.IsTrue(m.Undo());Assert.IsTrue(m.Undo());Assert.AreEqual(0,m.Count,"undo every place");
        Assert.IsFalse(m.Undo());
    }

    [Test] public void SaveRunsTheEditorChecksAndWritesTheJson()
    {
        Assert.IsTrue(HumanBuildServices.Available,"the editor registers the shared check and writer (HumanBuildPlayBridge)");
        string folder=Scratch("save");var m=Build(SameStructures[0]);
        var noAuthor=HumanBuildServices.Save(m.Boxes,"  ",folder,false,false);Assert.IsFalse(noAuthor.Saved);StringAssert.Contains("Author",noAuthor.Title);
        var o=HumanBuildServices.Save(m.Boxes,"Play Test",folder,false,false);
        Assert.IsTrue(o.Saved,o.Text);Assert.AreEqual("human-playtest-01",o.Id);Assert.AreEqual(folder+"/human-playtest-01.json",o.Path);
        var doc=StructureJson.Parse(File.ReadAllText(o.Path));
        Assert.AreEqual(2,doc.objects.Count(x=>x.settleAsDynamic));Assert.IsTrue(doc.validation.passed);Assert.AreEqual("Human",doc.generator.difficulty);
        StringAssert.Contains("Start position matches the training stairs",o.Text);StringAssert.Contains("Geometry passed",o.Text);
        Assert.AreEqual("human-playtest-02",HumanBuildServices.Save(m.Boxes,"Play Test",folder,false,false).Id,"next file is numbered -02");
        // A 2.0 m wall (Tall on Tall) fails the settlement's reachability check: not saved, with the reason.
        var wall=new HumanBuildModel();Assert.IsTrue(wall.Place(wall.Evaluate("Tall",false,0,.9f)));Assert.IsTrue(wall.Place(wall.Evaluate("Tall",false,0,.9f)));
        var failed=HumanBuildServices.Save(wall.Boxes,"Play Test",folder,false,false);
        Assert.IsFalse(failed.Saved);Assert.IsFalse(failed.CheckPassed);StringAssert.Contains("reach",failed.Text);
        Assert.AreEqual(2,Directory.GetFiles(folder,"*.json").Length);
    }

    // ---------------- free-size mode ----------------
    const string StandardFixtures="Assets/Tests/HumanBuildPlay/StandardJson";
    // Inputs of the committed fixtures StandardJson/human-refcheck-0{1,2,3}.json, written by the editor tool before the free-size mode existed.
    static readonly (string preset,bool rotated,float x,float z)[][] RefCheckStructures={SameStructures[0],SameStructures[2],SameStructures[1]};
    static Vector3 Free(string preset)=>HumanFreeSize.Of(preset).Size;
    static float[] A(Vector3 v)=>new[] {v.x,v.y,v.z};

    [Test] public void FreeSizeAdjustsInGridStepsAndStopsAtTheLimits()
    {
        foreach(var p in HumanBuildRules.Presets)
        {
            var preset=BoxPresets.Size(p);Assert.AreEqual(preset,Free(p),$"{p}: the free size starts at the preset size (same floats)");
            Assert.IsTrue(BoxPresets.Matches(p,A(Free(p))));
        }
        var s=HumanFreeSize.Of("Step");Assert.AreEqual(new Vector3Int(24,10,24),s.Steps);
        Assert.IsTrue(s.Adjust(0,1));Assert.IsTrue(s.Adjust(1,-1));Assert.IsTrue(s.Adjust(2,1));
        Near(new Vector3(1.25f,.45f,1.25f),s.Size,"one 0.05 m step per key press");
        int presses=0;while(s.Adjust(0,1))presses++;
        Assert.AreEqual(15,presses);Assert.AreEqual(HumanFreeSize.MaxSteps,s.Steps.x);Assert.AreEqual(2f,s.Size.x,1e-5f,"upper limit 2.00 m");
        Assert.IsFalse(s.Adjust(0,5),"no change past the upper limit");Assert.AreEqual(40,s.Steps.x);
        while(s.Adjust(1,-1)){}Assert.AreEqual(HumanFreeSize.MinSteps,s.Steps.y);Assert.AreEqual(.1f,s.Size.y,1e-5f,"lower limit 0.10 m");
        Assert.IsFalse(s.Adjust(1,-1));
        // The document check accepts exactly the sizes the builder can make.
        for(int k=HumanFreeSize.MinSteps;k<=HumanFreeSize.MaxSteps;k++)
        {
            var e=new HumanFreeSize {Steps=new Vector3Int(k,k,k)};Assert.AreEqual(float.Parse((k*5/100m).ToString(System.Globalization.CultureInfo.InvariantCulture),System.Globalization.CultureInfo.InvariantCulture),e.Size.x,$"{k} steps is the nearest float to {k*5/100m}");
            Assert.IsTrue(BoxPresets.FreeformSize(new[] {e.Size.x,e.Size.y,e.Size.z}),$"{k} steps");
        }
        Assert.IsFalse(BoxPresets.FreeformSize(new[] {.05f,.5f,1.2f}),"below 0.10 m");
        Assert.IsFalse(BoxPresets.FreeformSize(new[] {2.05f,.5f,1.2f}),"above 2.00 m");
        Assert.IsFalse(BoxPresets.FreeformSize(new[] {1.22f,.5f,1.2f}),"off the 0.05 m grid");
        // Controller: choosing a box resets the size to that preset; the reset button does the same.
        var go=new GameObject("free-size controller");
        try
        {
            var play=go.AddComponent<HumanBuildPlayMode>();play.SetFreeform(true);
            play.Select(1);Assert.AreEqual("Tall",play.Preset);Assert.AreEqual(HumanFreeSize.Of("Tall").Steps,play.FreeSize.Steps);
            Assert.IsTrue(play.AdjustSize(0,1));Assert.IsTrue(play.AdjustSize(2,-2));Assert.AreNotEqual(HumanFreeSize.Of("Tall").Steps,play.FreeSize.Steps);
            play.ResetSize();Assert.AreEqual(HumanFreeSize.Of("Tall").Steps,play.FreeSize.Steps);
            play.AdjustSize(1,3);play.Select(0);Assert.AreEqual(HumanFreeSize.Of("Step").Steps,play.FreeSize.Steps);
        }
        finally{UnityEngine.Object.DestroyImmediate(go);}
    }

    [Test] public void FreeSizeMassKeepsTheDensityOfItsPreset()
    {
        foreach(var p in HumanBuildRules.Presets)Assert.AreEqual(BoxPresets.Mass(p),BoxPresets.FreeformMass(p,A(BoxPresets.Size(p))),$"{p}: unchanged size keeps the preset mass");
        Assert.AreEqual(7.5f,BoxPresets.FreeformMass("Step",new[] {.6f,.5f,1.2f}),1e-4f,"half the Step volume, half the mass");
        Assert.AreEqual(12.5f,BoxPresets.FreeformMass("Tall",new[] {1.2f,.5f,1.2f}),1e-4f,"Tall density: 25 kg / 1.44 m^3");
        Assert.AreEqual(12.5f,BoxPresets.FreeformMass("Wide",new[] {1.8f,.5f,.6f}),1e-4f,"Wide density: 25 kg / 1.08 m^3");
        Assert.AreEqual(15.625f,BoxPresets.FreeformMass("Step",new[] {1.25f,.5f,1.2f}),1e-4f);
        Assert.AreEqual(.021f,BoxPresets.FreeformMass("Step",new[] {.1f,.1f,.1f}),1e-6f,"rounded to 1 g");
        // Same size, different starting preset: different density, different mass.
        Assert.AreNotEqual(BoxPresets.FreeformMass("Tall",A(BoxPresets.Size("Step"))),BoxPresets.FreeformMass("Step",A(BoxPresets.Size("Step"))));
        var free=new HumanBoxSpec("a","Step",new Vector3(0,.25f,1),false,new Vector3(1.5f,.5f,1.2f));
        var turned=new HumanBoxSpec("b","Step",new Vector3(0,.25f,1),true,new Vector3(1.5f,.5f,1.2f));
        Assert.AreEqual(18.75f,HumanBuildRules.MassOf(free),1e-4f);Assert.AreEqual(HumanBuildRules.MassOf(free),HumanBuildRules.MassOf(turned),1e-4f,"rotation keeps the mass");
        Assert.AreEqual(new Vector3(1.2f,.5f,1.5f),HumanBuildRules.FootprintOf(turned));
        Assert.AreEqual(15f,HumanBuildRules.MassOf(new HumanBoxSpec("c","Step",Vector3.zero,false)),"standard boxes keep the preset mass");
    }

    [Test] public void FreeformSaveGoesToItsOwnFolderWithTheMarkerSizesAndMasses()
    {
        string folder=Scratch("freeform");
        var go=new GameObject("free-size controller");
        try
        {
            var play=go.AddComponent<HumanBuildPlayMode>();
            Assert.AreEqual(HumanBuildServices.DefaultFolder,play.CurrentFolder);Assert.AreEqual("structures/human-v1",play.CurrentFolder);Assert.IsFalse(play.Freeform);
            play.Model.Place(play.Model.Evaluate("Step",false,0,1.5f));Assert.AreEqual(1,play.Model.Count);
            play.SetFreeform(true);Assert.IsTrue(play.Freeform);Assert.AreEqual("structures/human-v1-freeform",play.CurrentFolder);
            Assert.AreEqual(0,play.Model.Count,"switching mode starts a new empty structure");
            // Every box at a preset size: still a freeform structure, saved to the freeform folder.
            play.FreeformFolder=folder;play.Author="Free Test";
            Assert.IsTrue(play.Model.Place(play.Model.Evaluate("Wide",true,.01f,.92f,Free("Wide"))));
            Assert.IsTrue(play.Model.Place(play.Model.Evaluate("Step",false,0,1.21f,Free("Step"))));
            Near(new Vector3(0,.75f,1.2f),play.Model.Boxes[1].Position,"edge-aligned drop of a preset-size box matches the standard drop");
            var o=play.Save();Assert.IsNotNull(o);Assert.IsTrue(o.Saved,o.Text);Assert.AreEqual(folder+"/human-freetest-01.json",o.Path);
            string text=File.ReadAllText(o.Path);StringAssert.Contains("\"freeform\": true",text);
            var doc=StructureJson.Parse(text);Assert.IsTrue(doc.freeform);
            var settle=doc.objects.Where(x=>x.settleAsDynamic).ToArray();Assert.AreEqual(2,settle.Length);
            CollectionAssert.AreEqual(new[] {"Wide","Step"},settle.Select(x=>x.presetId).ToArray(),"base preset kept");
            CollectionAssert.AreEqual(new float?[] {25f,15f},settle.Select(x=>x.massKg).ToArray(),"preset sizes keep the preset masses");
            play.SetFreeform(false);Assert.AreEqual(HumanBuildServices.DefaultFolder,play.CurrentFolder);Assert.AreEqual(0,play.Model.Count);
        }
        finally{UnityEngine.Object.DestroyImmediate(go);}
        // A real free size: the JSON records the actual size and mass, and the document check holds the builder to its rules.
        var m=Build(SameStructures[0]);var free=new HumanBuildModel();
        foreach(var b in m.Boxes)Assert.IsTrue(free.Place(free.Evaluate(b.Preset,b.Rotated,b.Position.x,b.Position.z,Free(b.Preset))));
        var wide=free.Evaluate("Step",false,2.5f,3,new Vector3(1.5f,.5f,1.2f));Assert.IsTrue(wide.Ok,wide.Reason);Assert.IsTrue(free.Place(wide));
        Near(new Vector3(2.5f,.25f,3),wide.Box.Position,"edges on the 0.05 m grid");
        var saved=HumanBuildServices.Save(free.Boxes,"Free Test",folder,true,true);Assert.IsTrue(saved.Saved,saved.Text);Assert.AreEqual("human-freetest-02",saved.Id);
        var d=StructureJson.Parse(File.ReadAllText(saved.Path));var box=d.objects.Single(x=>x.settleAsDynamic&&Mathf.Abs(x.pose.position[0]-2.5f)<.05f);
        CollectionAssert.AreEqual(new[] {1.5f,.5f,1.2f},box.size,"actual size recorded");StringAssert.Contains("1.5,",File.ReadAllText(saved.Path));
        Assert.AreEqual(18.75f,box.massKg.Value,1e-4f);Assert.AreEqual("Step",box.presetId);
        StructureJson.Validate(d);
        float good=box.massKg.Value;box.massKg=good+1;Assert.Throws<InvalidDataException>(()=>StructureJson.Validate(d),"wrong mass");box.massKg=good;
        box.size[0]=1.52f;Assert.Throws<InvalidDataException>(()=>StructureJson.Validate(d),"off the grid");box.size[0]=2.1f;Assert.Throws<InvalidDataException>(()=>StructureJson.Validate(d),"above 2.00 m");box.size[0]=1.5f;
        d.freeform=false;Assert.Throws<InvalidDataException>(()=>StructureJson.Validate(d),"a standard document still allows only preset boxes");
        Assert.AreEqual(2,Directory.GetFiles(folder,"*.json").Length);
    }

    [Test] public void StandardModeJsonIsUnchanged()
    {
        string folder=Scratch("standard");
        for(int i=0;i<RefCheckStructures.Length;i++)
        {
            var o=HumanBuildServices.Save(Build(RefCheckStructures[i]).Boxes,"RefCheck",folder,true,false);Assert.IsTrue(o.Saved,o.Text);
            string fixture=Path.Combine(StandardFixtures,Path.GetFileName(o.Path));Assert.IsTrue(File.Exists(fixture),fixture);
            string text=File.ReadAllText(o.Path);
            Assert.AreEqual(File.ReadAllText(fixture),text,$"structure {i}: standard JSON differs from the pre-free-size fixture");
            StringAssert.DoesNotContain("freeform",text);Assert.IsFalse(StructureJson.Parse(text).freeform);
        }
        // Standard documents reject free boxes; the builder never mixes them.
        var mixed=new[] {new HumanBoxSpec("a","Step",new Vector3(0,.25f,1.2f),false,new Vector3(1.5f,.5f,1.2f))};
        Assert.Throws<ArgumentException>(()=>HumanBuildRules.BuildDocument(mixed,"human-mixed-01"));
    }

#if UNITY_EDITOR
    // The editor tool saves the same raw inputs in edit mode before the play-mode tests start (EditorToolReference below).
    [Test,PrebuildSetup(typeof(EditorToolReference))] public void SameBoxesGiveTheSameJsonAsTheEditorTool()
    {
        Assert.IsTrue(Directory.Exists(EditorReference),"editor-tool reference files were not written in edit mode");
        string folder=Scratch("same");
        for(int i=0;i<SameStructures.Length;i++)
        {
            var o=HumanBuildServices.Save(Build(SameStructures[i]).Boxes,Author,folder,true,false);Assert.IsTrue(o.Saved,o.Text);
            string reference=Path.Combine(EditorReference,Path.GetFileName(o.Path));Assert.IsTrue(File.Exists(reference),reference);
            Assert.AreEqual(File.ReadAllText(reference),File.ReadAllText(o.Path),$"structure {i}: in-game builder JSON differs from the editor tool's");
        }
    }

    // Edit mode, before Play: build each structure with the editor tool itself (HumanStructureTool.AddBox, auto drop) and save it with
    // HumanStructureTool.Save. The tool lives in the editor's predefined assembly, which test assemblies cannot reference, so it is called
    // by reflection.
    public sealed class EditorToolReference:IPrebuildSetup
    {
        public void Setup()
        {
            if(Directory.Exists(EditorReference))Directory.Delete(EditorReference,true);
            Type Find(string name)=>AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(name)).First(t=>t!=null);
            var tool=Find("HumanStructureTool");var structure=Find("PhysicalAI.HumanBuild.HumanStructure");var preset=Find("PhysicalAI.HumanBuild.HumanBoxPreset");
            var previous=SceneManager.GetActiveScene();var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);SceneManager.SetActiveScene(scene);
            try
            {
                foreach(var boxes in SameStructures)
                {
                    var root=new GameObject("Structure").AddComponent(structure);structure.GetField("Author").SetValue(root,Author);
                    foreach(var b in boxes)tool.GetMethod("AddBox").Invoke(null,new object[] {root,Enum.Parse(preset,b.preset),new Vector3(b.x,3,b.z),b.rotated});
                    var path=(string)tool.GetMethod("Save").Invoke(null,new object[] {root,EditorReference,false,true});
                    if(path==null)throw new InvalidOperationException("editor tool did not save the reference structure");
                    UnityEngine.Object.DestroyImmediate(root.gameObject);
                }
            }
            finally{if(previous.IsValid())SceneManager.SetActiveScene(previous);EditorSceneManager.CloseScene(scene,true);}
        }
    }

    [UnityTest] public IEnumerator SceneTryOutClimbsTheTwoStepAndReturnsToBuilding()
    {
        const string path="Assets/Scenes/HumanBuildPlay.unity";
        float oldScale=Time.timeScale;var oldSimulation=Physics.simulationMode;Physics.simulationMode=SimulationMode.FixedUpdate;
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path,new LoadSceneParameters(LoadSceneMode.Additive));
        var scene=SceneManager.GetSceneByPath(path);
        try
        {
            var play=scene.GetRootGameObjects().Select(r=>r.GetComponent<HumanBuildPlayMode>()).First(p=>p!=null);
            Assert.AreEqual(HumanBuildPlayMode.Mode.Build,play.Current);Assert.IsFalse(play.Agent.gameObject.activeSelf,"AI arena waits inactive");
            var behavior=play.Agent.GetComponent<BehaviorParameters>();
            Assert.AreEqual(BehaviorType.InferenceOnly,behavior.BehaviorType);Assert.IsNotNull(behavior.Model);Assert.IsTrue(behavior.DeterministicInference);
            foreach(var b in SameStructures[0])Assert.IsTrue(play.Model.Place(play.Model.Evaluate(b.preset,b.rotated,b.x,b.z)));
            yield return null;
            Assert.AreEqual(2,GameObject.Find("Boxes (built in Play mode)").transform.childCount,"box visuals follow the model");
            Time.timeScale=20;
            Assert.IsTrue(play.StartTrial());Assert.AreEqual(HumanBuildPlayMode.Mode.Trial,play.Current);
            float deadline=Time.realtimeSinceStartup+180;
            while(play.Result==HumanBuildPlayMode.TrialResult.Running&&Time.realtimeSinceStartup<deadline)yield return new WaitForFixedUpdate();
            Debug.Log($"HUMAN_BUILD_PLAY_TRYOUT result={play.Result} seconds={play.TrialSeconds:F2} structure={play.Agent.StructureId}");
            Assert.AreEqual(HumanBuildPlayMode.TryOutId,play.Agent.StructureId,"the agent climbed the built structure");
            Assert.AreEqual(HumanBuildPlayMode.TrialResult.Success,play.Result,"C2 s2026 climbs the training two-step");
            play.ReturnToBuild();Assert.AreEqual(HumanBuildPlayMode.Mode.Build,play.Current);Assert.AreEqual(2,play.Model.Count,"structure kept");
            // A second try-out reuses the paused arena (EndEpisode path).
            Assert.IsTrue(play.StartTrial());deadline=Time.realtimeSinceStartup+180;
            while(play.Result==HumanBuildPlayMode.TrialResult.Running&&Time.realtimeSinceStartup<deadline)yield return new WaitForFixedUpdate();
            Assert.AreEqual(HumanBuildPlayMode.TrialResult.Success,play.Result,"second try-out");
            play.ReturnToBuild();
            // Free-size mode: the same two-step built from preset-size free boxes (a freeform document) is tried the same way.
            play.SetFreeform(true);Assert.AreEqual(0,play.Model.Count);
            foreach(var b in SameStructures[0])Assert.IsTrue(play.Model.Place(play.Model.Evaluate(b.preset,b.rotated,b.x,b.z,Free(b.preset))));
            Assert.IsTrue(play.StartTrial(),"try-out accepts a freeform structure");deadline=Time.realtimeSinceStartup+180;
            while(play.Result==HumanBuildPlayMode.TrialResult.Running&&Time.realtimeSinceStartup<deadline)yield return new WaitForFixedUpdate();
            Debug.Log($"HUMAN_BUILD_PLAY_TRYOUT freeform result={play.Result} seconds={play.TrialSeconds:F2}");
            Assert.AreEqual(HumanBuildPlayMode.TrialResult.Success,play.Result,"freeform try-out");
            play.ReturnToBuild();Assert.IsTrue(play.Freeform);Assert.AreEqual(2,play.Model.Count);
        }
        finally
        {
            Time.timeScale=oldScale;Physics.simulationMode=oldSimulation;
            foreach(var root in scene.GetRootGameObjects())root.SetActive(false);
            SceneManager.UnloadSceneAsync(scene);
        }
    }
#endif
}
