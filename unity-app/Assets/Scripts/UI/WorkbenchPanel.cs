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
        UIButton _units;
        void Awake(){Instance=this;}
        void Start()
        {
            PanelDragHandle.Create(transform,.255f);
            _anchor=GetComponent<ControllerPaletteAnchor>();
            UI3D.Quad(transform,new Vector3(0,0,0),new Vector2(.68f,.49f),UI3D.PanelColor);
            UI3D.Label(transform,new Vector3(-.31f,.221f,-.003f),"PARAMETRIC VR",5,TextAnchor.MiddleLeft,UI3D.Accent);
            UI3D.Label(transform,new Vector3(-.31f,.189f,-.003f),"Robotics studio",13);
            _units=UI3D.Button(transform,new Vector3(.24f,.207f,-.006f),new Vector2(.135f,.035f),"Units · mm",DisplayUnits.Toggle);
            var pages=new[]{"Create","Part","Assemble","Analyze","Library","Files"};
            for(int i=0;i<pages.Length;i++){string page=pages[i];_tabs[page]=UI3D.Button(transform,new Vector3(-.275f+i*.11f,.131f,-.005f),new Vector2(.103f,.039f),page,()=>ShowPage(page));}
            _state=UI3D.Label(transform,new Vector3(-.31f,-.16f,-.003f),"",6);
            _feedback=UI3D.Label(transform,new Vector3(-.31f,-.206f,-.003f),"",5.5f);
            AppStatus.Changed+=Feedback;ShowPage("Create");
            if(RigRefs.IsXR)_anchor.SetPinned(true);
        }
        public void TogglePalette(){gameObject.SetActive(!gameObject.activeSelf);}
        public void ShowPage(string category)
        {
            PanelDock.CloseAll();
            gameObject.SetActive(true);_category=category;
            foreach(var tab in _tabs)tab.Value.SetSelected(tab.Key==category);
            if(_page!=null){_page.SetActive(false);Destroy(_page);}
            _page=new GameObject("Menu page "+category);_page.transform.SetParent(transform,false);
            int index=0;
            void Item(string label,System.Action action)
            {int i=index++;UI3D.Button(_page.transform,new Vector3(-.22f+(i%3)*.22f,.045f-(i/3)*.063f,-.006f),new Vector2(.205f,.051f),label,action);}
            switch(category)
            {
                case "Create":
                    Item("Box",()=>ParametricModel.CreateLocal("box",WorkspaceState.SpawnPoint()));
                    Item("Cylinder",()=>ParametricModel.CreateLocal("cylinder",WorkspaceState.SpawnPoint()));
                    Item("Tube",()=>ParametricModel.CreateLocal("tube",WorkspaceState.SpawnPoint()));
                    Item("Gear",()=>ParametricModel.CreateLocal("spur_gear",WorkspaceState.SpawnPoint()));
                    Item("Describe a part",()=>MainMenuPanel.Instance?.OnPromptButton());
                    Item("Push / pull",()=>ControllerToolbelt.Instance?.Activate(WorkshopTool.PushPull));
                    Item("CAD features",()=>CadToolsPanel.Instance?.Toggle());Item("Undo",WorkspaceHistory.Undo);Item("Redo",WorkspaceHistory.Redo);break;
                case "Assemble":
                    // Order follows the build: join parts, set motion, run, test.
                    Item("Mate (pin / face)",AssemblySystem.BeginMate);Item("Joints & drives",()=>RoboticsPanel.Instance?.Show("Joints"));
                    Item("Anchor / free",()=>{var m=ParametricModel.Selected;if(m==null)return;AssemblySystem.StopSimulation();WorkspaceHistory.Record();m.IsLocked=!m.IsLocked;AppStatus.Set(m.IsLocked?"Part anchored":"Part free");});
                    Item("Run / pause",AssemblySystem.StartSimulation);Item("Test drive / fly",()=>{if(VehicleControl.Active){VehicleControl.End();return;}if(!AssemblySystem.IsSimulating)AssemblySystem.StartSimulation();VehicleControl.Begin();});
                    Item("Release mate",AssemblySystem.RemoveSelectedMates);
                    Item("Group / ungroup",SpatialSelection.Group);Item("Multi-select",()=>{SpatialSelection.Multi=!SpatialSelection.Multi;AppStatus.Set(SpatialSelection.Multi?"Multi-select enabled":"Single selection");});Item("Physics settings",()=>RoboticsPanel.Instance?.Show("Simulate"));break;
                case "Components":
                    foreach(var c in new[]{("Wheel","wheel"),("Propeller","propeller"),("Brushless motor","brushless_motor"),("LiPo battery","lipo_battery"),("FC stack","fc_stack"),
                                           ("Crank disc","crank_disk"),("Connecting rod","connecting_rod"),("Piston","piston"),("Air cylinder","cylinder_block")})
                    {var kind=c.Item2;Item(c.Item1,()=>RunDetached(SpawnComponent(kind)));}
                    break;
                case "Part":
                    Item("Duplicate",()=>RunDetached(Duplicate()));Item("Delete part",MainMenuPanel.DeleteSelected);Item("CAD features",()=>CadToolsPanel.Instance?.Toggle());
                    Item("All parameters",ParameterPanel.ToggleAdvanced);Item("Push / pull",()=>ControllerToolbelt.Instance?.Activate(WorkshopTool.PushPull));Item("Holes & pins",()=>CadToolsPanel.Instance?.Show("Holes"));
                    Item("Group / ungroup",SpatialSelection.Group);Item("Export STL",ParametricVR.IO.ExportManager.ExportSelectedStl);Item("Export STEP",ParametricVR.IO.ExportManager.ExportSelectedStep);break;
                case "Analyze":
                    Item("Stress / flow",()=>EngineeringPanel.Instance?.Toggle());Item("Camera / scan",()=>AcquisitionPanel.Instance?.Toggle());Item("Exact solid",()=>RunDetached(Materialize()));
                    Item("Retry rebuild",()=>ParametricModel.Selected?.RequestRegeneration());Item("View 1:1",WorkspaceState.ResetView);Item("Select / move",()=>ControllerToolbelt.Instance?.Activate(WorkshopTool.Select));Item("All parameters",ParameterPanel.ToggleAdvanced);break;
                case "Library":
                    Item("Hardware catalog",()=>HardwareLibraryPanel.Instance?.Show());Item("Import STL / CAD",()=>ParametricVR.IO.ImportManager.ShowImportList(transform));Item("Mount selected",()=>HardwareLibraryPanel.Instance?.MountSelected());
                    Item("Motors & drives",()=>HardwareLibraryPanel.Instance?.Show("Motors"));Item("Controllers",()=>HardwareLibraryPanel.Instance?.Show("Controllers"));Item("Cameras",()=>HardwareLibraryPanel.Instance?.Show("Cameras"));Item("Sensors",()=>HardwareLibraryPanel.Instance?.Show("Sensors"));
                    Item("Wheels, props, mechanisms",()=>ShowPage("Components"));break;
                case "Files":
                    Item("Save workspace",WorkspaceState.Save);Item("Load workspace",WorkspaceState.Load);Item("Export STL",ParametricVR.IO.ExportManager.ExportSelectedStl);
                    Item("Export STEP",ParametricVR.IO.ExportManager.ExportSelectedStep);Item("Backend URL",()=>MainMenuPanel.Instance?.ConfigureServer());Item("Check backend",()=>MainMenuPanel.Instance?.PingServer());
                    Item("Recenter",()=>FindFirstObjectByType<WorkspaceLayout>()?.Recenter());Item("Pin / float",()=>_anchor.Toggle());Item("Controls",()=>AppStatus.Set("Right stick: hold, flick, release for quick tools. Left stick click: palette. Trigger: select/edit. Grip: move/turn. X/Y: undo/redo. Hold A: speak."));break;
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
            if(_state==null)return;var m=ParametricModel.Selected;
            var unit=DisplayUnits.LengthUnit;
            if(_units!=null&&!ReferenceEquals(unit,_shownUnit)){_shownUnit=unit;_units.Caption="Units · "+unit;}
            int scale=Mathf.RoundToInt(WorkspaceState.ViewScale*100);
            int flags=(m!=null&&m.IsCurrent?1:0)|(m!=null&&m.IsLocked?2:0)|(AssemblySystem.IsSimulating?4:0);
            string name=m==null?null:m.DisplayName;
            if(m==_shownModel&&ReferenceEquals(name,_shownName)&&scale==_shownScale&&flags==_shownFlags)return;
            _shownModel=m;_shownName=name;_shownScale=scale;_shownFlags=flags;
            _state.text=$"View {WorkspaceState.ViewScale:0.##}x | "+(m==null?"Select a part":m.DisplayName+(m.IsCurrent?"":" — CAD rebuild pending")+(m.IsLocked?" [anchored]":""))+
                (AssemblySystem.IsSimulating?" | contact preview running":"");
        }
        /// <summary>
        /// Backend round trips run on the always-active BackendClient: hiding the
        /// palette deactivates this object, which silently killed its coroutines mid-request.
        /// </summary>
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
        static IEnumerator Duplicate()
        {
            var model=ParametricModel.Selected;if(model==null)yield break;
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
                if(copy!=null&&source!=null){copy.transform.SetPositionAndRotation(source.transform.position+source.transform.right*.06f,source.transform.rotation);copy.GroupId="";}
            }
            else
            {
                WorkspaceHistory.Record();var snapshot=WorkspaceState.Capture();
                var source=System.Array.Find(snapshot.models,m=>m.id==model.InstanceId);source.id=System.Guid.NewGuid().ToString("N");
                source.position+=Vector3.right*.06f;var duplicate=ParametricModel.Restore(source);duplicate.Select();
            }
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
