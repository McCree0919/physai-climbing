using System.Collections.Generic;
using System.Linq;
using PhysicalAI.Climber;
using PhysicalAI.Learning;
using PhysicalAI.Structures;
using PhysicalAI.WarehouseKit;
using UnityEngine;

namespace PhysicalAI.HumanBuildPlay
{
    // In-game structure builder (Assets/Scenes/HumanBuildPlay.unity, docs/HUMAN_BUILD_PLAY_GUIDE.md), an alternative to the editor tool
    // Tools/Human Structures for people who do not know Unity. Press Play and build with the mouse: cards Step / Tall / Wide (keys 1/2/3), a
    // ghost that snaps to the 0.05 m grid and rests on the highest surface under it (green = can place, red = cannot, with the reason),
    // left click place, R rotate 90 degrees, right click delete, Ctrl+Z undo, C clear. "Save" runs the editor tool's own check and JSON writer
    // (HumanBuildServices, registered by the editor). "Try AI Climb" lets the C2 seed-2026 final policy (deterministic inference) climb the
    // structure from the ground start, as a demonstration only: nothing is recorded; the evaluation is scripts/run_human_eval.py.
    // The AI arena is the DemoPolicy arena (built by Assets/Editor/HumanBuildPlayBuilder.cs); its agent, body and physics are unchanged:
    // this component only assigns a one-structure curriculum, pauses the Academy clock between try-outs and recolours the swapped boxes.
    public sealed class HumanBuildPlayMode : MonoBehaviour
    {
        public enum Mode {Build,Trial}
        public enum TrialResult {None,Running,Success,Timeout,Fall}
        enum Dialog {None,Message,ConfirmClear,ConfirmInfeasible,ConfirmMode}
        public const string TryOutId="human-tryout";

        [SerializeField] HumanBuildCamera view;
        [SerializeField] Transform boxRoot,goalPreview;
        [SerializeField] GameObject ghost,startPose;
        [SerializeField] Material[] presetMaterials=new Material[3]; // Step, Tall, Wide
        [SerializeField] Material ghostOk,ghostBad;
        [SerializeField] ClimberAgent agent;
        [SerializeField] ClimbAcademyClock clock;
        // Warehouse look (docs/FINAL_LOOK.md, visual only): crate / pallet box visuals, a charging station on the top box instead of the goal
        // preview, and the try-out arena dressed by WarehouseArenaDresser (box visuals, charger at the goal, robot visual). Null = old look.
        [SerializeField] WarehouseLook look;
        [SerializeField] WarehouseArenaDresser dresser;
        [SerializeField] WarehouseCharger buildCharger;
        public string SaveFolder=HumanBuildServices.DefaultFolder;
        public string FreeformFolder=HumanBuildServices.FreeformFolder; // free-size structures, kept apart from the constrained set
        public string Author="";

        public HumanBuildModel Model {get;private set;}=new HumanBuildModel();
        // Free-size mode (top-bar switch "Presets / Free size", default off): the ghost's width / height / depth are adjustable (Q/A, W/S, E/D,
        // 0.05 m, 0.10..2.00 m), starting from the selected preset; saved as a freeform document to FreeformFolder.
        public bool Freeform {get;private set;}
        public HumanFreeSize FreeSize {get;set;}=HumanFreeSize.Of("Step");
        public string CurrentFolder=>Freeform?FreeformFolder:SaveFolder;
        public Mode Current {get;private set;}=Mode.Build;
        public TrialResult Result {get;private set;}=TrialResult.None;
        public float TrialSeconds {get;private set;}
        public int Selected {get;set;}
        public bool Rotated {get;set;}
        public string Preset=>HumanBuildRules.Presets[Selected];
        public HumanSaveOutcome LastSave {get;private set;}
        public ClimberAgent Agent=>agent;

        readonly List<GameObject> visuals=new List<GameObject>();int shownVersion=-1;
        HumanBuildModel.Candidate candidate;bool hasCandidate;
        Dialog dialog;string dialogTitle,dialogText;Vector2 dialogScroll;
        string flash;float flashUntil;
        Vector3 rightDown;bool rightPressed;
        int savedVersion=-1;string savedId;
        StructureDocument trialDoc;int trialVersion=-1,trialBaseline;float goalTime,lastElapsed;bool trialFeasible,fast;
        ClimberGoal goal;ClimberBody body;
        Font font;GUIStyle label,big,small,button,card,cardOn,field,box,warn;float scale=1;

