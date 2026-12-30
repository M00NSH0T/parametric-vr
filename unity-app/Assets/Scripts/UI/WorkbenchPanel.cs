using System.Collections;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.UI
{
    public class WorkbenchPanel : MonoBehaviour
    {
        TextMesh _state,_feedback;
        public static WorkbenchPanel Instance;
        GameObject _page;string _category="Create";ControllerPaletteAnchor _anchor;
        readonly System.Collections.Generic.Dictionary<string,UIButton> _tabs=new System.Collections.Generic.Dictionary<string,UIButton>();
        UIButton _units,_exit;float _exitArmedUntil;
        void Awake(){Instance=this;}
        void Start()
        {
            PanelDragHandle.Create(transform,.255f);
            _anchor=GetComponent<ControllerPaletteAnchor>();
            UI3D.Quad(transform,new Vector3(0,-.055f,0),new Vector2(.68f,.6f),UI3D.PanelColor);
            UI3D.Label(transform,new Vector3(-.31f,.221f,-.003f),"PARAMETRIC VR",5,TextAnchor.MiddleLeft,UI3D.Accent);
            UI3D.Label(transform,new Vector3(-.31f,.189f,-.003f),"Robotics studio",13);
            _units=UI3D.Button(transform,new Vector3(.24f,.207f,-.006f),new Vector2(.135f,.035f),"Units · mm",DisplayUnits.Toggle);
            // In the header so it is reachable from every page; the second press confirms.
            _exit=UI3D.IconButton(transform,new Vector3(.115f,.207f,-.006f),new Vector2(.075f,.06f),"exit","Exit",RequestExit,UI3D.DangerTint);
            // Icon tabs and tiles (owner: "the menus should be more graphical ... Too many words").
            var pages=new[]{("Create","create"),("Part","parameters"),("Assemble","mate"),("Analyze","analyze"),("Library","library"),("Files","save")};
            for(int i=0;i<pages.Length;i++){string page=pages[i].Item1;_tabs[page]=UI3D.IconButton(transform,new Vector3(-.275f+i*.11f,.131f,-.005f),new Vector2(.1f,.068f),pages[i].Item2,page,()=>ShowPage(page),UI3D.ViewTint);}
            _state=UI3D.Label(transform,new Vector3(-.31f,-.265f,-.003f),"",6);
            _feedback=UI3D.Label(transform,new Vector3(-.31f,-.31f,-.003f),"",5.5f);
            AppStatus.Changed+=Feedback;ShowPage("Create");
            if(RigRefs.IsXR)_anchor.SetPinned(true);
        }
        /// <summary>Left stick: shows the workbench in place of any other open palette (closing it), or hides the workbench.</summary>
        public void TogglePalette(){bool show=!gameObject.activeSelf;if(show)PanelDock.CloseAll();gameObject.SetActive(show);}
        /// <summary>First press arms for a few seconds, second press quits. Parts are not saved
        /// automatically: there is one save slot, and overwriting it unasked could lose the saved copy.</summary>
        void RequestExit()
        {
            if(Time.unscaledTime<_exitArmedUntil)
            {
                AppStatus.Set("Closing Parametric VR…");
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying=false;
#else
                Application.Quit();
#endif
                return;
            }
            _exitArmedUntil=Time.unscaledTime+4f;_exit.Caption="Confirm";_exit.SetSelected(true);
            AppStatus.Set("Press Confirm exit to close the app. Unsaved changes are lost: Files → Save workspace keeps them.");
        }
        /// <summary>Part page Round: rounds the edges picked on the part, or says how to pick them. It used to open the CAD palette,
        /// which rounded every vertical edge by 1 mm; on the Quest the owner found rounding "doesn't do anything" (2026-12-06).</summary>
        static void RoundFromMenu()
        {
            if(FeaturePick.HasEdges){SelectionBar.FinishEdges("fillet");return;}
            AppStatus.Set(ParametricModel.Selected==null?"Select a part, then click the edges to round (they light up as you point) and press Round on the bar"
                :"Click the edges to round on the part (they light up as you point), then press Round on the bar above it");
        }
        public void ShowPage(string category)
        {
            PanelDock.CloseAll();
            gameObject.SetActive(true);_category=category;
            foreach(var tab in _tabs)tab.Value.SetSelected(tab.Key==category);
            if(_page!=null){_page.SetActive(false);Destroy(_page);}
            _page=new GameObject("Menu page "+category);_page.transform.SetParent(transform,false);
            int index=0;
            // Five tiles a row, up to three rows: a picture and one word; the full name shows in the status line on hover.
            void Item(string glyph,string label,System.Action action,Color? tint=null)
            {int i=index++;UI3D.IconButton(_page.transform,new Vector3(-.26f+(i%5)*.13f,.035f-(i/5)*.105f,-.006f),new Vector2(.12f,.095f),glyph,label,action,tint??UI3D.TextColor);}
            var create=UI3D.CreateTint;var edit=UI3D.EditTint;var view=UI3D.ViewTint;var run=UI3D.RunTint;var danger=UI3D.DangerTint;
            switch(category)
            {
                case "Create":
                    Item("create","Box",()=>ParametricModel.CreateLocal("box",WorkspaceState.SpawnPoint()),create);
                    Item("circle","Cylinder",()=>ParametricModel.CreateLocal("cylinder",WorkspaceState.SpawnPoint()),create);
                    Item("shapes","Shapes",()=>ShowPage("Shapes"),create);
                    Item("sketch","Sketch",()=>ControllerToolbelt.Instance?.Activate(WorkshopTool.Sketch),create);
                    Item("sweep","Sweep",()=>ControllerToolbelt.Instance?.Activate(WorkshopTool.Sweep),create);
                    Item("array","Path copy",PathCopy.Begin,create);
                    Item("pushpull","Push/pull",()=>ControllerToolbelt.Instance?.Activate(WorkshopTool.PushPull),edit);
                    Item("assistant","Ask AI",()=>AssistantPanel.Instance?.Show(),create);Item("camera","Scan",()=>ScanPanel.Instance?.Show(),create);
                    Item("sculpt","Clay",()=>Sculpt.SculptTool.NewClay(WorkspaceState.SpawnPoint()),create);
                    Item("sculpt","Sculpt",()=>Sculpt.SculptTool.Begin(ParametricModel.Selected),edit);
                    Item("thread","Thread",()=>CadToolsPanel.Instance?.Show("Curves"),create);
                    Item("variable","Variables",()=>PartsLibraryPanel.Instance?.Show("vars"),create);
                    Item("undo","Undo",WorkspaceHistory.Undo,view);Item("redo","Redo",WorkspaceHistory.Redo,view);break;
                case "Snap":
                    // Owner, 2026-12-14: pick how dimension grips snap. Auto follows the part's size and the measurement
                    // system; a fixed step or off is kept per system (inches and metric each remember their own).
                    bool imperial=DisplayUnits.Imperial;string unitName=DisplayUnits.LengthUnit;
                    Item("snap","Auto (by size)",()=>{DimensionSnap.Set(DimensionSnap.Auto);ShowPage("Snap");},DimensionSnap.IsAuto?run:view);
                    Item("cancel","Off (free)",()=>{DimensionSnap.Set(DimensionSnap.Off);ShowPage("Snap");},DimensionSnap.IsOff?run:view);
                    foreach(var choice in imperial?DimensionSnap.InchChoices:DimensionSnap.MetricChoices)
                    {
                        double step=choice;bool on=!DimensionSnap.IsAuto&&!DimensionSnap.IsOff&&System.Math.Abs(double.Parse(DimensionSnap.Mode,System.Globalization.CultureInfo.InvariantCulture)-step)<1e-9;
                        Item("snap",DimensionSnap.Text(step,imperial?"in":"mm"),()=>{DimensionSnap.Set(step);ShowPage("Snap");},on?run:view);
                    }
                    Item("back","Back",()=>ShowPage("Analyze"),view);
                    Feedback("Dimension grips "+DimensionSnap.Describe()+" in "+(imperial?"inches":"metric ("+unitName+")")+". Auto: about 3 mm of hand travel per step at the part's size now, so shrink yourself for finer steps; ruler ticks show the steps while you drag. Stick click while dragging: free drag. Stick up/down: fine steps.");
                    break;
                case "Shapes":
                    // HSET-37: every starting shape; each is an exact CAD solid (hollow, cut, round and sculpt all work on it).
                    void Shape(string glyph,string label,string template)=>Item(glyph,label,()=>ParametricModel.CreateLocal(template,WorkspaceState.SpawnPoint()),create);
                    Shape("create","Box","box");Shape("circle","Cylinder","cylinder");Shape("sphere","Sphere","sphere");Shape("cone","Cone","cone");
                    Shape("pyramid","Pyramid","pyramid");Shape("wedge","Wedge","wedge");Shape("torus","Torus","torus");Shape("shell","Tube","tube");
                    Shape("hexagon","Hex prism","hex_prism");Shape("gear","Gear","spur_gear");
                    Item("back","Back",()=>ShowPage("Create"),view);break;
                case "Part":
                    Item("duplicate","Copy",()=>RunDetached(Duplicate()),edit);Item("delete","Delete",MainMenuPanel.DeleteSelected,danger);
                    Item("hole","Holes",()=>CadToolsPanel.Instance?.Show("Holes"),edit);Item("fillet","Round",RoundFromMenu,edit);
                    Item("mirror","Mirror",()=>CadToolsPanel.Instance?.Show("Symmetry"),edit);
                    Item("parameters","Values",ParameterPanel.ToggleAdvanced,edit);Item("group","Group",SpatialSelection.Group,edit);
                    Item("select","Gizmo",Gizmo.Toggle,edit);Item("select","Multi",()=>{SpatialSelection.Multi=!SpatialSelection.Multi;AppStatus.Set(SpatialSelection.Multi?"Multi-select enabled":"Single selection");},view);
                    Item("history","History",()=>PartsLibraryPanel.Instance?.Show("history"),edit);
                    Item("paint","Paint",()=>PartsLibraryPanel.Instance?.Show("paint"),edit);Item("search","Similar",SpatialSelection.SelectSimilar,view);
                    Item("union","Join",()=>CombineTool.Begin("union"),edit);Item("subtract","Cut",()=>CombineTool.Begin("cut"),edit);Item("intersect","Intersect",()=>CombineTool.Begin("intersect"),edit);break;
                case "Assemble":
                    // Order follows the build: join parts, set motion, run, test.
                    Item("mate","Mate",AssemblySystem.BeginMate,edit);Item("fasten","Fasten",()=>ControllerToolbelt.Instance?.Activate(WorkshopTool.Fasten),edit);
                    Item("ratio","Gears",GearMesh.Begin,edit);Item("array","Fill holes",()=>FastenTool.Replicate(ParametricModel.Selected),edit);Item("joints","Joints",()=>RoboticsPanel.Instance?.Show("Joints"),edit);
                    Item("anchor","Anchor",()=>{var m=ParametricModel.Selected;if(m==null)return;AssemblySystem.StopSimulation();WorkspaceHistory.Record();m.IsLocked=!m.IsLocked;AppStatus.Set(m.IsLocked?"Part anchored":"Part free");},edit);
                    Item("run","Run",AssemblySystem.StartSimulation,run);
                    Item("drive","Drive",()=>{if(VehicleControl.Active){VehicleControl.End();return;}if(!AssemblySystem.IsSimulating)AssemblySystem.StartSimulation();VehicleControl.Begin();},run);
                    Item("cancel","Release",AssemblySystem.RemoveSelectedMates,danger);Item("physics","Physics",()=>RoboticsPanel.Instance?.Show("Simulate"),view);
                    Item("interference",GrabContact.Enabled?"Collide on":"Collide off",()=>{GrabContact.Toggle();ShowPage("Assemble");},view);
                    Item("snap",AssemblySystem.SnapOnRelease?"Snap on":"Snap off",()=>{AssemblySystem.SnapOnRelease=!AssemblySystem.SnapOnRelease;AppStatus.Set(AssemblySystem.SnapOnRelease?"Snap on: pins seat in bores and near faces close flush when let go":"Snap off: parts stay where they are let go");ShowPage("Assemble");},view);break;
                case "Analyze":
                    Item("analyze","Stress",()=>EngineeringPanel.Instance?.Toggle(),run);Item("camera","Camera",()=>AcquisitionPanel.Instance?.Toggle(),view);
                    Item("check","Exact",()=>RunDetached(Materialize()),edit);Item("section",SectionView.Active?"Uncut":"Section",()=>{SectionView.Toggle();ShowPage("Analyze");},view);
                    Item("shrinkme","Shrink me",()=>WorkspaceState.ShrinkStep(1),view);Item("view","Full size",WorkspaceState.FullSize,view);Item("bom","Parts list",()=>PartsLibraryPanel.Instance?.Show("bom"),view);
                    Item("snap","Snap · "+DimensionSnap.Short(),()=>ShowPage("Snap"),view);
                    Item("ratio","Ratios",()=>PartsLibraryPanel.Instance?.Show("ratio"),view);Item("measure","Measure",()=>{MeasureTool.Toggle();PanelDock.CloseAll();},view);
                    Item("interference","Clash",ClashCheck.Run,view);Item("explode",ExplodeView.Exploded?"Collapse":"Explode",()=>{ExplodeView.Toggle();ShowPage("Analyze");},view);break;
                case "Library":
                    Item("library","Parts",()=>PartsLibraryPanel.Instance?.Show("sections"),view);
                    Item("gear","Gears",()=>PartsLibraryPanel.Instance?.ShowCategory("Motion","Spur & helical gears"),view);
                    Item("fasten","Screws",()=>PartsLibraryPanel.Instance?.ShowCategory("Fasteners","Screws & bolts"),view);
                    Item("chip","Catalog",()=>HardwareLibraryPanel.Instance?.Show(),view);
                    Item("drive","Motors",()=>HardwareLibraryPanel.Instance?.Show("Motors"),view);Item("chip","Boards",()=>HardwareLibraryPanel.Instance?.Show("Controllers"),view);
                    Item("camera","Cameras",()=>HardwareLibraryPanel.Instance?.Show("Cameras"),view);Item("view","Sensors",()=>HardwareLibraryPanel.Instance?.Show("Sensors"),view);
                    Item("import","Import",()=>ParametricVR.IO.ImportManager.ShowImportList(transform),view);Item("pin","Mount",()=>HardwareLibraryPanel.Instance?.MountSelected(),edit);
                    Item("store","Store",()=>StorePanel.Instance?.Show(),create);Item("price","My parts",()=>StorePanel.Instance?.Show("saved"),view);Item("drawing","From PC",()=>StorePanel.Instance?.Show("inbox"),view);break;
                case "Files":
                    // Owner, 2026-12-14: New, Save as and Import were hard to find, the Version button unclear, and exports
                    // should be named. Row 1 projects, row 2 exports (each asks for a file name), row 3 setup.
                    Item("save","Save",Projects.Save,run);Item("save","Save as…",Projects.SaveAsPrompt,run);Item("create","New",Projects.New,create);
                    Item("load","Projects",()=>PartsLibraryPanel.Instance?.Show("projects"),view);Item("history","Versions",()=>PartsLibraryPanel.Instance?.Show("versions"),view);
                    Item("export","STL",ParametricVR.IO.ExportManager.ExportSelectedStl,view);Item("export","STEP",ParametricVR.IO.ExportManager.ExportSelectedStep,view);
                    Item("drawing","Drawing",ParametricVR.IO.ExportManager.ExportSelectedDrawing,view);Item("print","3MF",ParametricVR.IO.ExportManager.ExportSelected3mf,run);Item("view","Views",()=>PartsLibraryPanel.Instance?.Show("views"),view);
                    Item("backend","Server",()=>MainMenuPanel.Instance?.ConfigureServer(),view);Item("backend","Rebuild",()=>{var m=ParametricModel.Selected;if(m==null){AppStatus.Set("Select a part to rebuild");return;}m.RequestRegeneration();AppStatus.Set(m.IsRemote?"Rebuilding "+m.DisplayName+" on the server…":"Rebuilt "+m.DisplayName);},view);Item("recenter","Recenter",()=>FindFirstObjectByType<WorkspaceLayout>()?.Recenter(),view);Item("pin","Pin",()=>_anchor.Toggle(),view);Item("help","Hints",()=>{ControllerHints.Toggle();if(ControllerHints.Visible)AppStatus.Set("Right stick: hold, flick, release for quick tools. Left stick click: palette. Trigger: select/edit. Grip: move/turn (parts stop at other parts). X/Y: undo/redo. Mic by your left hand (or hold A): ask the AI anything. Stand a screw on a face and let go to fasten it.");},view);break;
            }
            Feedback("Right stick: quick tools · left stick click: show/hide palette");
        }
        void Feedback(string message)
        {
            if(_feedback==null)return;var text="";int width=0;
            foreach(var word in message.Split(' ')){if(width+word.Length>72){text+="\n";width=0;}text+=word+" ";width+=word.Length+1;}_feedback.text=text;
        }
        void OnDestroy(){AppStatus.Changed-=Feedback;}
        void Button(int column,int row,string label,System.Action action)
        {UI3D.Button(transform,new Vector3(-.392f+column*.157f,.049f-row*.048f,-.004f),new Vector2(.148f,.039f),label,action);}
        // Rebuilding these strings every frame allocated garbage on the headset;
        // they are only reassigned when something they show has changed.
        string _shownUnit,_shownName;ParametricModel _shownModel;int _shownScale=-1,_shownFlags=-1;
        void Update()
        {
            if(_exitArmedUntil>0&&Time.unscaledTime>=_exitArmedUntil){_exitArmedUntil=0;_exit.Caption="Exit";_exit.SetSelected(false);}
            if(_state==null)return;var m=ParametricModel.Selected;
            var unit=DisplayUnits.LengthUnit;
            if(_units!=null&&!ReferenceEquals(unit,_shownUnit)){_shownUnit=unit;_units.Caption="Units · "+unit;}
            int scale=Mathf.RoundToInt(WorkspaceState.ViewScale*100);
            int flags=(m!=null&&m.IsCurrent?1:0)|(m!=null&&m.IsLocked?2:0)|(AssemblySystem.IsSimulating?4:0);
            string name=m==null?null:m.DisplayName;
            if(m==_shownModel&&ReferenceEquals(name,_shownName)&&scale==_shownScale&&flags==_shownFlags)return;
            _shownModel=m;_shownName=name;_shownScale=scale;_shownFlags=flags;
            _state.text=(WorkspaceState.Shrunk?(WorkspaceState.ViewScale>1?"You "+WorkspaceState.SizeLabel(WorkspaceState.ViewScale)+" size":"Overview "+WorkspaceState.SizeLabel(WorkspaceState.ViewScale))+" (view only)":"Full size")+" | "+(m==null?"Select a part":m.DisplayName+(m.IsCurrent?"":" — CAD rebuild pending")+(m.IsLocked?" [anchored]":""))+
                (AssemblySystem.IsSimulating?" | contact preview running":"");
        }
        /// <summary>
        /// Backend round trips run on the always-active BackendClient: hiding the
        /// palette deactivates this object, which silently killed its coroutines mid-request.
        /// </summary>
        /// <summary>Copy the selected part (selection bar, voice); copying the last copy again repeats its move.</summary>
        public static void DuplicateSelected()=>RunDetached(Duplicate());
        static void RunDetached(IEnumerator routine)
        {
            if(BackendClient.Instance!=null)BackendClient.Instance.StartCoroutine(routine);
            else AppStatus.Set("Backend client unavailable");
        }
        /// <summary>Library component (exact CAD with real-part density); public for the AI bridge.</summary>
        public static IEnumerator SpawnComponent(string kind)
        {
            AppStatus.Set("Building "+kind.Replace('_',' ')+"…");ModelResponse result=null;
            yield return ServiceClient.Call<ModelResponse>("POST","/components",new{kind,values=new System.Collections.Generic.Dictionary<string,float>()},r=>result=r,null,180);
            if(result!=null){WorkspaceHistory.Record();yield return BackendClient.Instance.SpawnRemoteModel(result);}
        }
        static string _lastSourceId,_lastCopyId;
        /// <summary>Where a copy of <paramref name="model"/> goes: beside it, or, when copying the last copy again, one more step of the move
        /// the user gave that copy (copy, move it, copy again = a row).</summary>
        static (Vector3 position,Quaternion rotation) CopyPose(ParametricModel model)
        {
            var source=model.InstanceId==_lastCopyId?System.Linq.Enumerable.FirstOrDefault(FindObjectsByType<ParametricModel>(FindObjectsSortMode.None),m=>m.InstanceId==_lastSourceId):null;
            if(source!=null)
            {
                var turn=model.transform.rotation*Quaternion.Inverse(source.transform.rotation);var step=model.transform.position-source.transform.position;
                if(step.sqrMagnitude>1e-8f||Quaternion.Angle(turn,Quaternion.identity)>.1f)return (model.transform.position+turn*step,turn*model.transform.rotation);
            }
            return (model.transform.position+model.transform.right*.06f,model.transform.rotation);
        }
        static IEnumerator Duplicate()
        {
            var model=ParametricModel.Selected;if(model==null)yield break;
            var pose=CopyPose(model);string sourceId=model.InstanceId;string clayJson=Sculpt.SculptBody.Save(model);
            if(!model.IsCurrent){AppStatus.Set("Wait for CAD regeneration");yield break;}
            if(model.IsRemote)
            {
                // Clone backend identity so editing a duplicate cannot alter the original's STEP.
                string body="{\"values\":"+ValuesJson(model)+"}";
                using var request=new UnityEngine.Networking.UnityWebRequest(BackendClient.Instance.baseUrl+"/models/"+model.RemoteId+"/clone","POST");
                request.uploadHandler=new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));request.SetRequestHeader("Content-Type","application/json");
                request.downloadHandler=new UnityEngine.Networking.DownloadHandlerBuffer();request.timeout=120;AppStatus.Set("Duplicating exact CAD part…");yield return request.SendWebRequest();
                if(request.result!=UnityEngine.Networking.UnityWebRequest.Result.Success){AppStatus.Set("Duplicate failed: "+BackendClient.ErrorText(request));yield break;}
                var source=model;ParametricModel copy=null;
                yield return BackendClient.Instance.SpawnRemoteModel(JsonUtility.FromJson<ModelResponse>(request.downloadHandler.text),created=>copy=created);
                // Place the copy beside its source (same orientation), like the local duplicate.
                if(copy!=null&&source!=null){copy.transform.SetPositionAndRotation(pose.position,pose.rotation);copy.GroupId="";_lastSourceId=sourceId;_lastCopyId=copy.InstanceId;}
                if(copy!=null&&clayJson!=null)Sculpt.SculptBody.Attach(copy,Sculpt.SculptBody.Parse(clayJson),clayJson);
            }
            else
            {
                WorkspaceHistory.Record();var snapshot=WorkspaceState.Capture();
                var source=System.Array.Find(snapshot.models,m=>m.id==model.InstanceId);source.id=System.Guid.NewGuid().ToString("N");
                var duplicate=ParametricModel.Restore(source);duplicate.transform.SetPositionAndRotation(pose.position,pose.rotation);duplicate.GroupId="";duplicate.Select();_lastSourceId=sourceId;_lastCopyId=duplicate.InstanceId;
            }
        }
        /// <summary>Copies of a part at the given world poses (copy along a path); one undo step.</summary>
        public static void CopyToPoses(ParametricModel model,System.Collections.Generic.IList<(Vector3 position,Quaternion rotation)> poses)=>RunDetached(CopyTo(model,poses));
        public static IEnumerator CopyTo(ParametricModel model,System.Collections.Generic.IList<(Vector3 position,Quaternion rotation)> poses)
        {
            if(model==null||poses==null||poses.Count==0)yield break;
            if(!model.IsCurrent){AppStatus.Set("Wait for CAD regeneration");yield break;}
            WorkspaceHistory.Record();
            if(!model.IsRemote)
            {
                var snapshot=WorkspaceState.Capture();var source=System.Array.Find(snapshot.models,m=>m.id==model.InstanceId);
                foreach(var pose in poses){source.id=System.Guid.NewGuid().ToString("N");var copy=ParametricModel.Restore(source);copy.transform.SetPositionAndRotation(pose.position,pose.rotation);copy.GroupId="";}
                AppStatus.Set(poses.Count+(poses.Count==1?" copy":" copies")+" placed · X undoes");yield break;
            }
            string body="{\"values\":"+ValuesJson(model)+"}";int made=0;
            foreach(var pose in poses)
            {
                using var request=new UnityEngine.Networking.UnityWebRequest(BackendClient.Instance.baseUrl+"/models/"+model.RemoteId+"/clone","POST");
                request.uploadHandler=new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));request.SetRequestHeader("Content-Type","application/json");
                request.downloadHandler=new UnityEngine.Networking.DownloadHandlerBuffer();request.timeout=120;yield return request.SendWebRequest();
                if(request.result!=UnityEngine.Networking.UnityWebRequest.Result.Success){AppStatus.Set("Copy "+(made+1)+" failed: "+BackendClient.ErrorText(request));yield break;}
                ParametricModel copy=null;yield return BackendClient.Instance.SpawnRemoteModel(JsonUtility.FromJson<ModelResponse>(request.downloadHandler.text),created=>copy=created);
                if(copy!=null){copy.transform.SetPositionAndRotation(pose.position,pose.rotation);copy.GroupId="";made++;AppStatus.Set("Placing copies… "+made+" of "+poses.Count);}
            }
            AppStatus.Set(made+(made==1?" copy":" copies")+" placed · X undoes");
        }
        public static string ValuesJson(ParametricModel model)
        {
            var builder=new System.Text.StringBuilder("{");
            foreach(var p in model.Params.parameters){if(builder.Length>1)builder.Append(',');builder.Append('"').Append(p.name.Replace("\\","\\\\").Replace("\"","\\\"")).Append("\":").Append(p.value.ToString("R",System.Globalization.CultureInfo.InvariantCulture));}
            return builder.Append('}').ToString();
        }
        static IEnumerator Materialize()
        {
            var model=ParametricModel.Selected;if(model==null){AppStatus.Set("Select a part first");yield break;}
            if(model.IsRemote){AppStatus.Set("This part is already an exact CAD solid");yield break;}
            if(string.IsNullOrEmpty(model.TemplateId)){AppStatus.Set("Imported meshes need reconstruction or CAD remodeling for STEP");yield break;}
            string request=LocalCadRequest.For(model);int revision=model.Revision;
            if(request==null){AppStatus.Set("This local template has no exact-solid adapter yet");yield break;}
            using var req=new UnityEngine.Networking.UnityWebRequest(BackendClient.Instance.baseUrl+"/models/local","POST");
            req.uploadHandler=new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(request));req.downloadHandler=new UnityEngine.Networking.DownloadHandlerBuffer();req.SetRequestHeader("Content-Type","application/json");req.timeout=120;
            AppStatus.Set("Building exact CAD solid…");
            yield return req.SendWebRequest();
            if(req.result!=UnityEngine.Networking.UnityWebRequest.Result.Success){AppStatus.Set("CAD conversion failed: "+BackendClient.ErrorText(req));yield break;}
            yield return BackendClient.Instance.ReplaceLocalWithCad(model,JsonUtility.FromJson<ModelResponse>(req.downloadHandler.text),revision);
        }
    }
}
