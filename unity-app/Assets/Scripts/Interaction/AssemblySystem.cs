using System;
using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Interaction
{
    [Serializable] public class MateData
    {
        public string a,b,kind;
        public Vector3 anchorA,anchorB,axisA,axisB;
        public string drive="off";
        public float target=30,effort=.05f,stroke=.05f;
        public float angleOffset;
        public Quaternion referenceRotation;
        public bool hasReference;
        /// <summary>This mate's physics joint while simulating. A part can carry several
        /// (a piston's wrist pin and its slider); drives act on their own joint.</summary>
        [NonSerialized] public Joint joint;
    }
    public class AssemblySystem : MonoBehaviour
    {
        public static bool IsSimulating {get;private set;}
        public static bool PickingMate;
        static readonly List<MateData> Mates=new List<MateData>();
        static ParametricModel _first;
        static Vector3 _point,_normal;
        static string _requestedKind="auto";
        public static bool Gravity;
        static WorkspaceSnapshot _simulationStart;
        public static MateData[] Capture() => Mates.Select(m=>{var copy=JsonUtility.FromJson<MateData>(JsonUtility.ToJson(m));if(IsSimulating)copy.angleOffset=RobotDrives.Position(m);return copy;}).ToArray();
        public static IEnumerable<MateData> Links => Mates;
        /// <summary>The part's drivable joint to show: one with a drive set, else its first revolute/slider.</summary>
        public static MateData Driven(ParametricModel model)=>model==null?null:Mates.Where(m=>m.a==model.InstanceId && (m.kind=="revolute"||m.kind=="slider")).OrderBy(m=>m.drive=="off"?1:0).FirstOrDefault();
        /// <summary>The joint a drive mode acts on: sliders take linear/air drives, revolutes motor/servo/thrust.</summary>
        public static MateData Driven(ParametricModel model,string mode)
        {
            if(model==null)return null;if(mode=="off")return Driven(model);
            string kind=mode=="linear"||mode=="pneumatic"?"slider":"revolute";
            return Mates.FirstOrDefault(m=>m.a==model.InstanceId&&m.kind==kind);
        }
        public static void AddLink(MateData mate){Mates.RemoveAll(m=>m.a==mate.a);Mates.Add(mate);}
        /// <summary>Add a mate beside the part's others (a screw is fixed to every part it clamps).</summary>
        public static void AddMate(MateData mate){Mates.RemoveAll(m=>m.a==mate.a&&m.b==mate.b);Mates.Add(mate);}
        /// <summary>Remove one mate (a part slid off the shaft it was mated to).</summary>
        public static void RemoveMate(MateData mate){Mates.Remove(mate);}
        public static void Restore(MateData[] mates) { Mates.Clear(); if(mates!=null) Mates.AddRange(mates); }
        public static void Invalidate(ParametricModel model)
        {
            RobotDrives.Invalidate(model.InstanceId);
            if(Mates.RemoveAll(m=>m.a==model.InstanceId || m.b==model.InstanceId)>0)
                AppStatus.Set("Geometry changed: affected mates removed; pick the mating faces again");
        }
        /// <summary>Mate (the tool, the Auto button, voice): with two parts selected, or one part beside another, the fit
        /// card lists the mates their shapes allow; otherwise surface picking.</summary>
        public static void BeginMate()
        {
            var selected=SpatialSelection.SelectedParts();
            if(selected.Length==1)
            {
                var one=selected[0];var near=one.GetWorldBounds();near.Expand(.1f);
                var nearest=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Where(m=>m!=one&&m.gameObject.activeInHierarchy&&near.Intersects(m.GetWorldBounds()))
                    .OrderBy(m=>Vector3.Distance(m.GetWorldBounds().ClosestPoint(one.GetWorldBounds().center),one.GetWorldBounds().center)).FirstOrDefault();
                if(nearest!=null)selected=new[]{one,nearest};
            }
            if(selected.Length==2&&!IsSimulating){PickingMate=false;_first=null;ParametricVR.UI.FitCard.Suggest(selected[0],selected[1]);return;}
            BeginMatePick("auto");
        }
        /// <summary>Surface-pick mating: the moving part's surface, then the target's.</summary>
        public static void BeginMatePick(string kind)=>BeginMate(kind);
        /// <summary>The last release snap (the fit card reads it).</summary>
        public static (ParametricModel moving,ParametricModel target,int frame) LastSnap;
        public static void BeginMate(string kind) { StopSimulation();DirectEditHandles.Enabled=false;_requestedKind=kind; PickingMate=true; _first=null; AppStatus.Set("Mate: select the moving part's surface, then the target surface"); }
        /// <summary>Every cylindrical surface the part's parameters describe, in the part's own frame:
        /// centre, axis, radius (part metres) and whether it is a hole (bore) or a pin (shaft).</summary>
        public static List<(Vector3 center,Vector3 axis,float radius,bool hole)> Cylinders(ParametricModel model)
        {
            var list=new List<(Vector3,Vector3,float,bool)>();
            var mesh=model!=null?model.GeometryMesh():null; if(mesh==null) return list;
            var bc=mesh.bounds.center;
            var p=model.Params;
            void Consider(Vector3 c,Vector3 ax,float r,bool isHole)
            {
                if(r<=0||ax.sqrMagnitude<1e-8f)return;list.Add((c,ax.normalized,r,isHole));
            }
            float D(ParameterDef d)=>UnitsUtil.ToMeters(d.value,d.unit);
            var inner=p.Get("inner_diameter")??p.Get("bore_diameter");
            if(inner!=null)Consider(bc,Vector3.up,D(inner)*.5f,true);
            var outer=p.Get("diameter")??p.Get("thread_diameter")??p.Get("base_diameter");
            if(outer!=null)Consider(bc,Vector3.up,D(outer)*.5f,false);
            // Hex shafts drive hex bores of their across-flats size.
            if(outer==null&&model.LibraryKind=="hex_shaft"&&p.Get("across_flats") is ParameterDef flats)Consider(bc,Vector3.up,D(flats)*.5f,false);
            // Output shaft standing on top (library brushless motor).
            var shaft=p.Get("shaft_diameter");var shaftLength=p.Get("shaft_length");
            // Library parts put the output shaft on the CAD origin (off-centre on servos and gearmotors).
            bool origin=!string.IsNullOrEmpty(model.LibraryKind);
            if(shaft!=null&&shaftLength!=null)Consider(new Vector3(origin?0:bc.x,mesh.bounds.max.y-D(shaftLength)*.5f,origin?0:bc.z),Vector3.up,D(shaft)*.5f,false);
            // Structured CAD holes and bosses (features.py) are vertical in CAD Z.
            foreach(var candidate in p.parameters.Where(v=>v.name.StartsWith("feature_")&&v.name.EndsWith("_diameter")))
            {
                var prefix=candidate.name.Substring(0,candidate.name.Length-"diameter".Length);
                bool boss=p.Get(prefix+"height")!=null;
                // A boss without a z value stands on top of the part (crank pins).
                float y=!boss?bc.y:p.Get(prefix+"z")!=null?p.Meters(prefix+"z")+p.Meters(prefix+"height")*.5f:mesh.bounds.max.y-p.Meters(prefix+"height")*.5f;
                Consider(new Vector3(-p.Meters(prefix+"x"),y,-p.Meters(prefix+"y")),Vector3.up,D(candidate)*.5f,!boss);
            }
            // Face-placed holes and pins (op3_hole_x ...), including bolt circles.
            foreach(var dia in p.parameters.Where(v=>v.name.StartsWith("op")&&(v.name.EndsWith("_hole_diameter")||v.name.EndsWith("_boss_diameter"))))
            {
                var prefix=dia.name.Substring(0,dia.name.Length-"diameter".Length);
                if(p.Get(prefix+"enabled") is ParameterDef on&&on.value<.5)continue;
                bool boss=prefix.EndsWith("_boss_");
                double V(string n,double fallback=0)=>p.Get(prefix+n)?.value??fallback;
                var n=new Vector3((float)V("nx"),(float)V("ny"),(float)V("nz",1));if(n.sqrMagnitude<1e-8f)continue;n.Normalize();
                var refAxis=Mathf.Abs(n.z)<.9f?new Vector3(0,0,1):new Vector3(1,0,0);
                var x0=Vector3.Cross(refAxis,n).normalized;var y0=Vector3.Cross(n,x0);
                int count=Mathf.Max(1,(int)Math.Round(V("count",1)));double pr=count>1?V("pattern_radius"):0,start=V("angle")*Mathf.Deg2Rad;
                // Same copies as cad_ops_runtime.symmetric_copies: repeat around the vertical axis
                // through (cx, cy), then mirror across x = cx and/or y = cy.
                var placements=new List<(Vector3 point,Vector3 normal)>();
                for(int i=0;i<count;i++)
                {
                    double a=start+2*Math.PI*i/count;
                    placements.Add((new Vector3((float)V("x"),(float)V("y"),(float)V("z"))+(x0*(float)Math.Cos(a)+y0*(float)Math.Sin(a))*(float)pr,n));
                }
                int repeat=Mathf.Max(1,(int)Math.Round(V("repeat",1)));int mirror=(int)Math.Round(V("mirror"));
                float cx=(float)V("cx"),cy=(float)V("cy");
                var copies=new List<(Vector3 point,Vector3 normal)>();
                for(int k=0;k<repeat;k++)
                {
                    var turn=Quaternion.AngleAxis(360f*k/repeat,Vector3.forward);var centre=new Vector3(cx,cy,0);
                    foreach(var (pt,dir) in placements)copies.Add((centre+turn*(pt-centre),turn*dir));
                }
                for(int flip=0;flip<2;flip++)if((mirror&(1<<flip))!=0)
                {
                    int existing=copies.Count;
                    for(int j=0;j<existing;j++)
                    {
                        var (pt,dir)=copies[j];
                        if(flip==0){pt.x=2*cx-pt.x;dir.x=-dir.x;}else{pt.y=2*cy-pt.y;dir.y=-dir.y;}
                        copies.Add((pt,dir));
                    }
                }
                foreach(var (cad,cn) in copies)
                {
                    var ax=new Vector3(-cn.x,cn.z,-cn.y);
                    var surface=new Vector3(-cad.x,cad.z,-cad.y)*.001f;
                    Vector3 c;
                    if(boss)c=surface+ax*p.Meters(prefix+"height")*.5f;
                    else if(V("depth")>0)c=surface-ax*p.Meters(prefix+"depth")*.5f;
                    else c=surface+ax*Vector3.Dot(bc-surface,ax);
                    Consider(c,ax,D(dia)*.5f,!boss);
                }
            }
            // Library motors and servos: their output shaft is a pin.
            if(!string.IsNullOrEmpty(model.OutputType)&&model.ShaftDiameterMm>0)Consider(model.JointPivot,model.JointAxis,model.ShaftDiameterMm*.0005f,false);
            return list;
        }
        static bool Cylinder(ParametricModel model,Vector3 point,out Vector3 center,out Vector3 axis,out float radius,out bool hole)
        {
            center=Vector3.zero; axis=Vector3.up; radius=0;hole=false;
            // Every cylindrical surface the parameters describe is a candidate; the
            // picked point chooses the one whose surface it lies closest to.
            float best=float.MaxValue;bool found=false;
            foreach(var (c,ax,r,h) in Cylinders(model))
            {
                float score=Mathf.Abs(Vector3.ProjectOnPlane(point-c,ax).magnitude-r);
                if(score<best){best=score;center=c;axis=ax;radius=r;hole=h;found=true;}
            }
            return found;
        }
        /// <summary>Magnetic snap on release (survey D8 snap assembly, D7 mate connectors). A released
        /// part with a pin near a matching bore of another part (or a bore dropped over a pin) —
        /// axes within 12°, the pin's axis within 4 mm (or a bore radius) of the bore's, the pin no
        /// larger than the bore and at most 0.6 mm or 10 % smaller, the two overlapping along the
        /// axis — slides coaxial and gets the mate Mate would infer (turning, sliding or
        /// cylindrical). Grouped parts move with it. X undoes. Screws fasten instead.</summary>
        public static bool SnapOnRelease=true;
        public static bool TrySnap(ParametricModel released,bool left=false)
        {
            if(!SnapOnRelease||released==null||IsSimulating||PickingMate||released.IsLocked||FastenTool.IsScrew(released))return false;
            var mine=Cylinders(released);if(mine.Count==0)return false;
            float scale=Mathf.Max(WorkspaceState.ViewScale,1e-4f);
            var group=new HashSet<ParametricModel>(SpatialSelection.Members(released));
            var reach=released.GetWorldBounds();reach.Expand(.02f*scale);
            float bestScore=float.MaxValue;ParametricModel target=null;Vector3 pa=default,na=default,pb=default,nb=default;
            foreach(var other in FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
            {
                if(other==released||group.Contains(other)||!other.gameObject.activeInHierarchy||FastenTool.IsScrew(other)||!reach.Intersects(other.GetWorldBounds()))continue;
                if(Mates.Any(m=>(m.a==released.InstanceId&&m.b==other.InstanceId)||(m.a==other.InstanceId&&m.b==released.InstanceId)))continue;
                foreach(var (ca,aa,ra,ha) in mine)foreach(var (cb,ab,rb,hb) in Cylinders(other))
                {
                    if(ha==hb)continue;
                    // radii in real metres
                    float realA=ra*released.transform.lossyScale.x/scale,realB=rb*other.transform.lossyScale.x/scale;
                    float pin=ha?realB:realA,bore=ha?realA:realB;
                    if(pin>bore+1e-5f||bore-pin>Mathf.Max(.0006f,.1f*bore))continue;
                    var wa=released.transform.TransformPoint(ca);var wb=other.transform.TransformPoint(cb);
                    var da=released.transform.TransformDirection(aa).normalized;var db=other.transform.TransformDirection(ab).normalized;
                    float angle=Vector3.Angle(da,db);angle=Mathf.Min(angle,180-angle);if(angle>12)continue;
                    // How far apart the axes run: the nearer of each centre to the other axis (a tilted pin entering a bore).
                    float off=Mathf.Min(Vector3.ProjectOnPlane(wa-wb,db).magnitude,Vector3.ProjectOnPlane(wb-wa,da).magnitude)/scale;
                    if(off>Mathf.Max(.004f,bore))continue;
                    if(Mathf.Abs(Vector3.Dot(wa-wb,db))>(Extent(released,aa)+Extent(other,ab))*.5f+.005f*scale)continue;
                    float score=angle/12+off/.004f;
                    if(score>=bestScore)continue;
                    bestScore=score;target=other;
                    // Points on the two chosen surfaces, so Pick finds exactly these cylinders.
                    var sideA=Vector3.Cross(da,Mathf.Abs(da.y)<.9f?Vector3.up:Vector3.right).normalized;
                    var sideB=Vector3.Cross(db,Mathf.Abs(db.y)<.9f?Vector3.up:Vector3.right).normalized;
                    pa=wa+sideA*realA*scale;na=ha?-sideA:sideA;
                    pb=wb+sideB*realB*scale;nb=hb?-sideB:sideB;
                }
            }
            if(target==null)return false;
            var oldPosition=released.transform.position;var oldRotation=released.transform.rotation;
            _requestedKind="auto";PickingMate=true;_first=null;
            Pick(released,pa,na);Pick(target,pb,nb);
            if(PickingMate){PickingMate=false;_first=null;return false;}
            // Grouped parts keep their places relative to the snapped part.
            var turn=released.transform.rotation*Quaternion.Inverse(oldRotation);
            foreach(var member in group)if(member!=null&&member!=released&&!member.IsLocked)
                member.transform.SetPositionAndRotation(released.transform.position+turn*(member.transform.position-oldPosition),turn*member.transform.rotation);
            Physics.SyncTransforms();
            var mate=Mates.Last();LastSnap=(released,target,Time.frameCount);
            Haptics.Pulse(.7f,.06f,left);
            AppStatus.Set("Snapped into place · "+mate.kind+" mate"+(mate.kind=="slider"?$" · travel {mate.stroke*1000:0.#} mm":"")+" · X undoes");
            return true;
        }
        /// <summary>Part length along a local axis (mesh bounds, scaled).</summary>
        static float Extent(ParametricModel m,Vector3 localAxis)
        {var s=Vector3.Scale(m.GeometryMesh().bounds.size,m.transform.lossyScale);return Mathf.Abs(localAxis.x)*s.x+Mathf.Abs(localAxis.y)*s.y+Mathf.Abs(localAxis.z)*s.z;}
        public static void Pick(ParametricModel model,Vector3 worldPoint,Vector3 worldNormal)
        {
            if(!PickingMate || model==null) return;
            // Keep the first pick in the moving part's own frame: the part may be
            // grabbed or nudged before the target is chosen.
            if(_first==null) { _first=model;_point=model.transform.InverseTransformPoint(worldPoint);_normal=model.transform.InverseTransformDirection(worldNormal).normalized;AppStatus.Set("Now select the target mating surface"); return; }
            if(model==_first) {AppStatus.Set("Choose a different part");return;}
            var moving=_first; var a=_point; var b=model.transform.InverseTransformPoint(worldPoint);
            var axisA=_normal;
            var axisB=model.transform.InverseTransformDirection(-worldNormal).normalized;
            string kind="fixed";
            bool ca=Cylinder(moving,a,out var ac,out var aa,out var ar,out var ah);
            bool cb=Cylinder(model,b,out var bc,out var ba,out var br,out var bh);
            bool pinInBore=ca && cb && ah!=bh;
            // True when both axes are cylinder/shaft axes, whose sign means nothing:
            // the moving part then turns the short way instead of possibly flipping over.
            bool axial=false;
            // Travel of a pin inside a longer bore (piston in a cylinder): the slider limit.
            float travel=0;
            if(pinInBore)
            {
                float pin=ah?br:ar, bore=ah?ar:br;
                if(pin>bore+1e-5f) {AppStatus.Set("Pin is larger than the bore; edit the dimensions before mating");return;}
                if(_requestedKind=="auto"||_requestedKind=="cylindrical"){a=ac;b=bc;axisA=aa;axisB=ba;kind="cylindrical";axial=true;}
                // A bore on a motor/servo output shaft turns with it but does not slide off.
                bool Shaft(ParametricModel m)=>(!string.IsNullOrEmpty(m.OutputType)&&m.ShaftDiameterMm>0)||m.Params.Get("shaft_diameter")!=null;
                // Auto: a pin turns in its bore (crank on a shaft, rod on a crank pin, wheel
                // on an axle) unless the bore is longer than the pin part by more than a pin
                // diameter, leaving it room to travel: a piston in a cylinder slides (and can
                // take a linear or air-cylinder drive). Guide rods through short bushings
                // need an explicit Slider; Cylindrical lets a pin slide and turn.
                float pinLength=ah?Extent(model,ba):Extent(moving,aa),boreLength=ah?Extent(moving,aa):Extent(model,ba);
                travel=Mathf.Max(0,boreLength-pinLength);
                if(_requestedKind=="auto")kind=travel>2*pin?"slider":"revolute";
                if(_requestedKind=="auto"&&((!ah&&Shaft(moving))||(!bh&&Shaft(model))))kind="revolute";
            }
            if(_requestedKind=="revolute"||_requestedKind=="slider")
            {
                kind=_requestedKind;
                bool axisAKnown=true,axisBKnown=true;
                if(ca){a=ac;axisA=aa;}else if(moving.ComponentRole!="part"){a=moving.JointPivot;axisA=moving.JointAxis;}else axisAKnown=false;
                if(cb){b=bc;axisB=ba;}else if(model.ComponentRole!="part"){b=model.JointPivot;axisB=model.JointAxis;}else axisBKnown=false;
                axial=axisAKnown&&axisBKnown;
            }
            else if(_requestedKind=="cylindrical"&&!pinInBore)
            {
                // Requested explicitly: use detected cylinder axes where available,
                // otherwise the picked surface normals define the shared axis.
                kind="cylindrical";
                if(ca){a=ac;axisA=aa;}
                if(cb){b=bc;axisB=ba;}
                axial=ca&&cb;
            }
            else if(_requestedKind=="planar")
            {
                // Face-to-face contact: normals opposed, free to slide in the plane
                // and turn about the normal.
                kind="planar";
            }
            WorkspaceHistory.Record();
            if(axial&&Vector3.Dot(moving.transform.TransformDirection(axisA),model.transform.TransformDirection(axisB))<0)axisB=-axisB;
            var targetAxis=model.transform.TransformDirection(axisB);
            moving.transform.rotation=Quaternion.FromToRotation(moving.transform.TransformDirection(axisA),targetAxis)*moving.transform.rotation;
            var targetPoint=model.transform.TransformPoint(b);
            // Cylindrical, and a slider on cylinder axes (piston in a bore), keep their place
            // along the axis; the slider's limit stays centred on the bore (anchor b).
            if(kind=="cylindrical"||(kind=="slider"&&axial)) targetPoint+=targetAxis*Vector3.Dot(moving.transform.TransformPoint(a)-targetPoint,targetAxis);
            // A turning pin/bore keeps its place along the axis while it is already on the
            // target (a crank pushed onto a long shaft); from farther away it snaps to centre.
            if(kind=="revolute"&&axial&&cb&&b==bc)
            {
                float along=Vector3.Dot(moving.transform.TransformPoint(a)-targetPoint,targetAxis);
                if(Mathf.Abs(along)<=Extent(model,axisB)*.5f){targetPoint+=targetAxis*along;b=model.transform.InverseTransformPoint(targetPoint);}
            }
            // Planar: only close the gap along the normal; keep the in-plane placement.
            if(kind=="planar") targetPoint=moving.transform.TransformPoint(a)+targetAxis*Vector3.Dot(targetPoint-moving.transform.TransformPoint(a),targetAxis);
            moving.transform.position+=targetPoint-moving.transform.TransformPoint(a);
            if(kind=="planar") b=model.transform.InverseTransformPoint(targetPoint);
            var mate=new MateData{a=moving.InstanceId,b=model.InstanceId,kind=kind,anchorA=a,anchorB=b,axisA=axisA,axisB=axisB};
            if(kind=="slider"&&axial&&travel>.001f)mate.stroke=Mathf.Min(travel,2);
            Mates.Add(mate);
            PickingMate=false;_first=null;
            AppStatus.Set(kind+" mate engaged"+(kind=="slider"?$" · travel {mate.stroke*1000:0.#} mm (Robotics → Stroke)":""));
        }
        public static void RemoveSelectedMates()
        {
            var model=ParametricModel.Selected; if(model==null){AppStatus.Set("Select a part to release its mates");return;}
            int count=Mates.Count(m=>m.a==model.InstanceId||m.b==model.InstanceId);
            if(count==0){AppStatus.Set(model.DisplayName+" has no mates to release");return;}
            StopSimulation(); WorkspaceHistory.Record(); Invalidate(model);
            AppStatus.Set("Released "+count+(count==1?" mate":" mates")+" of "+model.DisplayName);
        }
        public static void StopSimulation()
        {
            bool wasRunning=IsSimulating;
            if(IsSimulating)foreach(var mate in Mates)if(mate.kind=="revolute")mate.angleOffset=RobotDrives.Position(mate);
            foreach(var mate in Mates)mate.joint=null;
            IsSimulating=false;
            if(_idleStep>0){Time.fixedDeltaTime=_idleStep;_idleStep=0;}
            RobotDrives.EndRecording();
            foreach(var model in FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
            {
                foreach(var joint in model.GetComponents<ConfigurableJoint>()) Destroy(joint);
                foreach(var joint in model.GetComponents<HingeJoint>()) Destroy(joint);
                var rb=model.GetComponent<Rigidbody>(); if(rb!=null){rb.isKinematic=true;Destroy(rb);}
                var colliders=model.transform.Find("Contact voxels"); if(colliders!=null){colliders.gameObject.SetActive(false);Destroy(colliders.gameObject);}
                var collider=model.GetComponent<MeshCollider>(); if(collider!=null)collider.enabled=true;
            }
            if(wasRunning)AppStatus.Set("Physics paused");
        }
        public static void ResetSimulation()
        {
            if(_simulationStart==null){AppStatus.Set("Run a simulation before resetting");return;}
            var start=_simulationStart;StopSimulation();WorkspaceHistory.Record();bool previous=WorkspaceHistory.Restoring;WorkspaceHistory.Restoring=true;
            try{WorkspaceState.Restore(start);AppStatus.Set("Robot returned to its simulation start pose");}
            catch(System.IO.InvalidDataException e){_simulationStart=null;AppStatus.Set("Cannot reset: the start pose no longer matches the parts ("+e.Message.Split(';')[0]+"). Run physics again to record a new start.");}
            finally{WorkspaceHistory.Restoring=previous;}
        }
        /// <summary>When false (default), parts in one mate-connected mechanism do not collide
        /// with each other: a connecting rod may pass the block, a wheel its chassis. Turn on for
        /// contact-driven mechanisms such as cams and latches.</summary>
        public static bool MechanismContacts;
        static PhysicsMaterial _grip;
        static PhysicsMaterial Grip=>_grip!=null?_grip:(_grip=new PhysicsMaterial("Rubber-like grip"){dynamicFriction=.8f,staticFriction=.9f,frictionCombine=PhysicsMaterialCombine.Maximum,bounciness=0});
        static readonly string[] RoundWords={"wheel","tire","tyre","roller","pulley","disc","disk","rotor","prop"};
        static bool UseConvex(ParametricModel model)
        {
            if(model.CollisionShape=="convex")return true;if(model.CollisionShape=="voxel")return false;
            string t=model.TemplateId??"";if(t=="cylinder"||t=="tube"||t=="spur_gear"||t=="wheel"||t=="propeller")return true;
            string n=(model.DisplayName??"").ToLowerInvariant();return RoundWords.Any(n.Contains);
        }
        public static void SetCollisionShape(ParametricModel model,string shape)
        {
            if(model==null)return;StopSimulation();WorkspaceHistory.Record();model.CollisionShape=shape;
            AppStatus.Set(model.DisplayName+" contact: "+(shape=="auto"?(UseConvex(model)?"auto (convex, rolls)":"auto (voxels)"):shape));
        }
        static float MeshVolume(Mesh mesh)
        {
            var v=mesh.vertices;var t=mesh.triangles;double sum=0;
            for(int i=0;i<t.Length;i+=3)sum+=Vector3.Dot(v[t[i]],Vector3.Cross(v[t[i+1]],v[t[i+2]]));
            float volume=(float)Math.Abs(sum/6);
            // Reject obviously open/self-intersecting meshes (volume beyond the bounds).
            var s=mesh.bounds.size;return volume>1e-12f&&volume<=s.x*s.y*s.z*1.001f?volume:0;
        }
        static void IgnoreWithinMechanisms(ParametricModel[] models)
        {
            var parent=models.ToDictionary(m=>m.InstanceId,m=>m.InstanceId);
            string Find(string x){while(parent[x]!=x)x=parent[x]=parent[parent[x]];return x;}
            foreach(var mate in Mates)if(parent.ContainsKey(mate.a)&&parent.ContainsKey(mate.b))parent[Find(mate.a)]=Find(mate.b);
            foreach(var group in models.GroupBy(m=>Find(m.InstanceId)).Where(g=>g.Count()>1))
            {
                var parts=group.Select(m=>m.GetComponentsInChildren<Collider>().Where(c=>c.enabled).ToArray()).ToArray();
                for(int i=0;i<parts.Length;i++)for(int j=i+1;j<parts.Length;j++)
                    foreach(var a in parts[i])foreach(var b in parts[j])Physics.IgnoreCollision(a,b,true);
            }
        }
        /// <summary>Physics step while a mechanism simulates (500 Hz). Small linkages under
        /// real forces (a 15 g piston at 126 N) move several degrees per millisecond; at
        /// the app's 100 Hz step the closed loop tore apart. Restored when physics stops.</summary>
        public const float MechanismStep=.002f;
        /// <summary>Body spin cap (rad/s, ≈3800 rpm). PhysX clamps each body; a clamped crank
        /// in a closed loop fights its joints, so the cap sits above working speeds.</summary>
        public const float MaxSpin=400;
        static float _idleStep;
        public static void StartSimulation()
        {
            if(IsSimulating){StopSimulation();AppStatus.Set("Physics paused");return;}
            if(ExplodeView.Exploded)ExplodeView.Collapse(true);
            if(Mathf.Abs(WorkspaceState.ViewScale-1)>.001f){AppStatus.Set("Physics runs at full size: tap Full size (wrist menu or Analyze), then start it again");return;}
            // Gravity acts in room space; a tilted design space would make parts fall
            // sideways across the workbench grid. Turning the space about vertical is fine.
            if(Gravity&&Vector3.Angle(WorkspaceState.Models.up,Vector3.up)>1f){AppStatus.Set("Level the workspace (View 1:1) before physics with gravity");return;}
            var models=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
            if(models.Any(m=>!m.IsCurrent)){AppStatus.Set("Wait for CAD regeneration before physics");return;}
            WorkspaceHistory.Record();
            _simulationStart=WorkspaceState.Capture();
            try
            {
                foreach(var model in models)
                {
                    var mesh=model.GeometryMesh(); if(mesh==null)continue;
                    model.GetComponent<MeshCollider>().enabled=false;
                    var body=model.gameObject.AddComponent<Rigidbody>(); body.isKinematic=true;body.useGravity=Gravity;
                    body.maxAngularVelocity=MaxSpin;
                    // No hidden damping (Unity adds 0.05 angular): losses come from drives and contacts.
                    body.angularDamping=0;body.linearDamping=0;
                    body.solverIterations=16;body.solverVelocityIterations=8;
                    body.mass=Mathf.Max(.001f,mesh.bounds.size.x*mesh.bounds.size.y*mesh.bounds.size.z*1250);
                    body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
                    var root=new GameObject("Contact voxels");root.transform.SetParent(model.transform,false);
                    // Mass from the closed mesh volume (exact for watertight CAD); the
                    // voxel count is only a fallback for open or inverted meshes.
                    float volume=MeshVolume(mesh);
                    if(UseConvex(model))
                    {
                        // Wheels, rollers, discs: a convex hull rolls; boxy voxels bump.
                        var hull=root.AddComponent<MeshCollider>();hull.sharedMesh=mesh;hull.convex=true;hull.sharedMaterial=Grip;
                        body.mass=Mathf.Max(.001f,(volume>0?volume:mesh.bounds.size.x*mesh.bounds.size.y*mesh.bounds.size.z*.6f)*model.DensityKgM3);
                        body.ResetCenterOfMass();body.ResetInertiaTensor();continue;
                    }
                    var points=mesh.vertices;var faces=mesh.triangles;var bounds=mesh.bounds;
                    float cell=bounds.size.MaxComponent()/12;
                    var cells=new Vector3Int(Mathf.Max(2,Mathf.CeilToInt(bounds.size.x/cell)),Mathf.Max(2,Mathf.CeilToInt(bounds.size.y/cell)),Mathf.Max(2,Mathf.CeilToInt(bounds.size.z/cell)));
                    var spacing=new Vector3(bounds.size.x/cells.x,bounds.size.y/cells.y,bounds.size.z/cells.z);
                    // Bin triangle projections once. Imported meshes can have many
                    // triangles; a voxel ray only visits its narrow Y/Z column.
                    var columns=new List<int>[cells.y,cells.z];
                    for(int y=0;y<cells.y;y++)for(int z=0;z<cells.z;z++)columns[y,z]=new List<int>();
                    float drift=bounds.size.x*.001f;
                    for(int face=0;face<faces.Length;face+=3)
                    {
                        var a=points[faces[face]];var b=points[faces[face+1]];var c=points[faces[face+2]];
                        var minimum=Vector3.Min(a,Vector3.Min(b,c))-Vector3.one*drift;var maximum=Vector3.Max(a,Vector3.Max(b,c))+Vector3.one*drift;
                        int ya=Mathf.Clamp(Mathf.FloorToInt((minimum.y-bounds.min.y)/spacing.y),0,cells.y-1),yb=Mathf.Clamp(Mathf.FloorToInt((maximum.y-bounds.min.y)/spacing.y),0,cells.y-1);
                        int za=Mathf.Clamp(Mathf.FloorToInt((minimum.z-bounds.min.z)/spacing.z),0,cells.z-1),zb=Mathf.Clamp(Mathf.FloorToInt((maximum.z-bounds.min.z)/spacing.z),0,cells.z-1);
                        for(int y=ya;y<=yb;y++)for(int z=za;z<=zb;z++){columns[y,z].Add(faces[face]);columns[y,z].Add(faces[face+1]);columns[y,z].Add(faces[face+2]);}
                    }
                    var rays=new int[cells.y,cells.z][];
                    for(int y=0;y<cells.y;y++)for(int z=0;z<cells.z;z++)rays[y,z]=columns[y,z].ToArray();
                    int count=0;
                    var occupied=new bool[cells.x,cells.y,cells.z];
                    for(int x=0;x<cells.x;x++)for(int y=0;y<cells.y;y++)for(int z=0;z<cells.z;z++)
                    {
                        var point=bounds.min+Vector3.Scale(new Vector3(x+.5f,y+.5f,z+.5f),spacing);
                        occupied[x,y,z]=PointInside(point,points,rays[y,z],drift);if(occupied[x,y,z])count++;
                    }
                    // Merge adjacent occupied cells without filling holes: a rectangular
                    // part becomes one collider instead of hundreds of separate boxes.
                    for(int x=0;x<cells.x;x++)for(int y=0;y<cells.y;y++)for(int z=0;z<cells.z;z++)
                    {
                        if(!occupied[x,y,z])continue;int nx=1,ny=1,nz=1;
                        while(x+nx<cells.x&&occupied[x+nx,y,z])nx++;
                        while(y+ny<cells.y)
                        {bool full=true;for(int i=0;i<nx;i++)if(!occupied[x+i,y+ny,z])full=false;if(!full)break;ny++;}
                        while(z+nz<cells.z)
                        {bool full=true;for(int i=0;i<nx;i++)for(int j=0;j<ny;j++)if(!occupied[x+i,y+j,z+nz])full=false;if(!full)break;nz++;}
                        for(int i=0;i<nx;i++)for(int j=0;j<ny;j++)for(int k=0;k<nz;k++)occupied[x+i,y+j,z+k]=false;
                        var box=root.AddComponent<BoxCollider>();box.center=bounds.min+Vector3.Scale(new Vector3(x+nx*.5f,y+ny*.5f,z+nz*.5f),spacing);
                        box.size=Vector3.Scale(new Vector3(nx,ny,nz),spacing);box.contactOffset=Mathf.Max(.00001f,Mathf.Min(spacing.x,Mathf.Min(spacing.y,spacing.z))*.02f);
                    }
                    if(count==0) throw new InvalidOperationException(model.DisplayName+": no solid cells in the contact preview; check closed geometry and thickness");
                    body.mass=Mathf.Max(.001f,(volume>0?volume:count*spacing.x*spacing.y*spacing.z)*model.DensityKgM3);
                    model.GetComponent<MeshCollider>().enabled=false;
                    body.ResetCenterOfMass();body.ResetInertiaTensor();
                }
                foreach(var mate in Mates)
                {
                    var a=models.FirstOrDefault(m=>m.InstanceId==mate.a);var b=models.FirstOrDefault(m=>m.InstanceId==mate.b);
                    if(a==null||b==null)continue;
                    if(mate.kind=="revolute")
                    {
                        if(!mate.hasReference){mate.referenceRotation=Quaternion.Inverse(b.transform.rotation)*a.transform.rotation;mate.hasReference=true;}
                        mate.angleOffset=RobotDrives.RelativePosition(mate,a,b);
                        var hinge=a.gameObject.AddComponent<HingeJoint>();hinge.connectedBody=b.GetComponent<Rigidbody>();
                        hinge.autoConfigureConnectedAnchor=false;hinge.anchor=mate.anchorA;hinge.connectedAnchor=mate.anchorB;hinge.axis=mate.axisA;
                        hinge.enableCollision=false;mate.joint=hinge;continue;
                    }
                    var joint=a.gameObject.AddComponent<ConfigurableJoint>();joint.connectedBody=b.GetComponent<Rigidbody>();mate.joint=joint;
                    joint.autoConfigureConnectedAnchor=false;joint.anchor=mate.anchorA;joint.connectedAnchor=mate.anchorB;
                    joint.axis=mate.axisA;joint.secondaryAxis=Vector3.Cross(mate.axisA,Mathf.Abs(mate.axisA.y)<.9f?Vector3.up:Vector3.right).normalized;
                    joint.xMotion=mate.kind=="cylindrical"?ConfigurableJointMotion.Free:mate.kind=="slider"?ConfigurableJointMotion.Limited:ConfigurableJointMotion.Locked;
                    if(mate.kind=="slider")joint.linearLimit=new SoftJointLimit{limit=mate.stroke*.5f};
                    // Planar: joint X is the contact normal (locked); the two in-plane axes slide.
                    joint.yMotion=joint.zMotion=mate.kind=="planar"?ConfigurableJointMotion.Free:ConfigurableJointMotion.Locked;
                    joint.angularXMotion=mate.kind=="cylindrical"||mate.kind=="planar"?ConfigurableJointMotion.Free:ConfigurableJointMotion.Locked;
                    joint.angularYMotion=joint.angularZMotion=ConfigurableJointMotion.Locked;
                    joint.enableCollision=false;
                }
                if(!MechanismContacts)IgnoreWithinMechanisms(models);
                foreach(var model in models){var body=model.GetComponent<Rigidbody>();if(body!=null)body.isKinematic=model.IsLocked;}
                if(_idleStep<=0){_idleStep=Time.fixedDeltaTime;Time.fixedDeltaTime=MechanismStep;}
                Physics.SyncTransforms();RobotDrives.Initialize();IsSimulating=true;
                AppStatus.Set("Physics running: ideal mates, coarse contact"+(MechanismContacts?" (mated parts collide)":"; parts joined by mates pass through each other")+". Use drive controls or grip parts to test motion.");
            }
            catch(Exception e){StopSimulation();AppStatus.Set("Physics: "+e.Message);Debug.LogWarning("Physics preview could not start: "+e.Message);}
        }
        public static bool PointInside(Vector3 point,Vector3[] vertices,int[] triangles,float drift=float.PositiveInfinity)
        {
            var direction=new Vector3(1,.000173f,.000317f);int hits=0;float last=float.NegativeInfinity;
            var distances=new List<float>();
            for(int i=0;i<triangles.Length;i+=3)
            {
                Vector3 a=vertices[triangles[i]],e1=vertices[triangles[i+1]]-a,e2=vertices[triangles[i+2]]-a;
                var b=a+e1;var c=a+e2;
                if(point.y<Mathf.Min(a.y,Mathf.Min(b.y,c.y))-drift||point.y>Mathf.Max(a.y,Mathf.Max(b.y,c.y))+drift||
                   point.z<Mathf.Min(a.z,Mathf.Min(b.z,c.z))-drift||point.z>Mathf.Max(a.z,Mathf.Max(b.z,c.z))+drift)continue;
                var h=Vector3.Cross(direction,e2);float det=Vector3.Dot(e1,h);if(Mathf.Abs(det)<1e-12f)continue;
                var s=point-a;float u=Vector3.Dot(s,h)/det;if(u<0||u>1)continue;
                var q=Vector3.Cross(s,e1);float v=Vector3.Dot(direction,q)/det;if(v<0||u+v>1)continue;
                float t=Vector3.Dot(e2,q)/det;if(t>1e-8f)distances.Add(t);
            }
            distances.Sort();foreach(float t in distances){if(t-last>1e-7f)hits++;last=t;}
            return hits%2==1;
        }
    }
    static class VectorExtensions { public static float MaxComponent(this Vector3 v)=>Mathf.Max(v.x,Mathf.Max(v.y,v.z)); }
}
