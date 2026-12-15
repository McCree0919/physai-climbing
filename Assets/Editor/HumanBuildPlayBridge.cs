using System.Collections.Generic;
using PhysicalAI.HumanBuildPlay;
using UnityEditor;

// Registers the editor tool's check and JSON writer (HumanStructureTool.CheckSpecs / SaveChecked) for the in-game builder
// (Assets/Scenes/HumanBuildPlay.unity), so both tools run exactly the same code. Editor only: a player build has no saver.
// freeform = the in-game builder's free-size mode: same checks, document marked freeform (the caller picks its folder).
[InitializeOnLoad]
static class HumanBuildPlayBridge
{
    static HumanBuildPlayBridge(){HumanBuildServices.Check=Check;HumanBuildServices.Save=Save;}

    static HumanSaveOutcome Check(IReadOnlyList<HumanBoxSpec> boxes,string id,bool freeform)
    {
        var r=HumanStructureTool.CheckSpecs(boxes,id,freeform);
        return new HumanSaveOutcome {CheckPassed=r.ok,Feasible=r.ok&&r.feasibility.passed,Id=id,Settled=r.settled,Title=r.ok?"Checks passed":"Checks failed",Text=r.text};
    }

    static HumanSaveOutcome Save(IReadOnlyList<HumanBoxSpec> boxes,string author,string folder,bool allowInfeasible,bool freeform)
    {
        string name=HumanBuildRules.Sanitize(author);
        if(name.Length==0)return new HumanSaveOutcome {Title="Author ID required",Text="Enter an author ID using lowercase letters or digits, for example demo. Files are named human-demo-NN.json."};
        string id=HumanBuildRules.NextId(folder,name);
        string path=HumanStructureTool.SaveChecked(boxes,folder,id,_=>allowInfeasible,out var r,freeform);
        var o=new HumanSaveOutcome {CheckPassed=r.ok,Feasible=r.ok&&r.feasibility.passed,Saved=path!=null,Id=id,Path=path,Settled=r.settled};
        o.NeedsInfeasibleConfirm=r.ok&&path==null&&!r.feasibility.passed;
        o.Title=o.Saved?"Saved "+id:o.NeedsInfeasibleConfirm?"No route found":"Not saved. Checks failed.";
        o.Text=o.Saved?path+"\n\n"+r.text:o.NeedsInfeasibleConfirm?r.text+"\n\nSave anyway? This layout will be marked infeasible and excluded from scoring.":r.text;
        return o;
    }
}
