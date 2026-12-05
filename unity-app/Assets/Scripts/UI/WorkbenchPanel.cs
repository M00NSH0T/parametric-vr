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
        void Start()
        {
            PanelDragHandle.Create(transform,.13f);
            UI3D.Quad(transform,new Vector3(0,-.07f,0),new Vector2(.96f,.40f),UI3D.PanelColor);
            UI3D.Label(transform,new Vector3(-.45f,.097f,-.003f),"Spatial workbench",9);
            Button(0,0,"Push / pull",()=>{DirectEditHandles.Enabled=!DirectEditHandles.Enabled;AppStatus.Set(DirectEditHandles.Enabled?"Drag an amber dimension grip in the part's own frame":"Object handling");});
            Button(1,0,"Undo",WorkspaceHistory.Undo);Button(2,0,"Redo",WorkspaceHistory.Redo);
            Button(3,0,"Duplicate",()=>StartCoroutine(Duplicate()));Button(4,0,"View 1:1",WorkspaceState.ResetView);
            Button(5,0,"Help",()=>AppStatus.Set("Grip: move/turn. Empty left grip: move space; both empty grips: magnify. X/Y: undo/redo. A: speak. Amber grips: dimensions."));
            Button(0,1,"Mate faces",AssemblySystem.BeginMate);Button(1,1,"Release mate",AssemblySystem.RemoveSelectedMates);
            Button(2,1,"Anchor / free",()=>{var m=ParametricModel.Selected;if(m==null)return;AssemblySystem.StopSimulation();WorkspaceHistory.Record();m.IsLocked=!m.IsLocked;AppStatus.Set(m.IsLocked?"Part anchored":"Part free");});
            Button(3,1,"Physics",AssemblySystem.StartSimulation);Button(4,1,"Save",WorkspaceState.Save);Button(5,1,"Load",WorkspaceState.Load);
            Button(0,2,"Box",()=>ParametricModel.CreateLocal("box",WorkspaceState.SpawnPoint()));
            Button(1,2,"Cylinder",()=>ParametricModel.CreateLocal("cylinder",WorkspaceState.SpawnPoint()));
            Button(2,2,"Tube",()=>ParametricModel.CreateLocal("tube",WorkspaceState.SpawnPoint()));
            Button(3,2,"Retry CAD",()=>ParametricModel.Selected?.RequestRegeneration());
            Button(4,2,"Engineering",()=>EngineeringPanel.Instance?.Toggle());Button(5,2,"Camera",()=>AcquisitionPanel.Instance?.Toggle());
            Button(0,3,"Robotics",()=>RoboticsPanel.Instance?.Toggle());
            Button(1,3,"Motor demo",RoboticsPanel.CreateDemo);
            Button(2,3,"Gravity",()=>{AssemblySystem.StopSimulation();AssemblySystem.Gravity=!AssemblySystem.Gravity;AppStatus.Set(AssemblySystem.Gravity?"Gravity enabled for next simulation":"Gravity disabled");});
            Button(3,3,"Materialize CAD",()=>StartCoroutine(Materialize()));
            Button(4,3,"Group",()=>SpatialSelection.Group());
            Button(5,3,"Multi select",()=>{SpatialSelection.Multi=!SpatialSelection.Multi;AppStatus.Set(SpatialSelection.Multi?"Multi-select: touch parts with trigger":"Single selection");});
            _state=UI3D.Label(transform,new Vector3(-.45f,-.155f,-.003f),"",7);
            _feedback=UI3D.Label(transform,new Vector3(-.45f,-.205f,-.003f),"Grip to move and turn; enable Push / pull for dimension grips.",7);
            AppStatus.Changed+=Feedback;
        }
        void Feedback(string message)
        {
            if(_feedback==null)return;var text="";int width=0;
            foreach(var word in message.Split(' ')){if(width+word.Length>105){text+="\n";width=0;}text+=word+" ";width+=word.Length+1;}_feedback.text=text;
        }
        void OnDestroy(){AppStatus.Changed-=Feedback;}
        void Button(int column,int row,string label,System.Action action)
        {UI3D.Button(transform,new Vector3(-.392f+column*.157f,.049f-row*.048f,-.004f),new Vector2(.148f,.039f),label,action);}
        void Update()
        {
            if(_state==null)return;var m=ParametricModel.Selected;
            _state.text=$"View {WorkspaceState.ViewScale:0.##}x | "+(m==null?"Select a part":m.DisplayName+(m.IsCurrent?"":" — CAD rebuild pending")+(m.IsLocked?" [anchored]":""))+
                (AssemblySystem.IsSimulating?" | contact preview running":"");
        }
        IEnumerator Duplicate()
        {
            var model=ParametricModel.Selected;if(model==null)yield break;
            if(!model.IsCurrent){AppStatus.Set("Wait for CAD regeneration");yield break;}
            if(model.IsRemote)
            {
                // Clone backend identity so editing a duplicate cannot alter the original's STEP.
                string body="{\"values\":"+ValuesJson(model)+"}";
                using var request=new UnityEngine.Networking.UnityWebRequest(BackendClient.Instance.baseUrl+"/models/"+model.RemoteId+"/clone","POST");
                request.uploadHandler=new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));request.SetRequestHeader("Content-Type","application/json");
                request.downloadHandler=new UnityEngine.Networking.DownloadHandlerBuffer();request.timeout=120;yield return request.SendWebRequest();
                if(request.result!=UnityEngine.Networking.UnityWebRequest.Result.Success){AppStatus.Set("Duplicate failed: "+request.error);yield break;}
                yield return BackendClient.Instance.SpawnRemoteModel(JsonUtility.FromJson<ModelResponse>(request.downloadHandler.text));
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
            foreach(var p in model.Params.parameters){if(builder.Length>1)builder.Append(',');builder.Append('"').Append(p.name).Append("\":").Append(p.value.ToString(System.Globalization.CultureInfo.InvariantCulture));}
            return builder.Append('}').ToString();
        }
        IEnumerator Materialize()
        {
            var model=ParametricModel.Selected;if(model==null||model.IsRemote)yield break;
            if(string.IsNullOrEmpty(model.TemplateId)){AppStatus.Set("Imported meshes need reconstruction or CAD remodeling for STEP");yield break;}
            string request=LocalCadRequest.For(model);int revision=model.Revision;
            if(request==null){AppStatus.Set("This local template has no exact-solid adapter yet");yield break;}
            using var req=new UnityEngine.Networking.UnityWebRequest(BackendClient.Instance.baseUrl+"/models/local","POST");
            req.uploadHandler=new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(request));req.downloadHandler=new UnityEngine.Networking.DownloadHandlerBuffer();req.SetRequestHeader("Content-Type","application/json");req.timeout=120;
            yield return req.SendWebRequest();
            if(req.result!=UnityEngine.Networking.UnityWebRequest.Result.Success){AppStatus.Set("CAD conversion failed: "+req.downloadHandler.text);yield break;}
            yield return BackendClient.Instance.ReplaceLocalWithCad(model,JsonUtility.FromJson<ModelResponse>(req.downloadHandler.text),revision);
        }
    }
}
