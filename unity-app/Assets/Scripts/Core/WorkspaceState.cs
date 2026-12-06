using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ParametricVR.Parametric;
using ParametricVR.Interaction;
using UnityEngine;

namespace ParametricVR.Core
{
    [Serializable] public class MeshData
    {
        public float[] vertices = Array.Empty<float>();
        public int[] triangles = Array.Empty<int>();
        public static MeshData FromMesh(Mesh mesh)
        {
            if (mesh == null) return new MeshData();
            return new MeshData { vertices = mesh.vertices.SelectMany(v => new[]{v.x,v.y,v.z}).ToArray(), triangles = mesh.triangles };
        }
        public Mesh ToMesh()
        {
            var result = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var points = new Vector3[vertices.Length / 3];
            for (int i=0;i<points.Length;i++) points[i]=new Vector3(vertices[i*3],vertices[i*3+1],vertices[i*3+2]);
            result.vertices=points; result.triangles=triangles; result.RecalculateNormals(); result.RecalculateBounds();
            return result;
        }
    }
    [Serializable] public class ModelSnapshot
    {
        public string id, name, template, remote, parameters, provenance,hardware;
        public Vector3 position;
        public Quaternion rotation;
        public bool locked;
        public string role,group;
        public Vector3 axis,pivot;
        public float density;
        public bool calibrated;
        public MeshData mesh;
    }
    [Serializable] public class WorkspaceSnapshot
    {
        public int version = 1;
        public ModelSnapshot[] models;
        public MateData[] mates;
        public GearData[] gears;
    }

    public static class WorkspaceState
    {
        public static Transform Models { get; private set; }
        public static float ViewScale => Models == null ? 1 : Models.localScale.x;
        public static void Initialize()
        {
            if (Models != null) return;
            Models = new GameObject("Design space — view transform only").transform;
        }
        public static Vector3 SpawnPoint()
        {
            var head=RigRefs.Head;
            return head != null ? head.position+head.forward*.65f-Vector3.up*.20f : new Vector3(0,1.1f,.8f);
        }
        public static void ResetView()
        {
            if (AssemblySystem.IsSimulating) { AppStatus.Set("Pause physics before navigating"); return; }
            Models.localScale=Vector3.one; Models.rotation=Quaternion.identity; Models.position=Vector3.zero;
            AppStatus.Set("Workspace at physical 1:1 scale");
        }
        public static WorkspaceSnapshot Capture()
        {
            return new WorkspaceSnapshot { models = UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None)
                .Select(m=>new ModelSnapshot { id=m.InstanceId,name=m.DisplayName,template=m.TemplateId,remote=m.RemoteId,
                    position=m.transform.localPosition,rotation=m.transform.localRotation,locked=m.IsLocked,
                    parameters=JsonUtility.ToJson(m.Params),provenance=m.Provenance,hardware=m.HardwareId,mesh=MeshData.FromMesh(m.GeometryMesh()),
                    role=m.ComponentRole,axis=m.JointAxis,pivot=m.JointPivot,group=m.GroupId,density=m.DensityKgM3,calibrated=m.ScaleCalibrated }).ToArray(),
                mates=AssemblySystem.Capture(),gears=RobotDrives.Capture() };
        }
        public static void Restore(WorkspaceSnapshot snapshot)
        {
            if (snapshot == null || snapshot.version != 1 || snapshot.models == null) throw new InvalidDataException("Unsupported workspace file");
            var ids=new HashSet<string>();
            foreach(var model in snapshot.models)
            {
                if(model==null||string.IsNullOrEmpty(model.id)||!ids.Add(model.id)||!float.IsFinite(model.position.sqrMagnitude)||
                   !float.IsFinite(model.rotation.x+model.rotation.y+model.rotation.z+model.rotation.w)||model.rotation.x*model.rotation.x+model.rotation.y*model.rotation.y+model.rotation.z*model.rotation.z+model.rotation.w*model.rotation.w<.1f)
                    throw new InvalidDataException("Invalid or duplicate part identity/pose; current workspace retained");
                var mesh=model.mesh;
                if(mesh==null||mesh.vertices==null||mesh.triangles==null||mesh.vertices.Length<9||mesh.vertices.Length%3!=0||mesh.triangles.Length%3!=0||mesh.vertices.Any(v=>!float.IsFinite(v))||mesh.triangles.Any(i=>i<0||i>=mesh.vertices.Length/3))
                    throw new InvalidDataException("Invalid saved geometry; current workspace retained");
                var parameters=JsonUtility.FromJson<ParameterSet>(model.parameters);
                if(parameters?.parameters==null||parameters.parameters.Any(p=>p==null||!double.IsFinite(p.value)))throw new InvalidDataException("Invalid saved parameters; current workspace retained");
                if(!string.IsNullOrEmpty(model.template)&&LocalTemplates.Create(model.template)==null)throw new InvalidDataException("Unknown local template; current workspace retained");
            }
            if((snapshot.mates??Array.Empty<MateData>()).Any(m=>m==null||!ids.Contains(m.a)||!ids.Contains(m.b))||
               (snapshot.gears??Array.Empty<GearData>()).Any(g=>g==null||!ids.Contains(g.a)||!ids.Contains(g.b)))throw new InvalidDataException("Assembly references a missing part; current workspace retained");
            AssemblySystem.StopSimulation();
            foreach(var m in UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
            { m.gameObject.SetActive(false); UnityEngine.Object.Destroy(m.gameObject); }
            ParametricModel.ClearSelection();
            foreach(var m in snapshot.models) ParametricModel.Restore(m);
            AssemblySystem.Restore(snapshot.mates);
            RobotDrives.Restore(snapshot.gears);
        }
        public static void Save()
        {
            try
            {
                var path=Path.Combine(Application.persistentDataPath,"workspace.json");
                File.WriteAllText(path+".tmp",JsonUtility.ToJson(Capture()));
                File.Copy(path+".tmp",path,true); File.Delete(path+".tmp");
                AppStatus.Set("Workspace saved");
            } catch(Exception e) { AppStatus.Set("Save failed: "+e.Message); }
        }
        public static void Load()
        {
            try { var snapshot=JsonUtility.FromJson<WorkspaceSnapshot>(File.ReadAllText(Path.Combine(Application.persistentDataPath,"workspace.json")));
                WorkspaceHistory.Record(); WorkspaceHistory.Restoring=true;
                Restore(snapshot); AppStatus.Set("Workspace restored"); }
            catch(Exception e) { AppStatus.Set("Load failed: "+e.Message); }
            finally { WorkspaceHistory.Restoring=false; }
        }
    }

    public static class WorkspaceHistory
    {
        static readonly List<WorkspaceSnapshot> Past=new List<WorkspaceSnapshot>(), Future=new List<WorkspaceSnapshot>();
        public static bool Restoring;
        public static void Record()
        {
            if (Restoring || WorkspaceState.Models == null || AssemblySystem.IsSimulating) return;
            Past.Add(WorkspaceState.Capture()); if(Past.Count>24) Past.RemoveAt(0); Future.Clear();
        }
        static void Apply(List<WorkspaceSnapshot> from,List<WorkspaceSnapshot> to)
        {
            if (from.Count==0) { AppStatus.Set("No more history"); return; }
            to.Add(WorkspaceState.Capture()); var snapshot=from[from.Count-1]; from.RemoveAt(from.Count-1);
            Restoring=true;
            try { WorkspaceState.Restore(snapshot); } finally { Restoring=false; }
        }
        public static void Undo() { Apply(Past,Future); }
        public static void Redo() { Apply(Future,Past); }
    }
}
