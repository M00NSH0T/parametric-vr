using System;
using System.Collections;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.UI
{
    [Serializable] public class CadOperationRequest
    {
        public string operation,plane="YZ",edges="vertical",keep_side="negative";public bool linked,internalThread,left_hand;
        public float offset_mm,radius_mm=1,angle_deg=3,diameter_mm=8,pitch_mm=1.25f,length_mm=12;
    }
    [Serializable] public class CadCurveRequest
    {public string kind="helix";public float radius_mm=10,pitch_mm=5,turns=3,wire_diameter_mm=2,diameter_mm=8,length_mm=12;public bool left_hand;}
    public class CadToolsPanel : MonoBehaviour
    {
        public static CadToolsPanel Instance;public bool Busy{get;private set;}
        public bool LastSucceeded{get;private set;}public string LastError{get;private set;}
        GameObject _content,_page;TextMesh _status;string _tab="Finish";
        int _unitRevision=-1;
        readonly System.Collections.Generic.Dictionary<string,UIButton> _tabs=new System.Collections.Generic.Dictionary<string,UIButton>();
        public CadOperationRequest Settings=new CadOperationRequest();public CadCurveRequest Curve=new CadCurveRequest();
        void Awake(){Instance=this;}
        void Start()
        {
            _content=new GameObject("CAD feature tools");_content.transform.SetParent(transform,false);PanelDock.Register(_content);PanelDragHandle.Create(_content.transform,.29f);
            UI3D.Quad(_content.transform,Vector3.zero,new Vector2(.60f,.57f),UI3D.PanelColor);
            UI3D.Label(_content.transform,new Vector3(-.27f,.245f,-.003f),"CAD features",13);
            var pages=new[]{"Finish","Symmetry","Curves"};for(int i=0;i<3;i++){string page=pages[i];_tabs[page]=UI3D.Button(_content.transform,new Vector3(-.19f+i*.19f,.183f,-.006f),new Vector2(.18f,.04f),page,()=>ShowPage(page));}
            _status=UI3D.Label(_content.transform,new Vector3(-.27f,-.195f,-.003f),"Exact solid operations · source retained on failure",5.5f);
            ShowPage("Finish");_content.SetActive(false);
        }
        public void Toggle(){PanelDock.Toggle(_content);}
        public void ShowPage(string tab)
        {
            _tab=tab;_unitRevision=DisplayUnits.Revision;foreach(var t in _tabs)t.Value.SetSelected(t.Key==tab);
            if(_page!=null){_page.SetActive(false);Destroy(_page);}_page=new GameObject("CAD "+tab);_page.transform.SetParent(_content.transform,false);
            int n=0;void Item(string caption,Action action){int i=n++;UI3D.Button(_page.transform,new Vector3(-.143f+(i%2)*.286f,.105f-(i/2)*.065f,-.006f),new Vector2(.27f,.053f),caption,action);}
            void Number(string title,float value,string unit,Action<float> set)
            {string display=DisplayUnits.For(unit);DimensionNumpad.Prompt(title,(float)DisplayUnits.Convert(value,unit,display),display,v=>{set((float)DisplayUnits.Convert(v,display,unit));ShowPage(_tab);});}
            if(tab=="Finish")
            {
                Item("Round edges",()=>Apply("fillet"));Item("Bevel edges",()=>Apply("chamfer"));
                Item("Radius / bevel · "+UnitsUtil.Format(Settings.radius_mm,"mm"),()=>Number("Edge radius / bevel",Settings.radius_mm,"mm",v=>Settings.radius_mm=v));
                Item("Edges · "+Settings.edges,()=>{Settings.edges=Settings.edges=="vertical"?"top":Settings.edges=="top"?"bottom":Settings.edges=="bottom"?"all":"vertical";ShowPage(_tab);});
                Item("Taper walls",()=>Apply("taper"));Item("Angle · "+Settings.angle_deg+"°",()=>Number("Taper angle",Settings.angle_deg,"deg",v=>Settings.angle_deg=v));
                Item("Thread selected",()=>Apply("thread"));Item("Thread settings",()=>ShowPage("Curves"));
            }
            else if(tab=="Symmetry")
            {
                Item("Mirror copy",()=>{Settings.linked=false;Apply("mirror");});Item("Linked symmetry",()=>{Settings.linked=true;Apply("mirror");});
                Item("Plane · "+Settings.plane,()=>{Settings.plane=Settings.plane=="YZ"?"XZ":Settings.plane=="XZ"?"XY":"YZ";ShowPage(_tab);});
                Item("Offset · "+UnitsUtil.Format(Settings.offset_mm,"mm"),()=>Number("Mirror plane offset",Settings.offset_mm,"mm",v=>Settings.offset_mm=v));
                Item("Disable symmetry",DisableSymmetry);Item("All feature values",ParameterPanel.ToggleAdvanced);
                Item("Keep side · "+Settings.keep_side,()=>{Settings.keep_side=Settings.keep_side=="negative"?"positive":"negative";ShowPage(_tab);});
            }
            else
            {
                Item("Helix / spring",()=>CreateCurve("helix"));Item("Planar spiral",()=>CreateCurve("spiral"));
                Item("Printable thread",()=>CreateCurve("thread"));Item("Diameter · "+UnitsUtil.Format(Settings.diameter_mm,"mm"),()=>Number("Thread diameter",Settings.diameter_mm,"mm",v=>{Settings.diameter_mm=v;Curve.diameter_mm=v;}));
                Item("Pitch · "+UnitsUtil.Format(Curve.pitch_mm,"mm"),()=>Number("Pitch / turn spacing",Curve.pitch_mm,"mm",v=>{Curve.pitch_mm=v;Settings.pitch_mm=v;}));
                Item("Turns · "+Curve.turns,()=>Number("Spiral / helix turns",Curve.turns,"count",v=>Curve.turns=v));
                Item("Radius · "+UnitsUtil.Format(Curve.radius_mm,"mm"),()=>Number("Helix / spiral radius",Curve.radius_mm,"mm",v=>Curve.radius_mm=v));
                Item("Wire · "+UnitsUtil.Format(Curve.wire_diameter_mm,"mm"),()=>Number("Wire diameter",Curve.wire_diameter_mm,"mm",v=>Curve.wire_diameter_mm=v));
            }
        }
        void Update(){if(_content!=null&&_content.activeSelf&&_unitRevision!=DisplayUnits.Revision)ShowPage(_tab);if(_status!=null&&_content.activeSelf)_status.text=Busy?"Building exact CAD…\nThe current design is retained until success.":_tab=="Symmetry"?"Planes use part-local axes. Linked symmetry regenerates\nfrom source dimensions; disabling removes the reflection.":_tab=="Curves"?"Thread uses diameter / pitch / length, no ISO fit class.\nCurve and feature values remain editable on the result.":"Edge scope: vertical, top, bottom or all.\nTaper follows local height; geometry may limit the angle.";}
        public void Apply(string operation){if(!Busy){LastSucceeded=false;LastError=null;StartCoroutine(ApplyRoutine(operation));}}
        IEnumerator ApplyRoutine(string operation)
        {
            var model=ParametricModel.Selected;if(model==null){AppStatus.Set("Select an editable part first");yield break;}
            if(AssemblySystem.IsSimulating||model.IsLocked){AppStatus.Set("Pause physics and unlock the part first");yield break;}
            if(!model.IsCurrent){AppStatus.Set("Wait for the current CAD rebuild");yield break;}
            Busy=true;LastSucceeded=false;LastError=null;int revision=model.Revision;
            if(!model.IsRemote)
            {
                string body=LocalCadRequest.For(model);
                if(body==null){Busy=false;AppStatus.Set("Reference meshes need CAD remodeling before exact edge features");yield break;}
                ModelResponse converted=null;
                using(var request=new UnityEngine.Networking.UnityWebRequest(BackendClient.Instance.baseUrl+"/models/local","POST"))
                {
                    request.uploadHandler=new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));request.downloadHandler=new UnityEngine.Networking.DownloadHandlerBuffer();request.SetRequestHeader("Content-Type","application/json");request.timeout=120;yield return request.SendWebRequest();
                    if(request.result==UnityEngine.Networking.UnityWebRequest.Result.Success)converted=JsonUtility.FromJson<ModelResponse>(request.downloadHandler.text);else AppStatus.Set("Solid conversion failed: "+request.error);
                }
                if(converted==null){Busy=false;yield break;}
                yield return BackendClient.Instance.ReplaceLocalWithCad(model,converted,revision);model=ParametricModel.Selected;
                if(model==null||!model.IsRemote){Busy=false;yield break;}
            }
            revision=model.Revision;var settings=JsonUtility.FromJson<CadOperationRequest>(JsonUtility.ToJson(Settings));settings.operation=operation;
            // Unity is Y-up; backend CAD features use Z-up millimeters.
            settings.plane=Settings.plane=="XY"?"XZ":Settings.plane=="XZ"?"XY":"YZ";
            // OCCT glTF export followed by glTFast maps CAD (x,y,z) to
            // Unity (-x,z,-y). Plane offsets must follow the same mapping.
            if(Settings.plane=="XY"||Settings.plane=="YZ"){settings.offset_mm=-settings.offset_mm;settings.keep_side=Settings.keep_side=="negative"?"positive":"negative";}
            ModelResponse result=null;
            yield return ServiceClient.Call<ModelResponse>("POST","/cad/models/"+model.RemoteId+"/operations",new {operation=settings.operation,plane=settings.plane,offset_mm=settings.offset_mm,linked=settings.linked,keep_side=settings.keep_side,edges=settings.edges,radius_mm=settings.radius_mm,angle_deg=settings.angle_deg,diameter_mm=settings.diameter_mm,pitch_mm=settings.pitch_mm,length_mm=settings.length_mm,@internal=settings.internalThread,left_hand=settings.left_hand},r=>result=r,e=>LastError=e,180);
            if(result!=null&&model!=null&&model.Revision==revision)
            {
                if(operation=="mirror"&&!settings.linked){yield return BackendClient.Instance.SpawnRemoteModel(result);var copy=ParametricModel.Selected;if(copy!=null)copy.transform.SetPositionAndRotation(model.transform.position,model.transform.rotation);}
                else yield return BackendClient.Instance.ReplaceLocalWithCad(model,result,revision);
                LastSucceeded=ParametricModel.Selected!=null&&ParametricModel.Selected.RemoteId==result.model_id;
            }
            Busy=false;
        }
        public void CreateCurve(string kind){if(!Busy)StartCoroutine(CurveRoutine(kind));}
        IEnumerator CurveRoutine(string kind)
        {
            Busy=true;Curve.kind=kind;if(kind=="thread"){Curve.diameter_mm=Settings.diameter_mm;Curve.pitch_mm=Settings.pitch_mm;Curve.length_mm=Settings.length_mm;}
            ModelResponse result=null;yield return ServiceClient.Call<ModelResponse>("POST","/cad/curves",Curve,r=>result=r,null,180);
            if(result!=null)yield return BackendClient.Instance.SpawnRemoteModel(result);Busy=false;
        }
        public void DisableSymmetry()
        {
            var model=ParametricModel.Selected;if(model==null)return;
            var parameter=model.Params.parameters.FindLast(p=>p.label=="Mirror enabled");
            if(parameter==null){AppStatus.Set("This part has no linked mirror feature");return;}
            DimensionInput.TryApply(model,parameter.name,"0",out string message);AppStatus.Set(message);
        }
    }
}
