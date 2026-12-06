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
        public static MateData Driven(ParametricModel model)=>model==null?null:Mates.FirstOrDefault(m=>m.a==model.InstanceId && (m.kind=="revolute"||m.kind=="slider"));
        public static void AddLink(MateData mate){Mates.RemoveAll(m=>m.a==mate.a);Mates.Add(mate);}
        public static void Restore(MateData[] mates) { Mates.Clear(); if(mates!=null) Mates.AddRange(mates); }
        public static void Invalidate(ParametricModel model)
        {
            RobotDrives.Invalidate(model.InstanceId);
            if(Mates.RemoveAll(m=>m.a==model.InstanceId || m.b==model.InstanceId)>0)
                AppStatus.Set("Geometry changed: affected mates removed; pick the mating faces again");
        }
        public static void BeginMate() { BeginMate("auto"); }
        public static void BeginMate(string kind) { StopSimulation();DirectEditHandles.Enabled=false;_requestedKind=kind; PickingMate=true; _first=null; AppStatus.Set("Mate: select the moving part's surface, then the target surface"); }
        static bool Cylinder(ParametricModel model,Vector3 point,out Vector3 center,out Vector3 axis,out float radius,out bool hole)
        {
            center=Vector3.zero; axis=Vector3.up; radius=0;hole=false;
            var mesh=model.GeometryMesh(); if(mesh==null) return false;
            center=mesh.bounds.center;
            var p=model.Params; ParameterDef dimension=p.Get("inner_diameter")??p.Get("bore_diameter");
            if(dimension!=null) hole=true;
            else dimension=p.Get("diameter") ?? p.Get("thread_diameter");
            // Structured CAD holes retain their parameter names in the shared contract.
            float closest=float.MaxValue;
            foreach(var candidate in p.parameters.Where(v=>v.name.StartsWith("feature_")&&v.name.EndsWith("_diameter")))
            {
                var prefix=candidate.name.Substring(0,candidate.name.Length-"diameter".Length);
                if(p.Get(prefix+"height")!=null) continue; // bosses require separate identification
                var c=new Vector3(-p.Meters(prefix+"x"),center.y,-p.Meters(prefix+"y"));
                float distance=Vector3.ProjectOnPlane(point-c,Vector3.up).magnitude;
                if(distance<closest) { closest=distance; center=c; dimension=candidate;hole=true; }
            }
            if(dimension==null) return false;
            radius=UnitsUtil.ToMeters(dimension.value,dimension.unit)*.5f;
            return true;
        }
        public static void Pick(ParametricModel model,Vector3 worldPoint,Vector3 worldNormal)
        {
            if(!PickingMate || model==null) return;
            if(_first==null) { _first=model;_point=worldPoint;_normal=worldNormal;AppStatus.Set("Now select the target mating surface"); return; }
            if(model==_first) {AppStatus.Set("Choose a different part");return;}
            var moving=_first; var a=moving.transform.InverseTransformPoint(_point); var b=model.transform.InverseTransformPoint(worldPoint);
            var axisA=moving.transform.InverseTransformDirection(_normal).normalized;
            var axisB=model.transform.InverseTransformDirection(-worldNormal).normalized;
            string kind="fixed";
            bool ca=Cylinder(moving,a,out var ac,out var aa,out var ar,out var ah);
            bool cb=Cylinder(model,b,out var bc,out var ba,out var br,out var bh);
            if(ca && cb && ah!=bh)
            {
                float pin=ah?br:ar, bore=ah?ar:br;
                if(pin>bore+1e-5f) {AppStatus.Set("Pin is larger than the bore; edit the dimensions before mating");return;}
                a=ac;b=bc;axisA=aa;axisB=ba;kind="cylindrical";
            }
            if(_requestedKind=="revolute"||_requestedKind=="slider")
            {
                kind=_requestedKind;
                if(ca){a=ac;axisA=aa;}else if(moving.ComponentRole!="part"){a=moving.JointPivot;axisA=moving.JointAxis;}
                if(cb){b=bc;axisB=ba;}else if(model.ComponentRole!="part"){b=model.JointPivot;axisB=model.JointAxis;}
            }
            WorkspaceHistory.Record();
            var targetAxis=model.transform.TransformDirection(axisB);
            moving.transform.rotation=Quaternion.FromToRotation(moving.transform.TransformDirection(axisA),targetAxis)*moving.transform.rotation;
            var targetPoint=model.transform.TransformPoint(b);
            if(kind=="cylindrical") targetPoint+=targetAxis*Vector3.Dot(moving.transform.TransformPoint(a)-targetPoint,targetAxis);
            moving.transform.position+=targetPoint-moving.transform.TransformPoint(a);
            Mates.Add(new MateData{a=moving.InstanceId,b=model.InstanceId,kind=kind,anchorA=a,anchorB=b,axisA=axisA,axisB=axisB});
            PickingMate=false;_first=null;
            AppStatus.Set(kind+" mate engaged");
        }
        public static void RemoveSelectedMates()
        {
            var model=ParametricModel.Selected; if(model==null)return;
            StopSimulation(); WorkspaceHistory.Record(); Invalidate(model);
        }
        public static void StopSimulation()
        {
            bool wasRunning=IsSimulating;
            if(IsSimulating)foreach(var mate in Mates)if(mate.kind=="revolute")mate.angleOffset=RobotDrives.Position(mate);
            IsSimulating=false;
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
            try{WorkspaceState.Restore(start);AppStatus.Set("Robot returned to its simulation start pose");}finally{WorkspaceHistory.Restoring=previous;}
        }
        public static void StartSimulation()
        {
            if(IsSimulating){StopSimulation();AppStatus.Set("Physics paused");return;}
            if(Mathf.Abs(WorkspaceState.ViewScale-1)>.001f){AppStatus.Set("Return to 1:1 before starting physics");return;}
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
                    body.maxAngularVelocity=80;
                    body.solverIterations=12;body.solverVelocityIterations=8;
                    body.mass=Mathf.Max(.001f,mesh.bounds.size.x*mesh.bounds.size.y*mesh.bounds.size.z*1250);
                    body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
                    var root=new GameObject("Contact voxels");root.transform.SetParent(model.transform,false);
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
                    body.mass=Mathf.Max(.001f,count*spacing.x*spacing.y*spacing.z*model.DensityKgM3);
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
                        hinge.enableCollision=false;continue;
                    }
                    var joint=a.gameObject.AddComponent<ConfigurableJoint>();joint.connectedBody=b.GetComponent<Rigidbody>();
                    joint.autoConfigureConnectedAnchor=false;joint.anchor=mate.anchorA;joint.connectedAnchor=mate.anchorB;
                    joint.axis=mate.axisA;joint.secondaryAxis=Vector3.Cross(mate.axisA,Mathf.Abs(mate.axisA.y)<.9f?Vector3.up:Vector3.right).normalized;
                    joint.xMotion=mate.kind=="cylindrical"?ConfigurableJointMotion.Free:mate.kind=="slider"?ConfigurableJointMotion.Limited:ConfigurableJointMotion.Locked;
                    if(mate.kind=="slider")joint.linearLimit=new SoftJointLimit{limit=mate.stroke*.5f};
                    joint.yMotion=joint.zMotion=ConfigurableJointMotion.Locked;
                    joint.angularXMotion=mate.kind=="cylindrical"?ConfigurableJointMotion.Free:ConfigurableJointMotion.Locked;
                    joint.angularYMotion=joint.angularZMotion=ConfigurableJointMotion.Locked;
                    joint.enableCollision=false;
                }
                foreach(var model in models){var body=model.GetComponent<Rigidbody>();if(body!=null)body.isKinematic=model.IsLocked;}
                Physics.SyncTransforms();RobotDrives.Initialize();IsSimulating=true;AppStatus.Set("Physics running: coarse voxel contact and ideal mates. Use drive controls or grip parts to test motion.");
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
