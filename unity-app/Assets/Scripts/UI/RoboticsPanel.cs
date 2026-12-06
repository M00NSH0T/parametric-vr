using System;
using System.Collections;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.UI
{
    [Serializable] class SegmentInput {public MeshData mesh;}
    [Serializable] class SegmentPart {public string name,role;public float[] center,axis;public float confidence;public MeshData mesh;}
    [Serializable] class SegmentResult {public SegmentPart[] components;public bool can_decouple,requires_review;public string message;}
    [Serializable] class SplitInput {public MeshData mesh;public BoundaryPlane plane;}
    public class RoboticsPanel : MonoBehaviour
    {
        public static RoboticsPanel Instance;
        GameObject _content;TextMesh _info;SegmentResult _parts;ParametricModel _source;int _revision,_part;
        string _gearFirst;float _ratio=2;bool _ratioOverride;static bool _pickPivot;bool _busy;
        float _cutOffsetMM=-2;
        public bool Busy=>_busy;
        public string AIReviewState=>Newtonsoft.Json.JsonConvert.SerializeObject(new{source_id=_source?.InstanceId,source_revision=_revision,can_decouple=_parts?.can_decouple,message=_parts?.message,
            components=_parts?.components.Select(p=>new{p.name,p.role,p.center,p.axis,p.confidence,vertices=p.mesh.vertices.Length/3,triangles=p.mesh.triangles.Length/3}).ToArray()});
        public void ReviewComponent(int index,string role,Vector3? axis=null,Vector3? pivot=null)
        {
            if(_parts==null||index<0||index>=_parts.components.Length)throw new ArgumentException("Infer motor components and choose a valid component index first");
            if(role!="housing"&&role!="rotor"&&role!="component")throw new ArgumentException("Unsupported component role");
            var part=_parts.components[index];part.role=role;
            if(axis.HasValue){if(axis.Value.sqrMagnitude<.1f)throw new ArgumentException("Axis must be nonzero");var v=axis.Value.normalized;part.axis=new[]{v.x,v.y,v.z};}
            if(pivot.HasValue){var v=pivot.Value;part.center=new[]{v.x,v.y,v.z};}
            _part=index;
        }
        public void AICommand(string action)
        {if(action=="infer")StartCoroutine(Infer());else if(action=="apply_reviewed")Apply();else if(action=="proxy")Proxy();else if(action=="cut")StartCoroutine(Cut());}
        void Awake(){Instance=this;}
        void Start()
        {
            _content=new GameObject("Robotic assembly controls");_content.transform.SetParent(transform,false);
            PanelDock.Register(_content);PanelDragHandle.Create(_content.transform,.345f);
            UI3D.Quad(_content.transform,new Vector3(0,-.085f,0),new Vector2(.54f,.87f),UI3D.PanelColor);
            UI3D.Label(_content.transform,new Vector3(-.25f,.31f,-.003f),"Robotic assemblies",10);
            Button(0,0,"Infer motor parts",()=>StartCoroutine(Infer()));Button(1,0,"Apply reviewed split",Apply);
            Button(0,1,"Next component",()=>{if(_parts!=null)_part=(_part+1)%_parts.components.Length;});Button(1,1,"Change role",()=>{if(_parts==null)return;var p=_parts.components[_part];p.role=p.role=="housing"?"rotor":p.role=="rotor"?"component":"housing";});
            Button(0,2,"Shaft proxy",Proxy);Button(1,2,"Pick pivot / axis",()=>{_pickPivot=true;AppStatus.Set("Select an end face: its center hit and normal define the joint pivot/axis");});
            Button(0,3,"Revolute faces",()=>AssemblySystem.BeginMate("revolute"));Button(1,3,"Slider faces",()=>AssemblySystem.BeginMate("slider"));
            Button(0,4,"Rotary motor",()=>Drive("motor"));Button(1,4,"Servo",()=>Drive("servo"));
            Button(0,5,"Linear actuator",()=>Drive("linear"));Button(1,5,"Drive off",()=>Drive("off"));
            Button(0,6,"Target +",()=>{var link=AssemblySystem.Driven(ParametricModel.Selected);if(link!=null)link.target+=link.kind=="slider"?.005f:15;});
            Button(1,6,"Reverse / target -",()=>{var link=AssemblySystem.Driven(ParametricModel.Selected);if(link!=null)link.target=-link.target;});
            Button(0,7,"Effort x10",()=>{var link=AssemblySystem.Driven(ParametricModel.Selected);if(link!=null)link.effort=link.effort>=5?.005f:link.effort*10;});
            Button(1,7,"Gear ratio",()=>{_ratio=_ratio>=4?.5f:_ratio+.5f;_ratioOverride=true;});
            Button(0,8,"Couple two shafts",Couple);Button(1,8,"Run / pause",AssemblySystem.StartSimulation);
            Button(0,9,"Split at pivot plane",()=>StartCoroutine(Cut()));Button(1,9,"Cut offset mm",()=>SpatialKeyboard.Open("Offset from pivot plane (mm)",_cutOffsetMM.ToString(System.Globalization.CultureInfo.InvariantCulture),text=>{if(float.TryParse(text,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float offset)&&float.IsFinite(offset))_cutOffsetMM=offset;}));
            Button(0,10,"Stroke +",()=>{var link=AssemblySystem.Driven(ParametricModel.Selected);if(link!=null&&link.kind=="slider")link.stroke=link.stroke>=.20f?.05f:link.stroke+.05f;});
            Button(1,10,"Density kg/m³",()=>SpatialKeyboard.Open("Part density in kg/m³","1250",text=>{if(float.TryParse(text,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float density)&&float.IsFinite(density)&&density>=1&&density<=25000){AssemblySystem.StopSimulation();WorkspaceHistory.Record();if(ParametricModel.Selected!=null)ParametricModel.Selected.DensityKgM3=density;}}));
            Button(0,11,"Reset simulation",AssemblySystem.ResetSimulation);
            Button(1,11,"Record motion CSV",RobotDrives.ToggleRecording);
            _info=UI3D.Label(_content.transform,new Vector3(-.25f,-.325f,-.003f),"",6);_content.SetActive(false);
        }
        void Button(int column,int row,string text,Action action)=>UI3D.Button(_content.transform,new Vector3(column==0?-.13f:.13f,.26f-row*.046f,-.004f),new Vector2(.246f,.037f),text,action);
        public void Toggle(){PanelDock.Toggle(_content);}
        void Update()
        {
            if(_info==null||!_content.activeSelf)return;
            var model=ParametricModel.Selected;var link=AssemblySystem.Driven(model);
            string text=$"External gear ratio B/A {_ratio:0.#}\n";
            if(_parts!=null&&_parts.components.Length>0){var p=_parts.components[_part];text+=$"Review {_part+1}/{_parts.components.Length}: {p.role}\nAxis ({p.axis[0]:0.#},{p.axis[1]:0.#},{p.axis[2]:0.#}) | confidence {p.confidence:0.00}\n";}
            if(link!=null)
            {
                string units=link.kind=="slider"?"m":link.drive=="servo"?"deg":"rpm";
                text+=$"{link.drive}: target {link.target:0.###} {units}\nEffort cap {link.effort:0.###} {(link.kind=="slider"?"N":"N m")}\n";
                var hinge=model.GetComponent<HingeJoint>();if(hinge!=null)text+=$"Position {RobotDrives.Position(link):0.#}° | speed {hinge.velocity/6:0.#} rpm\n";
            }
            else text+="Select a driven rotor or slider.\n";
            _info.text=text+"Drive ratings are assumptions.\nIdeal joints/ratios; coarse voxel contacts.";
        }
        IEnumerator Infer()
        {
            if(_busy)yield break;var model=ParametricModel.Selected;if(model==null){AppStatus.Set("Select an imported motor");yield break;}
            _busy=true;_parts=null;_source=model;_revision=model.Revision;_part=0;
            yield return ServiceClient.Call<SegmentResult>("POST","/robotics/segment",new SegmentInput{mesh=MeshData.FromMesh(model.GeometryMesh())},r=>{_parts=r;AppStatus.Set(r.message);});_busy=false;
        }
        void Apply()
        {
            if(_parts==null||_source==null||_source.Revision!=_revision){AppStatus.Set("Infer the current motor geometry first");return;}
            if(!_parts.can_decouple){AppStatus.Set("Fused mesh: provide parts or use an explicit shaft proxy");return;}
            if(_parts.components.Count(p=>p.role=="housing")!=1||_parts.components.Count(p=>p.role=="rotor")!=1){AppStatus.Set("Review roles: choose exactly one housing and one rotor");return;}
            AssemblySystem.StopSimulation();WorkspaceHistory.Record();ParametricModel housing=null,rotor=null;
            foreach(var component in _parts.components)
            {
                var go=new GameObject(component.name);go.transform.SetParent(WorkspaceState.Models,false);go.transform.SetPositionAndRotation(_source.transform.position,_source.transform.rotation);
                var model=go.AddComponent<ParametricModel>();model.DisplayName=component.name;model.ComponentRole=component.role;
                model.DensityKgM3=_source.DensityKgM3;model.ScaleCalibrated=_source.ScaleCalibrated;
                model.Provenance=_source.Provenance+" | reviewed disconnected mesh component";model.JointAxis=Vector(component.axis);model.JointPivot=Vector(component.center);
                model.SetImportedMesh(component.mesh.ToMesh());model.IsLocked=component.role=="housing";
                if(component.role=="housing")housing=model;if(component.role=="rotor")rotor=model;
            }
            AssemblySystem.Invalidate(_source);_source.gameObject.SetActive(false);Destroy(_source.gameObject);
            var worldPivot=rotor.transform.TransformPoint(rotor.JointPivot);
            AssemblySystem.AddLink(new MateData{a=rotor.InstanceId,b=housing.InstanceId,kind="revolute",anchorA=rotor.JointPivot,
                anchorB=housing.transform.InverseTransformPoint(worldPivot),axisA=rotor.JointAxis,axisB=housing.transform.InverseTransformDirection(rotor.transform.TransformDirection(rotor.JointAxis)),drive="off"});
            rotor.Select();_parts=null;AppStatus.Set("Reviewed rotor separated from anchored housing. Choose a drive and run physics.");
        }
        static Vector3 Vector(float[] v)=>new Vector3(v[0],v[1],v[2]);
        public static void PickPivot(ParametricModel model,Vector3 point,Vector3 normal)
        {
            if(!_pickPivot)return;WorkspaceHistory.Record();model.JointPivot=model.transform.InverseTransformPoint(point);model.JointAxis=model.transform.InverseTransformDirection(normal).normalized;
            if(Instance!=null&&Instance._parts!=null&&Instance._parts.can_decouple&&Instance._source==model)
            {
                var part=Instance._parts.components[Instance._part];part.center=new[]{model.JointPivot.x,model.JointPivot.y,model.JointPivot.z};part.axis=new[]{model.JointAxis.x,model.JointAxis.y,model.JointAxis.z};
            }
            var link=AssemblySystem.Driven(model);
            if(link!=null)
            {
                AssemblySystem.StopSimulation();link.anchorA=model.JointPivot;link.axisA=model.JointAxis;
                var target=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m.InstanceId==link.b);
                if(target!=null){link.anchorB=target.transform.InverseTransformPoint(point);link.axisB=target.transform.InverseTransformDirection(normal);}
            }
            model.ComponentRole="joint component";_pickPivot=false;AppStatus.Set("Joint pivot and axis set from the selected face");
        }
        IEnumerator Cut()
        {
            if(_busy)yield break;var model=ParametricModel.Selected;if(model==null)yield break;
            _busy=true;_parts=null;_source=model;_revision=model.Revision;_part=0;
            var point=model.JointPivot+model.JointAxis*(_cutOffsetMM*.001f);var normal=model.JointAxis;
            yield return ServiceClient.Call<SegmentResult>("POST","/robotics/split",new SplitInput{mesh=MeshData.FromMesh(model.GeometryMesh()),plane=new BoundaryPlane{point=new[]{point.x,point.y,point.z},normal=new[]{normal.x,normal.y,normal.z}}},r=>{_parts=r;AppStatus.Set(r.message);});
            _busy=false;
        }
        void Proxy()
        {
            var housing=ParametricModel.Selected;if(housing==null)return;AssemblySystem.StopSimulation();WorkspaceHistory.Record();
            var mesh=housing.GeometryMesh();var center=mesh.bounds.center;float length=Mathf.Max(.02f,mesh.bounds.size.magnitude*.8f);
            var shaft=ParametricModel.CreateLocal("cylinder",housing.transform.TransformPoint(center));shaft.SetParameter("diameter",Mathf.Max(2,mesh.bounds.size.MaxComponent()*100));shaft.SetParameter("height",length*1000);
            shaft.transform.rotation=housing.transform.rotation*Quaternion.FromToRotation(Vector3.up,housing.JointAxis);
            shaft.transform.position-=shaft.transform.up*length*.5f;shaft.ComponentRole="explicit shaft proxy";shaft.JointPivot=new Vector3(0,length*.5f,0);
            shaft.Provenance="User-added shaft proxy; no hidden rotor recovered";housing.IsLocked=true;
            AssemblySystem.AddLink(new MateData{a=shaft.InstanceId,b=housing.InstanceId,kind="revolute",anchorA=shaft.JointPivot,anchorB=center,axisA=Vector3.up,axisB=housing.JointAxis});
            shaft.Select();AppStatus.Set("Explicit shaft proxy added; review diameter, pivot and drive assumptions");
        }
        void Drive(string mode)
        {
            var link=AssemblySystem.Driven(ParametricModel.Selected);if(link==null){AppStatus.Set("Create a revolute or slider mate on the driven part first");return;}
            if((mode=="linear")!=(link.kind=="slider")&&mode!="off"){AppStatus.Set("Linear drives need a slider; motors/servos need a revolute joint");return;}
            WorkspaceHistory.Record();link.drive=mode;link.target=mode=="linear"?.01f:mode=="servo"?45:30;
        }
        void Couple()
        {
            var model=ParametricModel.Selected;if(model==null||AssemblySystem.Driven(model)==null){AppStatus.Set("Select a shaft with a revolute mate");return;}
            if(_gearFirst==null){_gearFirst=model.InstanceId;AppStatus.Set("Select the other revolute shaft, then Couple two shafts again");return;}
            if(_gearFirst==model.InstanceId){AppStatus.Set("Select a different shaft");return;}
            if(!_ratioOverride)
            {
                var first=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m.InstanceId==_gearFirst);
                if(first!=null)
                {
                    float Radius(ParametricModel part){float radius=0;foreach(var point in part.GeometryMesh().vertices)radius=Mathf.Max(radius,Vector3.ProjectOnPlane(point-part.JointPivot,part.JointAxis).magnitude);return radius;}
                    _ratio=first.Params.Get("teeth")!=null&&model.Params.Get("teeth")!=null?
                        (float)(model.Params.Get("teeth").value/first.Params.Get("teeth").value):Mathf.Clamp(Radius(model)/Mathf.Max(Radius(first),.00001f),.05f,20);
                }
            }
            RobotDrives.AddGear(_gearFirst,model.InstanceId,_ratio);_gearFirst=null;
            if(!_ratioOverride)AppStatus.Set("Gear ratio estimated from radial geometry: "+_ratio.ToString("0.###")+". Review tooth counts/pitch and override as needed.");
        }
        public static void CreateDemo()
        {
            AssemblySystem.StopSimulation();WorkspaceHistory.Record();bool previous=WorkspaceHistory.Restoring;WorkspaceHistory.Restoring=true;
            try
            {
                var origin=WorkspaceState.SpawnPoint();
                var housing=ParametricModel.CreateLocal("box",origin);housing.SetParameter("width",90);housing.SetParameter("depth",40);housing.SetParameter("height",12);housing.IsLocked=true;housing.DisplayName="Demo anchored motor mount";
                var a=ParametricModel.CreateLocal("spur_gear",origin+new Vector3(-.015f,.015f,0));a.DisplayName="Demo motor output";
                var b=ParametricModel.CreateLocal("spur_gear",origin+new Vector3(.015f,.015f,0));b.SetParameter("teeth",40);b.transform.rotation=Quaternion.Euler(0,4.5f,0);b.DisplayName="Demo geared output";
                foreach(var shaft in new[]{a,b})
                {
                    var pivot=new Vector3(0,.004f,0);var world=shaft.transform.TransformPoint(pivot);
                    AssemblySystem.AddLink(new MateData{a=shaft.InstanceId,b=housing.InstanceId,kind="revolute",anchorA=pivot,anchorB=housing.transform.InverseTransformPoint(world),axisA=Vector3.up,axisB=Vector3.up,
                        drive=shaft==a?"motor":"off",target=30,effort=.01f});
                }
                RobotDrives.AddGear(a.InstanceId,b.InstanceId,2);
                var arm=ParametricModel.CreateLocal("box",origin+new Vector3(.035f,.026f,0));arm.SetParameter("width",45);arm.SetParameter("depth",6);arm.SetParameter("height",6);arm.DisplayName="Demo crank arm";
                var anchor=arm.transform.position;
                AssemblySystem.AddLink(new MateData{a=arm.InstanceId,b=b.InstanceId,kind="fixed",anchorA=Vector3.zero,anchorB=b.transform.InverseTransformPoint(anchor),axisA=Vector3.up,axisB=Vector3.up});
                a.Select();AppStatus.Set("Motor / 2:1 gear / crank testbed ready. Run physics to power the mechanism.");
            }
            finally{WorkspaceHistory.Restoring=previous;}
        }
    }
}