        public void Configure(HumanBuildCamera camera,Transform boxes,Transform goalVisual,GameObject ghostVisual,GameObject startVisual,Material[] presets,Material ok,Material bad,ClimberAgent climber,ClimbAcademyClock academyClock)
        {view=camera;boxRoot=boxes;goalPreview=goalVisual;ghost=ghostVisual;startPose=startVisual;presetMaterials=presets;ghostOk=ok;ghostBad=bad;agent=climber;clock=academyClock;}
        public void ConfigureLook(WarehouseLook warehouseLook,WarehouseArenaDresser arenaDresser,WarehouseCharger charger){look=warehouseLook;dresser=arenaDresser;buildCharger=charger;}
        public WarehouseArenaDresser Dresser=>dresser;
        public WarehouseCharger BuildCharger=>buildCharger;
        public HumanBuildCamera View=>view;

        // false: the mouse pointer neither shows the placement ghost nor places (scripted screenshots; FinalLookScreenshots)
        public bool PointerEnabled {get;set;}=true;
        void Awake()
        {
            if(agent!=null){body=agent.GetComponent<ClimberBody>();goal=agent.GetComponent<ClimberGoal>();}
            if(clock!=null)clock.enabled=false; // Academy paused until the first try-out
            if(dresser!=null)dresser.PresetOf=id=>trialDoc?.objects.FirstOrDefault(o=>o.id==id)?.presetId; // swapped boxes keep their preset look
            if(ghost!=null)ghost.SetActive(false);
        }
        void OnDisable(){if(fast){Time.timeScale=1;fast=false;}}

        // ---------------- build mode ----------------
        void Update()
        {
            bool modal=dialog!=Dialog.None,typing=GUIUtility.keyboardControl!=0;
            if(view!=null){view.InputEnabled=!modal;view.KeysEnabled=!modal&&!typing;} // typing the author name blocks keys, not the mouse
            if(Current==Mode.Trial)
            {
                if(!modal&&!typing&&(Input.GetKeyDown(KeyCode.Escape)||Input.GetKeyDown(KeyCode.B)))ReturnToBuild();
                return;
            }
            if(!modal&&!typing)Keys();
            var mouse=Input.mousePosition;bool overUi=modal||OverUi(mouse);
            hasCandidate=false;
            if(!overUi&&PointerEnabled&&view!=null)hasCandidate=Model.Target(view.GetComponent<Camera>().ScreenPointToRay(mouse),Preset,Rotated,out candidate,Freeform?FreeSize.Size:(Vector3?)null);
            if(!overUi&&Input.GetMouseButtonDown(0))
            {
                GUIUtility.keyboardControl=0;
                if(hasCandidate){if(!Model.Place(candidate))Flash("Cannot place box: "+candidate.Reason);}
            }
            if(Input.GetMouseButtonDown(1)){rightDown=mouse;rightPressed=!overUi;}
            if(Input.GetMouseButtonUp(1)&&rightPressed)
            {
                rightPressed=false;
                if((mouse-rightDown).magnitude<6&&!overUi&&view!=null)
                {
                    int index=Model.Raycast(view.GetComponent<Camera>().ScreenPointToRay(mouse),out _,out _,out _);
                    if(index>=0){string why=Model.Delete(index);if(why!=null)Flash(why);}
                }
            }
            RefreshVisuals();
        }
        void Keys()
        {
            if(Input.GetKeyDown(KeyCode.Alpha1)||Input.GetKeyDown(KeyCode.Keypad1))Select(0);
            if(Input.GetKeyDown(KeyCode.Alpha2)||Input.GetKeyDown(KeyCode.Keypad2))Select(1);
            if(Input.GetKeyDown(KeyCode.Alpha3)||Input.GetKeyDown(KeyCode.Keypad3))Select(2);
            if(Input.GetKeyDown(KeyCode.R))Rotated=!Rotated;
            if(Freeform)
            {
                (KeyCode up,KeyCode down,int axis)[] keys={(KeyCode.Q,KeyCode.A,0),(KeyCode.W,KeyCode.S,1),(KeyCode.E,KeyCode.D,2)};
                foreach(var (up,down,axis) in keys)
                {
                    if(Input.GetKeyDown(up)&&!AdjustSize(axis,1))Flash("Maximum size reached (2.00 m)");
                    if(Input.GetKeyDown(down)&&!AdjustSize(axis,-1))Flash("Minimum size reached (0.10 m)");
                }
            }
            bool ctrl=Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl)||Input.GetKey(KeyCode.LeftCommand)||Input.GetKey(KeyCode.RightCommand);
            if(ctrl&&Input.GetKeyDown(KeyCode.Z))UndoOnce();
            else if(Input.GetKeyDown(KeyCode.C))AskClear();
        }
        public void UndoOnce(){if(!Model.Undo())Flash("Nothing to undo");}
        // Card 1/2/3: the preset to place, or in free-size mode the starting point (size reset to the preset, its density for the mass).
        public void Select(int index){Selected=index;if(Freeform)FreeSize=HumanFreeSize.Of(Preset);}
        public bool AdjustSize(int axis,int delta){var s=FreeSize;bool changed=s.Adjust(axis,delta);FreeSize=s;return changed;}
        public void ResetSize(){FreeSize=HumanFreeSize.Of(Preset);}
        // Switching mode starts a new, empty structure (a structure is either all preset boxes or a freeform document).
        public void SetFreeform(bool on)
        {
            if(on==Freeform)return;
            Freeform=on;Model=new HumanBuildModel();shownVersion=-1;savedVersion=-1;savedId=null;trialDoc=null;trialVersion=-1;
            if(on)FreeSize=HumanFreeSize.Of(Preset);
        }
        void AskMode(bool on){if(on==Freeform)return;if(Model.Count==0)SetFreeform(on);else {pendingFreeform=on;dialog=Dialog.ConfirmMode;}}
        bool pendingFreeform;
        void AskClear(){if(Model.Count==0){Flash("The layout is already empty");return;}dialog=Dialog.ConfirmClear;}
        void Flash(string text){flash=text;flashUntil=Time.unscaledTime+2.5f;}

