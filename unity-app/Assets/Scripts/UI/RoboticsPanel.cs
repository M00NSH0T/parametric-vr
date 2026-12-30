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
        /// <summary>A click on a part is wanted for a joint pivot.</summary>
        public static bool PickingPivot=>_pickPivot;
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
            UI3D.Label(_content.transform,new Vector3(-.25f,.31f,-.003f),"Mechanisms & robotics",10);
            var pages=new[]{"Joints","Drives","Simulate","Motor import"};
            for(int i=0;i<pages.Length;i++){string page=pages[i];_tabs[page]=UI3D.Button(_content.transform,new Vector3(-.2025f+i*.135f,.262f,-.004f),new Vector2(.128f,.036f),page,()=>ShowPage(page));}
            _info=UI3D.Label(_content.transform,new Vector3(-.25f,-.2f,-.003f),"",6);
            CameraFeed.AttachScreen(_content.transform,new Vector3(0,-.4f,-.004f),new Vector2(.28f,.21f));
            ShowPage("Joints");_content.SetActive(false);
        }
        readonly System.Collections.Generic.Dictionary<string,UIButton> _tabs=new System.Collections.Generic.Dictionary<string,UIButton>();
        GameObject _pageRoot;string _page="Joints";
        static MateData Link=>AssemblySystem.Driven(ParametricModel.Selected);
        static string F(float v)=>v.ToString("0.###",System.Globalization.CultureInfo.InvariantCulture);
        public void ShowPage(string page)
        {
            _page=page;foreach(var t in _tabs)t.Value.SetSelected(t.Key==page);
            if(_pageRoot!=null){_pageRoot.SetActive(false);Destroy(_pageRoot);}
            _pageRoot=new GameObject("Robotics "+page);_pageRoot.transform.SetParent(_content.transform,false);
            var link=Link;var model=ParametricModel.Selected;
            void B(int column,int row,string text,Action action)=>UI3D.Button(_pageRoot.transform,new Vector3(column==0?-.13f:.13f,.205f-row*.046f,-.004f),new Vector2(.246f,.037f),text,()=>{action();if(_pageRoot!=null)ShowPage(_page);});
            void Number(string title,float value,string unit,Action<float> set)=>DimensionNumpad.Prompt(title,value,unit,v=>{if(float.IsFinite(v))set(v);ShowPage(_page);});
            if(page=="Joints")
            {
                B(0,0,"Revolute (hinge)",()=>AssemblySystem.BeginMate("revolute"));B(1,0,"Slider",()=>AssemblySystem.BeginMate("slider"));
                B(0,1,"Suggest mates",AssemblySystem.BeginMate);B(1,1,"Release mates",AssemblySystem.RemoveSelectedMates);
                B(0,2,"Pick pivot / axis",()=>{_pickPivot=true;AppStatus.Set("Select an end face: its center hit and normal define the joint pivot/axis");});
                B(1,2,"Stroke · "+(link!=null&&link.kind=="slider"?F(link.stroke*1000)+" mm":"slider"),()=>{if(link==null||link.kind!="slider"){AppStatus.Set("Select a part with a slider mate");return;}Number("Slider travel (total)",link.stroke*1000,"mm",v=>{WorkspaceHistory.Record();link.stroke=Mathf.Clamp(v,1,2000)*.001f;});});
                B(0,3,"Couple two shafts",Couple);B(1,3,"Gear ratio · "+F(_ratio),()=>Number("Gear ratio B/A",_ratio,"count",v=>{_ratio=Mathf.Clamp(v,.05f,20);_ratioOverride=true;}));
                B(0,4,"Anchor / free",()=>{if(model==null)return;AssemblySystem.StopSimulation();WorkspaceHistory.Record();model.IsLocked=!model.IsLocked;AppStatus.Set(model.IsLocked?"Part anchored":"Part free");});
                B(1,4,"Run / pause",AssemblySystem.StartSimulation);
            }
            else if(page=="Drives")
            {
                B(0,0,"Rotary motor",()=>Drive("motor"));B(1,0,"Servo",()=>Drive("servo"));
                B(0,1,"Rotor thrust (prop)",()=>Drive("thrust"));B(1,1,"Linear actuator",()=>Drive("linear"));
                B(0,2,"Air cylinder",()=>Drive("pneumatic"));B(1,2,"Drive off",()=>Drive("off"));
                string unit=DriveUnit(link);
                B(0,3,"Target · "+(link!=null?F(link.target)+" "+unit:"—"),()=>{if(link==null){AppStatus.Set("Select a part joined by a mate first (Joints page), then give it a drive");return;}Number("Drive target ("+unit+")",link.target,unit,v=>{WorkspaceHistory.Record();link.target=v;});});
                B(1,3,"Reverse",()=>{if(link==null){AppStatus.Set("Select a part joined by a mate first (Joints page), then give it a drive");return;}WorkspaceHistory.Record();link.target=-link.target;AppStatus.Set("Drive reversed: target "+F(link.target)+" "+unit);ShowPage(_page);});
                string effort=EffortLabel(link);
                B(0,4,effort+" · "+(link!=null?EffortValue(link):"—"),()=>{if(link==null){AppStatus.Set("Select a part joined by a mate first (Joints page), then give it a drive");return;}bool bore=link.drive=="pneumatic";Number(effort,bore?link.effort*1000:link.effort,bore?"mm":link.drive=="thrust"||link.kind=="slider"?"N":"N m",v=>{WorkspaceHistory.Record();link.effort=bore?Mathf.Clamp(v,2,500)*.001f:Mathf.Clamp(v,.0001f,10000);});});
                B(1,4,"Run / pause",AssemblySystem.StartSimulation);
            }
            else if(page=="Simulate")
            {
                B(0,0,AssemblySystem.IsSimulating?"Pause physics":"Run physics",AssemblySystem.StartSimulation);B(1,0,"Reset to start",AssemblySystem.ResetSimulation);
                B(0,1,"Gravity · "+(AssemblySystem.Gravity?"on":"off"),()=>{AssemblySystem.StopSimulation();AssemblySystem.Gravity=!AssemblySystem.Gravity;AppStatus.Set("Gravity "+(AssemblySystem.Gravity?"on":"off"));});
                B(1,1,VehicleControl.Active?"End test drive":"Test drive / fly",()=>{if(VehicleControl.Active)VehicleControl.End();else{if(!AssemblySystem.IsSimulating)AssemblySystem.StartSimulation();VehicleControl.Begin();}});
                B(0,2,"Mated parts collide · "+(AssemblySystem.MechanismContacts?"on":"off"),()=>{AssemblySystem.StopSimulation();AssemblySystem.MechanismContacts=!AssemblySystem.MechanismContacts;AppStatus.Set(AssemblySystem.MechanismContacts?"Parts joined by mates now collide (cams, latches)":"Parts joined by mates pass through each other (linkages, wheels)");});
                B(1,2,"Contact · "+(model!=null?model.CollisionShape:"—"),()=>{if(model!=null)AssemblySystem.SetCollisionShape(model,model.CollisionShape=="auto"?"convex":model.CollisionShape=="convex"?"voxel":"auto");});
                B(0,3,"Density · "+(model!=null?F(model.DensityKgM3):"—")+" kg/m³",()=>{if(model==null)return;Number("Part density (kg/m³)",model.DensityKgM3,"count",v=>{if(v<1||v>25000)return;AssemblySystem.StopSimulation();WorkspaceHistory.Record();model.DensityKgM3=v;});});
                B(1,3,"Record motion CSV",RobotDrives.ToggleRecording);
                B(0,4,"Motor playground",CreateDemo);
                B(1,4,CameraFeed.Active?"Camera view · off":"Camera view (selected)",()=>CameraFeed.Toggle(CameraFeed.Active?CameraFeed.Source:model));
            }
            else
            {
                B(0,0,"Infer motor parts",()=>StartCoroutine(Infer()));B(1,0,"Apply reviewed split",Apply);
                B(0,1,"Next component",()=>{if(_parts==null||_parts.components.Length==0){AppStatus.Set("Press Infer motor parts first");return;}_part=(_part+1)%_parts.components.Length;AppStatus.Set("Reviewing component "+(_part+1)+" of "+_parts.components.Length+": "+_parts.components[_part].role);});B(1,1,"Change role",()=>{if(_parts==null||_parts.components.Length==0){AppStatus.Set("Press Infer motor parts first");return;}var p=_parts.components[_part];p.role=p.role=="housing"?"rotor":p.role=="rotor"?"component":"housing";AppStatus.Set("Component "+(_part+1)+" is now the "+p.role);});
                B(0,2,"Shaft proxy",Proxy);B(1,2,"Pick pivot / axis",()=>{_pickPivot=true;AppStatus.Set("Select an end face: its center hit and normal define the joint pivot/axis");});
                B(0,3,"Split at pivot plane",()=>StartCoroutine(Cut()));B(1,3,"Cut offset · "+F(_cutOffsetMM)+" mm",()=>Number("Offset from pivot plane",_cutOffsetMM,"mm",v=>_cutOffsetMM=v));
            }
        }
        static string DriveUnit(MateData link)=>link==null?"":link.drive=="servo"?"deg":link.drive=="thrust"?"% throttle":link.drive=="pneumatic"?"kPa":link.kind=="slider"?"m":"rpm";
        static string EffortLabel(MateData link)=>link==null?"Effort":link.drive=="pneumatic"?"Bore":link.drive=="thrust"?"Max thrust":link.kind=="slider"?"Max force":"Max torque";
        static string EffortValue(MateData link)=>link.drive=="pneumatic"?F(link.effort*1000)+" mm":link.drive=="thrust"||link.kind=="slider"?F(link.effort)+" N":F(link.effort)+" N m";
        public void Toggle(){PanelDock.Toggle(_content);if(_content.activeSelf)ShowPage(_page);}
        public void Show(string page){if(!_content.activeSelf)PanelDock.Toggle(_content);ShowPage(page);}
        ParametricModel _shownSelection;bool _shownSimulating,_shownVehicle;
        void Update()
        {
            if(_info==null||!_content.activeSelf)return;
            var model=ParametricModel.Selected;var link=AssemblySystem.Driven(model);
            string text=$"External gear ratio B/A {_ratio:0.#}\n";
            if(_parts!=null&&_parts.components.Length>0){var p=_parts.components[_part];text+=$"Review {_part+1}/{_parts.components.Length}: {p.role}\nAxis ({p.axis[0]:0.#},{p.axis[1]:0.#},{p.axis[2]:0.#}) | confidence {p.confidence:0.00}\n";}
            if(link!=null)
            {
                text+=$"{link.kind} · {link.drive}: target {link.target:0.###} {DriveUnit(link)} · {EffortLabel(link)} {EffortValue(link)}\n";
                if(link.drive=="pneumatic")text+=$"Static piston force {link.target*1000*RobotDrives.PneumaticArea(link):0.#} N (pressure × bore area)\n";
                var hinge=link.joint as HingeJoint;if(hinge!=null&&AssemblySystem.IsSimulating)text+=$"Position {RobotDrives.Position(link):0.#}° | speed {hinge.velocity/6:0.#} rpm\n";
                if(link.kind=="slider"&&AssemblySystem.IsSimulating)text+=$"Slider position {RobotDrives.SliderPosition(link)*1000:0.#} mm of ±{link.stroke*500:0.#} mm\n";
            }
            else text+="Select a driven rotor or slider.\n";
            if(VehicleControl.Active)text+="Test drive: "+VehicleControl.Status+"\n";
            _info.text=text+"Drive ratings are assumptions. Ideal joints/ratios;\ncoarse contacts. Mated parts collide: "+(AssemblySystem.MechanismContacts?"yes":"no");
            if(_shownSelection!=ParametricModel.Selected||_shownSimulating!=AssemblySystem.IsSimulating||_shownVehicle!=VehicleControl.Active){_shownSelection=ParametricModel.Selected;_shownSimulating=AssemblySystem.IsSimulating;_shownVehicle=VehicleControl.Active;ShowPage(_page);}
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
            bool sliderMode=mode=="linear"||mode=="pneumatic";
            // A part may carry several joints (piston: wrist pin and slider); the drive picks its kind.
            var link=AssemblySystem.Driven(ParametricModel.Selected,mode);
            if(link==null){AppStatus.Set(mode=="off"?"Create a revolute or slider mate on the driven part first":sliderMode?"Linear / air drives need a slider mate on this part (piston in a bore)":"Motors, servos and rotors need a revolute mate on this part");return;}
            WorkspaceHistory.Record();link.drive=mode;
            switch(mode)
            {
                case "linear":link.target=.01f;break;
                case "servo":case "motor":
                {
                    // Use the library rating of the motor/servo this joint turns on (assumed values).
                    var parts=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
                    var hw=parts.FirstOrDefault(p=>(p.InstanceId==link.b||p.InstanceId==link.a)&&p.OutputType==(mode=="servo"?"servo":"dc_gearmotor"));
                    link.target=mode=="servo"?45:hw!=null&&hw.RatedRpm>0?hw.RatedRpm:30;
                    if(hw!=null&&hw.RatedTorqueNm>0){link.effort=hw.RatedTorqueNm;AppStatus.Set($"{mode} drive from {hw.DisplayName} rating (assumed): {(mode=="servo"?"":link.target.ToString("0")+" rpm, ")}{link.effort:0.###} N m");}
                    break;
                }
                case "thrust":link.target=0;if(link.effort<.5f)link.effort=5;AppStatus.Set("Rotor thrust: set max thrust per rotor, then Simulate › Test drive / fly");break;
                case "pneumatic":link.target=400;link.effort=RobotDrives.AutoBore(ParametricModel.Selected);
                    AppStatus.Set($"Air cylinder: 400 kPa on a {link.effort*1000:0.#} mm bore = {link.target*1000*RobotDrives.PneumaticArea(link):0.#} N static force");break;
            }
        }
        void Couple()
        {
            var model=ParametricModel.Selected;if(model==null||AssemblySystem.Driven(model,"motor")==null){AppStatus.Set("Select a shaft with a revolute mate");return;}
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
