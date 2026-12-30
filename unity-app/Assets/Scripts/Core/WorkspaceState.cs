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
        // Model meshes are never edited in place (every change makes a new Mesh), so
        // the copy for an unchanged mesh can be shared by all 24 undo snapshots
        // instead of re-reading every vertex on each recorded edit.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Mesh, MeshData> Cache =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Mesh, MeshData>();
        [Newtonsoft.Json.JsonIgnore] public bool IsEmpty => vertices == null || triangles == null || vertices.Length < 9 || triangles.Length < 3;
        public static MeshData FromMesh(Mesh mesh)
        {
            if (mesh == null) return new MeshData();
            if (Cache.TryGetValue(mesh, out var cached)) return cached;
            var points = mesh.vertices;
            var flat = new float[points.Length * 3];
            for (int i = 0; i < points.Length; i++)
            {
                flat[i * 3] = points[i].x; flat[i * 3 + 1] = points[i].y; flat[i * 3 + 2] = points[i].z;
            }
            var data = new MeshData { vertices = flat, triangles = mesh.triangles };
            Cache.Add(mesh, data);
            return data;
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
        public string paint;
        public Vector3 axis,pivot;
        public float density;
        public bool calibrated;
        /// <summary>Physics contact shape: auto, convex (round wheels) or voxel.</summary>
        public string collision;
        /// <summary>Library motor/servo output (type, shaft diameter mm, assumed rpm / torque).</summary>
        public string outputType;public float shaftMm,ratedRpm,ratedTorque,secondsPer60,cameraFov;
        /// <summary>True when a backend part was captured before its rebuild returned.</summary>
        public bool stale;
        /// <summary>Parts-library family (gear_spur, std_hex_nut ...) of a library part, for gear meshing and the BOM.</summary>
        public string kind;
        public MeshData mesh;
        /// <summary>Clay layer (strokes, exact clay features and the shape under them) as JSON; empty for an ordinary part.</summary>
        public string sculpt;
    }
    [Serializable] public class WorkspaceSnapshot
    {
        public int version = 1;
        public ModelSnapshot[] models;
        public MateData[] mates;
        public GearData[] gears;
        public VariableData[] variables;
        public BindingData[] bindings;
        /// <summary>Set only in project files (Projects): the project's name and its Ask AI conversation.</summary>
        public string project = "";
        public ChatSnapshot chat;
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
            // Owner, Quest 2026-12-08: a new box "should appear right in front of me, not off behind the menu". Half a
            // metre out along the level gaze, a little below the eyes, then the first spot that is clear of other parts
            // and not hidden behind an open palette or menu from where the head is.
            Vector3 forward=head!=null?Vector3.ProjectOnPlane(head.forward,Vector3.up):Vector3.forward;
            if(forward.sqrMagnitude<1e-4f)forward=Vector3.forward;forward.Normalize();
            var basePoint=head != null ? head.position+forward*.5f-Vector3.up*.15f : new Vector3(0,1.1f,.8f);
            var right=Vector3.Cross(Vector3.up,forward).normalized;
            var occupied=new List<Bounds>();
            foreach(var m in UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
                foreach(var r in m.GetComponentsInChildren<Renderer>()){var b=r.bounds;b.Expand(.04f);occupied.Add(b);}
            var screens=MenuBounds();
            bool Hidden(Vector3 p)
            {
                if(head==null)return false;var ray=new Ray(head.position,p-head.position);float d=Vector3.Distance(head.position,p);
                foreach(var b in screens)if(b.IntersectRay(ray,out float hit)&&hit<d)return true;
                return false;
            }
            for(int pass=0;pass<2;pass++)
                for(int i=0;i<15;i++)
                {
                    int k=(i+1)/2*(i%2==1?1:-1);
                    var candidate=basePoint+right*(.14f*k)+(pass==1?Vector3.up*.15f:Vector3.zero);
                    var probe=new Bounds(candidate,Vector3.one*.10f);
                    if(!occupied.Exists(b=>b.Intersects(probe))&&!Hidden(candidate))return candidate;
                }
            return basePoint;
        }
        /// <summary>World bounds of every open palette, panel and the selection bar (UI layer), each slightly padded.</summary>
        public static List<Bounds> MenuBounds()
        {
            var list=new List<Bounds>();
            foreach(var anchor in UnityEngine.Object.FindObjectsByType<ParametricVR.UI.ControllerPaletteAnchor>(FindObjectsSortMode.None))
            {
                if(!anchor.isActiveAndEnabled)continue;bool any=false;var b=new Bounds();
                foreach(var r in anchor.GetComponentsInChildren<Renderer>()){if(!r.enabled)continue;if(!any){b=r.bounds;any=true;}else b.Encapsulate(r.bounds);}
                if(any){b.Expand(.03f);list.Add(b);}
            }
            var bar=ParametricVR.Interaction.SelectionBar.Instance;
            if(bar!=null)foreach(var r in bar.GetComponentsInChildren<Renderer>()){if(r.enabled){var b=r.bounds;b.Expand(.02f);list.Add(b);}}
            return list;
        }
        public static void ResetView()
        {
            if (AssemblySystem.IsSimulating) { AppStatus.Set("Pause physics before navigating"); return; }
            Models.localScale=Vector3.one; Models.rotation=Quaternion.identity; Models.position=Vector3.zero; _hasFullSizePose=false;
            AppStatus.Set("Workspace at physical 1:1 scale");
        }

        // ---------------------------------------------------------------- shrink yourself
        // Owner, 2026-12-14: "I need to be able to not necessarily scale everything up, but rather shrink myself down ...
        // Temporarily, just so I can work in more detail. But I don't want to have to scale things up and risk losing
        // specific dimensions due to rounding errors when I scale back down. I also need to be able to do this with
        // complete assemblies of parts." Shrinking yourself is the view transform above and nothing else: every part,
        // mate, drive and dimension stays exactly as it is (their numbers are never multiplied), the whole design space
        // looks bigger around you, and Full size puts the design space back exactly where it was in the room.
        public const float MaxMagnification=100f, MinMagnification=.05f;
        public static readonly float[] ShrinkSteps={2,5,10,20,50,100};
        static bool _hasFullSizePose;static Vector3 _fullSizePosition;static Quaternion _fullSizeRotation=Quaternion.identity;
        static float _lastShrink=10;
        /// <summary>How big you are compared with the parts: 1 at full size, 0.1 when shrunk to a tenth.</summary>
        public static float OwnerSize=>1f/Mathf.Max(ViewScale,1e-6f);
        public static bool Shrunk=>Mathf.Abs(ViewScale-1)>.001f;
        public static string SizeLabel(float magnification)=>magnification>=1?"1/"+magnification.ToString("0.#"):magnification.ToString("0.##")+"×";
        /// <summary>Remembers where the design space sat at full size, the first time the view leaves 1:1.</summary>
        public static void NoteLeavingFullSize()
        {
            if(Models==null||Shrunk||_hasFullSizePose)return;
            _fullSizePosition=Models.position;_fullSizeRotation=Models.rotation;_hasFullSizePose=true;
        }
        /// <summary>A comfortable place to look at: half a metre ahead of the eyes at level gaze, a little below them.</summary>
        public static Vector3 WorkSpot()
        {
            var head=RigRefs.Head;if(head==null)return new Vector3(0,1.1f,.5f);
            var forward=Vector3.ProjectOnPlane(head.forward,Vector3.up);if(forward.sqrMagnitude<1e-4f)forward=Vector3.forward;
            return head.position+forward.normalized*.45f-Vector3.up*.12f;
        }
        static Vector3 FocusCenter(ParametricModel focus)
        {
            if(focus==null)return WorkSpot();
            var members=SpatialSelection.Members(focus);var bounds=focus.GetWorldBounds();
            foreach(var member in members)if(member!=null)bounds.Encapsulate(member.GetWorldBounds());
            return bounds.center;
        }
        /// <summary>Shrinks you to 1/<paramref name="magnification"/> of your size: the whole design space (every part and
        /// assembly) is shown that many times bigger about <paramref name="focus"/> (the selected part and its group; with
        /// none, what is in front of you), which is brought to the work spot in front of you. Nothing is resized.</summary>
        public static bool ShrinkTo(float magnification,ParametricModel focus=null)
        {
            if(Models==null)return false;
            if(AssemblySystem.IsSimulating){AppStatus.Set("Pause physics before shrinking yourself");return false;}
            if(!float.IsFinite(magnification)){AppStatus.Set("Pick a size such as 1/10");return false;}
            magnification=Mathf.Clamp(magnification,MinMagnification,MaxMagnification);
            if(Mathf.Abs(magnification-1)<.001f){FullSize();return true;}
            NoteLeavingFullSize();
            var center=FocusCenter(focus);var target=WorkSpot();
            float k=magnification/ViewScale;
            Models.position=center+(Models.position-center)*k;Models.localScale=Vector3.one*magnification;
            Models.position+=target-center;
            if(magnification>1)_lastShrink=magnification;
            AppStatus.Set(magnification>=1?"You are "+SizeLabel(magnification)+" size · parts and dimensions unchanged · Full size to return"
                :"Overview: parts shown at "+SizeLabel(magnification)+" · dimensions unchanged · Full size to return");
            return true;
        }
        /// <summary>Next smaller (direction 1) or larger (-1) step of 1/2, 1/5, 1/10, 1/20, 1/50, 1/100.</summary>
        public static void ShrinkStep(int direction)
        {
            float now=ViewScale,next=direction>0?ShrinkSteps.FirstOrDefault(s=>s>now*1.01f):ShrinkSteps.LastOrDefault(s=>s<now*.99f);
            if(next==0){if(direction>0)AppStatus.Set("You are already as small as you can go (1/"+MaxMagnification.ToString("0")+")");else FullSize();return;}
            ShrinkTo(next,ParametricModel.Selected);
        }
        /// <summary>The quick toggle (wrist menu, voice "shrink me"): at full size shrink to the last size used (1/10 at
        /// first) about the selected part; when shrunk, back to full size.</summary>
        public static void ToggleShrink(){if(Shrunk)FullSize();else ShrinkTo(_lastShrink,ParametricModel.Selected);}
        /// <summary>Back to your own size: the design space returns exactly to where it was in the room before you shrank.</summary>
        public static void FullSize()
        {
            if(Models==null)return;
            if(AssemblySystem.IsSimulating){AppStatus.Set("Pause physics before changing your size");return;}
            Models.localScale=Vector3.one;
            if(_hasFullSizePose)Models.SetPositionAndRotation(_fullSizePosition,_fullSizeRotation);
            _hasFullSizePose=false;
            AppStatus.Set("Full size · nothing was resized");
        }
        public static WorkspaceSnapshot Capture()
        {
            var live=new HashSet<string>(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Select(m=>m.InstanceId));
            return new WorkspaceSnapshot { models = UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None)
                .Select(m=>new ModelSnapshot { id=m.InstanceId,name=m.DisplayName,template=m.TemplateId,remote=m.RemoteId,
                    position=m.transform.localPosition,rotation=m.transform.localRotation,locked=m.IsLocked,
                    parameters=JsonUtility.ToJson(m.Params),provenance=m.Provenance,hardware=m.HardwareId,kind=m.LibraryKind,paint=ParametricVR.Interaction.Appearance.Save(m),mesh=MeshData.FromMesh(m.GeometryMesh()),sculpt=ParametricVR.Sculpt.SculptBody.Save(m),
                    role=m.ComponentRole,axis=m.JointAxis,pivot=m.JointPivot,group=m.GroupId,density=m.DensityKgM3,calibrated=m.ScaleCalibrated,collision=m.CollisionShape,outputType=m.OutputType,shaftMm=m.ShaftDiameterMm,ratedRpm=m.RatedRpm,ratedTorque=m.RatedTorqueNm,secondsPer60=m.SecondsPer60Deg,cameraFov=m.CameraFovDeg,
                    stale=m.IsRemote&&!m.IsCurrent }).ToArray(),
                mates=AssemblySystem.Capture().Where(m=>live.Contains(m.a)&&live.Contains(m.b)).ToArray(),gears=RobotDrives.Capture().Where(g=>live.Contains(g.a)&&live.Contains(g.b)).ToArray(),variables=ParametricVR.UI.Variables.Capture(),bindings=ParametricVR.UI.Variables.CaptureBindings() };
        }
        public static void Restore(WorkspaceSnapshot snapshot)
        {
            Validate(snapshot);
            AssemblySystem.StopSimulation();
            // Undo/redo rebuilds every part; keep the selected part (same stable ID)
            // selected so its on-part dimensions stay up instead of vanishing.
            string selectedId=ParametricModel.Selected!=null?ParametricModel.Selected.InstanceId:null;
            foreach(var m in UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
            { m.gameObject.SetActive(false); UnityEngine.Object.Destroy(m.gameObject); }
            ParametricModel.ClearSelection();
            foreach(var m in snapshot.models) ParametricModel.Restore(m);
            AssemblySystem.Restore(snapshot.mates);
            RobotDrives.Restore(snapshot.gears);
            ParametricVR.UI.Variables.Restore(snapshot.variables,snapshot.bindings);
            if(selectedId!=null)UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m.InstanceId==selectedId)?.Select();
        }
        /// <summary>Throws (leaving the workspace as it is) unless every part, joint and gear pair in the file is sound.</summary>
        public static void Validate(WorkspaceSnapshot snapshot)
        {
            if (snapshot == null || snapshot.version != 1 || snapshot.models == null) throw new InvalidDataException("Unsupported workspace file");
            var ids=new HashSet<string>();
            foreach(var model in snapshot.models)
            {
                if(model==null||string.IsNullOrEmpty(model.id)||!ids.Add(model.id)||!float.IsFinite(model.position.sqrMagnitude)||
                   !float.IsFinite(model.rotation.x+model.rotation.y+model.rotation.z+model.rotation.w)||model.rotation.x*model.rotation.x+model.rotation.y*model.rotation.y+model.rotation.z*model.rotation.z+model.rotation.w*model.rotation.w<.1f)
                    throw new InvalidDataException("Invalid or duplicate part identity/pose; current workspace retained");
                var mesh=model.mesh;
                if(mesh==null||mesh.IsEmpty||mesh.vertices.Length%3!=0||mesh.triangles.Length%3!=0||mesh.vertices.Any(v=>!float.IsFinite(v))||mesh.triangles.Any(i=>i<0||i>=mesh.vertices.Length/3))
                    throw new InvalidDataException("Invalid saved geometry; current workspace retained");
                var parameters=JsonUtility.FromJson<ParameterSet>(model.parameters);
                if(parameters?.parameters==null||parameters.parameters.Any(p=>p==null||!double.IsFinite(p.value)))throw new InvalidDataException("Invalid saved parameters; current workspace retained");
                if(!string.IsNullOrEmpty(model.template)&&LocalTemplates.Create(model.template)==null)throw new InvalidDataException("Unknown local template; current workspace retained");
            }
            if((snapshot.mates??Array.Empty<MateData>()).Any(m=>m==null||!ids.Contains(m.a)||!ids.Contains(m.b))||
               (snapshot.gears??Array.Empty<GearData>()).Any(g=>g==null||!ids.Contains(g.a)||!ids.Contains(g.b)))throw new InvalidDataException("Assembly references a missing part; current workspace retained");
        }
        /// <summary>Save button, wrist menu: saves the open project (the first Save asks for a name). See Projects.</summary>
        public static void Save()=>Projects.Save();
        /// <summary>Open button: the project list (Save as, New, and every saved project).</summary>
        public static void Load(){if(ParametricVR.UI.PartsLibraryPanel.Instance!=null)ParametricVR.UI.PartsLibraryPanel.Instance.Show("projects");else Projects.Reopen();}
    }

    public static class WorkspaceHistory
    {
        static readonly List<WorkspaceSnapshot> Past=new List<WorkspaceSnapshot>(), Future=new List<WorkspaceSnapshot>();
        public static bool Restoring;
        /// <summary>Counts recorded edits (autosave writes when it moved).</summary>
        public static int Changes{get;private set;}
        public static void Record()
        {
            Changes++;
            if (Restoring || WorkspaceState.Models == null || AssemblySystem.IsSimulating) return;
            Past.Add(WorkspaceState.Capture()); if(Past.Count>24) Past.RemoveAt(0); Future.Clear();
        }
        static void Apply(List<WorkspaceSnapshot> from,List<WorkspaceSnapshot> to)
        {
            if (from.Count==0) { AppStatus.Set("No more history"); return; }
            // Change the stacks only after the step restores: Restore validates
            // before touching the scene, so a bad step leaves the workspace and the
            // rest of the history intact instead of silently losing the current state.
            var current=WorkspaceState.Capture(); var snapshot=from[from.Count-1];
            Restoring=true;
            try { WorkspaceState.Restore(snapshot); }
            catch (Exception e) when (e is InvalidDataException || e is ArgumentException)
            {
                from.RemoveAt(from.Count-1);
                AppStatus.Set("Skipped an unusable history step: "+e.Message);
                return;
            }
            finally { Restoring=false; }
            from.RemoveAt(from.Count-1); to.Add(current);
        }
        public static void Undo() { Apply(Past,Future); }
        public static void Redo() { Apply(Future,Past); }
    }
}