        void RefreshVisuals()
        {
            if(shownVersion!=Model.Version)
            {
                shownVersion=Model.Version;
                foreach(var v in visuals)Destroy(v);visuals.Clear();
                foreach(var b in Model.Boxes)visuals.Add(Cube(b.Name,b,presetMaterials[System.Array.IndexOf(HumanBuildRules.Presets,b.Preset)]));
                var tape=EdgeTape();if(tape!=null)visuals.Add(tape);
                UpdateGoalPreview();
            }
            if(ghost!=null)
            {
                ghost.SetActive(hasCandidate&&Current==Mode.Build);
                if(hasCandidate)
                {
                    var f=HumanBuildRules.FootprintOf(candidate.Box);
                    ghost.transform.position=candidate.Box.Position;ghost.transform.localScale=f+Vector3.one*.004f;
                    var r=ghost.GetComponent<Renderer>();var m=candidate.Ok?ghostOk:ghostBad;if(r.sharedMaterial!=m)r.sharedMaterial=m;
                }
            }
        }
        GameObject Cube(string name,HumanBoxSpec b,Material material)
        {
            if(look!=null)
            {
                // size before rotation; a rotated box turns 90 degrees about y, which gives FootprintOf (width and depth swapped)
                var t=WarehouseBoxLook.Build(boxRoot,name,b.Preset,b.Free?b.Size:HumanBuildRules.PresetSize(b.Preset),look);
                t.SetPositionAndRotation(b.Position,b.Rotated?Quaternion.Euler(0,90,0):Quaternion.identity);return t.gameObject;
            }
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);Destroy(go.GetComponent<Collider>());go.name=name;go.transform.SetParent(boxRoot,false);
            go.transform.position=b.Position;go.transform.localScale=HumanBuildRules.FootprintOf(b);go.GetComponent<Renderer>().sharedMaterial=material;return go;
        }
        // Safety tape on the top edges the AI could grip (every built box is graspable): the grip rule's clearance capsule by geometry,
        // since the build-view boxes have no colliders (WarehouseEdgeTape; the FinalLook tests compare it with the rule in an arena).
        public const string TapeRootName="Edge tape (built in Play mode)";
        GameObject tapeRoot;
        GameObject EdgeTape()
        {
            if(look==null||look.Tape==null||Model.Count==0)return null;
            var boxes=Model.Boxes.Select(b=>new WarehouseEdgeTape.Box {Center=b.Position,Rotation=b.Rotated?Quaternion.Euler(0,90,0):Quaternion.identity,
                Size=b.Free?b.Size:HumanBuildRules.PresetSize(b.Preset)}).ToList();
            // beside the box root (which holds one visual per box), shown and hidden with it
            var root=new GameObject(TapeRootName).transform;root.SetParent(boxRoot.parent,false);root.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            root.gameObject.SetActive(boxRoot.gameObject.activeSelf);tapeRoot=root.gameObject;
            int i=0;
            foreach(var b in Model.Boxes)
            {
                int support=i++;
                var runs=WarehouseEdgeTape.ClearRuns(boxes[support],p=>WarehouseEdgeTape.GeometricClear(p,support,boxes));
                WarehouseEdgeTape.Build(root,b.Name,boxes[support],runs,WarehouseEdgeTape.Offset(b.Preset),look.Tape);
            }
            return root.gameObject;
        }
        // Same preview as the editor tool: above the highest box top, where the goal rule puts the goal.
        void UpdateGoalPreview()
        {
            if(buildCharger!=null)
            {
                if(goalPreview!=null)goalPreview.gameObject.SetActive(false);
                bool show=Model.Count>0&&Current==Mode.Build;buildCharger.gameObject.SetActive(show);if(!show)return;
                var t=Model.Boxes.Select(HumanBuildRules.BoundsOf).OrderByDescending(b=>b.max.y).First();
                buildCharger.transform.SetPositionAndRotation(new Vector3(t.center.x,t.max.y,t.center.z),Quaternion.identity);
                buildCharger.Fit(t.extents.z,Mathf.Min(t.size.x,t.size.z));return;
            }
            if(goalPreview==null)return;bool any=Model.Count>0;goalPreview.gameObject.SetActive(any&&Current==Mode.Build);if(!any)return;
            var top=Model.Boxes.Select(HumanBuildRules.BoundsOf).OrderByDescending(b=>b.max.y).First();
            goalPreview.position=new Vector3(top.center.x,top.max.y+.6f,top.center.z);goalPreview.localScale=new Vector3(.6f,.4f,.6f);
        }

        // ---------------- save ----------------
        public HumanSaveOutcome Save(bool allowInfeasible=false)
        {
            if(!HumanBuildServices.Available){Show("Cannot save","Saving requires Play mode in the Unity Editor.");return null;}
            if(Model.Count==0){Show("Empty layout","Place a box before saving.");return null;}
            if(savedVersion==Model.Version&&savedId!=null){Show("Already saved","This layout was saved as "+savedId+". Saving after an edit creates a new file.");return null;}
            var o=HumanBuildServices.Save(Model.Boxes,Author,CurrentFolder,allowInfeasible,Freeform);LastSave=o;
            if(o.Saved){savedVersion=Model.Version;savedId=o.Id;}
            dialog=o.NeedsInfeasibleConfirm?Dialog.ConfirmInfeasible:Dialog.Message;dialogTitle=o.Title;dialogText=o.Text;dialogScroll=Vector2.zero;
            return o;
        }
        void Show(string title,string text){dialog=Dialog.Message;dialogTitle=title;dialogText=text;dialogScroll=Vector2.zero;}

        // ---------------- AI try-out (demonstration only) ----------------
        public bool StartTrial()
        {
            if(agent==null||clock==null){Show("Cannot start climb","This scene has no AI arena.");return false;}
            if(Model.Count==0){Show("Empty layout","Place a box before starting the AI climb.");return false;}
            if(trialVersion!=Model.Version||trialDoc==null)
            {
                if(!HumanBuildServices.Available){Show("Cannot start climb","The stability check requires Play mode in the Unity Editor.");return false;}
                var o=HumanBuildServices.Check(Model.Boxes,TryOutId,Freeform);
                if(!o.CheckPassed){Show("Layout check failed",o.Text);return false;}
                trialDoc=o.Settled;trialFeasible=o.Feasible;trialVersion=Model.Version;
            }
            agent.Curriculum=new ClimbCurriculum(BoxStackGenerator.Smoke(true),0,new[] {(TryOutId,new[] {trialDoc})});agent.CurriculumStage=0;
            Current=Mode.Trial;SetBuildVisible(false);SetArenaVisible(true);
            if(!agent.gameObject.activeSelf){agent.gameObject.SetActive(true);clock.enabled=true;} // the episode starts at the next Academy step
            else {clock.enabled=true;agent.EndEpisode();} // ends the paused episode; the new one swaps in this structure
            TrainingSolver.Apply(body); // solver iterations as in training (6 / 1), set explicitly now that the arena is active
            trialBaseline=agent.CompletedEpisodes;goalTime=lastElapsed=0;TrialSeconds=0;Result=TrialResult.Running;
            if(view!=null)view.Follow(body);
            return true;
        }
        void FixedUpdate()
        {
            // Runs after ClimbAcademyClock (order -200), so an episode that ended in this step is already counted.
            if(Current!=Mode.Trial||Result!=TrialResult.Running)return;
            if(agent.CompletedEpisodes!=trialBaseline)
            {
                // Same display rule as DemoPolicyArena: success needs 0.3 s in the goal, so >= 0.2 s seen just before the end is a success.
                Result=goalTime>=.2f?TrialResult.Success:lastElapsed>=59.5f?TrialResult.Timeout:TrialResult.Fall;
                TrialSeconds=lastElapsed;clock.enabled=false;return; // paused; the agent already reset itself for the next episode
            }
            lastElapsed=TrialSeconds=agent.Elapsed;
            goalTime=goal.Contains(body.GetBodyState())?goalTime+Time.fixedDeltaTime:0;
        }
        public void ReturnToBuild()
        {
            if(Current!=Mode.Trial)return;
            if(Result==TrialResult.Running){clock.enabled=false;agent.EndEpisode();Result=TrialResult.None;}
            if(fast){Time.timeScale=1;fast=false;}
            Current=Mode.Build;SetArenaVisible(false);SetBuildVisible(true);if(view!=null)view.StopFollowing();UpdateGoalPreview();
        }
        void LateUpdate()
        {
            if(Current!=Mode.Trial||agent==null)return;
            if(dresser!=null)return; // warehouse look: the dresser draws the boxes and the charging station at the goal
            // Recolour the swapped boxes like the build view (visual only) and show the goal volume.
            foreach(Transform child in agent.transform)
            {
                if(child.GetComponent<Rigidbody>()!=null)continue;var r=child.GetComponent<Renderer>();if(r==null)continue;
                if(child.name=="ground"||child.name=="Ground"){r.enabled=false;continue;}
                var m=MaterialForSize(child.localScale);if(m!=null&&r.sharedMaterial!=m)r.sharedMaterial=m;
            }
            if(goalPreview!=null&&goal!=null){goalPreview.gameObject.SetActive(true);goalPreview.position=agent.transform.TransformPoint(goal.Center);goalPreview.localScale=goal.Size;}
        }
        Material MaterialForSize(Vector3 s)
        {
            for(int i=0;i<HumanBuildRules.Presets.Length;i++)
            {
                var p=HumanBuildRules.PresetSize(HumanBuildRules.Presets[i]);
                if((s-p).sqrMagnitude<1e-4f||(s-new Vector3(p.z,p.y,p.x)).sqrMagnitude<1e-4f)return presetMaterials[i];
            }
            return presetMaterials[0];
        }
        void SetBuildVisible(bool on)
        {
            if(boxRoot!=null)boxRoot.gameObject.SetActive(on);if(tapeRoot!=null)tapeRoot.SetActive(on);if(startPose!=null)startPose.SetActive(on);
            if(ghost!=null&&!on)ghost.SetActive(false);if(goalPreview!=null&&!on)goalPreview.gameObject.SetActive(false);
            if(buildCharger!=null&&!on)buildCharger.gameObject.SetActive(false);
        }
        void SetArenaVisible(bool on)
        {
            if(agent==null)return;
            if(dresser!=null)dresser.SetVisible(on); // first: hiding the robot visual gives the body renderers back, the loop below decides
            foreach(var r in agent.GetComponentsInChildren<Renderer>(true))r.enabled=on&&r.name!="ground"&&r.name!="Ground"&&(dresser==null||!dresser.Hides(r));
        }

        // ---------------- interface (IMGUI) ----------------
        Rect TopBar=>new Rect(0,0,Screen.width,48*scale);
        Rect Cards=>Freeform?new Rect(Screen.width*.5f-330*scale,Screen.height-160*scale,660*scale,160*scale):new Rect(Screen.width*.5f-300*scale,Screen.height-112*scale,600*scale,112*scale);
        bool OverUi(Vector3 mouse)
        {
            var p=new Vector2(mouse.x,Screen.height-mouse.y);
            return TopBar.Contains(p)||(Current==Mode.Build&&Cards.Contains(p));
        }
        void Styles()
        {
            scale=Mathf.Min(Screen.width/1280f,Mathf.Clamp(Screen.height/900f,.8f,2.2f));
            if(font==null)font=Font.CreateDynamicFontFromOSFont(new[] {"Arial","Helvetica","Liberation Sans","DejaVu Sans"},16);
            GUIStyle Make(GUIStyle from,int size,FontStyle style=FontStyle.Normal){var s=new GUIStyle(from) {font=font,fontSize=Mathf.RoundToInt(size*scale),fontStyle=style,richText=true};return s;}
            label=Make(GUI.skin.label,16);label.normal.textColor=Color.white;label.alignment=TextAnchor.MiddleLeft;
            small=Make(GUI.skin.label,13);small.normal.textColor=new Color(.85f,.87f,.9f);small.wordWrap=true;
            big=Make(GUI.skin.label,30,FontStyle.Bold);big.alignment=TextAnchor.MiddleCenter;big.normal.textColor=Color.white;
            warn=Make(GUI.skin.label,15,FontStyle.Bold);warn.normal.textColor=new Color(1,.45f,.4f);
            button=Make(GUI.skin.button,15);field=Make(GUI.skin.textField,16);field.alignment=TextAnchor.MiddleLeft;
            box=Make(GUI.skin.box,15);box.alignment=TextAnchor.UpperLeft;box.wordWrap=true;box.normal.textColor=Color.white;
            card=Make(GUI.skin.button,15);card.alignment=TextAnchor.MiddleCenter;
            cardOn=Make(card,15,FontStyle.Bold);cardOn.normal.textColor=cardOn.hover.textColor=new Color(.3f,1,.45f);
        }
        static void Panel(Rect r,float alpha=.72f){var c=GUI.color;GUI.color=new Color(0,0,0,alpha);GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=c;}

        void OnGUI()
        {
            Styles();
            if(Event.current.type==EventType.KeyDown&&(Event.current.keyCode==KeyCode.Return||Event.current.keyCode==KeyCode.KeypadEnter)&&GUIUtility.keyboardControl!=0)
            {GUIUtility.keyboardControl=0;Event.current.Use();} // Enter ends typing the author name
            GUI.enabled=dialog==Dialog.None;
            if(Current==Mode.Build)BuildGui();else TrialGui();
            GUI.enabled=true;
            if(flash!=null&&Time.unscaledTime<flashUntil)
            {
                var r=new Rect(Screen.width*.5f-260*scale,58*scale,520*scale,34*scale);Panel(r,.8f);
                var s=new GUIStyle(warn) {alignment=TextAnchor.MiddleCenter};GUI.Label(r,flash,s);
            }
            if(dialog!=Dialog.None)DialogGui();
        }
        void BuildGui()
        {
            var top=TopBar;Panel(top);float h=top.height,pad=10*scale,x=pad,y=7*scale,bh=h-14*scale;
            GUI.Label(new Rect(x,0,170*scale,h),$"Boxes <b>{Model.Count}</b> / {HumanBuildRules.MaxBoxes}",label);x+=150*scale;
            GUI.Label(new Rect(x,0,190*scale,h),$"Height <b>{Model.TopHeight:F2}</b> m",label);x+=160*scale;
            GUI.Label(new Rect(x,0,60*scale,h),"Author",label);x+=66*scale;
            GUI.SetNextControlName("author");Author=GUI.TextField(new Rect(x,y,150*scale,bh),Author??"",24,field);x+=160*scale;
            if(GUI.Button(new Rect(x,y,90*scale,bh),"Save",button)){GUIUtility.keyboardControl=0;Save();}x+=98*scale;
            if(GUI.Button(new Rect(x,y,130*scale,bh),"Try AI Climb",button)){GUIUtility.keyboardControl=0;StartTrial();}x+=138*scale;
            if(GUI.Button(new Rect(x,y,80*scale,bh),"Undo",button))UndoOnce();x+=88*scale;
            if(GUI.Button(new Rect(x,y,80*scale,bh),"Clear",button))AskClear();x+=88*scale;
            if(GUI.Button(new Rect(x,y,110*scale,bh),"Reset view",button)&&view!=null)view.ResetView();x+=118*scale;
            int mode=GUI.Toolbar(new Rect(x,y,210*scale,bh),Freeform?1:0,new[] {"Presets","Free size"},button);if(mode!=(Freeform?1:0))AskMode(mode==1);

            var cards=Cards;
            GUI.Label(new Rect(cards.x-200*scale,cards.y-4*scale,cards.width+400*scale,26*scale),
                $"<b>Click</b> Place   <b>R</b> Rotate ({(Rotated?90:0)}°)   <b>Right-click</b> Delete   <b>Ctrl+Z</b> Undo   <b>C</b> Clear   <b>Right-drag</b> Orbit   <b>Scroll</b> Zoom   <b>Middle-drag</b> Pan   <b>F</b> Reset view",
                new GUIStyle(small) {alignment=TextAnchor.MiddleCenter,wordWrap=false});
            if(Freeform)
            {
                var size=FreeSize.Size;float mass=BoxPresets.FreeformMass(Preset,new[] {size.x,size.y,size.z});
                var row=new Rect(cards.x,cards.y+26*scale,cards.width,40*scale);Panel(row,.6f);
                GUI.Label(new Rect(row.x+pad,row.y,row.width-190*scale,row.height),
                    $"<b>Q/A</b> W {size.x:0.00}   <b>W/S</b> H {size.y:0.00}   <b>E/D</b> D {size.z:0.00} m    {mass:0.0} kg ({Preset} density)",small);
                if(GUI.Button(new Rect(row.xMax-180*scale,row.y+4*scale,174*scale,row.height-8*scale),"Reset size",button))ResetSize();
                cards=new Rect(cards.x,cards.y+48*scale,cards.width,cards.height-48*scale);
            }
            float w=(cards.width-2*pad)/3;
            for(int i=0;i<3;i++)
            {
                var s=HumanBuildRules.PresetSize(HumanBuildRules.Presets[i]);
                var r=new Rect(cards.x+i*(w+pad),cards.y+24*scale,w,cards.height-30*scale);
                string text=$"{i+1}   {HumanBuildRules.Presets[i]}"+(Freeform?" (base)":"")+$"\n{s.x:0.0} × {s.y:0.0} × {s.z:0.0} m";
                if(GUI.Button(r,text,i==Selected?cardOn:card))Select(i);
            }
            if(hasCandidate&&!candidate.Ok&&dialog==Dialog.None)
            {
                var m=Event.current.mousePosition;var c=new GUIContent(candidate.Reason);var size=warn.CalcSize(c);
                var r=new Rect(Mathf.Min(m.x+18*scale,Screen.width-size.x-18*scale),Mathf.Min(m.y+14*scale,Screen.height-size.y-10*scale),size.x+14*scale,size.y+6*scale);Panel(r,.8f);GUI.Label(new Rect(r.x+7*scale,r.y+3*scale,size.x,size.y),c,warn);
            }
        }
        void TrialGui()
        {
            var top=TopBar;Panel(top);float h=top.height,pad=10*scale,y=7*scale,bh=h-14*scale;
            string state=Result==TrialResult.Running?$"Climbing   {TrialSeconds:F1} s / 60 s":"Finished";
            GUI.Label(new Rect(pad,0,520*scale,h),"C2 seed 2026 (deterministic)   "+state,label);
            float x=Screen.width-pad-120*scale;
            if(GUI.Button(new Rect(x,y,120*scale,bh),"Back to build",button))ReturnToBuild();x-=128*scale;
            if(Result!=TrialResult.Running&&GUI.Button(new Rect(x,y,120*scale,bh),"Try again",button))StartTrial();
            else if(Result==TrialResult.Running&&GUI.Button(new Rect(x,y,120*scale,bh),fast?"Normal speed":"3x speed",button)){fast=!fast;Time.timeScale=fast?3:1;}
            GUI.Label(new Rect(pad,Screen.height-30*scale,Screen.width-2*pad,26*scale),"Demo only. This run does not count toward evaluation results."+(trialFeasible?"":"  The geometry check found no route. The AI may fail."),small);
            if(Result==TrialResult.Success||Result==TrialResult.Timeout||Result==TrialResult.Fall)
            {
                string text=Result==TrialResult.Success?$"<color=#4dff6a>Goal reached!</color>   {TrialSeconds:F1} s":Result==TrialResult.Timeout?"<color=#ffd24d>Time up</color>   Goal missed after 60 s":$"<color=#ff6a5a>Climb failed</color>   {TrialSeconds:F1} s";
                var r=new Rect(Screen.width*.5f-330*scale,Screen.height*.5f-45*scale,660*scale,90*scale);Panel(r,.65f);
                GUI.Label(r,text,big);
            }
        }
        void DialogGui()
        {
            var r=new Rect(Screen.width*.5f-330*scale,Screen.height*.5f-210*scale,660*scale,420*scale);
            Panel(new Rect(0,0,Screen.width,Screen.height),.35f);
            float pad=16*scale,bh=36*scale;
            if(dialog==Dialog.ConfirmMode)
            {
                r=new Rect(Screen.width*.5f-280*scale,Screen.height*.5f-90*scale,560*scale,180*scale);Panel(r,.95f);
                GUI.Label(new Rect(r.x+pad,r.y+pad,r.width-2*pad,70*scale),$"Switch to {(pendingFreeform?"free size":"presets")}?\nThis clears the current layout ({Model.Count} boxes). Unsaved changes will be lost.",new GUIStyle(label) {wordWrap=true});
                if(GUI.Button(new Rect(r.x+pad,r.yMax-bh-pad,140*scale,bh),"Switch",button)){dialog=Dialog.None;SetFreeform(pendingFreeform);}
                if(GUI.Button(new Rect(r.xMax-pad-140*scale,r.yMax-bh-pad,140*scale,bh),"Cancel",button))dialog=Dialog.None;
                return;
            }
            if(dialog==Dialog.ConfirmClear)
            {
                r=new Rect(Screen.width*.5f-250*scale,Screen.height*.5f-80*scale,500*scale,160*scale);Panel(r,.95f);
                GUI.Label(new Rect(r.x+pad,r.y+pad,r.width-2*pad,40*scale),$"Clear the layout ({Model.Count} boxes)? Press Ctrl+Z to undo.",label);
                if(GUI.Button(new Rect(r.x+pad,r.yMax-bh-pad,140*scale,bh),"Clear",button)){Model.Clear();dialog=Dialog.None;}
                if(GUI.Button(new Rect(r.xMax-pad-140*scale,r.yMax-bh-pad,140*scale,bh),"Cancel",button))dialog=Dialog.None;
                if(Event.current.type==EventType.KeyDown&&Event.current.keyCode==KeyCode.Escape)dialog=Dialog.None;
                return;
            }
            Panel(r,.92f);
            GUI.Label(new Rect(r.x+pad,r.y+pad,r.width-2*pad,34*scale),"<b>"+dialogTitle+"</b>",label);
            var content=new GUIContent(dialogText??"");float width=r.width-2*pad-20*scale;float height=small.CalcHeight(content,width);
            var area=new Rect(r.x+pad,r.y+pad+40*scale,r.width-2*pad,r.height-2*pad-40*scale-bh-12*scale);
            dialogScroll=GUI.BeginScrollView(area,dialogScroll,new Rect(0,0,width,height));GUI.Label(new Rect(0,0,width,height),content,small);GUI.EndScrollView();
            if(dialog==Dialog.ConfirmInfeasible)
            {
                if(GUI.Button(new Rect(r.x+pad,r.yMax-bh-pad,160*scale,bh),"Save anyway",button)){dialog=Dialog.None;Save(true);}
                if(GUI.Button(new Rect(r.xMax-pad-140*scale,r.yMax-bh-pad,140*scale,bh),"Cancel",button))dialog=Dialog.None;
            }
            else if(GUI.Button(new Rect(r.xMax-pad-140*scale,r.yMax-bh-pad,140*scale,bh),"OK",button))dialog=Dialog.None;
        }
        public bool DialogOpen=>dialog!=Dialog.None;
        public string DialogTitle=>dialogTitle;
        public void CloseDialog(){dialog=Dialog.None;}
    }
}
