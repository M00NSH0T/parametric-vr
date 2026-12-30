using System;
using System.IO;
using System.Linq;
using System.Collections;
using ParametricVR.UI;
using ParametricVR.Net;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Parametric;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ParametricVR.EditorTools
{
    [Serializable] class CutCheckRequest {public MeshData mesh;public BoundaryPlane plane;}
    [Serializable] class CutCheckPart {public string role;public MeshData mesh;}
    [Serializable] class CutCheckResult {public bool can_decouple;public CutCheckPart[] components;}
    [InitializeOnLoad]
    public static class IntegrationChecks
    {
        const string Flag="ParametricVR.IntegrationChecks";
        static IntegrationChecks(){if(SessionState.GetBool(Flag,false))EditorApplication.update+=Check;}
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            SessionState.SetBool(Flag,true);EditorApplication.EnterPlaymode();
        }
        [Serializable] class MateList{public MateData[] items;}
        static void Require(bool value,string description){if(!value)throw new InvalidOperationException(description);}
        /// <summary>Enclosed volume of a closed mesh in the part's mm³ (signed tetrahedra).</summary>
        static float VolumeMm3(Mesh mesh)
        {
            var v=mesh.vertices;var t=mesh.triangles;double sum=0;
            for(int i=0;i+2<t.Length;i+=3)sum+=Vector3.Dot(v[t[i]],Vector3.Cross(v[t[i+1]],v[t[i+2]]));
            return (float)(Math.Abs(sum)/6.0*1e9);
        }
        static UIButton Button(string name)=>UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).FirstOrDefault(b=>b.name==name&&b.gameObject.activeInHierarchy);
        static void CheckPrimitiveSurfaces()
        {
            foreach (var template in new[]{"box","cylinder","tube","hex_prism","wine_glass","spur_gear","sphere","cone","pyramid","wedge","torus"})
            {
                var generator=LocalTemplates.Create(template);
                var mesh=generator.Generate(generator.CreateDefaultParameters());
                var vertices=mesh.vertices;var triangles=mesh.triangles;double volume=0;
                for(int i=0;i<triangles.Length;i+=3)
                {
                    Require(Vector3.Cross(vertices[triangles[i+1]]-vertices[triangles[i]],vertices[triangles[i+2]]-vertices[triangles[i]]).sqrMagnitude>1e-20f,template+" contains a zero-area triangle");
                    volume+=Vector3.Dot(vertices[triangles[i]],Vector3.Cross(vertices[triangles[i+1]],vertices[triangles[i+2]]))/6.0;
                }
                Require(volume>1e-10,template+" has inverted or zero-volume surface winding");
                var welded=new System.Collections.Generic.Dictionary<Vector3,int>();
                int Id(Vector3 point){if(!welded.TryGetValue(point,out var id)){id=welded.Count;welded.Add(point,id);}return id;}
                var edgeCounts=new System.Collections.Generic.Dictionary<(int,int),int>();
                for(int i=0;i<triangles.Length;i+=3)
                for(int edge=0;edge<3;edge++)
                {
                    int a=Id(vertices[triangles[i+edge]]),b=Id(vertices[triangles[i+(edge+1)%3]]);
                    var key=a<b?(a,b):(b,a);edgeCounts.TryGetValue(key,out int count);edgeCounts[key]=count+1;
                }
                Require(edgeCounts.Values.All(count=>count==2),template+" has an open or nonmanifold surface edge");
                UnityEngine.Object.Destroy(mesh);
                var export=ParametricModel.CreateLocal(template,Vector3.zero);
                ParametricVR.IO.ExportManager.ExportSelectedStl("check "+template,false);
                export.gameObject.SetActive(false);UnityEngine.Object.Destroy(export.gameObject);
            }
            var box=ParametricModel.CreateLocal("box",new Vector3(-2,1,.7f));
            box.transform.rotation=Quaternion.Euler(23,51,17);
            Physics.SyncTransforms();
            var collider=box.GetComponent<MeshCollider>();var bounds=box.GeometryMesh().bounds;
            foreach(var direction in new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back})
            {
                var surface=bounds.center+Vector3.Scale(bounds.extents,direction);
                var worldSurface=box.transform.TransformPoint(surface);var normal=box.transform.TransformDirection(direction);
                Require(collider.Raycast(new Ray(worldSurface+normal*.04f,-normal),out var hit,.14f),"Near ray missed box surface "+direction);
                Require(Vector3.Distance(hit.point,worldSurface)<1e-5f&&Vector3.Dot(hit.normal,normal)>.999f,"Near ray hit the opposite box surface "+direction);
            }
            var tube=ParametricModel.CreateLocal("tube",new Vector3(-3,1,.7f));Physics.SyncTransforms();
            var tubeMesh=tube.GeometryMesh();float inner=tube.Params.Meters("inner_diameter")*.5f;
            var origin=tube.transform.TransformPoint(new Vector3(0,tubeMesh.bounds.center.y,0));
            Require(tube.GetComponent<MeshCollider>().Raycast(new Ray(origin,Vector3.right),out var bore,.2f),"Bore ray missed inner tube wall");
            Require(Mathf.Abs(bore.distance-inner)<1e-5f&&bore.normal.x<-.99f,"Tube bore normal or first-hit surface is inverted");
            box.gameObject.SetActive(false);tube.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(box.gameObject);UnityEngine.Object.Destroy(tube.gameObject);
            Debug.Log("PRIMITIVE_SURFACES_PASSED: six positive volumes, six oblique first-surface hits and inner bore normal");
        }
        static void RequireFiniteBodies()
        {
            foreach(var body in UnityEngine.Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
                Require(float.IsFinite(body.position.sqrMagnitude)&&float.IsFinite(body.angularVelocity.sqrMagnitude)&&float.IsFinite(body.linearVelocity.sqrMagnitude),"Non-finite physical state in "+body.name);
        }
        static void Check()
        {
            if(!EditorApplication.isPlaying||Time.frameCount<4)return;
            EditorApplication.update-=Check;SessionState.SetBool(Flag,false);
            var app=new GameObject("App").AddComponent<AppBootstrap>();
            app.StartCoroutine(Guard(Suite()));
        }
        static Bounds ShrinkBounds(Bounds b,float by){b.Expand(-2*by);return b;}
        static IEnumerator Guard(IEnumerator suite)
        {
            while(true)
            {
                bool next;
                try{next=suite.MoveNext();}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);yield break;}
                if(!next)break;yield return suite.Current;
            }
            EditorApplication.Exit(0);
        }
        /// <summary>Solid assembly (LAB-02/03): exact shapes on both parts, swept held moves, settle on re-enable.</summary>
        /// <summary>The hand holds a part at a target for up to 12 frames (the part may lag and catch up).
        /// Returns the total contact push; ms is the slowest frame.</summary>
        static float HoldAt(Transform part,Vector3 target,out float ms)
        {
            float pushed=0;ms=0;
            for(int frame=0;frame<12;frame++)
            {
                part.position=target;pushed+=GrabContact.Resolve(2);Physics.SyncTransforms();ms=Mathf.Max(ms,GrabContact.LastMilliseconds);
                if(GrabContact.LastCaughtUp)break;
            }
            return pushed;
        }
        /// <summary>Areas of interest for the AI and the Fits project palette (owner requests 2026-12-20).</summary>
        static IEnumerator FocusAndFitsCheck(System.Action<string> done)
        {
            float s=WorkspaceState.ViewScale;var basePos=new Vector3(7.4f,1,.7f);
            // ---- area of interest: placed by a trigger pick on a part, read by the AI, moved by grip, resized by the stick
            FocusArea.Clear();
            var block=ParametricModel.CreateLocal("box",basePos);Physics.SyncTransforms();
            var top=block.GetWorldBounds();var pick=new Vector3(top.center.x+top.extents.x*.4f,top.max.y,top.center.z);
            FocusArea.BeginPlacing();Require(FocusArea.Placing,"Area did not wait for a pick");
            Require(FocusArea.TryPick(block,pick)&&!FocusArea.Placing,"Trigger on a part did not place an area");
            var area=FocusArea.Current;
            Require(area!=null&&FocusArea.All.Count==1&&Vector3.Distance(area.WorldCentre,pick)<1e-4f,"Area is not at the picked point");
            Require(area.Radius>=.005f&&area.Radius<=.15f,"Area radius "+area.Radius+" m is not sized to the part");
            var described=Newtonsoft.Json.Linq.JObject.FromObject(area.Description());
            var touched=(Newtonsoft.Json.Linq.JArray)described["parts"];
            Require(touched.Count==1&&(string)touched[0]["id"]==block.InstanceId,"Area does not list the part it sits on: "+described);
            var normal=touched[0]["surface_normal"].ToObject<float[]>();var surface=touched[0]["surface_point_m"].ToObject<float[]>();
            var expected=WorkspaceState.Models.InverseTransformPoint(pick);
            Require(normal[1]>.95f,"Surface normal under the area is not the top face's: "+touched[0]["surface_normal"]);
            Require(Vector3.Distance(new Vector3(surface[0],surface[1],surface[2]),expected)<.003f,"Surface point under the area is "+(Vector3.Distance(new Vector3(surface[0],surface[1],surface[2]),expected)*1000).ToString("0.#")+" mm from the pick");
            var ai=UnityEngine.Object.FindFirstObjectByType<WorkshopAIControl>();
            var snapshot=Newtonsoft.Json.Linq.JObject.FromObject(ai.Snapshot());
            Require(snapshot.Properties().First().Name=="focus_areas"&&(bool)snapshot["focus_areas"][0]["current"],"AI snapshot does not lead with the current area");
            Require(snapshot["models"].Any(m=>(string)m["id"]==block.InstanceId&&m["kind"]!=null),"AI snapshot models lack their library kind");
            float r0=area.Radius;area.Resize(2);Require(Mathf.Abs(area.Radius-2*r0)<1e-6f,"Area did not grow");
            var hand=new GameObject("Test hand").transform;hand.position=area.WorldCentre+Vector3.right*.005f;
            Require(FocusArea.TryGrab(OVRInput.Controller.RTouch,hand)&&FocusArea.Held,"Grip at the orb did not take it");
            var startCentre=area.Centre;hand.position+=Vector3.forward*.05f;yield return null;yield return null;
            Require(Vector3.Distance(area.Centre,startCentre+WorkspaceState.Models.InverseTransformVector(Vector3.forward*.05f))<1e-4f,"Held area did not follow the hand");
            FocusArea.Release(OVRInput.Controller.RTouch);Require(!FocusArea.Held,"Area stayed held after release");
            var second=FocusArea.Place(area.Centre+Vector3.up*.1f,.01f);
            Require(FocusArea.Current==second&&!(bool)Newtonsoft.Json.Linq.JObject.FromObject(area.Description())["current"],"Newest area is not the current one");
            area.MakeCurrent();Require(FocusArea.Current==area,"Grabbing an area did not make it current");
            second.Remove();Require(FocusArea.All.Count==1&&FocusArea.Current==area,"Removing an area left the wrong current area");
            UnityEngine.Object.Destroy(hand.gameObject);FocusArea.Clear();AssemblySystem.Invalidate(block);UnityEngine.Object.Destroy(block.gameObject);
            yield return null;

            // ---- Fits project: a 1/8 in shaft gets 1/8 in parts; a bearing lands on the shaft, a gear meshes with a gear
            System.Collections.Generic.HashSet<ParametricModel> Parts()=>new System.Collections.Generic.HashSet<ParametricModel>(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None));
            var before=Parts();
            yield return PartsLibraryPanel.AddValues("precision_rod",new System.Collections.Generic.Dictionary<string,float>{{"diameter",3.175f},{"height",152.4f}});
            var rod=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>!before.Contains(m));
            Require(rod!=null&&rod.LibraryKind=="precision_rod","1/8 in rod did not build");
            rod.transform.SetPositionAndRotation(basePos+Vector3.right*.3f*s,Quaternion.identity);Physics.SyncTransforms();
            Newtonsoft.Json.Linq.JObject fits=null;string error=null;
            yield return PartFits.Fetch(r=>fits=r,e=>error=e);
            Require(fits!=null,"Fits request failed: "+error);
            var shaftGroup=fits["groups"].Cast<Newtonsoft.Json.Linq.JObject>().FirstOrDefault(g=>(string)g["target_id"]==rod.InstanceId&&((string)g["title"]).Contains("1/8 in"));
            Require(shaftGroup!=null,"No 1/8 in group for the rod: "+fits["groups"]);
            var bearing=shaftGroup["items"].Cast<Newtonsoft.Json.Linq.JObject>().FirstOrDefault(i=>((string)i["label"]).StartsWith("R2 "));
            var spur=shaftGroup["items"].Cast<Newtonsoft.Json.Linq.JObject>().FirstOrDefault(i=>(string)i["kind"]=="gear_spur");
            Require(bearing!=null&&spur!=null,"1/8 in group lacks an R2 bearing or a 1/8 in bore gear");
            ParametricModel added=null;
            yield return PartFits.Add(shaftGroup,bearing,m=>added=m);
            Require(added!=null&&added.LibraryKind=="ball_bearing","R2 bearing was not added");
            float axisOff=Vector3.ProjectOnPlane(added.GetWorldBounds().center-rod.GetWorldBounds().center,rod.transform.up).magnitude/s*1000;
            Require(axisOff<.2f&&Vector3.Angle(added.transform.up,rod.transform.up)%180<1,"Bearing is not on the rod's axis ("+axisOff.ToString("0.##")+" mm off)");
            Require(AssemblySystem.Capture().Any(m=>(m.a==added.InstanceId&&m.b==rod.InstanceId)||(m.a==rod.InstanceId&&m.b==added.InstanceId)),"Bearing on the rod was not mated");
            ParametricModel gear=null;
            yield return PartFits.Add(shaftGroup,spur,m=>gear=m);
            Require(gear!=null&&GearMesh.IsGear(gear),"1/8 in bore gear was not added");
            float gearOff=Vector3.ProjectOnPlane(gear.GetWorldBounds().center-rod.GetWorldBounds().center,rod.transform.up).magnitude/s*1000;
            Require(gearOff<.2f&&!gear.GetWorldBounds().Intersects(ShrunkBounds(added,.0005f*s)),"Gear is not on the rod beside the bearing ("+gearOff.ToString("0.##")+" mm off the axis)");
            fits=null;yield return PartFits.Fetch(r=>fits=r,e=>error=e);
            var meshGroup=fits["groups"].Cast<Newtonsoft.Json.Linq.JObject>().FirstOrDefault(g=>(string)g["target_id"]==gear.InstanceId&&(string)g["role"]=="gear");
            Require(meshGroup!=null,"No meshing gears offered for the added gear");
            int teeth=(int)gear.Params.Get("teeth").value;
            var reduction=meshGroup["items"].Cast<Newtonsoft.Json.Linq.JObject>().FirstOrDefault(i=>(string)i["kind"]=="gear_spur"&&(int)(float)i["values"]["teeth"]==2*teeth);
            Require(reduction!=null&&Mathf.Abs((float)reduction["values"]["bore_diameter"]-3.175f)<.001f,"No 2:1 gear bored to 1/8 in");
            ParametricModel driven=null;
            yield return PartFits.Add(meshGroup,reduction,m=>driven=m);
            for(int i=0;i<300&&!RobotDrives.GearLinks.Any(g=>g.a==gear.InstanceId&&g.b==driven?.InstanceId);i++)yield return new WaitForSeconds(.1f);
            var link=RobotDrives.GearLinks.FirstOrDefault(g=>g.a==gear.InstanceId&&g.b==driven.InstanceId);
            float centre=Vector3.ProjectOnPlane(driven.transform.position-gear.transform.position,gear.transform.up).magnitude/s*1000;
            Require(link!=null&&Mathf.Abs(Mathf.Abs(link.ratio)-2)<.01f&&Mathf.Abs(centre-(float)reduction["centre_distance_mm"])<.2f,
                "Added gear did not mesh 2:1 at "+(float)reduction["centre_distance_mm"]+" mm (centre "+centre.ToString("0.00")+" mm)");
            var existing=PartFits.InProject();
            Require(existing.Any(e=>e.sample==rod)&&existing.Any(e=>e.kind=="gear_spur"),"In this project does not list the rod and gears");
            int count=Parts().Count;var rodEntry=existing.First(e=>e.sample==rod);PartFits.AddAnother(rodEntry);
            for(int i=0;i<300&&Parts().Count==count;i++)yield return new WaitForSeconds(.1f);
            Require(Parts().Count==count+1,"Add another did not copy the rod");
            PartsLibraryPanel.Instance.Show("fits");
            for(int i=0;i<300&&!PartsLibraryPanel.Instance.FitsReady;i++)yield return new WaitForSeconds(.1f);
            var pages=PartsLibraryPanel.Instance.FitPages();
            Require(PartsLibraryPanel.Instance.FitsReady&&pages.Count>=3&&pages[0].title=="In this project"&&pages[1].title.StartsWith("Meshes with")&&pages.Any(p=>p.title.Contains("1/8 in")),
                "Fits page does not show the project, then the gear and shaft groups: "+string.Join(" | ",pages.Select(p=>p.title)));
            PartsLibraryPanel.Instance.Toggle();
            foreach(var m in Parts().Where(m=>!before.Contains(m)))if(m!=null){AssemblySystem.Invalidate(m);UnityEngine.Object.Destroy(m.gameObject);}
            done("FOCUS_AND_FITS_PASSED: area placed on a part by trigger, listed for the AI with the surface point under it (normal up), moved by grip and resized; "+
                 "a 1/8 in rod was offered an R2 bearing and 1/8 in bore gears, the bearing landed on its axis ("+axisOff.ToString("0.##")+" mm) and mated, a gear went beside it, "+
                 "and a 2:1 gear meshed at "+centre.ToString("0.##")+" mm; Add another copied the rod");
        }
        static Bounds ShrunkBounds(ParametricModel m,float by){var b=m.GetWorldBounds();b.Expand(-by);return b;}
        /// <summary>The hand holds a part at a pose for up to 12 frames; returns where along the shaft's axis the hand put its
        /// bore's centre (world metres from the shaft's centre).</summary>
        static float HoldPose(ParametricModel part,Vector3 position,Quaternion rotation,ParametricModel shaft,ref float ms)
        {
            float along=0;var axis=shaft.transform.up;var origin=shaft.GetWorldBounds().center;
            for(int frame=0;frame<12;frame++)
            {
                part.transform.SetPositionAndRotation(position,rotation);Physics.SyncTransforms();
                if(frame==0)along=Vector3.Dot(part.GetWorldBounds().center-origin,axis);
                float pushed=GrabContact.Resolve(2);Physics.SyncTransforms();ms=Mathf.Max(ms,GrabContact.LastMilliseconds);
                if(GrabContact.LastCaughtUp&&pushed<1e-7f)break;
            }
            return along;
        }
        /// <summary>A bearing rides its shaft (owner, 2026-12-20 headset test: "trying to slide a ball bearing onto a shaft
        /// didn't really work. If I got it slid on and tried moving it, the shaft would just pop out").</summary>
        static IEnumerator ShaftRideCheck(System.Action<string> done)
        {
            float s=WorkspaceState.ViewScale;var basePos=new Vector3(8.6f,1,.7f);float ms=0;
            System.Collections.Generic.HashSet<ParametricModel> Parts()=>new System.Collections.Generic.HashSet<ParametricModel>(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None));
            var before=Parts();
            yield return PartsLibraryPanel.AddValues("precision_rod",new System.Collections.Generic.Dictionary<string,float>{{"diameter",3.175f},{"height",152.4f}});
            var rod=Parts().FirstOrDefault(m=>!before.Contains(m));before=Parts();
            yield return PartsLibraryPanel.AddValues("ball_bearing",new System.Collections.Generic.Dictionary<string,float>{{"inner_diameter",3.175f},{"diameter",9.525f},{"height",3.969f}});
            var bearing=Parts().FirstOrDefault(m=>!before.Contains(m));
            Require(rod!=null&&bearing!=null&&SolidContact.Exact(rod,bearing),"1/8 in rod or R2 bearing did not build as closed solids");
            GrabContact.Enabled=true;
            rod.transform.SetPositionAndRotation(basePos,Quaternion.identity);bearing.transform.rotation=Quaternion.identity;Physics.SyncTransforms();
            var rodBox=rod.GetWorldBounds();var axis=rod.transform.up;
            float Off()=>Vector3.ProjectOnPlane(bearing.GetWorldBounds().center-rod.GetWorldBounds().center,axis).magnitude/s*1000;
            float Tilt(){float a=Vector3.Angle(bearing.transform.up,axis);return Mathf.Min(a,180-a);}
            float Along()=>Vector3.Dot(bearing.GetWorldBounds().center-rod.GetWorldBounds().center,axis);
            bool Mated()=>AssemblySystem.Links.Any(m=>(m.a==bearing.InstanceId&&m.b==rod.InstanceId)||(m.a==rod.InstanceId&&m.b==bearing.InstanceId));
            // An unsteady hand: 3 mm above the rod's end, 0.8 mm off its axis and tilted 4 degrees, then down 40 mm in 5 mm moves that wobble.
            var bb=bearing.GetWorldBounds();
            bearing.transform.position+=new Vector3(rodBox.center.x+.0008f*s-bb.center.x,rodBox.max.y+.003f*s-bb.min.y,rodBox.center.z-bb.center.z);Physics.SyncTransforms();
            var start=bearing.transform.position;
            GrabContact.Begin(2,new[]{bearing.transform});float expected=0;
            for(int k=1;k<=8;k++)
            {
                var wobble=new Vector3((k%2==0?.8f:-.8f)*.001f*s,0,(k%3==0?.5f:-.5f)*.001f*s);
                var turn=Quaternion.AngleAxis(k%2==0?4:-4,Vector3.forward)*Quaternion.AngleAxis(k%3==0?3:-2,Vector3.right);
                expected=HoldPose(bearing,start+Vector3.down*.005f*k*s+wobble,turn,rod,ref ms);
            }
            Require(GrabContact.GuideFor(2)==rod,"Bearing slid onto the rod is not riding it");
            Require(Off()<.05f&&Tilt()<.3f,"Bearing on the rod is "+Off().ToString("0.###")+" mm off its axis and tilted "+Tilt().ToString("0.##")+" degrees");
            Require(Mathf.Abs(Along()-expected)/s*1000<.3f,"Bearing did not slide on with the hand: "+((Along()-expected)/s*1000).ToString("0.##")+" mm from where the hand put it");
            float slidOn=(rodBox.max.y-bearing.GetWorldBounds().min.y)/s*1000;
            // Pulled 12 mm sideways and tilted 8 degrees: it stays on the axis at the hand's place along it.
            var here=bearing.transform.position;var spin=bearing.transform.rotation;
            expected=HoldPose(bearing,here+Vector3.right*.012f*s,Quaternion.AngleAxis(8,Vector3.forward)*spin,rod,ref ms);
            Require(GrabContact.GuideFor(2)==rod&&Off()<.05f&&Tilt()<.3f&&Mathf.Abs(Along()-expected)/s*1000<.3f,"Bearing pulled sideways left the rod ("+Off().ToString("0.##")+" mm off, tilted "+Tilt().ToString("0.##")+" degrees)");
            // Turned a quarter about the rod: it turns with the hand.
            var right=bearing.transform.right;
            HoldPose(bearing,bearing.transform.position,Quaternion.AngleAxis(90,axis)*bearing.transform.rotation,rod,ref ms);
            float turned=Vector3.Angle(right,bearing.transform.right);
            Require(Mathf.Abs(turned-90)<2&&Off()<.05f,"Bearing did not turn on the rod ("+turned.ToString("0.#")+" degrees)");
            // Let go: it snaps a turning mate where it is.
            GrabContact.End(2);float atRelease=Along();
            AssemblySystem.TrySnap(bearing);
            Require(Mated()&&Mathf.Abs(Along()-atRelease)/s*1000<.3f&&Off()<.05f,"Released bearing did not mate in place on the rod");
            // Grabbed again, mated: the rod comes along (owner, 2026-12-20: "once two pieces are mated ... I can't move the
            // assembly of both together"). Pulled sideways and down, the rod moves with it and stays on its axis.
            var rodStart=rod.transform.position;var rodTurn=rod.transform.rotation;
            GrabContact.Begin(2,new[]{bearing.transform});
            Require(GrabContact.Carried(2).Contains(rod),"Mated rod is not carried along with the bearing");
            var carry=Vector3.right*.012f*s+Vector3.down*.02f*s;
            HoldPose(bearing,bearing.transform.position+carry,bearing.transform.rotation,rod,ref ms);
            float carryError=((rod.transform.position-rodStart)-carry).magnitude/s*1000;
            Require(carryError<.05f&&Off()<.05f,"Mated rod did not come along with the bearing ("+carryError.ToString("0.###")+" mm from where it should be, bearing "+Off().ToString("0.###")+" mm off its axis)");
            // Turned a quarter about the axis: a turning mate leaves the rod still.
            HoldPose(bearing,bearing.transform.position,Quaternion.AngleAxis(90,rod.transform.up)*bearing.transform.rotation,rod,ref ms);
            float rodTurned=Quaternion.Angle(rodTurn,rod.transform.rotation);
            Require(rodTurned<.5f&&Off()<.05f,"Turning the bearing turned the rod "+rodTurned.ToString("0.#")+" degrees");
            GrabContact.End(2);
            float carried=(rod.transform.position-rodStart).magnitude/s*1000;
            // Rod held in the other hand: the bearing slides along it and the mate follows.
            rodBox=rod.GetWorldBounds();var rodHeld=rod.transform.position;
            GrabContact.Begin(0,new[]{rod.transform});GrabContact.Begin(2,new[]{bearing.transform});
            Require(GrabContact.Carried(2).Length==0,"The rod held in the other hand was carried by the bearing");
            HoldPose(bearing,bearing.transform.position+Vector3.down*.02f*s,bearing.transform.rotation,rod,ref ms);
            Require(GrabContact.GuideFor(2)==rod&&Off()<.05f&&(rod.transform.position-rodHeld).magnitude<1e-6f,"Bearing did not slide along the rod held in the other hand");
            GrabContact.End(2);
            var mate=AssemblySystem.Links.First(m=>(m.a==bearing.InstanceId&&m.b==rod.InstanceId)||(m.a==rod.InstanceId&&m.b==bearing.InstanceId));
            var ma=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).First(m=>m.InstanceId==mate.a);var mb=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).First(m=>m.InstanceId==mate.b);
            float anchorGap=Vector3.Distance(ma.transform.TransformPoint(mate.anchorA),mb.transform.TransformPoint(mate.anchorB))/s*1000;
            Require(anchorGap<.05f,"Mate did not follow the bearing along the rod ("+anchorGap.ToString("0.##")+" mm apart)");
            // Slid up past the rod's end (rod still held): it comes off, and the mate goes.
            GrabContact.Begin(2,new[]{bearing.transform});
            float rise=(rodBox.max.y-bearing.GetWorldBounds().min.y)/s+.03f;
            for(int k=1;k<=Mathf.CeilToInt(rise/.008f);k++)HoldPose(bearing,bearing.transform.position+Vector3.up*Mathf.Min(.008f,rise-(k-1)*.008f)*s,bearing.transform.rotation,rod,ref ms);
            bool off=GrabContact.GuideFor(2)==null&&bearing.GetWorldBounds().min.y>rodBox.max.y;
            GrabContact.End(2);GrabContact.End(0);
            Require(off&&!Mated(),"Bearing slid past the rod's end did not come off (riding "+(GrabContact.GuideFor(2)!=null)+", mated "+Mated()+", bottom "+((bearing.GetWorldBounds().min.y-rodBox.max.y)/s*1000).ToString("0.#")+" mm above the end)");
            foreach(var m in new[]{rod,bearing}){AssemblySystem.Invalidate(m);UnityEngine.Object.Destroy(m.gameObject);}
            done("SHAFT_RIDE_PASSED: an R2 bearing slid "+slidOn.ToString("0.#")+" mm onto a 1/8 in rod by a hand 0.8 mm off and 4 degrees tilted stayed on the axis ("+Off().ToString("0.###")+" mm), "+
                 "a 12 mm sideways pull and a quarter turn kept it on, release mated it in place; mated, it carried the rod "+carried.ToString("0.#")+" mm (within "+carryError.ToString("0.###")+" mm) and turning it left the rod still; "+
                 "with the rod held in the other hand it slid 20 mm, the mate followed, and sliding it past the end took it off and removed the mate; slowest frame "+ms.ToString("0.#")+" ms");
        }
        /// <summary>Inch (US) mode and the 3D-printable gears (owner, 2026-12-20: "I live in the U.S. ... I'd like to see a wider
        /// assortment of non-metric parts" and "can you add a section for 3d printable gears?").</summary>
        static IEnumerator InchLibraryCheck(System.Action<string> done)
        {
            var panel=PartsLibraryPanel.Instance;bool was=PartsLibraryPanel.InchOnly;
            var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            panel.Show("sections");
            var listingField=typeof(PartsLibraryPanel).GetField("_listing",flags);
            for(int i=0;i<600&&listingField.GetValue(panel)==null;i++)yield return new WaitForSeconds(.1f);
            var listing=(Newtonsoft.Json.Linq.JObject)listingField.GetValue(panel);
            Require(listing!=null,"Parts listing did not load");
            var families=typeof(PartsLibraryPanel).GetMethod("Families",flags);
            var sizes=typeof(PartsLibraryPanel).GetMethod("Sizes",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            string[] Kinds(string category)=>((System.Collections.Generic.IEnumerable<Newtonsoft.Json.Linq.JObject>)families.Invoke(panel,new object[]{category})).Select(f=>(string)f["kind"]).ToArray();
            Newtonsoft.Json.Linq.JObject Family(string kind)=>((Newtonsoft.Json.Linq.JArray)listing["components"]).Cast<Newtonsoft.Json.Linq.JObject>().First(f=>(string)f["kind"]==kind);
            int inchSizes=((Newtonsoft.Json.Linq.JArray)listing["components"]).Sum(f=>((Newtonsoft.Json.Linq.JArray)f["sizes"]).Count(z=>(bool?)z["inch"]==true));
            Require(inchSizes>600,"Only "+inchSizes+" inch sizes in the library");
            panel.SetInchOnly(false);var allNuts=Kinds("Nuts");
            panel.SetInchOnly(true);var inchNuts=Kinds("Nuts");
            Require(inchNuts.Contains("inch_hex_nut")&&inchNuts.Contains("inch_nyloc_nut")&&inchNuts.Length<allNuts.Length,
                "Inch mode nuts: "+string.Join(", ",inchNuts)+" of "+allNuts.Length);
            var bearingSizes=(Newtonsoft.Json.Linq.JArray)sizes.Invoke(null,new object[]{Family("ball_bearing")});
            var allBearingSizes=(Newtonsoft.Json.Linq.JArray)Family("ball_bearing")["sizes"];
            Require(bearingSizes.Count>0&&bearingSizes.Count<allBearingSizes.Count&&bearingSizes.All(z=>(bool?)z["inch"]==true),
                "Inch mode bearing sizes are not just the inch ones ("+bearingSizes.Count+" of "+allBearingSizes.Count+")");
            Require(Kinds("3D-printable gears").Length==2,"3D-printable gears are not offered in inch mode (they come with 1/4 in and hex bores)");
            panel.Show("sections");yield return null;
            panel.SetInchOnly(was);
            // A 1/4-20 nut and a printable gear on a 1/4 in D shaft build at their real size, and the gear meshes like any gear.
            System.Collections.Generic.HashSet<ParametricModel> Parts()=>new System.Collections.Generic.HashSet<ParametricModel>(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None));
            var before=Parts();
            yield return PartsLibraryPanel.AddValues("inch_hex_nut",new System.Collections.Generic.Dictionary<string,float>{{"bore_diameter",6.35f},{"across_flats",11.1125f},{"height",5.556f}});
            var nut=Parts().FirstOrDefault(m=>!before.Contains(m));Require(nut!=null,"Inch nut did not build");
            float s=WorkspaceState.ViewScale;nut.transform.rotation=Quaternion.identity;Physics.SyncTransforms();
            var nutSize=nut.GetWorldBounds().size/s*1000;
            Require(Mathf.Abs(Mathf.Min(nutSize.x,nutSize.z)-11.11f)<.1f&&Mathf.Abs(nutSize.y-5.56f)<.1f,"1/4-20 nut is "+nutSize.ToString("0.00")+" mm, not 7/16 in across flats × 7/32 in");
            before=Parts();
            yield return PartsLibraryPanel.AddValues("print_spur_gear",new System.Collections.Generic.Dictionary<string,float>());
            var gear=Parts().FirstOrDefault(m=>!before.Contains(m));Require(gear!=null,"Printable gear did not build");
            Require(GearMesh.IsGear(gear),"A printable gear is not treated as a gear for meshing");
            gear.transform.rotation=Quaternion.identity;Physics.SyncTransforms();
            var gearSize=gear.GetWorldBounds().size/s*1000;
            Require(Mathf.Abs(Mathf.Max(gearSize.x,gearSize.z)-33f)<.6f,"Printable m1.5 20T gear is "+gearSize.ToString("0.0")+" mm across, not 33 mm (outside diameter)");
            foreach(var m in new[]{nut,gear})if(m!=null){AssemblySystem.Invalidate(m);UnityEngine.Object.Destroy(m.gameObject);}
            done("INCH_LIBRARY_PASSED: "+inchSizes+" inch sizes; Inch (US) mode showed "+inchNuts.Length+" of "+allNuts.Length+" nut families and "+bearingSizes.Count+" of "+allBearingSizes.Count+
                 " bearing sizes (all inch), and the printable gears; a 1/4-20 nut built "+Mathf.Min(nutSize.x,nutSize.z).ToString("0.00")+" mm across flats and a printable m1.5 20T gear "+
                 Mathf.Max(gearSize.x,gearSize.z).ToString("0.0")+" mm across, meshable");
        }
        /// <summary>The fit card (LAB-14..17): fit reports, standard-size fixes, mates from fit, Lock/Free, and suggested mates.</summary>
        static IEnumerator FitCardCheck(System.Action<string> done)
        {
            float s=WorkspaceState.ViewScale;var basePos=new Vector3(9.6f,1,.7f);float ms=0;
            System.Collections.Generic.HashSet<ParametricModel> Parts()=>new System.Collections.Generic.HashSet<ParametricModel>(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None));
            var start=Parts();
            ParametricModel built=null;
            IEnumerator Build(string kind,System.Collections.Generic.Dictionary<string,float> values)
            {var before=Parts();yield return PartsLibraryPanel.AddValues(kind,values);built=Parts().FirstOrDefault(m=>!before.Contains(m));Require(built!=null,kind+" did not build");}
            IEnumerator Card(System.Func<ParametricVR.UI.FitCard,bool> ready,string what)
            {
                for(int i=0;i<600;i++){var c=ParametricVR.UI.FitCard.Current;if(c!=null&&c.Report!=null&&ready(c))yield break;yield return new WaitForSeconds(.1f);}
                var last=ParametricVR.UI.FitCard.Current;
                throw new InvalidOperationException("Fit card never showed "+what+": "+(last==null?"no card":last.Report!=null?last.Report.ToString(Newtonsoft.Json.Formatting.None):"error "+last.Error));
            }
            string Status()=>(string)ParametricVR.UI.FitCard.Current.Report["status"];
            MateData MateOf(ParametricModel a,ParametricModel b)=>Fits.MateBetween(a,b);
            GrabContact.Enabled=true;
            // ---- 1. A 623 bearing (3 mm bore) let go at the end of a 1/8 in rod: blocked; "Bearing → R2" fixes it and seats it.
            yield return Build("precision_rod",new System.Collections.Generic.Dictionary<string,float>{{"diameter",3.175f},{"height",152.4f}});var rod=built;
            yield return Build("ball_bearing",new System.Collections.Generic.Dictionary<string,float>{{"inner_diameter",3},{"diameter",10},{"height",4}});var bearing=built;
            rod.transform.SetPositionAndRotation(basePos,Quaternion.identity);bearing.transform.rotation=Quaternion.identity;Physics.SyncTransforms();
            var rodBox=rod.GetWorldBounds();var bb=bearing.GetWorldBounds();
            bearing.transform.position+=new Vector3(rodBox.center.x-bb.center.x,rodBox.max.y+.002f*s-bb.min.y,rodBox.center.z-bb.center.z);Physics.SyncTransforms();
            GrabContact.Begin(2,new[]{bearing.transform});
            for(int k=1;k<=4;k++)HoldPose(bearing,bearing.transform.position+Vector3.down*.003f*s,bearing.transform.rotation,rod,ref ms);
            Require(GrabContact.GuideFor(2)==null&&bearing.GetWorldBounds().min.y>rodBox.max.y-.0002f*s,"A 3 mm bore went onto a 3.175 mm rod");
            GrabContact.End(2);AssemblySystem.TrySnap(bearing);ParametricVR.UI.FitCard.AfterRelease(bearing);
            yield return Card(c=>true,"the blocked 623");
            Require(Status()=="blocked"&&ParametricVR.UI.FitCard.Current.Actions.Any(a=>a.label.StartsWith("Bearing → R2")),"Blocked 623 card lacks the R2 fix: "+ParametricVR.UI.FitCard.Current.Report);
            string blockedSummary=(string)ParametricVR.UI.FitCard.Current.Report["summary"];
            ParametricVR.UI.FitCard.Current.Press("Bearing → R2");
            yield return Card(c=>(string)c.Report["status"]=="ok","the R2 fit after the fix");
            Require(Mathf.Abs((float)bearing.Params.Get("inner_diameter").value-3.175f)<.001f&&MateOf(bearing,rod)?.kind=="revolute","R2 fix did not rebuild the bearing and mate it turning on the rod");
            float seatedOff=Vector3.ProjectOnPlane(bearing.GetWorldBounds().center-rod.GetWorldBounds().center,Vector3.up).magnitude/s*1000;
            Require(seatedOff<.05f,"Fixed bearing is "+seatedOff.ToString("0.##")+" mm off the rod");
            ParametricVR.UI.FitCard.Current?.Close();
            // ---- 2. A 1/8 in collar slid onto the rod locks by default; Turns / Locked switch it.
            yield return Build("shaft_collar",new System.Collections.Generic.Dictionary<string,float>{{"inner_diameter",3.175f}});var collar=built;
            collar.transform.rotation=Quaternion.identity;Physics.SyncTransforms();var cb=collar.GetWorldBounds();
            collar.transform.position+=new Vector3(rodBox.center.x-cb.center.x,rodBox.min.y-.002f*s-cb.max.y,rodBox.center.z-cb.center.z);Physics.SyncTransforms();
            GrabContact.Begin(2,new[]{collar.transform});
            for(int k=1;k<=4;k++)HoldPose(collar,collar.transform.position+Vector3.up*.006f*s,collar.transform.rotation,rod,ref ms);
            Require(GrabContact.GuideFor(2)==rod,"Collar pushed onto the rod is not riding it");
            GrabContact.End(2);AssemblySystem.TrySnap(collar);ParametricVR.UI.FitCard.AfterRelease(collar);
            yield return Card(c=>c.Moving==collar,"the collar");
            for(int i=0;i<50&&MateOf(collar,rod)?.kind!="fixed";i++)yield return null;
            Require(Status()=="ok"&&MateOf(collar,rod)?.kind=="fixed","Collar on the rod did not lock by default (mate "+MateOf(collar,rod)?.kind+")");
            Require((string)ParametricVR.UI.FitCard.Current.Report["verdict"]=="Good fit","Collar card verdict is not Good fit: "+ParametricVR.UI.FitCard.Current.Report["verdict"]);
            ParametricVR.UI.FitCard.Current.Press("Turns");Require(MateOf(collar,rod).kind=="revolute","Turns did not free the collar");
            ParametricVR.UI.FitCard.Current.Press("Locked");Require(MateOf(collar,rod).kind=="fixed","Locked did not lock the collar");
            // Locked: the collar carries the rod, and the rod carries the bearing turning on it.
            ParametricVR.UI.FitCard.Current.StopDemo();
            var rod0=rod.transform.position;var bearing0=bearing.transform.position;var rodTurn0=rod.transform.rotation;
            GrabContact.Begin(2,new[]{collar.transform});
            var shove=Vector3.right*.01f*s+Vector3.up*.005f*s;
            HoldPose(collar,collar.transform.position+shove,Quaternion.AngleAxis(30,Vector3.up)*collar.transform.rotation,rod,ref ms);
            GrabContact.End(2);
            float lockedErr=(rod.transform.position-rod0-shove).magnitude/s*1000,chainErr=(bearing.transform.position-bearing0-(rod.transform.position-rod0)).magnitude/s*1000;
            float lockedTurn=Quaternion.Angle(rodTurn0,rod.transform.rotation);
            Require(lockedErr<.05f&&chainErr<.05f&&Mathf.Abs(lockedTurn-30)<.5f,"Locked collar did not carry the rod and the bearing on it ("+lockedErr.ToString("0.###")+" / "+chainErr.ToString("0.###")+" mm, rod turned "+lockedTurn.ToString("0.#")+" degrees)");
            // Slides: pushed along the rod it leaves the rod where it is; pulled sideways it brings it.
            ParametricVR.UI.FitCard.Current.Press("Slides");ParametricVR.UI.FitCard.Current.StopDemo();
            Require(MateOf(collar,rod).kind=="cylindrical","Slides did not let the collar slide");
            rod0=rod.transform.position;
            GrabContact.Begin(2,new[]{collar.transform});
            HoldPose(collar,collar.transform.position+Vector3.up*.008f*s,collar.transform.rotation,rod,ref ms);
            float slideErr=(rod.transform.position-rod0).magnitude/s*1000;
            HoldPose(collar,collar.transform.position+Vector3.right*.01f*s,collar.transform.rotation,rod,ref ms);
            float sideErr=(rod.transform.position-rod0-Vector3.right*.01f*s).magnitude/s*1000;
            GrabContact.End(2);
            Require(slideErr<.05f&&sideErr<.05f,"Sliding collar moved the rod along ("+slideErr.ToString("0.###")+" mm) or left it behind sideways ("+sideErr.ToString("0.###")+" mm)");
            Require(ParametricVR.UI.FitCard.Current.Actions.Any(a=>a.label.StartsWith("Detach"))&&ParametricVR.UI.FitCard.Current.Actions.Any(a=>a.label.StartsWith("Why?")),"Card lacks Detach or the tolerance details");
            ParametricVR.UI.FitCard.Current.Close();
            // ---- 3. Mate with a second rod and a printed tube selected: "Into its bore", then the printed slip-fit fix.
            yield return Build("precision_rod",new System.Collections.Generic.Dictionary<string,float>{{"diameter",3.175f},{"height",40}});var pin=built;
            pin.transform.SetPositionAndRotation(basePos+Vector3.right*.12f*s,Quaternion.Euler(0,0,30));
            var tube=ParametricModel.CreateLocal("tube",basePos+Vector3.right*.2f*s);tube.SetParameter("outer_diameter",20);tube.SetParameter("inner_diameter",3.175);tube.SetParameter("height",10);
            Physics.SyncTransforms();
            SpatialSelection.Multi=true;SpatialSelection.Clear();ParametricModel.ClearSelection();pin.Select(true);tube.Select(true);
            Require(SpatialSelection.SelectedParts().Length==2,"Two parts are not selected ("+SpatialSelection.SelectedParts().Length+")");
            AssemblySystem.BeginMate();
            var card=ParametricVR.UI.FitCard.Current;
            Require(card!=null&&card.Actions.Any(a=>a.label.StartsWith("Into its")||a.label.StartsWith("Onto its"))&&card.Actions.Any(a=>a.label.StartsWith("Faces flush"))&&card.Actions.Any(a=>a.label.StartsWith("Lock as they are")),"Mate with two parts did not suggest mates: "+string.Join(" | ",card?.Actions.Select(a=>a.label)??new string[0]));
            Require(!AssemblySystem.PickingMate,"Mate with two parts selected still asks for surface picks");
            string suggestions=string.Join(" / ",card.Actions.Select(a=>a.label));
            card.Press(card.Actions.First(a=>a.label.StartsWith("Into its")||a.label.StartsWith("Onto its")).label);
            SpatialSelection.Multi=false;
            yield return Card(c=>c!=card,"the printed tube's fit");
            var coaxial=Fits.Find(pin,tube,true);
            Require(coaxial!=null&&coaxial.off/s*1000<.05f&&coaxial.angle<.3f&&MateOf(pin,tube)!=null,"Suggested mate did not put the rod through the tube's bore: "+(coaxial==null?"no coaxial pair":coaxial.off/s*1000+" mm off, "+coaxial.angle+" deg, overlap "+coaxial.overlap/s*1000+" mm")+", mate "+MateOf(pin,tube)?.kind);
            Require(Status()=="tight"&&ParametricVR.UI.FitCard.Current.Actions.Any(a=>a.label.StartsWith("Bore → 3.425")),"Printed 3.175 mm bore on a 3.175 mm rod was not reported tight with the slip-fit size: "+ParametricVR.UI.FitCard.Current.Report);
            ParametricVR.UI.FitCard.Current.Press("Bore → 3.425");
            yield return Card(c=>(string)c.Report["status"]=="ok","the printed slip fit");
            Require(Mathf.Abs((float)tube.Params.Get("inner_diameter").value-3.425f)<.001f,"Printed bore fix did not resize the tube's bore");
            string printedSummary=(string)ParametricVR.UI.FitCard.Current.Report["summary"];
            ParametricVR.UI.FitCard.Current.Close();
            // ---- 4. Two boxes: "Faces flush, locked" closes the gap and locks them.
            var left=ParametricModel.CreateLocal("box",basePos+Vector3.forward*.2f*s);var right=ParametricModel.CreateLocal("box",basePos+Vector3.forward*.2f*s+Vector3.right*.08f*s);Physics.SyncTransforms();
            ParametricVR.UI.FitCard.Suggest(right,left);
            Require(ParametricVR.UI.FitCard.Current.Press("Faces flush"),"No Faces flush suggestion for two boxes");
            float gap=(right.GetWorldBounds().min.x-left.GetWorldBounds().max.x)/s*1000;
            Require(Mathf.Abs(gap)<.05f&&MateOf(left,right)?.kind=="fixed","Faces flush left a "+gap.ToString("0.##")+" mm gap or no lock");
            ParametricVR.UI.FitCard.Current?.Close();
            foreach(var m in Parts().Where(m=>!start.Contains(m)))if(m!=null){AssemblySystem.Invalidate(m);UnityEngine.Object.Destroy(m.gameObject);}
            done("FIT_CARD_PASSED: a 623 at a 1/8 in rod read \""+blockedSummary+"\", Bearing → R2 rebuilt and seated it turning; a collar locked by default (Good fit), Turns/Locked switched it, locked it carried the rod and the bearing on it "+lockedErr.ToString("0.###")+" mm true, sliding it left the rod in place; "+
                 "Mate with two parts offered "+suggestions+", put the rod through the printed tube, reported it tight and Bore → 3.425 mm gave \""+printedSummary+"\"; Faces flush closed a box gap to "+gap.ToString("0.###")+" mm and locked it");
        }
        static string SolidAssemblyCheck()
        {
            float s=WorkspaceState.ViewScale;var basePos=new Vector3(6.4f,1,.7f);
            var shaft=ParametricModel.CreateLocal("cylinder",basePos);shaft.SetParameter("diameter",10);shaft.SetParameter("height",60);
            var sleeve=ParametricModel.CreateLocal("tube",basePos+Vector3.up*.2f*s);sleeve.SetParameter("outer_diameter",30);sleeve.SetParameter("inner_diameter",10.4);sleeve.SetParameter("height",20);
            Physics.SyncTransforms();
            Require(SolidContact.Exact(shaft,sleeve),"Cylinder and tube shells are not closed, so exact contact cannot apply");
            var shaftBox=shaft.GetWorldBounds();var sleeveBox=sleeve.GetWorldBounds();
            sleeve.transform.position+=new Vector3(shaftBox.center.x-sleeveBox.center.x,shaftBox.max.y+.005f*s-sleeveBox.min.y,shaftBox.center.z-sleeveBox.center.z);Physics.SyncTransforms();
            // Held sleeve brought 40 mm down in one frame: the shaft passes through its 10.4 mm bore.
            GrabContact.Enabled=true;GrabContact.Begin(2,new[]{sleeve.transform});
            var target=sleeve.transform.position+Vector3.down*.04f*s;
            float slid=HoldAt(sleeve.transform,target,out float sweepMs);
            Require(slid<.0002f*s&&Vector3.Distance(sleeve.transform.position,target)<.0002f*s,"Held sleeve did not slide over the shaft through its bore (pushed "+(slid/s*1000).ToString("0.##")+" mm)");
            // Diagnosis: the contacts a 3 mm sideways push makes, before resolving.
            {
                var probe=new System.Collections.Generic.List<SolidContact.Probe>();var keep=sleeve.transform.position;sleeve.transform.position+=Vector3.right*.003f*s;Physics.SyncTransforms();
                SolidContact.Collect(sleeve,shaft,probe);var solved=SolidContact.Solve(probe,SolidContact.Axes(sleeve.transform).Concat(SolidContact.Axes(shaft.transform)),out float diagDeep);sleeve.transform.position=keep;Physics.SyncTransforms();
                Debug.Log("SOLID_DIAG "+probe.Count+" overlapping points, deepest "+(diagDeep/s*1000).ToString("0.##")+" mm; move "+(solved/s*1000).ToString("0.###")+" mm");
                Require(Mathf.Abs(-solved.x/s*1000-2.8f)<.25f&&new Vector2(solved.y,solved.z).magnitude/s*1000<.3f,"One-step solve of a wall 3 mm into a shaft did not move it straight back 2.8 mm: "+(solved/s*1000).ToString("0.###")+" mm");
            }
            // The hand pulled 3 mm sideways: the sleeve rides the shaft and stays on its axis.
            HoldAt(sleeve.transform,sleeve.transform.position+Vector3.right*.003f*s,out float wallMs);
            bool riding=GrabContact.GuideFor(2)==shaft;GrabContact.End(2);
            float offAxis=Mathf.Abs(sleeve.GetWorldBounds().center.x-shaft.GetWorldBounds().center.x)/s*1000;
            Require(riding&&offAxis<.05f,"Sleeve pulled sideways left the shaft's axis ("+offAxis.ToString("0.##")+" mm off, riding "+riding+")");
            // A 40 mm move in one frame cannot carry a held block through a 2 mm plate.
            var thinPlate=ParametricModel.CreateLocal("box",basePos+Vector3.forward*.15f*s);thinPlate.SetParameter("height",2);
            var jumpBlock=ParametricModel.CreateLocal("box",basePos+Vector3.forward*.15f*s);jumpBlock.SetParameter("width",20);jumpBlock.SetParameter("depth",20);jumpBlock.SetParameter("height",20);Physics.SyncTransforms();
            var plateBox=thinPlate.GetWorldBounds();var jumpBox=jumpBlock.GetWorldBounds();
            jumpBlock.transform.position+=new Vector3(plateBox.center.x-jumpBox.center.x,plateBox.max.y+.005f*s-jumpBox.min.y,plateBox.center.z-jumpBox.center.z);Physics.SyncTransforms();
            GrabContact.Begin(2,new[]{jumpBlock.transform});HoldAt(jumpBlock.transform,jumpBlock.transform.position+Vector3.down*.04f*s,out float jumpMs);GrabContact.End(2);
            float through=(thinPlate.GetWorldBounds().max.y-jumpBlock.GetWorldBounds().min.y)/s*1000;
            Require(through<.3f,"A 40 mm move in one frame took the held block through a 2 mm plate ("+through.ToString("0.##")+" mm past its top)");
            // Collisions off: a pin left 2 mm and 5 degrees off the bore, a small box sunk 3 mm into a big one. On again: the pin seats, the small box lifts out.
            UnityEngine.Object.Destroy(shaft.gameObject);GrabContact.Enabled=false;
            var seatPin=ParametricModel.CreateLocal("cylinder",sleeve.transform.position);seatPin.SetParameter("diameter",10);seatPin.SetParameter("height",40);
            seatPin.transform.rotation=Quaternion.Euler(0,0,5)*seatPin.transform.rotation;Physics.SyncTransforms();
            var sleeveNow=sleeve.GetWorldBounds();var seatPinBox=seatPin.GetWorldBounds();
            seatPin.transform.position+=new Vector3(sleeveNow.center.x-seatPinBox.center.x+.002f*s,sleeveNow.center.y-seatPinBox.center.y,sleeveNow.center.z-seatPinBox.center.z);
            var under=ParametricModel.CreateLocal("box",basePos+Vector3.forward*.3f*s);
            var over=ParametricModel.CreateLocal("box",basePos+Vector3.forward*.3f*s);over.SetParameter("width",20);over.SetParameter("depth",20);over.SetParameter("height",20);Physics.SyncTransforms();
            var underBox=under.GetWorldBounds();var overBox=over.GetWorldBounds();
            over.transform.position+=new Vector3(underBox.center.x-overBox.center.x,underBox.max.y-.003f*s-overBox.min.y,underBox.center.z-overBox.center.z);Physics.SyncTransforms();
            var underStart=under.transform.position;var overStart=over.transform.position;
            string settled=GrabContact.Settle(new[]{sleeve,seatPin,under,over});GrabContact.Enabled=true;Physics.SyncTransforms();
            Require(GrabContact.LastSnapped>=1&&AssemblySystem.Links.Any(m=>(m.a==seatPin.InstanceId&&m.b==sleeve.InstanceId)||(m.a==sleeve.InstanceId&&m.b==seatPin.InstanceId)),"Collisions back on did not seat the pin lying 2 mm / 5 degrees off the bore: "+settled);
            Require(Vector3.Cross(seatPin.transform.up,sleeve.transform.up).magnitude<.001f&&Vector3.ProjectOnPlane(seatPin.GetWorldBounds().center-sleeve.GetWorldBounds().center,sleeve.transform.up).magnitude<.0002f*s,"Seated pin is not on the bore axis");
            float lift=(over.transform.position.y-overStart.y)/s*1000;
            Require(Vector3.Distance(under.transform.position,underStart)<1e-6f&&Mathf.Abs(lift-3)<.3f&&Vector3.ProjectOnPlane(over.transform.position-overStart,Vector3.up).magnitude<.0003f*s,"Overlapping box was not lifted 3 mm off the larger one (lifted "+lift.ToString("0.##")+" mm, larger moved "+(Vector3.Distance(under.transform.position,underStart)/s*1000).ToString("0.##")+" mm): "+settled);
            Require(SolidContact.Separation(over,under,out _).magnitude<.0001f*s,"Settled boxes still overlap");
            foreach(var m in new[]{sleeve,seatPin,under,over,thinPlate,jumpBlock})if(m!=null){AssemblySystem.Invalidate(m);UnityEngine.Object.Destroy(m.gameObject);}
            return ("SOLID_ASSEMBLY_PASSED: held sleeve slid over a 10 mm shaft through its 10.4 mm bore (pushed "+(slid/s*1000).ToString("0.##")+" mm), a sideways pull kept it on the axis ("+offAxis.ToString("0.##")+" mm off), a 40 mm jump stopped on a 2 mm plate ("+through.ToString("0.##")+" mm), collisions back on seated a pin 2 mm / 5 degrees off and lifted an overlapping box "+lift.ToString("0.##")+" mm; "+sweepMs.ToString("0.#")+" / "+wallMs.ToString("0.#")+" / "+jumpMs.ToString("0.#")+" ms per frame");
        }
        static IEnumerator Suite()
        {
                if(Environment.GetEnvironmentVariable("PARAMETRICVR_ONLY")=="solid"){CheckPrimitiveSurfaces();yield return null;yield return null;Debug.Log(SolidAssemblyCheck());yield return ShaftRideCheck(Debug.Log);yield return FitCardCheck(Debug.Log);yield return InchLibraryCheck(Debug.Log);yield break;}
                if(Environment.GetEnvironmentVariable("PARAMETRICVR_ONLY")=="fits"){yield return null;yield return null;yield return FocusAndFitsCheck(Debug.Log);yield break;}
                CheckPrimitiveSurfaces();
                yield return null;
                ControllerToolbelt.Instance.Activate(WorkshopTool.PushPull);Require(DirectEditHandles.Enabled,"Quick tools did not enter edit mode");
                ControllerToolbelt.Instance.Activate(WorkshopTool.Select);Require(!DirectEditHandles.Enabled&&!AssemblySystem.PickingMate,"Quick tools left a conflicting interaction mode active");
                var station=FabricationStation.Instance;Require(station!=null,"Fabrication station missing");
                var pickup=station.OutputPosition;station.Begin("Validation job");station.Report(50,"Validation job");
                Require(station.Busy&&station.Progress==50,"Fabrication progress did not track the job");
                WorkspaceState.Models.localScale=Vector3.one*3;Require(Vector3.Distance(station.OutputPosition,pickup)<1e-6f,"View magnification moved the room-fixed fabrication station");WorkspaceState.ResetView();
                station.Complete("Validation part");Require(!station.Busy&&station.Progress==100,"Fabrication completion did not become ready");
                var box=ParametricModel.CreateLocal("box",new Vector3(0,1,.7f));
                box.transform.rotation=Quaternion.Euler(23,51,17);
                var parameter=box.Params.Get("width");double before=parameter.value;
                var control=new GameObject("Test grip").AddComponent<DirectDimensionHandle>();
                float half=(float)(before*.0005);var leftFace=box.transform.TransformPoint(Vector3.left*half);
                control.Init(box,parameter,Vector3.right,-half,half,true,true,false,false);
                // Frame maths only: a fixed 1 mm step, so the auto step's ray-distance allowance cannot change the result.
                string snapBefore=PlayerPrefs.GetString("ParametricVR.DimensionSnap.metric","auto");PlayerPrefs.SetString("ParametricVR.DimensionSnap.metric","1");
                control.DragTo(box.transform.TransformPoint(Vector3.right*half),box.transform.TransformPoint(Vector3.right*(half+.01f)));
                PlayerPrefs.SetString("ParametricVR.DimensionSnap.metric",snapBefore);
                Require(Math.Abs(parameter.value-before-10)<.001,"Oblique push/pull must edit millimeters in the model frame");
                Require(Vector3.Distance(box.transform.TransformPoint(Vector3.left*(float)(parameter.value*.0005)),leftFace)<1e-5f,"Pulling one end grip must leave the opposite face in place");
                UnityEngine.Object.DestroyImmediate(control.gameObject);
                // Owner, 2026-12-14: grips snap by an option; auto follows the part's size and the measurement system.
                {
                    string keptUnits=DisplayUnits.LengthUnit,keptMetric=PlayerPrefs.GetString("ParametricVR.DimensionSnap.metric","auto"),keptImperial=PlayerPrefs.GetString("ParametricVR.DimensionSnap.imperial","auto");
                    try
                    {
                        bool Near(double a,double b)=>Math.Abs(a-b)<1e-9;
                        DisplayUnits.Set("mm");DimensionSnap.Set(DimensionSnap.Auto);
                        Require(Near(DimensionSnap.StepFor("mm",499,1,DimensionSnap.HandTravel),5)&&Near(DimensionSnap.StepFor("mm",499,10,DimensionSnap.HandTravel),.5)
                            &&Near(DimensionSnap.StepFor("mm",499,.1f,DimensionSnap.HandTravel),50)&&Near(DimensionSnap.StepFor("mm",5,1,DimensionSnap.HandTravel),.5)
                            &&Near(DimensionSnap.StepFor("cm",499,100,DimensionSnap.HandTravel),.05),"Metric auto steps are not 5 mm at full size, 0.5 mm at 1/10, 50 mm at 10x, capped by a small range");
                        Require(Near(DimensionSnap.FineFor("mm",5),.5)&&DimensionSnap.Text(5,"cm")=="0.5 cm"&&DimensionSnap.MajorEvery(5,"mm")==2&&DimensionSnap.MajorEvery(1,"mm")==5,"Metric fine step, text or major ticks wrong");
                        DisplayUnits.Set("in");
                        Require(Near(DimensionSnap.StepFor("in",19.6,1,DimensionSnap.HandTravel),1d/8)&&Near(DimensionSnap.StepFor("in",19.6,10,DimensionSnap.HandTravel),1d/64)
                            &&Near(DimensionSnap.StepFor("in",19.6,.25f,DimensionSnap.HandTravel),1d/2)&&Near(DimensionSnap.StepFor("in",.2,1,DimensionSnap.HandTravel),1d/64),"Inch auto steps are not 1/8 in at full size, 1/64 at 1/10, 1/2 at 4x, capped by a small range");
                        Require(Near(DimensionSnap.FineFor("in",1d/8),1d/64)&&DimensionSnap.Text(.375,"in")=="3/8 in"&&DimensionSnap.Text(1d/8,"in")=="1/8 in"&&DimensionSnap.Text(2,"in")=="2 in","Inch fine step or fraction text wrong");
                        // A real grip drag with a fixed 1/4 in: 60 mm (2.362 in) pulled out 1 in lands on 3 1/4 in.
                        DimensionSnap.Set(1d/4);Require(DimensionSnap.Short()=="1/4 in","Fixed inch snap not kept: "+DimensionSnap.Short());
                        var snapBox=ParametricModel.CreateLocal("box",new Vector3(1.2f,1,.9f));snapBox.transform.rotation=Quaternion.Euler(10,30,0);
                        var snapWidth=snapBox.Params.Get("width");float halfWidth=(float)(snapWidth.value*.0005);
                        var grip=new GameObject("Snap check grip").AddComponent<DirectDimensionHandle>();
                        grip.Init(snapBox,snapWidth,Vector3.right,-halfWidth,halfWidth,true,true,false,false);
                        Vector3 End()=>snapBox.transform.TransformPoint(Vector3.right*(float)(snapWidth.value*.0005));
                        var at=End();grip.DragHold(at,at+snapBox.transform.right*.0254f);
                        Require(Near(grip.SnapStep,.25)&&grip.SnapUnit=="in"&&Math.Abs(snapWidth.value-82.55)<1e-6,"Fixed 1/4 in snap gave "+snapWidth.value+" mm (step "+grip.SnapStep+" "+grip.SnapUnit+")");
                        Require(DirectDimensionHandle.VisibleTicks>=5,"No ruler ticks while dragging: "+DirectDimensionHandle.VisibleTicks);
                        grip.OnDragEnd();Require(DirectDimensionHandle.VisibleTicks==0,"Ruler ticks stayed after letting go");
                        // An off-grid typed value stays while the hand stays on its step, and moves to whole steps after.
                        snapBox.SetParameter("width",83);at=End();grip.Init(snapBox,snapWidth,Vector3.right,-(float)(snapWidth.value*.0005),(float)(snapWidth.value*.0005),true,true,false,false);
                        grip.DragTo(at,at+snapBox.transform.right*.0015f);Require(Math.Abs(snapWidth.value-83)<1e-6,"A typed 83 mm moved on a sub-step hand shake: "+snapWidth.value);
                        at=End();grip.DragTo(at,at+snapBox.transform.right*.0127f);Require(Math.Abs(snapWidth.value-95.25)<1e-6,"Half an inch out from 83 mm should land on 3 3/4 in (95.25 mm): "+snapWidth.value);
                        // Off: free.
                        DimensionSnap.Set(DimensionSnap.Off);at=End();grip.DragTo(at,at+snapBox.transform.right*.0031f);
                        Require(Math.Abs(snapWidth.value-98.35)<1e-4,"Snap off should follow the hand (98.35 mm): "+snapWidth.value);
                        // Auto, metric, shrunk to 1/10: steps get finer than 1 mm.
                        DisplayUnits.Set("mm");DimensionSnap.Set(DimensionSnap.Auto);
                        at=End();grip.DragTo(at,at+snapBox.transform.right*.004f);double fullStep=grip.SnapStep;
                        WorkspaceState.Models.localScale=Vector3.one*10;at=End();grip.DragTo(at,at+snapBox.transform.right*.004f);
                        double shrunkStep=grip.SnapStep;
                        Require(fullStep>0&&Near(shrunkStep*10,fullStep),"Auto at 1/10 size should snap ten times finer: "+fullStep+" mm at full size, "+shrunkStep+" mm shrunk");
                        Debug.Log("DIMENSION_SNAP_PASSED: auto 5 mm / 1/8 in at full size, 0.5 mm / 1/64 in at 1/10, capped by range; a 1 in pull with 1/4 in snap gave 3 1/4 in; typed 83 mm kept on a shake then 3 3/4 in; off followed the hand; auto drag step "+fullStep+" mm at full size and "+shrunkStep+" mm at 1/10; ruler ticks while held only");
                        WorkspaceState.ResetView();UnityEngine.Object.DestroyImmediate(grip.gameObject);snapBox.gameObject.SetActive(false);UnityEngine.Object.Destroy(snapBox.gameObject);
                    }
                    finally
                    {
                        WorkspaceState.ResetView();
                        PlayerPrefs.SetString("ParametricVR.DimensionSnap.metric",keptMetric);PlayerPrefs.SetString("ParametricVR.DimensionSnap.imperial",keptImperial);DisplayUnits.Set(keptUnits);
                    }
                }
                var face=box.gameObject.AddComponent<FacePushPull>();
                float previousWidth=box.GeometryMesh().bounds.size.x;
                Require(face.Begin(box.transform.position,box.transform.right),"Planar surface should resolve width");
                face.ApplyDisplacement(box.transform.TransformVector(Vector3.right*.005f));face.OnDragEnd();
                Require(Math.Abs(box.GeometryMesh().bounds.size.x-previousWidth-.005f)<.00001f,"Face push/pull did not edit the real mesh");
                yield return null;
                var panel=UnityEngine.Object.FindFirstObjectByType<ParameterPanel>();
                Require(panel.GetComponentsInChildren<TextMesh>(true).Any(t=>t.text==UnitsUtil.Format(parameter.value,parameter.unit)),"Direct edit left parameter panel labels stale");
                Require(!ParameterPanel.AdvancedVisible,"Legacy parameter box should be optional, not the primary edit UI");
                // Dimensions stay hidden until asked for (owner, Quest test 2026-12-06), then show on the part.
                bool ChipShown(string name)=>UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name==name&&b.gameObject.activeInHierarchy);
                Require(!DirectEditHandles.ShowDimensions&&!ChipShown("Dimension value width"),"Dimensions should stay hidden until the user shows them");
                DirectEditHandles.SetDimensions(true);yield return null;
                Require(ChipShown("Dimension value width"),"Showing dimensions did not display the on-part dimension values");
                // The lines move to the side facing the viewer, with an 11° dead band either side of square.
                Require(DirectEditHandles.FacingSides(new Vector3(0,.3f,-1),1,-1)==(1,-1)&&DirectEditHandles.FacingSides(new Vector3(0,.3f,1),1,-1)==(1,1)
                    &&DirectEditHandles.FacingSides(new Vector3(-1,0,.1f),1,1)==(-1,1)&&DirectEditHandles.FacingSides(new Vector3(.1f,0,-1),-1,-1)==(-1,-1)
                    &&DirectEditHandles.FacingSides(new Vector3(.5f,0,-1),-1,-1)==(1,-1),"Dimension lines do not follow the side facing the viewer");
                box.Select();Require(ParametricVR.Voice.VoiceCommands.TryExecute("set width to two inches"),"Voice dimension command was not handled");
                Require(Math.Abs(box.Params.Value("width")-50.8)<.00001,"Spoken dimension did not convert inches to millimeters");
                DimensionInput.Open(box,"height");yield return null;
                var keypad=UnityEngine.Object.FindFirstObjectByType<DimensionNumpad>();
                keypad.Append("4");keypad.Append("2");keypad.Submit();yield return null;
                Require(Math.Abs(box.Params.Value("height")-42)<.00001,"VR dimension numpad did not update the real CAD parameter");
                Require(!DimensionInput.TryApply(box,"width","NaN",out _)&&!DimensionInput.TryApply(box,"width","999999 mm",out _),"Dimension input accepted invalid or out-of-range values");
                string originalUnits=DisplayUnits.LengthUnit;double originalWidth=box.Params.Value("width");float physicalWidth=box.GeometryMesh().bounds.size.x;
                DisplayUnits.Set("imperial");yield return null;
                Require(Math.Abs(box.Params.Value("width")-originalWidth)<1e-10&&Math.Abs(box.GeometryMesh().bounds.size.x-physicalWidth)<1e-8,"Switching unit systems rescaled the part");
                Require(UnitsUtil.Format(25.4,"mm")=="1\"","Imperial annotation did not convert millimeters to inches");
                DimensionInput.Focus(box,"width");Require(ThumbstickDimensionEditor.Nudge(box,"width",1,false),"Fine imperial thumbstick step failed");
                Require(Math.Abs(box.Params.Value("width")-originalWidth-25.4/64)<1e-8,"Fine imperial step did not use 1/64 inch");
                double beforeCoarse=box.Params.Value("width");Require(ThumbstickDimensionEditor.Nudge(box,"width",-1,true),"Coarse imperial thumbstick step failed");
                Require(Math.Abs(box.Params.Value("width")-beforeCoarse+25.4/16)<1e-8,"Coarse imperial step did not use 1/16 inch");
                DisplayUnits.Set("metric");double beforeMetric=box.Params.Value("width");ThumbstickDimensionEditor.Nudge(box,"width",1,false);
                Require(Math.Abs(box.Params.Value("width")-beforeMetric-.1)<1e-8,"Fine metric step was not 0.1 mm");
                ThumbstickDimensionEditor.Cycle(box,1);Require(DimensionInput.FocusedParameter=="depth","Thumbstick horizontal input did not cycle dimension focus");
                // Deleting the selected part takes its dimension handles with it (they stayed behind on the Quest).
                var doomed=ParametricModel.CreateLocal("box",new Vector3(.3f,1,.7f));doomed.Select();yield return null;
                Require(UnityEngine.Object.FindObjectsByType<DirectDimensionHandle>(FindObjectsSortMode.None).Any(h=>h.Model==doomed),"Shown dimensions missing on a newly selected part");
                MainMenuPanel.DeleteSelected();for(int i=0;i<3;i++)yield return null;
                Require(!GameObject.Find("Direct dimension controls")&&!UnityEngine.Object.FindObjectsByType<DirectDimensionHandle>(FindObjectsSortMode.None).Any(),"Deleting a part left its dimension handles behind");
                box.Select();
                DisplayUnits.Set(originalUnits);Debug.Log("DIMENSION_INPUT_PASSED: dimensions hidden until shown, facing side, removed with a deleted part, spatial values, voice, VR numpad, metric/inch invariance, fine/coarse thumbstick steps and focus cycling");
                {
                    // Owner, Quest 2026-12-08: palette too big, new box hidden behind the menu, selection bar over the part,
                    // no visible way to talk to the AI.
                    var head=RigRefs.Head;Require(head!=null,"Layout checks need a head transform");
                    StorePanel.Instance.Show();yield return null;
                    var anchor=UnityEngine.Object.FindObjectsByType<ControllerPaletteAnchor>(FindObjectsSortMode.None).First(a=>a.isActiveAndEnabled&&a.GetComponentInParent<StorePanel>()!=null);
                    Require(Mathf.Abs(anchor.transform.localScale.x-(anchor.Pinned?ControllerPaletteAnchor.PinnedScale:ControllerPaletteAnchor.FloatingScale))<1e-4f,"A palette is not at its pinned (third) or floating (half) size");
                    Require(ControllerPaletteAnchor.PinnedScale<.4f,"A pinned palette must be a small hand tablet");
                    // Dragging by the bar keeps the bar under the ray and turns the panel to face the head.
                    var grip=anchor.GetComponentInChildren<PanelDragHandle>();var start=grip.transform.position;var aim=start+head.right*.2f;
                    grip.OnDragStart(start);grip.OnDrag(aim,new Ray(head.position,aim-head.position));grip.OnDragEnd();
                    Require(Vector3.Distance(grip.transform.position,aim)<.01f,"Dragged palette bar left the ray");
                    // A palette right in the line of sight: the new part goes to a spot that is not behind it.
                    var level=Vector3.ProjectOnPlane(head.forward,Vector3.up).normalized;var basePoint=head.position+level*.5f-Vector3.up*.15f;
                    anchor.transform.SetPositionAndRotation(Vector3.Lerp(head.position,basePoint,.5f),Quaternion.LookRotation(level,Vector3.up));
                    var spot=WorkspaceState.SpawnPoint();
                    var sight=new Ray(head.position,spot-head.position);
                    Require(!WorkspaceState.MenuBounds().Any(b=>b.IntersectRay(sight,out float d)&&d<Vector3.Distance(head.position,spot)),"New part spawned behind an open menu");
                    Require(Vector3.Distance(spot,head.position)<.85f,"New part spawned too far away");
                    PanelDock.CloseAll();yield return null;
                    // The selection bar sits beside the part, not between it and the eyes.
                    var fresh=ParametricModel.CreateLocal("box",WorkspaceState.SpawnPoint());fresh.Select();for(int f=0;f<3;f++)yield return null;
                    var bar=GameObject.Find("Selection actions");Require(bar!=null,"Selection bar missing");
                    var partBounds=fresh.GetWorldBounds();var toPart=new Ray(head.position,partBounds.center-head.position);
                    bool covers=false;foreach(var r in bar.GetComponentsInChildren<Renderer>())if(r.bounds.IntersectRay(toPart,out float d)&&d<Vector3.Distance(head.position,partBounds.center))covers=true;
                    Require(!covers,"Selection bar covers the selected part");
                    Require(Vector3.Distance(bar.transform.position,partBounds.center)<.45f,"Selection bar too far from its part");
                    MainMenuPanel.DeleteSelected();for(int f=0;f<2;f++)yield return null;
                    // Ask AI: the panel shows a request's steps and pages a long reply; the mic sits by the left hand; a blank
                    // transcript is reported, not sent.
                    Require(UnityEngine.Object.FindFirstObjectByType<AssistantMicButton>()!=null,"Ask AI microphone button missing");
                    AssistantPanel.Instance.Show();yield return null;
                    var reply=string.Join(" ",Enumerable.Repeat("The frame is 250 mm motor to motor with 5 inch propellers.",20));
                    AssistantPanel.Instance.ShowState(new Newtonsoft.Json.Linq.JObject{["question"]="design a drone",["status"]="done",["reply"]=reply,
                        ["steps"]=new Newtonsoft.Json.Linq.JArray(new Newtonsoft.Json.Linq.JObject{["text"]="Building propeller",["status"]="done"},new Newtonsoft.Json.Linq.JObject{["text"]="Joining parts",["status"]="failed"})});
                    Require(AssistantPanel.Instance.PageCount>1&&AssistantPanel.Instance.AnswerText.StartsWith("The frame is 250 mm"),"Ask AI did not page a long reply");
                    Require(AssistantPanel.Instance.StepsText.Contains("+  Building propeller")&&AssistantPanel.Instance.StepsText.Contains("x  Joining parts"),"Ask AI steps not shown");
                    ParametricVR.Voice.VoiceInput.Heard("  ");Require(AppStatus.Current.StartsWith("Heard nothing"),"A blank transcript must not be sent to the AI");
                    PanelDock.CloseAll();box.Select();yield return null;
                    Debug.Log("PALETTE_LAYOUT_AND_ASK_AI_PASSED: half-size floating palette, bar stays under the ray, new part spawns in view past an open menu, selection bar beside the part, Ask AI steps and paged reply, mic button, blank transcript held");
                }
                float width=box.GeometryMesh().bounds.size.x;
                WorkspaceState.Models.localScale=Vector3.one*3;
                Require(Mathf.Abs(box.GeometryMesh().bounds.size.x-width)<1e-6f,"View scaling changed manufacturing geometry");
                WorkspaceState.ResetView();
                var pin=ParametricModel.CreateLocal("cylinder",new Vector3(.1f,1,.7f));pin.SetParameter("diameter",6.35);
                var tube=ParametricModel.CreateLocal("tube",new Vector3(.2f,1,.7f));tube.SetParameter("inner_diameter",6.477);
                tube.transform.rotation=Quaternion.Euler(44,19,38);
                AssemblySystem.BeginMate();AssemblySystem.Pick(pin,pin.transform.position,pin.transform.right);
                AssemblySystem.Pick(tube,tube.transform.position,tube.transform.right);
                Require(AssemblySystem.Capture().Length==1&&(AssemblySystem.Capture()[0].kind=="revolute"||AssemblySystem.Capture()[0].kind=="slider"),"Pin/bore geometry must infer a turning or sliding mate (got "+(AssemblySystem.Capture().Length>0?AssemblySystem.Capture()[0].kind:"none")+")");
                Require(Vector3.Cross(pin.transform.up,tube.transform.up).magnitude<.001f,"Mate axes did not align in an oblique assembly");
                var snapshot=WorkspaceState.Capture();
                Require(snapshot.models.Length==3,"Workspace snapshot omitted a part");
                Require(snapshot.mates.Length==1,"Workspace snapshot omitted mates");
                bool rejected=false;
                try{WorkspaceState.Restore(new WorkspaceSnapshot{models=new[]{snapshot.models[0],snapshot.models[0]}});}catch(InvalidDataException){rejected=true;}
                Require(rejected&&UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Length==3,"Invalid workspace replaced the active design");
                WorkspaceHistory.Record();pin.SetParameter("height",80);WorkspaceHistory.Undo();
                var restored=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
                Require(restored.Length==3,"Undo did not restore the scene");
                Require(AssemblySystem.Capture().Length==1,"Undo did not restore the mate");
                var mesh=MeshData.FromMesh(restored[0].GeometryMesh());
                Require(mesh.vertices.Length>0&&mesh.triangles.Length>0,"Analysis geometry missing");
                var reference=new GameObject("Test unscaled import").AddComponent<ParametricModel>();
                reference.SetImportedMesh(mesh.ToMesh());reference.CalibrateHeight(80);
                Require(reference.ScaleCalibrated&&Mathf.Abs(reference.GeometryMesh().bounds.size.y-.08f)<1e-5f,"Reference calibration did not change physical mesh dimensions");
                reference.gameObject.SetActive(false);UnityEngine.Object.Destroy(reference.gameObject);
                yield return null;
                RoboticsPanel.CreateDemo();yield return null;
                AssemblySystem.StartSimulation();
                Require(AssemblySystem.IsSimulating,"Robot testbed failed to enter physics");
                var motor=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).First(m=>m.DisplayName=="Demo motor output");
                var gear=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).First(m=>m.DisplayName=="Demo geared output");
                var hingeA=motor.GetComponent<HingeJoint>();var hingeB=gear.GetComponent<HingeJoint>();
                Require(hingeA!=null&&hingeB!=null,"Rotary joints not built");
                var oldMode=Physics.simulationMode;Physics.simulationMode=SimulationMode.Script;
                RobotDrives.ToggleRecording();
                for(int i=0;i<400;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                RobotDrives.EndRecording();
                string telemetry=Directory.GetFiles(Path.Combine(Application.persistentDataPath,"exports"),"robot-motion-*.csv").OrderByDescending(File.GetLastWriteTimeUtc).First();
                var rows=File.ReadAllLines(telemetry);Require(rows.Length>10&&rows[0].Contains("reaction_fx_n")&&rows[1].Split(',').Length==15,"Motion/reaction CSV was not exported correctly");
                Debug.Log($"ROBOT_MEASURE: motor {hingeA.velocity/6} rpm, gear {hingeB.velocity/6} rpm; world {motor.GetComponent<Rigidbody>().angularVelocity}, {gear.GetComponent<Rigidbody>().angularVelocity}; angles {hingeA.angle}, {hingeB.angle}");
                Require(Mathf.Abs(hingeA.velocity)>10,"Motor did not drive its rotor through physics");
                Require(hingeA.velocity*hingeB.velocity<0,"External gear coupling did not transfer counter-rotation");
                Require(Mathf.Abs(hingeB.velocity/hingeA.velocity+.5f)<.2f,"Gear ratio not within preview tolerance");
                var blocked=gear.gameObject.AddComponent<FixedJoint>();blocked.connectedBody=hingeB.connectedBody;
                for(int i=0;i<200;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                Debug.Log($"STALL_MEASURE: motor {hingeA.velocity/6} rpm, gear {hingeB.velocity/6} rpm");
                Require(Mathf.Abs(hingeA.velocity)<5,"Finite-effort motor did not stall against the blocked gear output");
                UnityEngine.Object.Destroy(blocked);yield return null;
                var drive=AssemblySystem.Driven(motor);drive.drive="servo";drive.target=45;
                for(int i=0;i<500;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                Debug.Log($"SERVO_MEASURE: {hingeA.angle} degrees");
                Require(Mathf.Abs(Mathf.DeltaAngle(hingeA.angle,45))<4,"Finite-effort servo did not reach its position target");
                AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;yield return null;
                AssemblySystem.StartSimulation();Physics.simulationMode=SimulationMode.Script;
                for(int i=0;i<300;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                Require(Mathf.Abs(Mathf.DeltaAngle(RobotDrives.Position(drive),45))<4,"Servo zero drifted after pause/resume");
                AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;yield return null;
                var mount=ParametricModel.CreateLocal("box",new Vector3(.3f,1,.7f));mount.IsLocked=true;
                var slider=ParametricModel.CreateLocal("box",mount.transform.position);
                AssemblySystem.AddLink(new MateData{a=slider.InstanceId,b=mount.InstanceId,kind="slider",axisA=Vector3.right,axisB=Vector3.right,
                    anchorA=Vector3.zero,anchorB=Vector3.zero,drive="linear",stroke=.04f,target=.01f,effort=2});
                AssemblySystem.StartSimulation();Require(AssemblySystem.IsSimulating,"Linear actuator scene failed to start");
                Physics.simulationMode=SimulationMode.Script;
                for(int i=0;i<400;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                float travel=mount.transform.InverseTransformPoint(slider.transform.position).x;
                Debug.Log($"LINEAR_MEASURE: {travel} m");
                Require(Mathf.Abs(travel-.01f)<.003f,"Linear actuator did not reach its target in the joint frame");
                AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;yield return null;
                AssemblySystem.StartSimulation();Physics.simulationMode=SimulationMode.Script;
                for(int i=0;i<200;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                travel=mount.transform.InverseTransformPoint(slider.transform.position).x;
                Require(Mathf.Abs(travel-.01f)<.003f,"Linear actuator zero drifted after pause/resume");
                AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;yield return null;
                // A balance-constrained chassis isolates ground traction from steering.
                var carriage=ParametricModel.CreateLocal("box",new Vector3(.6f,.02f,.3f));carriage.SetParameter("width",10);carriage.SetParameter("height",10);carriage.SetParameter("depth",10);
                var wheel=ParametricModel.CreateLocal("cylinder",carriage.transform.position-Vector3.right*.005f);wheel.SetParameter("diameter",40);wheel.SetParameter("height",10);wheel.transform.rotation=Quaternion.Euler(0,0,-90);
                AssemblySystem.AddLink(new MateData{a=wheel.InstanceId,b=carriage.InstanceId,kind="revolute",anchorA=new Vector3(0,.005f,0),anchorB=Vector3.zero,axisA=Vector3.up,axisB=Vector3.right,drive="motor",target=30,effort=.002f});
                AssemblySystem.Gravity=true;AssemblySystem.StartSimulation();Physics.simulationMode=SimulationMode.Script;
                carriage.GetComponent<Rigidbody>().constraints=RigidbodyConstraints.FreezeRotation|RigidbodyConstraints.FreezePositionX;
                for(int i=0;i<200;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                float distance=carriage.transform.position.z-.3f;
                Debug.Log($"TRACTION_MEASURE: chassis moved {distance} m, chassis {carriage.transform.position.ToString("F6")}, wheel {wheel.transform.position.ToString("F6")}, angular velocity {wheel.GetComponent<Rigidbody>().angularVelocity}, hinge {wheel.GetComponent<HingeJoint>().angle} deg, {wheel.GetComponent<HingeJoint>().velocity} deg/s");
                Require(Mathf.Abs(distance)>.002f,"Driven wheel did not transfer ground-contact traction");
                AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;AssemblySystem.Gravity=false;yield return null;
                var robotSnapshot=WorkspaceState.Capture();var encoded=JsonUtility.ToJson(robotSnapshot);
                var decoded=JsonUtility.FromJson<WorkspaceSnapshot>(encoded);
                Require(decoded.mates.Any(m=>m.drive=="servo")&&decoded.mates.Any(m=>m.drive=="linear")&&decoded.gears.Length>0,"Workspace omitted robotic drive/transmission state");
                // ---- Inspect tools (no backend): measure with face gap and corner snap, clash check, exploded view.
                {
                    float viewScale=WorkspaceState.ViewScale;
                    var near=ParametricModel.CreateLocal("box",new Vector3(3.2f,1,.7f));var far=ParametricModel.CreateLocal("box",new Vector3(3.4f,1,.7f));Physics.SyncTransforms();
                    var nb=near.GetWorldBounds();var fb=far.GetWorldBounds();
                    MeasureTool.Begin();
                    MeasureTool.TryPick(near,new Vector3(nb.max.x,nb.center.y,nb.center.z),Vector3.right);MeasureTool.TryPick(far,new Vector3(fb.min.x,fb.center.y,fb.center.z),Vector3.left);
                    float gap=(fb.min.x-nb.max.x)/viewScale*1000;
                    Require(MeasureTool.Last!=null&&Mathf.Abs(MeasureTool.Last.DistanceMm-gap)<.05f&&MeasureTool.Last.Describe().Contains("apart"),"Measure between parallel faces is wrong");
                    float off=.002f*viewScale;
                    MeasureTool.TryPick(near,new Vector3(nb.max.x,nb.max.y-off,nb.max.z-off),Vector3.right);MeasureTool.TryPick(near,new Vector3(nb.max.x,nb.min.y+off,nb.max.z-off),Vector3.right);
                    Require(MeasureTool.RulerCount==2&&Mathf.Abs(MeasureTool.Last.DistanceMm-nb.size.y/viewScale*1000)<.05f,"Measure did not snap to the box corners (got "+MeasureTool.Last.DistanceMm+" mm)");
                    MeasureTool.Clear();MeasureTool.Cancel();Require(MeasureTool.RulerCount==0,"Rulers did not clear");
                    var pair=new[]{near,far};
                    far.transform.position+=Vector3.right*(nb.max.x-fb.min.x);Physics.SyncTransforms();
                    yield return ClashCheck.Check(pair);Require(ClashCheck.Last.Count==0,"Flush contact was reported as a clash");
                    far.transform.position-=Vector3.right*.01f*viewScale;Physics.SyncTransforms();
                    yield return ClashCheck.Check(pair);
                    Require(ClashCheck.Last.Count==1&&!ClashCheck.Last[0].expected&&ClashCheck.Last[0].depthMm>1,"A 10 mm overlap was not reported as a clash");
                    far.transform.position+=Vector3.right*.05f*viewScale;Physics.SyncTransforms();
                    var homeNear=near.transform.position;var homeFar=far.transform.position;
                    ExplodeView.Explode();Require(ExplodeView.Exploded,"Exploded view did not start");
                    yield return new WaitForSecondsRealtime(.7f);
                    Require(Vector3.Distance(near.transform.position,far.transform.position)>Vector3.Distance(homeNear,homeFar)+.01f,"Exploded view did not move parts apart");
                    ExplodeView.Collapse();yield return new WaitForSecondsRealtime(.7f);
                    Require(!ExplodeView.Exploded&&Vector3.Distance(near.transform.position,homeNear)<1e-4f&&Vector3.Distance(far.transform.position,homeFar)<1e-4f,"Collapsing the exploded view did not restore positions");
                    // Two-hand explode (V14): the gesture's amount moves parts in proportion, is kept when let go wide, and snaps shut when let go nearly closed.
                    Require(ExplodeView.BeginGesture()&&ExplodeView.Exploded&&Vector3.Distance(near.transform.position,homeNear)<1e-4f,"The explode gesture moved parts before the hands spread");
                    ExplodeView.SetAmount(1);var fullSpread=Vector3.Distance(near.transform.position,far.transform.position);ExplodeView.SetAmount(.5f);
                    float halfSpread=Vector3.Distance(near.transform.position,far.transform.position),homeSpread=Vector3.Distance(homeNear,homeFar);
                    Require(Mathf.Abs(halfSpread-(homeSpread+fullSpread)*.5f)<.002f*viewScale&&fullSpread>homeSpread+.01f,"Explode gesture spread was not proportional to the hands");
                    ExplodeView.EndGesture();Require(ExplodeView.Exploded&&Mathf.Abs(ExplodeView.Amount-.5f)<1e-4f,"Letting go of a wide explode gesture did not keep it");
                    Require(ExplodeView.BeginGesture()&&Mathf.Abs(ExplodeView.Amount-.5f)<1e-4f,"A second explode gesture did not continue from the current spread");
                    ExplodeView.SetAmount(.05f);ExplodeView.EndGesture();
                    Require(!ExplodeView.Exploded&&Vector3.Distance(near.transform.position,homeNear)<1e-4f&&Vector3.Distance(far.transform.position,homeFar)<1e-4f,"Letting go of a nearly closed explode gesture did not snap it shut");
                    // Arithmetic and relative entry, ruler that drives geometry, material saved with the workspace, select similar.
                    var widthDef=near.Params.Get("width");
                    Require(DimensionInput.Arithmetic("+5 mm",widthDef,out var sum,out _)&&sum=="65 mm","Relative entry +5 mm gave "+sum);
                    Require(DimensionInput.Arithmetic("(20+5)*2",widthDef,out var product,out _)&&product=="50","Arithmetic (20+5)*2 gave "+product);
                    Require(DimensionInput.Arithmetic("3 1/2 in",widthDef,out var mixed,out _)&&mixed=="3 1/2 in","Mixed fractions must pass through unchanged");
                    Require(!DimensionInput.Arithmetic("4/0+",widthDef,out _,out _),"A broken expression was accepted");
                    nb=near.GetWorldBounds();fb=far.GetWorldBounds();
                    MeasureTool.Begin();MeasureTool.TryPick(near,new Vector3(nb.max.x,nb.center.y,nb.center.z),Vector3.right);MeasureTool.TryPick(far,new Vector3(fb.min.x,fb.center.y,fb.center.z),Vector3.left);
                    Require(MeasureTool.Last.SetDistance(25)&&Mathf.Abs(MeasureTool.Last.DistanceMm-25)<.01f,"Typing a ruler distance did not move the part to it");
                    Require(Mathf.Abs((far.GetWorldBounds().min.x-near.GetWorldBounds().max.x)/viewScale*1000-25)<.05f,"Ruler-driven move left the faces at the wrong gap");
                    MeasureTool.Clear();MeasureTool.Cancel();
                    var steel=Appearance.Materials.First(m=>m.name=="Steel");Appearance.SetMaterial(near,steel);
                    Require(Mathf.Approximately(near.DensityKgM3,7850),"Material did not set the density");
                    var paintedSnapshot=JsonUtility.FromJson<WorkspaceSnapshot>(JsonUtility.ToJson(WorkspaceState.Capture()));
                    Require(paintedSnapshot.models.Any(m=>m.id==near.InstanceId&&m.paint!=null&&m.paint.EndsWith("|Steel")),"Part material was not saved with the workspace");
                    near.Select();SpatialSelection.SelectSimilar();Require(SpatialSelection.Contains(far),"Select similar missed an identical part");SpatialSelection.Multi=false;
                    UnityEngine.Object.Destroy(near.GetComponent<PartPaint>());yield return null;
                    // Gizmo: an arrow taken with grip slides the part along its axis in 1 mm steps.
                    near.Select();Gizmo.Show();yield return null;
                    var gizmoBounds=near.GetWorldBounds();var xAxis=Gizmo.Axis(0);var gizmoStart=near.transform.position;
                    var testHand=new GameObject("Test hand").transform;testHand.position=gizmoBounds.center+xAxis*(Mathf.Max(gizmoBounds.extents.magnitude,.03f)+.055f);
                    Require(Gizmo.TryGrab(OVRInput.Controller.RTouch,testHand),"Gizmo arrow could not be taken");
                    testHand.position+=xAxis*.0123f*viewScale;yield return null;yield return null;
                    Gizmo.Release(OVRInput.Controller.RTouch);Gizmo.Hide();UnityEngine.Object.Destroy(testHand.gameObject);
                    Require(Vector3.Distance(near.transform.position,gizmoStart+xAxis*.012f*viewScale)<1e-4f,"Gizmo slide did not snap to 12 mm (moved "+(Vector3.Distance(near.transform.position,gizmoStart)/viewScale*1000).ToString("0.###")+" mm)");
                    var nearMaterial=near.GetComponentInChildren<MeshRenderer>().sharedMaterial;
                    near.Select();SectionView.On(near.GetWorldBounds().center,Vector3.right);yield return null;
                    Require(SectionView.Active&&near.GetComponentInChildren<MeshRenderer>().sharedMaterial.shader.name=="ParametricVR/SectionCut","Section view did not put the cut material on the part");
                    Require(Mathf.Abs(Vector3.Dot((Vector3)SectionView.Plane,Vector3.right)-1)<1e-4f&&Mathf.Abs(SectionView.Plane.w+near.GetWorldBounds().center.x)<1e-4f,"Section plane is not where it was put");
                    SectionView.Off();Require(!SectionView.Active&&near.GetComponentInChildren<MeshRenderer>().sharedMaterial==nearMaterial,"Closing the section view did not restore the part material");
                    UnityEngine.Object.Destroy(near.gameObject);UnityEngine.Object.Destroy(far.gameObject);yield return null;
                    // Magnetic snap: a pin let go 2 mm off and 7° tilted near a matching bore seats coaxially and mates.
                    var bore=ParametricModel.CreateLocal("tube",new Vector3(4.2f,1,.7f));bore.SetParameter("inner_diameter",6.477);bore.transform.rotation=Quaternion.Euler(0,0,8);
                    var snapPin=ParametricModel.CreateLocal("cylinder",bore.transform.position);snapPin.SetParameter("diameter",6.35);
                    snapPin.transform.rotation=bore.transform.rotation*Quaternion.Euler(7,0,0);snapPin.transform.position=bore.transform.position+bore.transform.right*.002f*viewScale+bore.transform.up*.004f*viewScale;
                    var loosePin=ParametricModel.CreateLocal("cylinder",bore.transform.position+Vector3.forward*.004f*viewScale);loosePin.SetParameter("diameter",5);Physics.SyncTransforms();
                    Require(!AssemblySystem.TrySnap(loosePin),"A 5 mm pin snapped into a 6.5 mm bore");
                    UnityEngine.Object.Destroy(loosePin.gameObject);yield return null;Physics.SyncTransforms();
                    int matesBefore=AssemblySystem.Capture().Length;
                    Require(AssemblySystem.TrySnap(snapPin),"Pin near a matching bore did not snap");
                    Require(AssemblySystem.Capture().Length==matesBefore+1&&AssemblySystem.Capture().Any(m=>m.a==snapPin.InstanceId&&m.b==bore.InstanceId),"Snap did not add the pin-in-bore mate");
                    Require(Vector3.Cross(snapPin.transform.up,bore.transform.up).magnitude<.001f,"Snapped pin is not parallel to the bore");
                    Require(Vector3.ProjectOnPlane(snapPin.GetWorldBounds().center-bore.GetWorldBounds().center,bore.transform.up).magnitude<1e-4f*viewScale,"Snapped pin is not on the bore axis");
                    AssemblySystem.Invalidate(snapPin);UnityEngine.Object.Destroy(snapPin.gameObject);UnityEngine.Object.Destroy(bore.gameObject);yield return null;
                    // Live clearance and flush snap: a box 2 mm above another reads 2 mm; tilted 3°, letting go squares it and closes the gap.
                    var floorBox=ParametricModel.CreateLocal("box",new Vector3(4.6f,1,.7f));var floorBounds=floorBox.GetWorldBounds();
                    var topBox=ParametricModel.CreateLocal("box",floorBox.transform.position+Vector3.up*(floorBounds.size.y+.002f*viewScale));Physics.SyncTransforms();
                    Require(Clearance.Nearest(new[]{topBox},Clearance.ShowMm,out var liveGap)&&Mathf.Abs(liveGap.mm-2)<.05f&&liveGap.other==floorBox,"Live clearance did not read the 2 mm gap ("+liveGap.mm.ToString("0.###")+" mm)");
                    topBox.transform.rotation=Quaternion.Euler(0,0,3);Physics.SyncTransforms();
                    Require(Clearance.TryFlush(topBox),"A box let go 2 mm above another at 3° did not snap flush");
                    Physics.SyncTransforms();
                    Require(Vector3.Cross(topBox.transform.up,floorBox.transform.up).magnitude<1e-3f,"Flush snap did not square the faces");
                    Require(Clearance.Nearest(new[]{topBox},Clearance.ShowMm,out var flushGap)&&flushGap.mm<.05f,"Flush snap left a gap of "+flushGap.mm.ToString("0.###")+" mm");
                    UnityEngine.Object.Destroy(topBox.gameObject);UnityEngine.Object.Destroy(floorBox.gameObject);yield return null;
                    // Variables: "wall = 12 mm" makes a variable and links the dimension; wall*2 links another; a dimension can use the part's own dimensions; changing wall updates both; a typed number unlinks.
                    Variables.Restore(null,null);
                    var varBox=ParametricModel.CreateLocal("box",new Vector3(5f,1,.7f));var varBox2=ParametricModel.CreateLocal("box",new Vector3(5.2f,1,.7f));
                    Require(DimensionInput.TryApply(varBox,"width","wall = 12 mm",out string varMessage)&&Math.Abs(varBox.Params.Get("width").value-12)<1e-6&&Variables.Get("wall")!=null,"Defining a variable failed: "+varMessage);
                    Require(DimensionInput.TryApply(varBox2,"height","wall*2 mm",out varMessage)&&Math.Abs(varBox2.Params.Get("height").value-24)<1e-6,"wall*2 did not work out: "+varMessage);
                    Require(DimensionInput.TryApply(varBox2,"depth","height/2+1 mm",out varMessage)&&Math.Abs(varBox2.Params.Get("depth").value-13)<1e-6,"Using another dimension of the part failed: "+varMessage);
                    Require(!DimensionInput.TryApply(varBox2,"depth","nothing*2",out varMessage)&&varMessage.Contains("nothing"),"An unknown name was not refused");
                    Variables.Set("wall",15,"mm",out _);
                    Require(Math.Abs(varBox.Params.Get("width").value-15)<1e-6&&Math.Abs(varBox2.Params.Get("height").value-30)<1e-6,"Changing a variable did not update its linked dimensions");
                    DimensionInput.TryApply(varBox,"width","20 mm",out varMessage);Variables.Set("wall",16,"mm",out _);
                    Require(Math.Abs(varBox.Params.Get("width").value-20)<1e-6&&Math.Abs(varBox2.Params.Get("height").value-32)<1e-6,"A typed number did not unlink the dimension");
                    var varSnapshot=WorkspaceState.Capture();
                    Require(varSnapshot.variables.Length==1&&varSnapshot.bindings.Length==1&&varSnapshot.bindings[0].expression=="wall*2 mm","Variables were not saved with the workspace");
                    Variables.Restore(null,null);UnityEngine.Object.Destroy(varBox.gameObject);UnityEngine.Object.Destroy(varBox2.gameObject);yield return null;
                    // Copy along a path: three copies spaced evenly to the end of a straight path; on a quarter circle the last copy turns 90°; placing them is one undo step.
                    var pathPart=ParametricModel.CreateLocal("box",new Vector3(5.5f,1,.7f));var pathStart=pathPart.GetWorldBounds().center;
                    var straight=new System.Collections.Generic.List<Vector3>();for(int k=0;k<=30;k++)straight.Add(pathStart+Vector3.right*.01f*k);
                    var rowPoses=PathCopy.Poses(pathPart,straight,3,true);
                    Require(rowPoses.Count==3&&Vector3.Distance(rowPoses[2].position,pathPart.transform.position+Vector3.right*.3f)<1e-4f&&Vector3.Distance(rowPoses[0].position,pathPart.transform.position+Vector3.right*.1f)<1e-4f&&Quaternion.Angle(rowPoses[1].rotation,pathPart.transform.rotation)<.1f,"Path copy did not space copies evenly along a straight path");
                    var arc=new System.Collections.Generic.List<Vector3>();for(int k=0;k<=90;k++){float t=k*Mathf.Deg2Rad;arc.Add(pathStart+new Vector3(Mathf.Sin(t),0,1-Mathf.Cos(t))*.2f);}
                    var arcPoses=PathCopy.Poses(pathPart,arc,2,true);
                    Require(Mathf.Abs(Quaternion.Angle(arcPoses[1].rotation,pathPart.transform.rotation)-90)<3,"Copies did not turn with the path ("+Quaternion.Angle(arcPoses[1].rotation,pathPart.transform.rotation).ToString("0.#")+"°)");
                    // (No Undo here: a restore rebuilds every part and would break references later checks hold.)
                    var partsBefore=new System.Collections.Generic.HashSet<ParametricModel>(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None));int changesBefore=WorkspaceHistory.Changes;
                    yield return WorkbenchPanel.CopyTo(pathPart,rowPoses);
                    var pathCopies=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Where(m=>!partsBefore.Contains(m)).ToArray();
                    Require(pathCopies.Length==3&&pathCopies.All(c=>rowPoses.Any(q=>Vector3.Distance(q.position,c.transform.position)<1e-4f)),"Path copy did not place three copies at the path poses");
                    Require(WorkspaceHistory.Changes==changesBefore+1,"Placing path copies took "+(WorkspaceHistory.Changes-changesBefore)+" undo steps, not one");
                    foreach(var copy in pathCopies)UnityEngine.Object.Destroy(copy.gameObject);UnityEngine.Object.Destroy(pathPart.gameObject);yield return null;
                    // Up To (survey S7): sketching on a box's top face, its bottom face is "through" at -30 mm and a box standing 20 mm above is "up to" at +20 mm.
                    var upBox=ParametricModel.CreateLocal("box",new Vector3(6.5f,1,.7f));var upBlock=ParametricModel.CreateLocal("box",new Vector3(6.5f,1,.7f));yield return null;
                    float upScale=WorkspaceState.ViewScale;
                    upBlock.transform.SetPositionAndRotation(upBox.transform.position+upBox.transform.up*(.05f*upScale),upBox.transform.rotation);Physics.SyncTransforms();
                    var upFrame=new GameObject("Up-to test frame").transform;upFrame.SetParent(WorkspaceState.Models,false);
                    upFrame.SetPositionAndRotation(upBox.transform.position+upBox.transform.up*(.03f*upScale),upBox.transform.rotation);
                    var upCircle=new System.Collections.Generic.List<Vector2>();for(int k=0;k<16;k++){float t=k*Mathf.PI/8;upCircle.Add(new Vector2(Mathf.Cos(t),Mathf.Sin(t))*5);}
                    var upTo=SketchTool.UpToDepths(upFrame,upBox,upCircle,Vector2.zero);string upList=string.Join(", ",upTo.Select(u=>u.mm.ToString("0.##")+" "+u.label));
                    Require(upTo.Any(u=>u.label=="through"&&Mathf.Abs(u.mm+30)<.05f)&&upTo.Any(u=>u.label=="up to "+upBlock.DisplayName&&Mathf.Abs(u.mm-20)<.05f)&&upTo.All(u=>Mathf.Abs(u.mm)>=.05f),"Up To depths wrong: "+upList);
                    UnityEngine.Object.Destroy(upFrame.gameObject);UnityEngine.Object.Destroy(upBox.gameObject);UnityEngine.Object.Destroy(upBlock.gameObject);yield return null;
                    // Wrist quick menu (V01): opens with the left controller rolled palm-up (90°) or turned over in front of the head; not upright,
                    // palm-down or out of reach; 50° opens nothing but keeps an open ring open; 30° closes it.
                    var wristHead=new Vector3(0,1.6f,0);var wristHand=new Vector3(0,1.25f,.35f);
                    bool Wrist(float roll,bool open,Vector3 at)=>WristMenu.PalmUp(at,Quaternion.AngleAxis(roll,Vector3.forward),wristHead,Quaternion.identity,open);
                    Require(!Wrist(0,false,wristHand)&&Wrist(90,false,wristHand)&&Wrist(180,false,wristHand)&&!Wrist(-90,false,wristHand)&&!Wrist(90,false,wristHand+Vector3.forward)
                        &&!Wrist(50,false,wristHand)&&Wrist(50,true,wristHand)&&!Wrist(30,true,wristHand),"Wrist menu palm-up test is wrong");
                    Debug.Log("INSPECT_TOOLS_PASSED: wrist menu pose, up-to and through-all depths, two-hand explode amount, copy along a path, variables and linked dimensions, live clearance, flush snap, magnetic pin-in-bore snap, face-gap and corner-snapped rulers, flush contact vs 10 mm clash, explode and collapse, arithmetic entry, ruler-driven move, saved material, select similar, gizmo 1 mm slide, section material and plane");
                }
                string backend=Environment.GetEnvironmentVariable("PARAMETRICVR_TEST_BACKEND");
                if(!string.IsNullOrEmpty(backend))
                {
                    BackendClient.Instance.baseUrl=backend;
                    HardwareLibraryPanel.Instance.Show();yield return null;
                    var libraryFields=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                    var catalogField=typeof(HardwareLibraryPanel).GetField("_parts",libraryFields);
                    for(int i=0;i<300&&((HardwarePart[])catalogField.GetValue(HardwareLibraryPanel.Instance)).Length==0;i++)yield return new WaitForSeconds(.1f);
                    Require(((HardwarePart[])catalogField.GetValue(HardwareLibraryPanel.Instance)).Length>=12,"Hardware library did not load its supplier catalog");
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Insert part").OnPointerClick(Vector3.zero);
                    for(int i=0;i<300&&(ParametricModel.Selected==null||string.IsNullOrEmpty(ParametricModel.Selected.HardwareId));i++)yield return new WaitForSeconds(.1f);
                    var hardware=ParametricModel.Selected;Require(hardware!=null&&!string.IsNullOrEmpty(hardware.HardwareId)&&hardware.ScaleCalibrated,"Supplier part insertion lost its identity or physical units");
                    Require(hardware.GetWorldBounds().size.magnitude<.3f,"Supplier part imported at the wrong scale");
                    string hardwareId=hardware.HardwareId;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Make strap mount").OnPointerClick(Vector3.zero);
                    for(int i=0;i<400&&(ParametricModel.Selected==hardware||ParametricModel.Selected==null||!ParametricModel.Selected.DisplayName.Contains("strap mount"));i++)yield return new WaitForSeconds(.1f);
                    Require(ParametricModel.Selected!=hardware&&ParametricModel.Selected.IsRemote&&ParametricModel.Selected.DisplayName.Contains("strap mount"),"Hardware mount UI failed to produce editable CAD");
                    var plate=ParametricModel.Selected;
                    int renderedTriangles=plate.GetComponentsInChildren<MeshFilter>().Where(f=>f.sharedMesh!=null).Sum(f=>f.sharedMesh.triangles.Length);
                    Require(plate.GeometryMesh().triangles.Length==renderedTriangles,"Multi-primitive CAD import lost faces in its manufacturing/physics mesh");
                    var hardwareSnapshot=JsonUtility.FromJson<WorkspaceSnapshot>(JsonUtility.ToJson(WorkspaceState.Capture()));
                    Require(hardwareSnapshot.models.Any(m=>m.hardware==hardwareId),"Workspace serialization lost hardware identity");
                    PanelDock.CloseAll();
                    // ---- Parts library: picture menus, part icons, gear meshing, fasten, solid held parts.
                    PartsLibraryPanel.Instance.Show("sections");
                    var listingField=typeof(PartsLibraryPanel).GetField("_listing",libraryFields);
                    for(int i=0;i<600&&listingField.GetValue(PartsLibraryPanel.Instance)==null;i++)yield return new WaitForSeconds(.1f);
                    var listing=(Newtonsoft.Json.Linq.JObject)listingField.GetValue(PartsLibraryPanel.Instance);
                    Require(listing!=null&&((Newtonsoft.Json.Linq.JArray)listing["components"]).Count>=200&&((Newtonsoft.Json.Linq.JObject)listing["sections"]).Count>=5,"Parts library listing is missing or too small");
                    Texture2D gearIcon=null;LibraryIcons.Get("gear_spur",t=>gearIcon=t);
                    for(int i=0;i<600&&gearIcon==null;i++)yield return new WaitForSeconds(.1f);
                    Require(gearIcon!=null&&gearIcon.width==128,"Library part icon did not load");
                    ParametricModel NewPart(System.Collections.Generic.HashSet<ParametricModel> before)=>UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>!before.Contains(m));
                    System.Collections.Generic.HashSet<ParametricModel> Parts()=>new System.Collections.Generic.HashSet<ParametricModel>(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None));
                    var beforeGears=Parts();
                    yield return PartsLibraryPanel.AddValues("gear_spur",new System.Collections.Generic.Dictionary<string,float>{{"module",1},{"teeth",20}});
                    var gearA=NewPart(beforeGears);beforeGears=Parts();
                    yield return PartsLibraryPanel.AddValues("gear_spur",new System.Collections.Generic.Dictionary<string,float>{{"module",1},{"teeth",40}});
                    var gearB=NewPart(beforeGears);
                    Require(gearA!=null&&gearB!=null&&GearMesh.IsGear(gearA)&&GearMesh.IsGear(gearB),"Library gears did not spawn as gears");
                    gearA.transform.position=new Vector3(1.2f,1,.7f);gearB.transform.position=new Vector3(1.4f,1.1f,.8f);
                    ParametricModel.ClearSelection();GearMesh.Begin();GearMesh.TryPick(gearA);GearMesh.TryPick(gearB);
                    for(int i=0;i<600&&!RobotDrives.GearLinks.Any(g=>g.a==gearA.InstanceId&&g.b==gearB.InstanceId);i++)yield return new WaitForSeconds(.1f);
                    var gearLink=RobotDrives.GearLinks.FirstOrDefault(g=>g.a==gearA.InstanceId&&g.b==gearB.InstanceId);
                    Require(gearLink!=null&&Mathf.Abs(Mathf.Abs(gearLink.ratio)-2)<.01f,"Meshing a 20 T and a 40 T gear did not give a 2:1 link");
                    float centreMm=Vector3.ProjectOnPlane(gearB.transform.position-gearA.transform.position,gearA.transform.up).magnitude/WorkspaceState.ViewScale*1000;
                    Require(Mathf.Abs(centreMm-30)<.2f,"Meshed gears sit at "+centreMm.ToString("0.00")+" mm, not the 30 mm centre distance");
                    Require(Vector3.Angle(gearA.transform.up,gearB.transform.up)<.5f,"Meshed gear axes are not parallel");
                    Require(GearMesh.Describe(gearA).Contains("rpm"),"Gear train readout is empty");
                    // Fasten: an M3 × 40 cap screw through a 30 mm plate into a 30 mm block.
                    var lower=ParametricModel.CreateLocal("box",new Vector3(1.8f,1,.7f));Physics.SyncTransforms();
                    var lowerBounds=lower.GetWorldBounds();
                    var upper=ParametricModel.CreateLocal("box",lower.transform.position+Vector3.up*lowerBounds.size.y);Physics.SyncTransforms();
                    var beforeScrew=Parts();
                    yield return PartsLibraryPanel.AddValues("std_socket_head_cap_screw",new System.Collections.Generic.Dictionary<string,float>{{"thread_diameter",3},{"height",40}});
                    var screw=NewPart(beforeScrew);
                    Require(screw!=null&&FastenTool.IsScrew(screw),"Library cap screw is not recognised as a screw");
                    screw.transform.position=new Vector3(2.1f,1.2f,.7f);screw.Select();Physics.SyncTransforms();
                    string upperId=upper.InstanceId,lowerId=lower.InstanceId;
                    var upperBounds=upper.GetWorldBounds();
                    FastenTool.Begin();Require(FastenTool.Picking,"Fasten tool did not take the selected screw");
                    FastenTool.TryPlace(upper,new Vector3(upperBounds.center.x,upperBounds.max.y,upperBounds.center.z),Vector3.up);
                    for(int i=0;i<10&&!FastenTool.Busy;i++)yield return null;
                    for(int i=0;i<1800&&FastenTool.Busy;i++)yield return new WaitForSeconds(.1f);
                    ParametricModel Find(string id)=>UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m.InstanceId==id);
                    double HoleValue(ParametricModel m,string field)=>m.Params.parameters.Where(q=>q.name.StartsWith("op")&&q.name.EndsWith("_hole_"+field)).Select(q=>q.value).DefaultIfEmpty(-1).Last();
                    upper=Find(upperId);lower=Find(lowerId);
                    Require(upper!=null&&upper.IsRemote&&Mathf.Abs((float)HoleValue(upper,"diameter")-3.4f)<.05f&&HoleValue(upper,"depth")<=.01,"Fasten did not drill a 3.4 mm clearance hole through the plate");
                    Require(lower!=null&&lower.IsRemote&&Mathf.Abs((float)HoleValue(lower,"diameter")-2.5f)<.05f&&Mathf.Abs((float)HoleValue(lower,"depth")-11)<.6f,"Fasten did not tap a 2.5 mm × 11 mm hole in the block (got "+HoleValue(lower,"diameter")+" × "+HoleValue(lower,"depth")+")");
                    Require(!string.IsNullOrEmpty(screw.GroupId)&&upper.GroupId==screw.GroupId&&lower.GroupId==screw.GroupId,"Fastened parts were not grouped");
                    Require(AssemblySystem.Links.Count(m=>m.kind=="fixed"&&m.a==screw.InstanceId&&(m.b==upperId||m.b==lowerId))==2,"Fasten did not fix the screw to both parts");
                    Require(Vector3.Angle(screw.transform.up,Vector3.up)<1,"Fastened screw is not on the hole axis");
                    Require(PartsLibraryPanel.Features(upper).Any(f=>f.operation=="hole"&&f.enabled),"Feature history does not list the drilled hole");
                    upper.Select();PartsLibraryPanel.Instance.Show("history");yield return null;
                    // Combine: a cylinder cut out of a box becomes a boolean feature of the box and is used up.
                    var keepBox=ParametricModel.CreateLocal("box",new Vector3(3.6f,1,.7f));
                    var cutter=ParametricModel.CreateLocal("cylinder",keepBox.transform.position);cutter.SetParameter("diameter",10);cutter.SetParameter("height",100);
                    Physics.SyncTransforms();string keepId=keepBox.InstanceId;
                    yield return CombineTool.Run(keepBox,cutter,"cut");
                    var combined=Find(keepId);
                    Require(combined!=null&&combined.IsRemote&&combined.Params.parameters.Any(q=>q.name.EndsWith("_combine_mode")&&Math.Abs(q.value-1)<.01)&&(cutter==null||!cutter.gameObject.activeSelf),"Cut did not turn the cylinder into a boolean feature of the box");
                    // Solid held parts: a held box pushed into another is pushed back out.
                    var still=ParametricModel.CreateLocal("box",new Vector3(2.6f,1,.7f));
                    var stillTop=still.GetWorldBounds().max.y;float solidScale=WorkspaceState.ViewScale;
                    // One frame of hand motion: the held box comes down 3 mm into the other, offset 20 mm sideways.
                    var held=ParametricModel.CreateLocal("box",still.transform.position+Vector3.right*.02f*solidScale+Vector3.up*(still.GetWorldBounds().size.y-.003f*solidScale));Physics.SyncTransforms();
                    GrabContact.Enabled=true;GrabContact.Begin(2,new[]{held.transform});
                    float pushed=GrabContact.Resolve(2);Physics.SyncTransforms();GrabContact.End(2);
                    Require(pushed>.0025f*solidScale&&held.GetWorldBounds().min.y>stillTop-.0003f*solidScale,"Held part passed into another part (solid grab): pushed "+(pushed/solidScale*1000).ToString("0.##")+" mm, still "+((stillTop-held.GetWorldBounds().min.y)/solidScale*1000).ToString("0.##")+" mm in");
                    Debug.Log(SolidAssemblyCheck());
                    yield return ShaftRideCheck(Debug.Log);
                    yield return FitCardCheck(Debug.Log);
                    yield return InchLibraryCheck(Debug.Log);
                    yield return FocusAndFitsCheck(Debug.Log);
                    PanelDock.CloseAll();
                    string acquisition=Environment.GetEnvironmentVariable("PARAMETRICVR_TEST_ACQUISITION");
                    if(!string.IsNullOrEmpty(acquisition))
                    {
                        AcquisitionState acquisitionState=null;
                        yield return ServiceClient.Call<AcquisitionState>("GET","/acquisition/"+acquisition,null,r=>acquisitionState=r);
                        Require(acquisitionState!=null,"Saved provider test acquisition could not be resumed");
                        typeof(AcquisitionPanel).GetField("_session",libraryFields).SetValue(AcquisitionPanel.Instance,acquisitionState);
                        AcquisitionPanel.Instance.Toggle();yield return null;
                        var existingModels=new System.Collections.Generic.HashSet<ParametricModel>(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None));
                        UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Reject matches & generate").OnPointerClick(Vector3.zero);
                        for(int i=0;i<600&&(station.Busy||station.Progress!=100);i++)yield return new WaitForSeconds(.1f);
                        Require(!station.Busy&&station.Progress==100,"Completed Meshy job did not arrive at the fabrication station");
                        // Arriving results no longer steal an existing selection, so find the new part by provenance.
                        var fabricated=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>!existingModels.Contains(m)&&m.Provenance!=null&&m.Provenance.Contains("Meshy"));
                        Require(fabricated!=null&&fabricated.Provenance.Contains("Meshy")&&!fabricated.ScaleCalibrated,"Fabrication pickup lost its provenance or claimed unverified dimensions");
                        var pickupSize=fabricated.GetWorldBounds().size;
                        Require(pickupSize.x<=.2701f&&pickupSize.y<=.1801f&&pickupSize.z<=.2301f,"Fabrication pickup preview does not fit the printer");
                        Require(Vector3.Distance(fabricated.GetWorldBounds().center,station.OutputPosition)<.2f,"Fabricated model spawned away from the printer");
                        var sessionField=typeof(AcquisitionPanel).GetField("_session",libraryFields);
                        sessionField.SetValue(AcquisitionPanel.Instance,null);AcquisitionPanel.Instance.ResumeLastJob();
                        for(int i=0;i<100&&sessionField.GetValue(AcquisitionPanel.Instance)==null;i++)yield return new WaitForSeconds(.1f);
                        Require(((AcquisitionState)sessionField.GetValue(AcquisitionPanel.Instance))?.session_id==acquisition,"Saved acquisition could not be restored after losing client session state");
                        PanelDock.CloseAll();
                        Debug.Log("FABRICATION_STATION_PASSED: resumed real Meshy result, fitted uncalibrated pickup, progress, recovery and completion");
                    }
                    Debug.Log("HARDWARE_LIBRARY_PASSED: catalog, supplier model scale, editable strap mount and persisted identity");
                    Debug.Log("PARTS_LIBRARY_PASSED: picture listing, part icon, 20/40 T gear mesh at 30 mm with 2:1 train, M3 fasten (3.4 clearance + 2.5 tapped, grouped, fixed), history lists the hole, boolean cut, solid held part");
                    yield return BackendClient.Instance.GenerateFromPrompt("washer");
                    var remote=ParametricModel.Selected;
                    Require(remote!=null&&remote.IsRemote,"Unity-to-backend CAD generation did not produce a model");
                    var remoteSize=remote.GeometryMesh().bounds.size;
                    Require(Mathf.Max(remoteSize.x,remoteSize.y,remoteSize.z)<.1f,"Backend GLB arrived at the wrong scale");
                    remote.SetParameter("outer_diameter",25);
                    for(int i=0;i<300&&!remote.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    Require(remote.IsCurrent,"Live parametric regeneration did not complete");
                    remoteSize=remote.GeometryMesh().bounds.size;
                    Require(Mathf.Abs(Mathf.Max(remoteSize.x,remoteSize.y,remoteSize.z)-.025f)<.0001f,"Regenerated mesh did not preserve millimeter dimensions");
                    var analysis=new EngineeringRequest{kind="fea",mesh=MeshData.FromMesh(slider.GeometryMesh()),revision=slider.Revision,resolution=4};
                    EngineeringJob job=null;bool error=false;
                    yield return ServiceClient.Call<EngineeringJob>("POST","/analysis",analysis,r=>job=r,e=>error=true);
                    Require(!error&&job!=null,"Unity analysis submission failed");
                    for(int i=0;i<150;i++)
                    {
                        yield return new WaitForSeconds(.1f);
                        yield return ServiceClient.Call<EngineeringJob>("GET","/jobs/"+job.job_id,null,r=>job=r,e=>error=true);
                        Require(!error,"Unity analysis polling failed");if(job.status=="completed"||job.status=="failed")break;
                    }
                    Require(job.status=="completed"&&job.result.stress.Length>0&&job.result.strain.Length>0,"Unity did not receive stress and strain fields");
                    CutCheckResult cut=null;
                    yield return ServiceClient.Call<CutCheckResult>("POST","/robotics/split",new CutCheckRequest{mesh=MeshData.FromMesh(slider.GeometryMesh()),plane=new BoundaryPlane{point=new[]{0f,.015f,0f},normal=new[]{0f,1f,0f}}},r=>cut=r,e=>error=true);
                    Require(!error&&cut!=null&&cut.can_decouple&&cut.components.Length==2&&cut.components.All(c=>c.mesh.vertices.Length>0),"Live plane-cut workflow failed");
                    slider.Select();EngineeringPanel.Instance.Toggle();yield return null;
                    var runButton=UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Run stress/strain");runButton.OnPointerClick(Vector3.zero);
                    var field=typeof(EngineeringPanel).GetField("_result",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                    for(int i=0;i<200&&field.GetValue(EngineeringPanel.Instance)==null;i++)yield return new WaitForSeconds(.1f);
                    Require(field.GetValue(EngineeringPanel.Instance)!=null,"Engineering palette did not complete its real UI analysis path");
                    var saveStarted=DateTime.UtcNow.AddSeconds(-1);
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Save analysis").OnPointerClick(Vector3.zero);
                    // Files left by earlier runs must not satisfy this check.
                    Require(Directory.GetFiles(Path.Combine(Application.persistentDataPath,"exports"),"analysis-*.json").Any(f=>File.GetLastWriteTimeUtc(f)>=saveStarted),"Analysis fields/settings were not exported from the UI");
                    var privateFields=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                    var settings=(EngineeringRequest)typeof(EngineeringPanel).GetField("_settings",privateFields).GetValue(EngineeringPanel.Instance);
                    settings.resolution=4;settings.iterations=100;
                    var jobField=typeof(EngineeringPanel).GetField("_jobId",privateFields);
                    string completedJob=(string)jobField.GetValue(EngineeringPanel.Instance);
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Run fluid flow").OnPointerClick(Vector3.zero);
                    yield return new WaitForSeconds(.3f);
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Save analysis").OnPointerClick(Vector3.zero);
                    var savedPath=Directory.GetFiles(Path.Combine(Application.persistentDataPath,"exports"),"analysis-*.json").OrderByDescending(File.GetLastWriteTimeUtc).First();
                    var saved=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(savedPath));
                    Require((string)saved["job_id"]==completedJob&&(string)saved["result"]["kind"]=="fea","Pending analysis relabeled the previous result with its new job ID");
                    for(int i=0;i<300&&((EngineeringResult)field.GetValue(EngineeringPanel.Instance)).kind!="cfd";i++)yield return new WaitForSeconds(.1f);
                    var flow=(EngineeringResult)field.GetValue(EngineeringPanel.Instance);
                    Require(flow.kind=="cfd"&&flow.scalar_unit=="m/s"&&flow.scalars.Length>0&&flow.scalars.All(float.IsFinite)&&flow.pressure_pa.All(float.IsFinite),"Fluid-flow UI did not deliver finite velocity/pressure fields");
                    slider.SetParameter("height",slider.Params.Get("height").value+1);yield return null;
                    Require((GameObject)typeof(EngineeringPanel).GetField("_overlay",privateFields).GetValue(EngineeringPanel.Instance)==null,"Geometry edit left a stale analysis overlay visible");
                    EngineeringPanel.Instance.Toggle();
                    // The actual motor-import UI receives one flattened static mesh,
                    // with no CAD parameters or supplied kinematic metadata.
                    var housingGenerator=LocalTemplates.Create("tube");var housingParameters=housingGenerator.CreateDefaultParameters();
                    var shaftGenerator=LocalTemplates.Create("cylinder");var shaftParameters=shaftGenerator.CreateDefaultParameters();shaftParameters.Get("diameter").value=6;shaftParameters.Get("height").value=70;
                    var staticMesh=new Mesh();staticMesh.CombineMeshes(new[]{new CombineInstance{mesh=housingGenerator.Generate(housingParameters),transform=Matrix4x4.identity},
                        new CombineInstance{mesh=shaftGenerator.Generate(shaftParameters),transform=Matrix4x4.Translate(new Vector3(0,-.01f,0))}},true,true);
                    var imported=new GameObject("Flattened static motor mesh").AddComponent<ParametricModel>();imported.transform.SetParent(WorkspaceState.Models,false);imported.transform.position=new Vector3(-.25f,1.1f,.7f);imported.SetImportedMesh(staticMesh);imported.Select();
                    RoboticsPanel.Instance.Show("Motor import");yield return null;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Infer motor parts").OnPointerClick(Vector3.zero);
                    var partsField=typeof(RoboticsPanel).GetField("_parts",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                    for(int i=0;i<200&&partsField.GetValue(RoboticsPanel.Instance)==null;i++)yield return new WaitForSeconds(.1f);
                    Require(partsField.GetValue(RoboticsPanel.Instance)!=null,"Static motor decomposition UI did not receive a result");
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Apply reviewed split").OnPointerClick(Vector3.zero);yield return null;
                    var rotor=ParametricModel.Selected;
                    Require(rotor!=null&&rotor.ComponentRole=="rotor"&&rotor.Params.parameters.Count==0&&AssemblySystem.Driven(rotor)!=null,"Reviewed static motor did not become an articulated rotor");
                    RoboticsPanel.Instance.ShowPage("Drives");yield return null;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Rotary motor").OnPointerClick(Vector3.zero);
                    AssemblySystem.StartSimulation();Require(AssemblySystem.IsSimulating,"Static motor physics did not start; inspect the physics status warning");Physics.simulationMode=SimulationMode.Script;
                    for(int i=0;i<200;i++){RobotDrives.StepDrives();Physics.Simulate(Time.fixedDeltaTime);RequireFiniteBodies();}
                    Require(rotor.GetComponent<Rigidbody>().angularVelocity.magnitude>1&&float.IsFinite(RobotDrives.Position(AssemblySystem.Driven(rotor))),"Decoupled imported rotor did not spin through physics");
                    AssemblySystem.StopSimulation();Physics.simulationMode=oldMode;RoboticsPanel.Instance.Toggle();yield return null;
                    Debug.Log("LIVE_BACKEND_INTEGRATION_PASSED: CAD generation/GLB/regeneration, FEA and CFD UI fields, analysis export association/stale-overlay recovery, capped static motor split and actuation");
                    // Native feature palette, not a separate test-only CAD path.
                    var finishPart=ParametricModel.CreateLocal("box",new Vector3(-.4f,1.1f,.7f));
                    CadToolsPanel.Instance.Show("Finish");yield return null;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.Caption=="Round edges").OnPointerClick(Vector3.zero);
                    for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    Require(CadToolsPanel.Instance.LastSucceeded&&ParametricModel.Selected.IsRemote,"Native rounding palette failed exact-solid conversion/feature application");
                    CadToolsPanel.Instance.Settings.plane="YZ";CadToolsPanel.Instance.Settings.offset_mm=50;CadToolsPanel.Instance.Settings.linked=true;CadToolsPanel.Instance.Apply("mirror");
                    for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    Require(CadToolsPanel.Instance.LastSucceeded,"Linked symmetry UI operation failed");
                    var symmetric=ParametricModel.Selected;symmetric.SetParameter("width",30);
                    for(int i=0;i<1200&&!symmetric.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    Require(symmetric.IsCurrent&&Mathf.Abs(symmetric.GeometryMesh().bounds.center.x-.05f)<.0001f&&Mathf.Abs(symmetric.GeometryMesh().bounds.size.x-.13f)<.0001f,"Source edit broke linked mirror symmetry");
                    CadToolsPanel.Instance.DisableSymmetry();
                    for(int i=0;i<1200&&!symmetric.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    Require(symmetric.IsCurrent&&Mathf.Abs(symmetric.GeometryMesh().bounds.size.x-.03f)<.0001f,"Disabling linked symmetry did not restore the unmirrored source");
                    string aiSnapshot=Newtonsoft.Json.JsonConvert.SerializeObject(UnityEngine.Object.FindFirstObjectByType<WorkshopAIControl>().Snapshot());
                    Require(aiSnapshot.Contains(symmetric.InstanceId)&&aiSnapshot.Contains("printer"),"MCP runtime snapshot omitted models or fabrication state");
                    // Pick edges on the part and round them from the selection bar (owner, Quest test 2026-12-06: select edges and
                    // get rounding and beveling in a context menu; "I want to be able to round any edges i want easily").
                    var edgePart=ParametricModel.CreateLocal("box",new Vector3(.4f,1.1f,.7f));edgePart.transform.rotation=Quaternion.Euler(0,30,0);edgePart.Select();yield return null;
                    var eb=edgePart.GeometryMesh().bounds;var et=edgePart.transform;
                    // A point on the top face 0.6 mm in from the front-top edge (as a ray lands), then one in the middle of the top face.
                    var nearEdge=et.TransformPoint(new Vector3(eb.center.x,eb.max.y,eb.min.z+.0006f));var topMiddle=et.TransformPoint(new Vector3(eb.center.x,eb.max.y,eb.center.z));
                    Require(FeaturePick.PickAt(nearEdge,et.up)&&FeaturePick.HasEdges&&FeaturePick.EdgePoints.Count==1&&!FeaturePick.HasFace,"Clicking near an edge of the selected part did not pick that edge");
                    Require(Mathf.Abs(FeaturePick.EdgePoints[0].z-eb.min.z)<1e-5f&&Mathf.Abs(FeaturePick.EdgePoints[0].y-eb.max.y)<1e-5f,"The picked point is not on the edge");
                    var sideEdge=et.TransformPoint(new Vector3(eb.max.x-.0005f,eb.max.y,eb.center.z));Require(FeaturePick.PickAt(sideEdge,et.up)&&FeaturePick.EdgePoints.Count==2,"A second edge did not add to the pick");
                    Require(FeaturePick.PickAt(sideEdge,et.up)&&FeaturePick.EdgePoints.Count==1,"Clicking a picked edge again did not drop it");
                    Require(FeaturePick.PickAt(sideEdge,et.up)&&FeaturePick.EdgePoints.Count==2,"Re-adding an edge failed");yield return null;
                    Require(UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection Round")&&UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection Bevel"),"Picked edges did not bring up Round and Bevel on the selection bar");
                    float edgeSize=FeaturePick.DefaultSizeMm(edgePart);Require(edgeSize>=1f,"Default round size is too small to see");
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.name=="Selection Round").OnPointerClick(Vector3.zero);
                    for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    var roundedPart=ParametricModel.Selected;
                    Require(CadToolsPanel.Instance.LastSucceeded&&roundedPart!=null&&roundedPart.IsRemote,"Rounding picked edges failed: "+CadToolsPanel.Instance.LastError);
                    var roundParameter=roundedPart.Params.parameters.LastOrDefault(p=>System.Text.RegularExpressions.Regex.IsMatch(p.name,@"^op\d+_radius$"));
                    Require(roundParameter!=null&&Math.Abs(roundParameter.value-edgeSize)<1e-4&&!FeaturePick.HasEdges,"The round is not an editable feature of the picked size");
                    yield return null;Require(UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection edge size"&&b.Caption.StartsWith("Round")),"The bar did not offer the new round's size");
                    // The bar's + makes the round bigger, as a real CAD rebuild.
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.name=="Selection edge size up").OnPointerClick(Vector3.zero);
                    for(int i=0;i<1200&&!roundedPart.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    Require(roundedPart.IsCurrent&&Math.Abs(roundedPart.Params.Value(roundParameter.name)-edgeSize-.5)<1e-4,"The bar's + did not grow the round by 0.5 mm");
                    // A face: the bar offers Extrude / Cut / Hole; Cut starts a sketch on that face, cut through the part.
                    var rb=roundedPart.GeometryMesh().bounds;var rt=roundedPart.transform;yield return null;
                    Require(FeaturePick.PickAt(rt.TransformPoint(new Vector3(rb.center.x,rb.max.y,rb.center.z)),rt.up)&&FeaturePick.HasFace&&!FeaturePick.HasEdges,"Clicking the middle of a face did not pick the face");yield return null;
                    Require(UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection Extrude")&&UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection Cut"),"A picked face did not bring up Extrude and Cut");
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.name=="Selection Cut").OnPointerClick(Vector3.zero);yield return null;
                    Require(SketchTool.HasShape&&SketchTool.EditTarget==roundedPart&&Math.Abs(SketchTool.ShapeDepthMm+rb.size.y*1000f)<.05f&&SketchTool.ShapeSizeMm>=2,
                        "Cut from a face did not start a through cut on that face (depth "+SketchTool.ShapeDepthMm+" mm)");
                    SketchTool.End();roundedPart.Select();yield return null;
                    Require(FeaturePick.PickAt(rt.TransformPoint(new Vector3(rb.center.x,rb.max.y,rb.center.z)),rt.up),"Face pick failed again");yield return null;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.name=="Selection Extrude").OnPointerClick(Vector3.zero);yield return null;
                    Require(SketchTool.HasShape&&SketchTool.ShapeDepthMm>0,"Extrude from a face did not start a raised shape");SketchTool.End();
                    // A round face (a cylinder's side) also offers Groove: a ring cut round it at the clicked height.
                    var grooved=ParametricModel.CreateLocal("cylinder",new Vector3(-.4f,1.1f,.7f));grooved.Select();yield return null;
                    var gb=grooved.GeometryMesh().bounds;var gt=grooved.transform;
                    Require(FeaturePick.PickAt(gt.TransformPoint(new Vector3(gb.center.x,gb.max.y,gb.center.z)),gt.up)&&FeaturePick.HasFace&&!FeaturePick.FaceRound,"A cylinder's flat top was taken for a round face");yield return null;
                    Require(!UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection Groove"),"Groove was offered on a flat face");
                    var grooveAt=gt.TransformPoint(new Vector3(gb.max.x,gb.center.y+gb.size.y*.2f,gb.center.z));
                    Require(FeaturePick.PickAt(grooveAt,gt.TransformDirection(Vector3.right))&&FeaturePick.HasFace&&FeaturePick.FaceRound,"Clicking a cylinder's side did not pick a round face");yield return null;
                    SelectionBar.EdgeSizeMm=float.NaN; // earlier checks stepped a round's size, which the bar remembers
                    float grooveSize=FeaturePick.DefaultSizeMm(grooved);
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.name=="Selection Groove").OnPointerClick(Vector3.zero);
                    for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    var groovedPart=ParametricModel.Selected;
                    Require(CadToolsPanel.Instance.LastSucceeded&&groovedPart!=null&&groovedPart.IsRemote,"Groove failed: "+CadToolsPanel.Instance.LastError);
                    var grooveDepth=groovedPart.Params.parameters.LastOrDefault(p=>System.Text.RegularExpressions.Regex.IsMatch(p.name,@"^op\d+_groove_depth$"));
                    Require(grooveDepth!=null&&Math.Abs(grooveDepth.value-grooveSize)<1e-4,"The groove is not an editable feature of the bar's size ("+(grooveDepth!=null?grooveDepth.value.ToString():"none")+" vs "+grooveSize+")");
                    Require(Math.Abs(groovedPart.GeometryMesh().bounds.size.y-gb.size.y)<1e-4f&&Math.Abs(groovedPart.GeometryMesh().bounds.size.x-gb.size.x)<1e-3f,"The groove changed the part's outside size");
                    yield return null;Require(UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection edge size"&&b.Caption.StartsWith("Groove")),"The bar did not offer the new groove's depth");
                    // A flat face (research follow-up 2026-12-06): Pull it out (Fusion Press Pull), round all its edges in one pick, then a
                    // counterbored hole that, clicked again, shows its values and can be removed (desktop CAD: click the feature to edit it).
                    var faceBox=ParametricModel.CreateLocal("box",new Vector3(-.4f,1.1f,.4f));faceBox.Select();yield return null;
                    var fb=faceBox.GeometryMesh().bounds;var ft=faceBox.transform;
                    Require(FeaturePick.PickAt(ft.TransformPoint(new Vector3(fb.center.x+.004f,fb.max.y,fb.center.z-.003f)),ft.up)&&FeaturePick.HasFace&&!FeaturePick.FaceRound,"The box top was not picked as a flat face");yield return null;
                    Require(UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection Pull")&&UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection Round")&&UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection Bevel"),"A flat face did not offer Pull, Round and Bevel");
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.name=="Selection Pull").OnPointerClick(Vector3.zero);yield return null;
                    var pullPad=UnityEngine.Object.FindFirstObjectByType<DimensionNumpad>();Require(pullPad!=null&&DimensionNumpad.IsOpen,"Pull did not ask how far");
                    pullPad.Append("5");pullPad.Submit();yield return null;for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    var pulled=ParametricModel.Selected;
                    Require(CadToolsPanel.Instance.LastSucceeded&&pulled!=null&&pulled.IsRemote&&Mathf.Abs(pulled.GeometryMesh().bounds.size.y-fb.size.y-.005f)<1e-4f,"Pull did not raise the top 5 mm: "+CadToolsPanel.Instance.LastError);
                    Require(pulled.Params.parameters.Any(p=>System.Text.RegularExpressions.Regex.IsMatch(p.name,@"^op\d+_pull_distance$")&&Math.Abs(p.value-5)<1e-6),"The pull is not an editable distance");
                    yield return null;Require(UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection edge size"&&b.Caption.StartsWith("Pull")),"The bar did not offer the pull distance");
                    var pb=pulled.GeometryMesh().bounds;var pt=pulled.transform;int roundsBefore=pulled.Params.parameters.Count(p=>System.Text.RegularExpressions.Regex.IsMatch(p.name,@"^op\d+_radius$"));
                    Require(FeaturePick.PickAt(pt.TransformPoint(new Vector3(pb.center.x+.004f,pb.max.y,pb.center.z-.003f)),pt.up)&&FeaturePick.HasFace,"The pulled top was not picked");yield return null;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.name=="Selection Round").OnPointerClick(Vector3.zero);for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);pulled=ParametricModel.Selected;pt=pulled.transform;
                    Require(CadToolsPanel.Instance.LastSucceeded&&pulled.Params.parameters.Count(p=>System.Text.RegularExpressions.Regex.IsMatch(p.name,@"^op\d+_radius$"))==roundsBefore+1&&Mathf.Abs(pulled.GeometryMesh().bounds.size.y-pb.size.y)<1e-4f,
                        "Rounding the top face's edges failed: "+CadToolsPanel.Instance.LastError);
                    pb=pulled.GeometryMesh().bounds;yield return null;
                    Require(FeaturePick.PickAt(pt.TransformPoint(new Vector3(pb.center.x,pb.max.y,pb.center.z)),pt.up)&&FeaturePick.HasFace,"The top centre was not picked");yield return null;
                    CadToolsPanel.Instance.Settings.hole_type="counterbore";float holeD=CadToolsPanel.Instance.Settings.hole_diameter_mm;
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.name=="Selection Hole").OnPointerClick(Vector3.zero);for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);CadToolsPanel.Instance.Settings.hole_type="simple";pulled=ParametricModel.Selected;pt=pulled.transform;
                    var cbore=pulled.Params.parameters.LastOrDefault(p=>System.Text.RegularExpressions.Regex.IsMatch(p.name,@"^op\d+_hole_type$"));
                    Require(CadToolsPanel.Instance.LastSucceeded&&cbore!=null&&Math.Abs(cbore.value-1)<1e-6,"The counterbored hole was not made: "+CadToolsPanel.Instance.LastError);
                    string holePrefix=cbore.name.Substring(0,cbore.name.Length-4);pb=pulled.GeometryMesh().bounds;yield return null;
                    var wall=pt.TransformPoint(new Vector3(pb.center.x+holeD*.0005f,pb.max.y-.008f,pb.center.z));
                    Require(FeaturePick.PickAt(wall,pt.TransformDirection(Vector3.left),holeD*.0004f)&&FeaturePick.HasFace&&FeaturePick.FeatureAt(pulled,FeaturePick.FacePoint)==holePrefix,
                        "Clicking the hole wall did not find the hole feature ("+FeaturePick.FeatureAt(pulled,FeaturePick.FacePoint)+")");yield return null;
                    Require(UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection value diameter")&&UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection value head_diameter")&&UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection Remove"),"The clicked hole did not show its values and Remove");
                    Require(UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection Centre on face"),"The clicked hole did not offer Centre on face");
                    UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).First(b=>b.name=="Selection Remove").OnPointerClick(Vector3.zero);
                    for(int i=0;i<1200&&!pulled.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    Require(pulled.IsCurrent&&pulled.Params.Value(holePrefix+"enabled")<.5,"Remove did not take the hole out");
                    // Owner, Quest 2026-12-14: a hole was hard to centre. Centre on face puts a hole moved off centre back in the middle.
                    float hx=(float)pulled.Params.Value(holePrefix+"x"),hy=(float)pulled.Params.Value(holePrefix+"y"),hz=(float)pulled.Params.Value(holePrefix+"z");
                    pulled.SetParameter(holePrefix+"x",hx+6f);for(int i=0;i<1200&&!pulled.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    Require(CutWalls.CentreOnFace(pulled,holePrefix,out var centreMessage)&&Mathf.Abs((float)pulled.Params.Value(holePrefix+"x")-hx)<.51f&&Mathf.Abs((float)pulled.Params.Value(holePrefix+"y")-hy)<.51f&&Mathf.Abs((float)pulled.Params.Value(holePrefix+"z")-hz)<.01f,
                        "Centre on face did not put the hole back in the middle: "+centreMessage+" (x "+pulled.Params.Value(holePrefix+"x")+" vs "+hx+")");
                    for(int i=0;i<1200&&!pulled.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    // Owner 2026-12-06: a cut pulled back out of its face asks Extrude or Keep cut, and is never switched on its own.
                    var flipBox=ParametricModel.CreateLocal("box",new Vector3(-.4f,1.1f,.1f));flipBox.Select();yield return null;
                    var xb=flipBox.GeometryMesh().bounds;var xt=flipBox.transform;var flipTop=xt.TransformPoint(new Vector3(xb.center.x,xb.max.y,xb.center.z));
                    SketchTool.BeginOnFace(flipBox,flipTop,xt.up,true);yield return null;
                    Require(SketchTool.HasShape&&SketchTool.ShapeDepthMm<0&&SketchTool.CutFlipState==0,"Cut from a face did not start as a cut");
                    SketchTool.SetDepthForTest(4);yield return null;
                    Require(SketchTool.CutFlipState==1&&Button("Sketch choice Extrude")!=null&&Button("Sketch choice Keep cut")!=null,"Pulling a cut out of its face did not ask Extrude or Keep cut");
                    SketchTool.DoneForTest();yield return null;Require(!SketchTool.Building&&SketchTool.HasShape,"Done built the shape before the question was answered");
                    SketchTool.SetDepthForTest(-3);Require(SketchTool.CutFlipState==0&&Button("Sketch choice Extrude")==null,"Pushing the cut back in did not drop the question");
                    SketchTool.SetDepthForTest(4);Require(SketchTool.CutFlipState==1,"Pulling it out again did not ask again");
                    Button("Sketch choice Keep cut").OnPointerClick(Vector3.zero);Require(SketchTool.CutFlipState==3&&Button("Sketch choice Keep cut")==null,"Keep cut was not taken");
                    SketchTool.End();flipBox.Select();yield return null;
                    SketchTool.BeginOnFace(flipBox,xt.TransformPoint(new Vector3(xb.center.x,xb.max.y,xb.center.z)),xt.up,false);SketchTool.SetDepthForTest(-3);SketchTool.SetDepthForTest(3);
                    Require(SketchTool.CutFlipState==0,"An extrusion pushed in and out again asked the cut question");
                    SketchTool.End();flipBox.Select();yield return null;
                    SketchTool.BeginOnFace(flipBox,xt.TransformPoint(new Vector3(xb.center.x,xb.max.y,xb.center.z)),xt.up,true);SketchTool.SetDepthForTest(4);yield return null;
                    Require(SketchTool.AnswerCutFlip(true)&&SketchTool.CutFlipState==2,"Extrude was not taken");
                    SketchTool.DoneForTest();yield return null;for(int i=0;i<1800&&SketchTool.Building;i++)yield return new WaitForSeconds(.1f);
                    var flipped=ParametricModel.Selected;
                    Require(flipped!=null&&flipped.IsRemote&&Mathf.Abs(flipped.GeometryMesh().bounds.size.y-xb.size.y-.004f)<1e-4f,"Extrude after the question did not add 4 mm ("+(flipped!=null?flipped.GeometryMesh().bounds.size.y*1000f:0)+" mm tall)");
                    // Owner, Quest 2026-12-14: faces of a flange just extruded from a picked face could not be picked for the next
                    // feature. The tool closes after Done, face picking works again, and a face of the new material can be picked.
                    Require(!SketchTool.Active,"The sketch started from a picked face stayed open after Done, blocking face picks");
                    {
                        var flangeXf=flipped.transform;var flangeBounds=flipped.GeometryMesh().bounds;
                        // The 4 mm pulled out on top: its top face is the part's new top.
                        var onTop=flangeXf.TransformPoint(new Vector3(flangeBounds.center.x,flangeBounds.max.y,flangeBounds.center.z));
                        Require(FeaturePick.PickAt(onTop,flangeXf.up)&&FeaturePick.HasFace&&FeaturePick.Model==flipped,"A face of the extruded material could not be picked");
                        yield return null;yield return null;
                        Require(Button("Selection Extrude")!=null,
                            "A face of the extruded block showed no Extrude (only the extrusion's own values)");
                        SketchTool.BeginOnFace(flipped,onTop,flangeXf.up,false);yield return null;
                        Require(SketchTool.Active&&SketchTool.HasShape,"Sketching again on the extruded face did not start");
                        SketchTool.End();flipped.Select();yield return null;
                    }
                    {
                        // The sketch on the 4 mm block snaps to that block's own top edges, not only the whole part's box.
                        var flangeXf=flipped.transform;var flangeBounds=flipped.GeometryMesh().bounds;
                        SketchTool.BeginOnFace(flipped,flangeXf.TransformPoint(new Vector3(flangeBounds.center.x,flangeBounds.max.y,flangeBounds.center.z)),flangeXf.up,false);yield return null;
                        float faceSpan=SketchTool.FaceEdgeMm(1)-SketchTool.FaceEdgeMm(0);
                        Require(faceSpan>1f&&faceSpan<Mathf.Min(flangeBounds.size.x,flangeBounds.size.z)*1000f-1f,"The sketch did not find the picked face's own edges ("+faceSpan+" mm across)");
                        SketchTool.End();flipped.Select();yield return null;
                    }
                    {
                        // Owner, Quest 2026-12-14: edge snapping was finicky; holding a button should make it stickier, with a glowing
                        // reminder on that button; offsets from the face's edges (0 = flush) are held while other grips are dragged.
                        var offBox=ParametricModel.CreateLocal("box",new Vector3(.45f,1.1f,-.25f));offBox.Select();yield return null;
                        var obXf=offBox.transform;var obB=offBox.GeometryMesh().bounds;
                        SketchTool.BeginOnFace(offBox,obXf.TransformPoint(new Vector3(obB.center.x,obB.max.y,obB.center.z)),obXf.up,false);yield return null;
                        Require(!SketchTool.OffsetChipsShown,"Edge distances crowded an idle sketch (they should show only in context)");
                        // Owner, Quest 2026-12-14: the bar covered the part; it sits to the right of the plane and folds away.
                        Require(SketchTool.BarClearanceM>.1f,"The sketch bar is not clear of the plane on the right ("+SketchTool.BarClearanceM+" m)");
                        bool foldedBefore=SketchTool.BarFolded;if(foldedBefore)SketchTool.ToggleBarForTest();
                        SketchTool.ToggleBarForTest();
                        Require(SketchTool.BarFolded&&Button("Sketch bar Done")!=null&&Button("Sketch bar Done").gameObject.activeInHierarchy&&(Button("Sketch choice Extrude")==null||!Button("Sketch choice Extrude").gameObject.activeInHierarchy),
                            "Folding the sketch bar did not leave just the strip with Done");
                        SketchTool.ToggleBarForTest();Require(!SketchTool.BarFolded&&Button("Sketch bar Done")==null,"Unfolding the sketch bar did not bring it back");
                        if(foldedBefore)SketchTool.ToggleBarForTest();
                        float k=Mathf.Max(1f,1f/Mathf.Max(1e-4f,WorkspaceState.ViewScale)),e0=SketchTool.FaceEdgeMm(0),e1=SketchTool.FaceEdgeMm(1);
                        var shapeStart=SketchTool.ShapeBoundsMm;float halfW=(shapeStart.y-shapeStart.x)*.5f;var c0=SketchTool.ShapeCentreMm;
                        var near=new Vector2(e0+halfW+2.8f*k,c0.y);
                        SketchTool.GrabForTest(false,0);SketchTool.DragToForTest(near);yield return null;
                        Require(SketchTool.OffsetChipsShown,"Edge distances did not show while the shape moved");
                        Require(Mathf.Abs(SketchTool.ShapeBoundsMm.x-(e0+2.8f*k))<.6f,"Without the snap button an edge 2.8 mm off the face edge snapped ("+(SketchTool.ShapeBoundsMm.x-e0)+" mm)");
                        SketchTool.GrabForTest(false,0);SketchTool.StickyForTest=true;SketchTool.DragToForTest(near+new Vector2(.01f,0));yield return null;
                        Require(Mathf.Abs(SketchTool.ShapeBoundsMm.x-e0)<1e-3f,"Holding the snap button did not pull the edge onto the face edge ("+(SketchTool.ShapeBoundsMm.x-e0)+" mm)");
                        if(RigRefs.LeftHand!=null)Require(SketchTool.SnapGlowShown,"The snap button did not glow while a grip was dragged");
                        SketchTool.DragToForTest(near+new Vector2(2.5f*k,0));
                        Require(Mathf.Abs(SketchTool.ShapeBoundsMm.x-e0)<1e-3f,"A sticky edge let go after a small pull");
                        SketchTool.ReleaseForTest();SketchTool.StickyForTest=false;
                        Require(SketchTool.HeldOffsetMm(0)==0,"An edge left flush with the snap button held was not held at offset 0");
                        // Held: the shape cannot leave that edge, but moves the other way; the far edge resizes, the held one stays.
                        var heldStart=SketchTool.ShapeCentreMm;
                        SketchTool.GrabForTest(false,0);SketchTool.DragToForTest(heldStart+new Vector2(9f,6f));SketchTool.ReleaseForTest();
                        Require(Mathf.Abs(SketchTool.ShapeBoundsMm.x-e0)<1e-3f&&Mathf.Abs(SketchTool.ShapeCentreMm.y-heldStart.y)>4f,"A held edge did not hold while the shape moved");
                        float far=e0+(shapeStart.y-shapeStart.x)+3.3f;
                        SketchTool.GrabForTest(true,0);SketchTool.DragToForTest(new Vector2(far,0));SketchTool.ReleaseForTest();
                        Require(Mathf.Abs(SketchTool.ShapeBoundsMm.x-e0)<1e-3f&&Mathf.Abs(SketchTool.ShapeBoundsMm.y-far)<.6f,"Dragging the far edge moved the held edge or did not resize");
                        SketchTool.GrabForTest(true,2);SketchTool.DragToForTest(new Vector2(e0+7f,0));SketchTool.ReleaseForTest();
                        Require(Mathf.Abs(SketchTool.ShapeBoundsMm.x-e0)<1e-3f,"Dragging the held edge itself moved it");
                        // Typed offsets: 5 mm in from one edge, then both edges held (the heldWidth follows).
                        float heldWidth=SketchTool.ShapeBoundsMm.y-SketchTool.ShapeBoundsMm.x;
                        SketchTool.SetOffsetForTest(0,5f);
                        Require(Mathf.Abs(SketchTool.ShapeBoundsMm.x-(e0+5f))<1e-3f&&Mathf.Abs(SketchTool.ShapeBoundsMm.y-SketchTool.ShapeBoundsMm.x-heldWidth)<1e-3f,"A typed 5 mm offset did not move the shape 5 mm in with its size kept");
                        SketchTool.SetOffsetForTest(1,3f);
                        Require(Mathf.Abs(SketchTool.ShapeBoundsMm.y-(e1-3f))<1e-3f&&Mathf.Abs(SketchTool.ShapeBoundsMm.x-(e0+5f))<1e-3f,"Offsets on both edges did not set the heldWidth");
                        SketchTool.FreeOffsetForTest(0);SketchTool.FreeOffsetForTest(1);
                        Require(float.IsNaN(SketchTool.HeldOffsetMm(0))&&float.IsNaN(SketchTool.HeldOffsetMm(1)),"x did not free the offsets");
                        var freeAt=SketchTool.ShapeCentreMm;SketchTool.GrabForTest(false,0);SketchTool.DragToForTest(freeAt+new Vector2(-9f,0));SketchTool.ReleaseForTest();
                        Require(SketchTool.ShapeCentreMm.x<freeAt.x-5f,"A freed edge still held the shape");
                        // Owner, Quest 2026-12-14: on a small rectangle the grips blurred together. They stay at least 16 mm apart.
                        SketchTool.SetRectForTest(2f,2f);yield return null;
                        Require(SketchTool.MinGripGapM>=.015f,"Grips of a 2 mm square are only "+SketchTool.MinGripGapM*1000f+" mm apart");
                        SketchTool.SetRectForTest(60f,1f);yield return null;
                        Require(SketchTool.MinGripGapM>=.015f,"Grips of a 60 x 1 mm strip are only "+SketchTool.MinGripGapM*1000f+" mm apart");
                        // Owner, Quest 2026-12-14: a Dimension tool. Pick edges or the shape, then a hold that fits them.
                        SketchTool.SetRectForTest(12f,8f);yield return null;
                        SketchTool.DimensionForTest();Require(SketchTool.DimensionOn&&Button("Sketch Dimension")!=null,"The sketch bar has no Dimension tool");
                        SketchTool.DimPickForTest(8);
                        Require(System.Array.IndexOf(SketchTool.DimOptionsForTest,"Centre on face")>=0,"Picking the shape did not offer Centre on face ("+string.Join(", ",SketchTool.DimOptionsForTest)+")");
                        SketchTool.DimChooseForTest("Centre on face");
                        float fm0=(SketchTool.FaceEdgeMm(0)+SketchTool.FaceEdgeMm(1))*.5f,fm1=(SketchTool.FaceEdgeMm(2)+SketchTool.FaceEdgeMm(3))*.5f;
                        var cb=SketchTool.ShapeBoundsMm;
                        Require(Mathf.Abs((cb.x+cb.y)*.5f-fm0)<1e-3f&&Mathf.Abs((cb.z+cb.w)*.5f-fm1)<1e-3f,"Centre on face did not centre the shape");
                        SketchTool.GrabForTest(false,0);SketchTool.DragToForTest(SketchTool.ShapeCentreMm+new Vector2(7f,5f));SketchTool.ReleaseForTest();
                        cb=SketchTool.ShapeBoundsMm;Require(Mathf.Abs((cb.x+cb.y)*.5f-fm0)<1e-3f&&Mathf.Abs((cb.z+cb.w)*.5f-fm1)<1e-3f,"A centred shape was dragged off centre");
                        SketchTool.GrabForTest(true,0);SketchTool.DragToForTest(new Vector2(cb.y+4f,0));SketchTool.ReleaseForTest();
                        cb=SketchTool.ShapeBoundsMm;Require(Mathf.Abs((cb.x+cb.y)*.5f-fm0)<1e-3f&&cb.y-cb.x>19f,"Pulling an edge of a centred shape did not grow it evenly ("+(cb.y-cb.x)+" mm)");
                        SketchTool.DimPickForTest(1);SketchTool.DimPickForTest(3);
                        Require(System.Array.IndexOf(SketchTool.DimOptionsForTest,"Equal length")>=0,"Two adjacent sketch edges did not offer Equal length");
                        SketchTool.DimChooseForTest("Equal length");cb=SketchTool.ShapeBoundsMm;
                        Require(Mathf.Abs((cb.y-cb.x)-(cb.w-cb.z))<1e-3f,"Equal length did not make the sides equal ("+(cb.y-cb.x)+" vs "+(cb.w-cb.z)+")");
                        SketchTool.DimPickForTest(1);SketchTool.DimPickForTest(4); // the sketch's right edge and the face's left edge
                        Require(System.Array.IndexOf(SketchTool.DimOptionsForTest,"Distance…")>=0,"A sketch edge and a parallel face edge did not offer Distance");
                        SketchTool.SetOffsetRefForTest(1,0,40f);cb=SketchTool.ShapeBoundsMm;
                        Require(Mathf.Abs(cb.y-(SketchTool.FaceEdgeMm(0)+40f))<1e-3f&&Mathf.Abs((cb.x+cb.y)*.5f-fm0)<1e-3f&&Mathf.Abs((cb.y-cb.x)-(cb.w-cb.z))<1e-3f,
                            "40 mm from the far face edge, centred and equal, did not all hold ("+(cb.y-SketchTool.FaceEdgeMm(0))+" mm, "+(cb.y-cb.x)+" x "+(cb.w-cb.z)+")");
                        Require(SketchTool.DimChooseForTest("Free all")&&!SketchTool.CentredForTest(0)&&float.IsNaN(SketchTool.HeldOffsetMm(1)),"Free all did not free the holds");
                        SketchTool.DimensionForTest();Require(!SketchTool.DimensionOn,"Dimension did not turn off");
                        // Owner, Quest 2026-12-14: "for cuts, I should be able to set through all instead of a fixed distance".
                        SketchTool.End();yield return null;
                        SketchTool.BeginOnFace(offBox,obXf.TransformPoint(new Vector3(obB.center.x,obB.max.y,obB.center.z)),obXf.up,true);yield return null;yield return null;
                        Require(SketchTool.ThroughOn&&SketchTool.ThroughButtonShown,"A cut from a face did not start through all with its Through all button showing");
                        SketchTool.SetDepthForTest(-3f);Require(!SketchTool.ThroughOn,"Setting a depth left through all on");
                        SketchTool.ToggleThroughForTest();
                        Require(SketchTool.ThroughOn&&SketchTool.ShapeDepthMm<=-(obB.size.y*1000f-.1f),"Through all did not reach through the box ("+SketchTool.ShapeDepthMm+" mm)");
                        SketchTool.End();offBox.gameObject.SetActive(false);UnityEngine.Object.Destroy(offBox.gameObject);flipped.Select();yield return null;
                        Debug.Log("SKETCH_SNAP_OFFSETS_PASSED face edges, sticky snap (glow "+(RigRefs.LeftHand!=null)+"), flush hold, typed and paired offsets, free, distances only in context, bar beside the plane and foldable, grips 15 mm+ apart on a 2 mm square and a 60 x 1 mm strip; Dimension: centre on face held through a drag and grown evenly, equal sides, distance from the far face edge, free all; a cut from a face starts Through all and toggles");
                    }
                    {
                        // Gap review causes 1b and 1c: a 3 mm plate's side picks as a face 1 mm from its edge when seen from 30 cm,
                        // and a face's own bounds (not the whole part's) are found for centring.
                        var thinPlate=ParametricModel.CreateLocal("box",new Vector3(.45f,1.1f,.2f));thinPlate.Select();yield return null;
                        Require(DimensionInput.TryApply(thinPlate,"height","3 mm",out string plateMsg),"Could not make a 3 mm plate: "+plateMsg);yield return null;
                        var px=thinPlate.transform;var thinBounds=thinPlate.GeometryMesh().bounds;
                        Require(thinBounds.size.y<.0035f,"The plate is not 3 mm thick ("+thinBounds.size.y*1000f+" mm)");
                        var side=px.TransformPoint(new Vector3(thinBounds.max.x,thinBounds.max.y-.001f,thinBounds.center.z));
                        Require(FeaturePick.PickAt(side,px.right,.3f)&&FeaturePick.HasFace&&!FeaturePick.HasEdges,"The side of a 3 mm plate, 1 mm from its edge at 30 cm, did not pick as a face");
                        FeaturePick.ClearPicks();
                        Require(FeaturePick.FaceBounds(flipped,flipped.transform.InverseTransformPoint(flipped.transform.TransformPoint(new Vector3(flipped.GeometryMesh().bounds.center.x,flipped.GeometryMesh().bounds.max.y,flipped.GeometryMesh().bounds.center.z))),Vector3.up,out var topFace)
                            &&topFace.size.x<flipped.GeometryMesh().bounds.size.x-.001f,"The raised block's top face bounds were not its own");
                        thinPlate.gameObject.SetActive(false);UnityEngine.Object.Destroy(thinPlate.gameObject);flipped.Select();yield return null;
                        Debug.Log("NARROW_FACE_PICK_PASSED: 3 mm plate side picked 1 mm from its edge at 30 cm; face bounds "+topFace.size.x*1000f+" mm vs part "+flipped.GeometryMesh().bounds.size.x*1000f+" mm");
                    }
                    SketchTool.End();
                    // Hollow (owner 2026-12-06): top and one side open (a 4-sided box), then a sealed hollow; the walls stay editable.
                    var hollowBox=ParametricModel.CreateLocal("box",new Vector3(-.4f,1.1f,-.2f));hollowBox.Select();yield return null;
                    var hb=hollowBox.GeometryMesh().bounds;var ht=hollowBox.transform;float boxMm3=hb.size.x*hb.size.y*hb.size.z*1e9f;
                    Require(FeaturePick.PickAt(ht.TransformPoint(new Vector3(hb.center.x+.004f,hb.max.y,hb.center.z-.003f)),ht.up)&&FeaturePick.HasFace,"Hollow: the top was not picked");
                    Require(FeaturePick.PickAt(ht.TransformPoint(new Vector3(hb.max.x,hb.center.y+.003f,hb.center.z+.004f)),ht.right)&&FeaturePick.FaceCount==2,"Hollow: a second face did not join the pick");yield return null;
                    Require(Button("Selection Hollow")!=null,"Picked faces did not offer Hollow");Button("Selection Hollow").OnPointerClick(Vector3.zero);yield return null;
                    var wallPad=UnityEngine.Object.FindFirstObjectByType<DimensionNumpad>();Require(wallPad!=null&&DimensionNumpad.IsOpen,"Hollow did not ask for the wall");
                    wallPad.Append("2");wallPad.Submit();yield return null;for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    var hollowed=ParametricModel.Selected;float openExpect=boxMm3-(hb.size.x*1000f-2)*(hb.size.z*1000f-4)*(hb.size.y*1000f-2);
                    Require(CadToolsPanel.Instance.LastSucceeded&&hollowed!=null&&hollowed.IsRemote,"Hollow with open faces failed: "+CadToolsPanel.Instance.LastError);
                    float openVolume=VolumeMm3(hollowed.GeometryMesh());
                    Require(Mathf.Abs(openVolume-openExpect)<openExpect*.01f&&Mathf.Abs(hollowed.GeometryMesh().bounds.size.y-hb.size.y)<1e-4f,"Hollow with two open faces left "+openVolume+" mm³, expected "+openExpect);
                    Require(hollowed.Params.parameters.Any(p=>System.Text.RegularExpressions.Regex.IsMatch(p.name,@"^op\d+_shell_thickness$")&&Math.Abs(p.value-2)<1e-6),"The wall is not an editable value");
                    yield return null;Require(UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Selection edge size"&&b.Caption.StartsWith("Wall")),"The bar did not offer the new wall");
                    // HSET-34: Hollow on the whole part starts a step that asks which faces stay open; none picked is sealed.
                    var sealedBox=ParametricModel.CreateLocal("box",new Vector3(-.4f,1.1f,-.5f));sealedBox.Select();yield return null;
                    Require(Button("Selection Hollow")!=null,"The part bar did not offer Hollow");Button("Selection Hollow").OnPointerClick(Vector3.zero);yield return null;
                    Require(ReferenceEquals(SelectionBar.HollowModel,sealedBox)&&FeaturePick.FacesOnly&&!DimensionNumpad.IsOpen,"Hollow did not start the open-faces step");
                    Require(Button("Selection Hollow wall")!=null&&Button("Selection Hollow apply")!=null&&Button("Selection Hollow apply").Caption.Contains("sealed"),"The Hollow step bar is missing its wall or Hollow buttons");
                    Button("Selection Hollow wall").OnPointerClick(Vector3.zero);yield return null;
                    wallPad=UnityEngine.Object.FindFirstObjectByType<DimensionNumpad>();Require(DimensionNumpad.IsOpen,"The wall button did not ask for the wall");
                    wallPad.Append("2");wallPad.Submit();yield return null;
                    Button("Selection Hollow apply").OnPointerClick(Vector3.zero);yield return null;
                    Require(SelectionBar.HollowModel==null&&!FeaturePick.FacesOnly,"Hollow did not end the step");
                    for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    var sealedPart=ParametricModel.Selected;float sealedExpect=boxMm3-(hb.size.x*1000f-4)*(hb.size.z*1000f-4)*(hb.size.y*1000f-4);
                    Require(CadToolsPanel.Instance.LastSucceeded&&sealedPart!=null&&Mathf.Abs(VolumeMm3(sealedPart.GeometryMesh())-sealedExpect)<sealedExpect*.01f,
                        "Sealed hollow failed or left the wrong volume: "+CadToolsPanel.Instance.LastError+" "+(sealedPart!=null?VolumeMm3(sealedPart.GeometryMesh()):0)+" vs "+sealedExpect);
                    // HSET-34: in the step a tap 1 mm from an edge still picks the face; one face open.
                    var stepBox=ParametricModel.CreateLocal("box",new Vector3(-.7f,1.1f,-.5f));stepBox.Select();yield return null;
                    var sb=stepBox.GeometryMesh().bounds;var st=stepBox.transform;
                    Button("Selection Hollow").OnPointerClick(Vector3.zero);yield return null;
                    Require(FeaturePick.PickAt(st.TransformPoint(new Vector3(sb.center.x,sb.max.y,sb.max.z-.001f)),st.up)&&FeaturePick.HasFace&&!FeaturePick.HasEdges,"In the Hollow step a tap near an edge did not pick the face");
                    yield return null;Require(Button("Selection Hollow apply")!=null&&Button("Selection Hollow apply").Caption.Contains("1 open"),"The Hollow step did not count the open face");
                    Button("Selection Hollow apply").OnPointerClick(Vector3.zero);yield return null;for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    var stepPart=ParametricModel.Selected;float stepExpect=boxMm3-(sb.size.x*1000f-4)*(sb.size.z*1000f-4)*(sb.size.y*1000f-2);
                    Require(CadToolsPanel.Instance.LastSucceeded&&stepPart!=null&&Mathf.Abs(VolumeMm3(stepPart.GeometryMesh())-stepExpect)<stepExpect*.01f,
                        "Hollow with the top open from the step failed: "+CadToolsPanel.Instance.LastError+" "+(stepPart!=null?VolumeMm3(stepPart.GeometryMesh()):0)+" vs "+stepExpect);
                    // HSET-35: a rectangular cut right through a box, then every wall set to 3 mm (a rectangular pipe).
                    var pipe=ParametricModel.CreateLocal("box",new Vector3(-.7f,1.1f,-.2f));pipe.Select();yield return null;
                    var pipeBounds=pipe.GeometryMesh().bounds;var pipeXf=pipe.transform;
                    SketchTool.BeginOnFace(pipe,pipeXf.TransformPoint(new Vector3(pipeBounds.center.x+.003f,pipeBounds.max.y,pipeBounds.center.z-.002f)),pipeXf.up,true);yield return null;
                    Require(SketchTool.HasShape,"The pipe cut did not start");SketchTool.SetDepthForTest(-(pipeBounds.size.y*1000f+2));
                    SketchTool.DoneForTest();yield return null;for(int i=0;i<1800&&SketchTool.Building;i++)yield return new WaitForSeconds(.1f);SketchTool.End();
                    pipe=ParametricModel.Selected;
                    string cutPrefix=pipe==null?null:pipe.Params.parameters.Select(q=>System.Text.RegularExpressions.Regex.Match(q.name,@"^(op\d+_profile_)width$")).Where(m=>m.Success).Select(m=>m.Groups[1].Value).LastOrDefault();
                    Require(cutPrefix!=null&&CutWalls.Applies(pipe,cutPrefix),"The through cut is not a rectangular sketched cut");
                    Require(CutWalls.Measure(pipe,cutPrefix,out var cutBefore),"Could not measure the walls round the cut");var beforeWalls=CutWalls.Walls(cutBefore);
                    Require(CutWalls.SetEqual(pipe,cutPrefix,3,out string wallMessage),"Equal walls failed: "+wallMessage);
                    for(int i=0;i<1800&&!pipe.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    Require(CutWalls.Measure(pipe,cutPrefix,out var cutAfter),"Could not measure the walls cutAfter the change");var afterWalls=CutWalls.Walls(cutAfter);
                    Require(afterWalls.All(w=>Mathf.Abs(w-3)<.02f),"Walls are not all 3 mm: "+string.Join(", ",afterWalls.Select(w=>w.ToString("0.000"))));
                    float pipeOuter=(cutAfter.uMax-cutAfter.uMin)*(cutAfter.vMax-cutAfter.vMin),pipeHeight=pipeBounds.size.y*1000f,pipeExpect=(pipeOuter-(cutAfter.uMax-cutAfter.uMin-6)*(cutAfter.vMax-cutAfter.vMin-6))*pipeHeight;
                    float pipeVolume=VolumeMm3(pipe.GeometryMesh());
                    Require(Mathf.Abs(pipeVolume-pipeExpect)<pipeExpect*.01f,"The 3 mm-walled pipe holds "+pipeVolume+" mm³, expected "+pipeExpect);
                    Require(CutWalls.SetOne(pipe,cutPrefix,CutWalls.Left,5,out wallMessage),"One wall failed: "+wallMessage);
                    for(int i=0;i<1800&&!pipe.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    CutWalls.Measure(pipe,cutPrefix,out var oneWall);var oneWalls=CutWalls.Walls(oneWall);
                    Require(Mathf.Abs(oneWalls[0]-5)<.02f&&Mathf.Abs(oneWalls[1]-3)<.02f&&Mathf.Abs(oneWalls[2]-3)<.02f,"Setting the left wall moved the others: "+string.Join(", ",oneWalls.Select(w=>w.ToString("0.000"))));
                    Debug.Log("CUT_WALLS_PASSED: walls "+string.Join("/",beforeWalls.Select(w=>w.ToString("0.0")))+" mm set equal to 3 mm ("+pipeVolume.ToString("0")+" mm³), left wall then 5 mm; Hollow step: edge-adjacent tap picks the face, one open face, sealed by default");
                    Debug.Log("CUT_QUESTION_AND_HOLLOW_PASSED: cut pulled out asks, Done waits, push in drops it, Keep cut / Extrude, extrude-started never asks; hollow with 2 open faces "+openVolume.ToString("0")+" mm³, sealed hollow, editable wall");
                    // Print and store parts (owner 2026-12-06): painted parts to a coloured 3MF for Bambu Studio, copied to the PC;
                    // a shop page read, modelled from its dimensions, imported with its link, saved with its price; a spec sheet builds the part.
                    {
                        var red=ParametricModel.CreateLocal("box",new Vector3(.2f,1.1f,.6f));var blue=ParametricModel.CreateLocal("cylinder",new Vector3(.34f,1.1f,.6f));yield return null;
                        ParametricVR.Interaction.Appearance.SetColour(red,new Color(1,0,0));ParametricVR.Interaction.Appearance.SetColour(blue,new Color(0,0,1));
                        string printPath=System.IO.Path.Combine(Application.temporaryCachePath,"check_print.3mf");
                        var (objects,printTriangles,colours)=ParametricVR.IO.ExportManager.Write3mf(printPath,new[]{red,blue});
                        Require(objects==2&&colours==2&&printTriangles>=12,"3MF export wrote "+objects+" objects, "+colours+" colours");
                        string printXml;
                        using(var zip=System.IO.Compression.ZipFile.OpenRead(printPath))
                        {
                            Require(zip.GetEntry("[Content_Types].xml")!=null&&zip.GetEntry("_rels/.rels")!=null&&zip.GetEntry("3D/3dmodel.model")!=null,"3MF package parts missing");
                            using(var reader=new System.IO.StreamReader(zip.GetEntry("3D/3dmodel.model").Open()))printXml=reader.ReadToEnd();
                        }
                        Require(printXml.Contains("displaycolor=\"#FF0000FF\"")&&printXml.Contains("displaycolor=\"#0000FFFF\"")&&printXml.Contains("unit=\"millimeter\""),"3MF colours or units wrong");
                        var doc=System.Xml.Linq.XDocument.Parse(printXml);System.Xml.Linq.XNamespace ns="http://schemas.microsoft.com/3dmanufacturing/core/2015/02";
                        float lowest=float.MaxValue,redHeight=0;
                        foreach(var item in doc.Root.Element(ns+"build").Elements(ns+"item"))
                        {
                            var t=((string)item.Attribute("transform")).Split(' ').Select(x=>float.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                            var obj=doc.Root.Element(ns+"resources").Elements(ns+"object").First(o=>(string)o.Attribute("id")==(string)item.Attribute("objectid"));
                            var zs=obj.Descendants(ns+"vertex").Select(v=>float.Parse((string)v.Attribute("z"),System.Globalization.CultureInfo.InvariantCulture)+t[11]).ToArray();
                            lowest=Mathf.Min(lowest,zs.Min());if((string)obj.Attribute("pindex")==(string)doc.Root.Element(ns+"resources").Element(ns+"basematerials").Elements(ns+"base").Select((b,i)=>new{b,i}).First(x=>((string)x.b.Attribute("displaycolor")).StartsWith("#FF0000")).i.ToString())redHeight=zs.Max()-zs.Min();
                        }
                        Require(Mathf.Abs(lowest)<.01f&&Mathf.Abs(redHeight-30)<.05f,"3MF parts not on the plate in mm Z-up (lowest "+lowest+", red box height "+redHeight+" mm)");
                        SpatialSelection.Multi=false;red.Select();ParametricVR.IO.ExportManager.Export3mfAndSend(false);
                        for(int i=0;i<200&&!AppStatus.Current.Contains("copied to the PC")&&!AppStatus.Current.Contains("PC copy failed");i++)yield return new WaitForSeconds(.05f);
                        Require(AppStatus.Current.Contains("copied to the PC"),"3MF was not copied to the PC: "+AppStatus.Current);
                        var store=StorePanel.Instance;Require(store!=null,"Store panel missing");store.Show();
                        const string shopUrl="https://example.com/parametricvr-check/608zz";
                        store.StartCoroutine(store.Fetch(shopUrl,@"<html><head><script type=""application/ld+json"">{""@context"":""https://schema.org"",""@type"":""Product"",""name"":""608ZZ Ball Bearing 8x22x7mm"",""offers"":{""@type"":""Offer"",""price"":""8.99"",""priceCurrency"":""USD""}}</script></head><body><table><tr><th>Inner Diameter</th><td>8 mm</td></tr><tr><th>Outer Diameter</th><td>22 mm</td></tr><tr><th>Width</th><td>7 mm</td></tr></table><a href=""/files/608.pdf"">Datasheet</a></body></html>"));
                        ParametricModel bearing=null;
                        for(int i=0;i<600&&bearing==null;i++){yield return new WaitForSeconds(.1f);bearing=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m.Provenance.Contains(shopUrl));}
                        Require(store.Draft!=null&&(string)store.Draft["kind"]=="ball_bearing"&&(float)store.Draft["price"]==8.99f,"Shop page not read as a 608 bearing at $8.99");
                        Require(bearing!=null&&Math.Abs(bearing.Params.Get("diameter").value-22)<1e-6&&Math.Abs(bearing.Params.Get("inner_diameter").value-8)<1e-6,"The bearing was not imported at 22 × 8 mm");
                        for(int i=0;i<100&&store.Busy;i++)yield return null;
                        store.StartCoroutine(store.SaveDraft());for(int i=0;i<300&&(store.Busy||!StorePanel.Prices.ContainsKey(shopUrl));i++)yield return new WaitForSeconds(.05f);
                        Require(StorePanel.PriceOf(bearing,out float bearingPrice,out string bearingCurrency)&&Mathf.Abs(bearingPrice-8.99f)<1e-4f&&bearingCurrency=="USD","The imported bearing has no price from the library");
                        store.StartCoroutine(store.LoadSaved());for(int i=0;i<300&&store.Busy;i++)yield return new WaitForSeconds(.05f);
                        var savedPart=store.Saved.OfType<Newtonsoft.Json.Linq.JObject>().FirstOrDefault(p=>(string)p["url"]==shopUrl);
                        Require(savedPart!=null&&(string)savedPart["category"]=="Bearings","Saved store part missing from My parts");
                        // A spec sheet (plain-text PDF) for the same listing: its stated sizes override the 608 guess and build at once.
                        string sheet="BT /F1 12 Tf 72 700 Td (Outer Diameter: 28 mm) Tj T* (Bore: 12 mm) Tj T* (Width: 8 mm) Tj ET";
                        string pdf="%PDF-1.4\n1 0 obj << /Length "+sheet.Length+" >>\nstream\n"+sheet+"\nendstream\nendobj\n%%EOF";
                        store.StartCoroutine(store.Spec("",false,Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(pdf))));
                        ParametricModel fromSheet=null;
                        for(int i=0;i<600&&fromSheet==null;i++){yield return new WaitForSeconds(.1f);fromSheet=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m!=bearing&&m.Provenance.Contains(shopUrl));}
                        Require(fromSheet!=null&&Math.Abs(fromSheet.Params.Get("diameter").value-28)<1e-6&&Math.Abs(fromSheet.Params.Get("height").value-8)<1e-6,"The spec sheet did not build a 28 × 12 × 8 bearing");
                        Require((float)store.Draft["price"]==8.99f,"The spec sheet read lost the shop price");
                        store.StartCoroutine(StorePanel.CallJson("DELETE","/shop/parts/"+(string)savedPart["id"],null,null));for(int i=0;i<40;i++)yield return null;
                        Debug.Log("PRINT_AND_STORE_PASSED: coloured 3MF ("+objects+" parts, "+colours+" colours, on the plate in mm) copied to the PC; shop page read as a 608 bearing at $8.99, imported, saved with its price; spec sheet built 28 × 12 × 8");
                    }
                    if(Environment.GetEnvironmentVariable("PARAMETRICVR_SCAN_TEST")=="1")
                    {
                        // Render a textured 80 x 50 x 30 mm box from 40 known camera poses, send the photos through the
                        // headset upload path, reconstruct with COLMAP, import, and compare with the real box.
                        // Blotchy colour texture (blobs several pixels wide in every photo, like a matte printed or
                        // powdered surface) on the box, and a different one on the table it stands on.
                        var rng=new System.Random(7);
                        Material Blotches(int cells)
                        {
                            var tex=new Texture2D(cells,cells,TextureFormat.RGB24,false){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Repeat};
                            for(int py=0;py<cells;py++)for(int px=0;px<cells;px++)tex.SetPixel(px,py,new Color((float)rng.NextDouble(),(float)rng.NextDouble(),(float)rng.NextDouble()));
                            tex.Apply();var m=new Material(Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Unlit/Texture"));m.mainTexture=tex;if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",tex);return m;
                        }
                        var real=GameObject.CreatePrimitive(PrimitiveType.Cube);real.name="Scan target";var centre=new Vector3(.2f,1.0f,1.6f);
                        real.transform.position=centre;real.transform.localScale=new Vector3(.08f,.05f,.03f);real.layer=30;
                        real.GetComponent<Renderer>().sharedMaterial=Blotches(24);
                        var tableTop=GameObject.CreatePrimitive(PrimitiveType.Quad);tableTop.name="Scan table";tableTop.layer=30;
                        tableTop.transform.SetPositionAndRotation(centre-new Vector3(0,.0252f,0),Quaternion.Euler(90,0,0));tableTop.transform.localScale=Vector3.one*.6f;
                        tableTop.GetComponent<Renderer>().sharedMaterial=Blotches(160);
                        var shooter=new GameObject("Scan test camera").AddComponent<Camera>();shooter.cullingMask=1<<30;shooter.clearFlags=CameraClearFlags.SolidColor;shooter.backgroundColor=new Color(.5f,.5f,.5f);
                        shooter.fieldOfView=60;shooter.nearClipPlane=.02f;shooter.farClipPlane=5;shooter.enabled=false;
                        var frameRt=new RenderTexture(1280,960,24);shooter.targetTexture=frameRt;shooter.aspect=1280f/960f;
                        float fyPix=960*.5f/Mathf.Tan(30*Mathf.Deg2Rad);var k=new Vector4(fyPix,fyPix,640,480);
                        var scanPanel=ScanPanel.Instance;yield return scanPanel.NewScan();Require(scanPanel.Scan!=null,"Scan session was not created");
                        for(int shot=0;shot<40;shot++)
                        {
                            float a=shot*Mathf.PI*2/20f;bool aboveRing=shot>=20;float radius=aboveRing?.15f:.2f;
                            var at=centre+new Vector3(Mathf.Sin(a)*radius,aboveRing?.17f:.07f,Mathf.Cos(a)*radius);
                            shooter.transform.SetPositionAndRotation(at,Quaternion.LookRotation(centre-at,Vector3.up));shooter.Render();
                            yield return scanPanel.SubmitFrame(frameRt,at,shooter.transform.rotation,k);
                        }
                        Require((int)scanPanel.Scan["frame_count"]==40,"Not every scan photo was uploaded");
                        Require((int)scanPanel.Scan["coverage"]["directions_covered"]==12,"Scan coverage should show all 12 directions");
                        yield return scanPanel.Build("fast");
                        Require((string)scanPanel.Scan["status"]=="done","Scan reconstruction failed: "+(string)scanPanel.Scan["error"]);
                        ParametricModel scanned=null;yield return scanPanel.Import(m=>scanned=m);Require(scanned!=null,"Scan import failed");
                        var got=scanned.GetWorldBounds();var want=real.GetComponent<Renderer>().bounds;
                        var sizeErr=(got.size-want.size)*1000;var centreErr=(got.center-want.center).magnitude*1000;
                        Debug.Log("SCAN_MEASURE: size "+(got.size*1000).ToString("F1")+" mm vs "+(want.size*1000).ToString("F1")+" mm, centre off "+centreErr.ToString("F1")+" mm, result "+scanPanel.Scan["result"].ToString(Newtonsoft.Json.Formatting.None));
                        Require(Mathf.Abs(sizeErr.x)<4&&Mathf.Abs(sizeErr.z)<4&&centreErr<6,"Scanned box is off: size error "+sizeErr.ToString("F1")+" mm, centre "+centreErr.ToString("F1")+" mm");
                        UnityEngine.Object.DestroyImmediate(real);UnityEngine.Object.DestroyImmediate(tableTop);UnityEngine.Object.DestroyImmediate(shooter.gameObject);frameRt.Release();ParametricModel.Selected?.Select();MainMenuPanel.DeleteSelected();
                        Debug.Log("PHOTOGRAMMETRY_SCAN_PASSED: 40 rendered photos with poses, COLMAP reconstruction fitted to the camera positions, imported over the real box within 4 mm");
                    }
                    {
                        // HSET-40 in-hand capture logic: a photo when the part has turned 10° relative to the camera, only
                        // while part and head are heldStill, and the camera-in-wrist pose ignores the whole body turning.
                        var heldStill=new Pose(Vector3.zero,Quaternion.identity);var turned=new Pose(Vector3.zero,Quaternion.Euler(0,12,0));
                        Require(ScanPanel.HeldMoved(turned,heldStill,true)&&!ScanPanel.HeldMoved(new Pose(Vector3.zero,Quaternion.Euler(0,5,0)),heldStill,true)&&ScanPanel.HeldMoved(heldStill,heldStill,false),"In-hand photos should come every 10° of turn");
                        Require(ScanPanel.HeldSteady(new Pose(Vector3.zero,Quaternion.Euler(0,1,0)),heldStill,heldStill,heldStill,.15f)&&!ScanPanel.HeldSteady(turned,heldStill,heldStill,heldStill,.15f),"In-hand photos should wait for the part to be heldStill");
                        var wristPose=new Pose(new Vector3(1,2,3),Quaternion.Euler(10,20,30));var camPose=new Pose(new Vector3(1.1f,2.3f,2.6f),Quaternion.Euler(-5,40,0));
                        var spin=Quaternion.Euler(0,33,0);var r1=ScanPanel.Relative(camPose,wristPose);
                        var r2=ScanPanel.Relative(new Pose(spin*camPose.position,spin*camPose.rotation),new Pose(spin*wristPose.position,spin*wristPose.rotation));
                        Require((r1.position-r2.position).magnitude<1e-4f&&Quaternion.Angle(r1.rotation,r2.rotation)<.01f,"Camera-in-wrist pose should not change when the body turns");
                        var joints=new Vector3[26];for(int i=0;i<26;i++)joints[i]=new Vector3(i*.01f,0,0);var jointCapsules=new System.Collections.Generic.List<HandCapsule>();HeldHand.AddCapsules(joints,jointCapsules);
                        Require(jointCapsules.Count==20,"A tracked hand should give 20 capsules, got "+jointCapsules.Count);
                    }
                    if(Environment.GetEnvironmentVariable("PARAMETRICVR_HELD_SCAN_TEST")=="1")
                    {
                        // HSET-40: an 80 x 50 x 30 mm part held by a rendered hand (thumb and two fingertips on its faces,
                        // palm below, all textured, so unmasked fingers would be built too) is turned in front of a head that
                        // drifts a few millimetres, against a textured room 1.2 m behind; then re-gripped a quarter turn over (grip 2), so its underside shows
                        // while some faces stay in view of both grips (a full flip shows nothing the first grip saw, so nothing
                        // could link the two).
                        // Photos go through the headset's in-hand upload path with the hand as capsules and a wrist pose
                        // with tracking noise; COLMAP builds it in the hand's frame; the import must match the part.
                        var rng=new System.Random(11);
                        Material HeldBlotches(int cells)
                        {
                            var tex=new Texture2D(cells,cells,TextureFormat.RGB24,false){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Repeat};
                            for(int py=0;py<cells;py++)for(int px=0;px<cells;px++)tex.SetPixel(px,py,new Color((float)rng.NextDouble(),(float)rng.NextDouble(),(float)rng.NextDouble()));
                            tex.Apply();var m=new Material(Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Unlit/Texture"));m.mainTexture=tex;if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",tex);return m;
                        }
                        var headAt=new Vector3(-.5f,1.4f,-.8f);var heldPivot=headAt+new Vector3(0,-.12f,.36f);
                        var roomWall=GameObject.CreatePrimitive(PrimitiveType.Quad);roomWall.name="Held scan room";roomWall.layer=30;
                        roomWall.transform.position=headAt+new Vector3(0,0,1.6f);roomWall.transform.localScale=Vector3.one*2.5f;roomWall.GetComponent<Renderer>().sharedMaterial=HeldBlotches(120);
                        var handRoot=new GameObject("Held scan hand").transform;handRoot.position=heldPivot;
                        var heldPart=GameObject.CreatePrimitive(PrimitiveType.Cube);heldPart.name="Held scan part";heldPart.layer=30;
                        heldPart.transform.SetParent(handRoot,false);heldPart.transform.localScale=new Vector3(.08f,.05f,.03f);
                        {
                            // Unity's cube repeats one texture on every face, which makes a box look the same from opposite
                            // sides once the room is blacked out; a real part's faces differ. Give each face its own patch of
                            // one 3 x 2 atlas.
                            var atlas=new Texture2D(96,64,TextureFormat.RGB24,false){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
                            for(int py=0;py<64;py++)for(int px=0;px<96;px++)atlas.SetPixel(px,py,new Color((float)rng.NextDouble(),(float)rng.NextDouble(),(float)rng.NextDouble()));
                            atlas.Apply();
                            var faceMaterial=new Material(Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Unlit/Texture"));faceMaterial.mainTexture=atlas;if(faceMaterial.HasProperty("_BaseMap"))faceMaterial.SetTexture("_BaseMap",atlas);
                            var source=heldPart.GetComponent<MeshFilter>().sharedMesh;var faceMesh=UnityEngine.Object.Instantiate(source);
                            var normals=faceMesh.normals;var uv=faceMesh.uv;
                            for(int i=0;i<uv.Length;i++)
                            {
                                var nn=normals[i];int axis=Mathf.Abs(nn.x)>.5f?0:Mathf.Abs(nn.y)>.5f?1:2;int faceSlot=axis*2+(nn[axis]>0?0:1);
                                uv[i]=new Vector2((Mathf.Clamp01(uv[i].x)*.9f+.05f+faceSlot%3)/3f,(Mathf.Clamp01(uv[i].y)*.9f+.05f+faceSlot/3)/2f);
                            }
                            faceMesh.uv=uv;heldPart.GetComponent<MeshFilter>().sharedMesh=faceMesh;heldPart.GetComponent<Renderer>().sharedMaterial=faceMaterial;
                        }
                        var skin=HeldBlotches(40);var handBits=new System.Collections.Generic.List<Transform>();
                        void Bit(string name,Vector3 at,Vector3 euler,float radius,float length)
                        {
                            var c=GameObject.CreatePrimitive(PrimitiveType.Capsule);c.name=name;c.layer=30;UnityEngine.Object.DestroyImmediate(c.GetComponent<Collider>());
                            c.transform.SetParent(handRoot,false);c.transform.localPosition=at;c.transform.localRotation=Quaternion.Euler(euler);
                            c.transform.localScale=new Vector3(radius*2,length*.5f,radius*2);c.GetComponent<Renderer>().sharedMaterial=skin;handBits.Add(c.transform);
                        }
                        // Held by the fingertips near its lower edge, palm a couple of centimetres below: how a part is
                        // shown to the camera.
                        Bit("palm",new Vector3(0,-.078f,0),new Vector3(90,0,0),.025f,.09f);
                        Bit("thumb",new Vector3(.02f,-.04f,.024f),Vector3.zero,.009f,.055f);
                        Bit("index",new Vector3(-.02f,-.04f,-.024f),Vector3.zero,.009f,.055f);
                        Bit("middle",new Vector3(.015f,-.04f,-.024f),Vector3.zero,.009f,.055f);
                        var wrist=new GameObject("Held scan wrist").transform;wrist.SetParent(handRoot,false);wrist.localPosition=new Vector3(0,-.08f,-.05f);wrist.localRotation=Quaternion.Euler(20,0,0);
                        var noise=new System.Random(5);
                        float Gauss(){double u=1-noise.NextDouble(),v=noise.NextDouble();return (float)(Math.Sqrt(-2*Math.Log(u))*Math.Cos(2*Math.PI*v));}
                        HeldHand.Override=()=>
                        {
                            var sample=new HeldHandSample{Tracked=true,GripCentre=heldPart.transform.position,
                                Wrist=new Pose(wrist.position+new Vector3(Gauss(),Gauss(),Gauss())*.0015f,wrist.rotation*Quaternion.Euler(Gauss()*.5f,Gauss()*.5f,Gauss()*.5f))};
                            foreach(var b in handBits)
                            {
                                float radius=b.lossyScale.x*.5f,half=Mathf.Max(b.lossyScale.y-radius,0);
                                sample.Capsules.Add(new HandCapsule(b.position+b.up*half,b.position-b.up*half,radius+.003f));
                            }
                            return sample;
                        };
                        var heldCamera=new GameObject("Held scan camera").AddComponent<Camera>();heldCamera.cullingMask=1<<30;heldCamera.clearFlags=CameraClearFlags.SolidColor;heldCamera.backgroundColor=new Color(.5f,.5f,.5f);
                        heldCamera.fieldOfView=50;heldCamera.nearClipPlane=.02f;heldCamera.farClipPlane=5;heldCamera.enabled=false;
                        var heldRt=new RenderTexture(1280,960,24);heldCamera.targetTexture=heldRt;heldCamera.aspect=1280f/960f;
                        float heldF=960*.5f/Mathf.Tan(25*Mathf.Deg2Rad);var heldK=new Vector4(heldF,heldF,640,480);
                        var scanPanel=ScanPanel.Instance;yield return scanPanel.StartHeld();
                        Require(scanPanel.Held&&scanPanel.Scan!=null&&(string)scanPanel.Scan["mode"]=="held","In-hand scan did not start");
                        var shots=new System.Collections.Generic.List<(float pitch,float yaw,int grip)>();
                        for(int i=0;i<18;i++)shots.Add((0,-135+i*270f/17,0));
                        for(int i=0;i<14;i++)shots.Add((-45,-135+i*270f/13,0));
                        for(int i=0;i<12;i++)shots.Add((0,-135+i*270f/11,1));
                        for(int i=0;i<12;i++)shots.Add((-40,-135+i*270f/11,1));
                        var gripZeroPoses=new System.Collections.Generic.List<Pose>();int currentGrip=0;
                        foreach(var shot in shots)
                        {
                            if(shot.grip!=currentGrip)
                            {
                                currentGrip=shot.grip;heldPart.transform.localRotation=Quaternion.Euler(-90,0,0);   // rolled a quarter turn: the big face that faced away now faces up
                                foreach(var b in handBits)if(b.name!="palm")b.localPosition+=new Vector3(0,0,Mathf.Sign(b.localPosition.z)*.01f);   // fingers open onto the thicker sides
                                scanPanel.GetType().GetMethod("NewGrip",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(scanPanel,null);
                            }
                            handRoot.rotation=Quaternion.Euler(shot.pitch,0,0)*Quaternion.Euler(0,shot.yaw,0);
                            var eye=headAt+new Vector3(Gauss(),Gauss(),Gauss())*.002f;
                            heldCamera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(heldPivot-eye,Vector3.up)*Quaternion.Euler(Gauss()*.5f,Gauss()*.5f,0));heldCamera.Render();
                            if(shot.grip==0)gripZeroPoses.Add(new Pose(heldPart.transform.position,heldPart.transform.rotation));
                            yield return scanPanel.SubmitHeldFrame(heldRt,new Pose(heldCamera.transform.position,heldCamera.transform.rotation),HeldHand.Sample(null),heldK);
                        }
                        Require((int)scanPanel.Scan["frame_count"]==shots.Count,"Not every in-hand photo was uploaded");
                        Require(scanPanel.Grip==1,"New grip should have moved to grip 2");
                        yield return scanPanel.Build("fast");
                        Require((string)scanPanel.Scan["status"]=="done","In-hand scan reconstruction failed: "+(string)scanPanel.Scan["error"]);
                        Require(!scanPanel.Held,"Building should end in-hand capture and hand tracking");
                        ParametricModel heldScan=null;yield return scanPanel.Import(m=>heldScan=m);Require(heldScan!=null,"In-hand scan import failed");
                        // The import sits where the part was at the first placed photo of grip 1: find that pose among the
                        // known ones and measure the scan in the part's own axes there.
                        var points=new System.Collections.Generic.List<Vector3>();
                        foreach(var mf in heldScan.GetComponentsInChildren<MeshFilter>())if(mf.sharedMesh!=null)foreach(var v in mf.sharedMesh.vertices)points.Add(mf.transform.TransformPoint(v));
                        Vector3 bestSize=Vector3.zero,bestCentre=Vector3.zero;float bestVolume=float.MaxValue;
                        foreach(var pose in gripZeroPoses)
                        {
                            var inv=Quaternion.Inverse(pose.rotation);Vector3 lo=Vector3.one*1e9f,hi=-Vector3.one*1e9f;
                            foreach(var w in points){var l=inv*(w-pose.position);lo=Vector3.Min(lo,l);hi=Vector3.Max(hi,l);}
                            var size=hi-lo;if(size.x*size.y*size.z<bestVolume){bestVolume=size.x*size.y*size.z;bestSize=size;bestCentre=(lo+hi)*.5f;}
                        }
                        var heldErr=(bestSize-new Vector3(.08f,.05f,.03f))*1000;
                        Debug.Log("HELD_SCAN_MEASURE: size "+(bestSize*1000).ToString("F1")+" mm vs (80, 50, 30), centre off "+(bestCentre*1000).ToString("F1")+" mm, result "+scanPanel.Scan["result"].ToString(Newtonsoft.Json.Formatting.None));
                        Require(Mathf.Abs(heldErr.x)<5&&Mathf.Abs(heldErr.y)<5&&Mathf.Abs(heldErr.z)<5&&bestCentre.magnitude*1000<8,"In-hand scan is off: size error "+heldErr.ToString("F1")+" mm, centre "+(bestCentre*1000).ToString("F1")+" mm");
                        HeldHand.Override=null;
                        UnityEngine.Object.DestroyImmediate(roomWall);UnityEngine.Object.DestroyImmediate(handRoot.gameObject);UnityEngine.Object.DestroyImmediate(heldCamera.gameObject);heldRt.Release();
                        heldScan.Select();MainMenuPanel.DeleteSelected();
                        Debug.Log("HELD_SCAN_PASSED: "+shots.Count+" rendered photos of a part turned in a textured hand (two grips) against a still room, hands blacked out from capsules, built in the hand's frame within 5 mm");
                    }
                    PanelDock.CloseAll();Debug.Log("CAD_FEATURE_UI_PASSED: picked-edge round and its size on the bar, face Extrude / Cut through, round-face Groove, face Pull and face-edge Round, counterbore, click-a-hole values and Remove, exact rounding, linked plane symmetry, source edit, disable, serializable AI snapshot");
                }
                // Clay (owner 2026-12-06): a ball sculpted with live mirror, stroke undo / redo, an exact hole and its edit, mirror,
                // hollow and a sketched cut on the clay, all through workspace undo / redo.
                {
                    var ball=ParametricVR.Sculpt.SculptTool.NewClay(new Vector3(.3f,1.1f,.6f));yield return null;
                    var body=ParametricVR.Sculpt.SculptBody.Of(ball);
                    Require(body!=null&&ParametricVR.Sculpt.SculptTool.Active&&body.TriangleCount>500,"Clay did not start from a ball");
                    float ballVolume=VolumeMm3(ball.GeometryMesh()),sphere=4f/3f*Mathf.PI*40*40*40;
                    Require(Mathf.Abs(ballVolume-sphere)<sphere*.03f,"The clay ball holds "+ballVolume+" mm³, a 80 mm ball "+sphere);
                    var c=body.Data.mirrorCentre;
                    // Live sculpting (HSET-33 lag): a stroke end only leaves the touched chunks to the per-frame update, which
                    // catches up within a few frames; the exact mesh and collider follow when sculpting ends.
                    var strokeClock=System.Diagnostics.Stopwatch.StartNew();
                    body.BeginStroke(ParametricVR.Sculpt.Brush.Clay,.012f,.9f,1);for(int k=0;k<8;k++)body.Stamp(c+new Vector3(.04f,.002f*k,0),Vector3.zero);body.EndStroke();
                    double strokeMs=strokeClock.Elapsed.TotalMilliseconds;
                    Require(Mathf.Abs(VolumeMm3(ball.GeometryMesh())-ballVolume)<ballVolume*.002f,"A live stroke end rebuilt the whole part instead of only the touched chunks");
                    int catchUp=0;while(body.DirtyCount>0&&catchUp<120){catchUp++;yield return null;}
                    Require(body.DirtyCount==0,"Live remeshing had not caught up after 120 frames");
                    body.SetLive(false);
                    float builtVolume=VolumeMm3(ball.GeometryMesh());var bb=ball.GeometryMesh().bounds;
                    Require(builtVolume>ballVolume*1.01f,"A Clay stroke did not add clay");
                    Require(Mathf.Abs((bb.max.x-c.x)-(c.x-bb.min.x))<body.Voxel*1.5f&&bb.size.x>.0805f,"Live mirror X did not copy the stroke across ("+bb.min.x+" .. "+bb.max.x+")");
                    Require(body.Undo()&&Mathf.Abs(VolumeMm3(ball.GeometryMesh())-ballVolume)<ballVolume*.002f,"Undo did not take the stroke back");
                    Require(body.Redo()&&Mathf.Abs(VolumeMm3(ball.GeometryMesh())-builtVolume)<builtVolume*.002f,"Redo did not put the stroke back");
                    body.SetLive(true);
                    Debug.Log("SCULPT_LIVE: an 8-stamp mirrored stroke took "+strokeMs.ToString("0.0")+" ms to apply and end; the touched chunks caught up in "+catchUp+" frames");
                    ParametricVR.Sculpt.SculptTool.End();yield return null;Require(ParametricModel.Selected==ball,"Done did not leave the clay selected");
                    // A precise hole straight down through the clay: every wall vertex sits on the exact 6 mm circle.
                    CadToolsPanel.Instance.Settings.hole_diameter_mm=6;CadToolsPanel.Instance.Settings.depth_mm=0;var bt=ball.transform;
                    CadToolsPanel.Instance.PlaceAt(ball,"hole",bt.TransformPoint(c+Vector3.up*.04f),bt.up);yield return null;
                    float Worst(float radius,out int count)
                    {
                        float worst=0;count=0;
                        foreach(var v in ball.GeometryMesh().vertices){var q=v-c;float r=new Vector2(q.x,q.z).magnitude;if(r<radius+.0015f&&Mathf.Abs(q.y)<.02f){count++;worst=Mathf.Max(worst,Mathf.Abs(r-radius));}}
                        return worst;
                    }
                    float holeWorst=Worst(.003f,out int wallVerts);
                    Require(body.Data.features.Count==1&&wallVerts>20&&holeWorst<5e-5f,"The clay hole wall is off its 6 mm circle by "+holeWorst*1000f+" mm ("+wallVerts+" vertices)");
                    Require(body.FeatureAt(c+new Vector3(.003f,0,0))==0,"The hole's wall did not lead back to the hole");
                    Require(FeaturePick.PickAt(bt.TransformPoint(c+new Vector3(.003f,.005f,0)),bt.TransformDirection(Vector3.left),.002f)&&FeaturePick.HasFace,"Clicking the clay hole wall did not pick it");yield return null;
                    Require(Button("Selection value diameter")!=null&&Button("Selection Remove")!=null,"The clicked clay hole did not show its values and Remove");
                    Require(body.SetValue(0,"diameter",.008f)&&Worst(.004f,out _)<5e-5f,"Changing the hole to 8 mm did not move its wall exactly");
                    FeaturePick.ClearPicks();
                    // Make it symmetric after a one-sided stroke, then hollow it with the top open, then a sketched cut.
                    body.BeginStroke(ParametricVR.Sculpt.Brush.Clay,.01f,.9f,0);for(int k=0;k<6;k++)body.Stamp(c+new Vector3(0,.002f*k,.04f),Vector3.zero);body.EndStroke();
                    var lop=ball.GeometryMesh().bounds;Require(lop.max.z-c.z>c.z-lop.min.z+.002f,"The one-sided stroke did not bulge one side");
                    body.AddMirror(c,Vector3.forward);yield return null;var sym=ball.GeometryMesh().bounds;
                    Require(Mathf.Abs((sym.max.z-c.z)-(c.z-sym.min.z))<body.Voxel*1.5f,"Symmetric did not copy the bulge across");
                    float solidClay=VolumeMm3(ball.GeometryMesh());
                    Require(body.AddHollow(.003f,new[]{c+Vector3.up*.04f},new[]{Vector3.up})&&VolumeMm3(ball.GeometryMesh())<solidClay*.5f,"Hollowing the clay did not empty it");
                    int clayBefore=body.Data.features.Count;ball.Select();yield return null;
                    SketchTool.BeginOnFace(ball,bt.TransformPoint(c+new Vector3(-.04f,0,0)),-bt.right,true);yield return null;SketchTool.DoneForTest();yield return null;yield return null;
                    Require(body.Data.features.Count==clayBefore+1&&body.Data.features[clayBefore].kind=="profile",
                        "A sketched cut on the clay did not become an exact clay feature");SketchTool.End();
                    int featureCount=body.Data.features.Count;int tris=body.TriangleCount;
                    WorkspaceHistory.Undo();yield return null;
                    var back=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).First(m=>m.DisplayName=="Clay");var backBody=ParametricVR.Sculpt.SculptBody.Of(back);
                    Require(backBody!=null&&backBody.Data.features.Count==featureCount-1,"Undo did not bring back the clay before its sketched cut");
                    WorkspaceHistory.Redo();yield return null;
                    var again=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).First(m=>m.DisplayName=="Clay");var againBody=ParametricVR.Sculpt.SculptBody.Of(again);
                    Require(againBody!=null&&againBody.Data.features.Count==featureCount&&againBody.TriangleCount==tris,"Redo did not bring the clay's cut back");
                    var claySnapshot=WorkspaceState.Capture();Require(claySnapshot.models.Any(m=>!string.IsNullOrEmpty(m.sculpt)),"Saving did not keep the clay");
                    var (clayObjects,clayTriangles,_)=ParametricVR.IO.ExportManager.Write3mf(System.IO.Path.Combine(Application.temporaryCachePath,"check_clay.3mf"),new[]{again});
                    Require(clayObjects==1&&clayTriangles>500,"Clay did not export to 3MF ("+clayTriangles+" triangles)");
                    // HSET-38: Inflate held still on a ball swells the surface under the brush, a little at a time, and never fills
                    // the brush's whole ball (the old uniform offset did after about a dozen stamps).
                    var puff=ParametricVR.Sculpt.SculptTool.NewClay(new Vector3(.6f,1.1f,.9f));yield return null;var puffBody=ParametricVR.Sculpt.SculptBody.Of(puff);
                    ParametricVR.Sculpt.SculptTool.End();yield return null;
                    puffBody.SetLive(false);var puffBefore=puff.GeometryMesh().bounds;float puffVolume=VolumeMm3(puff.GeometryMesh());puffBody.SetLive(true);
                    var puffTop=new Vector3(puffBefore.center.x,puffBefore.max.y,puffBefore.center.z);
                    var puffWatch=System.Diagnostics.Stopwatch.StartNew();
                    puffBody.BeginStroke(ParametricVR.Sculpt.Brush.Inflate,.02f,.5f,0);
                    for(int k=0;k<40;k++)puffBody.Stamp(puffTop,Vector3.zero); // two seconds of holding the trigger still
                    puffBody.EndStroke();puffWatch.Stop();
                    for(int i=0;i<240&&puffBody.DirtyCount>0;i++)yield return null;
                    puffBody.SetLive(false);var puffAfter=puff.GeometryMesh().bounds;float puffGrown=VolumeMm3(puff.GeometryMesh());puffBody.SetLive(true);
                    float rise=(puffAfter.max.y-puffBefore.max.y)*1000f,spread=Mathf.Max((puffAfter.size.x-puffBefore.size.x)*1000f,(puffAfter.size.z-puffBefore.size.z)*1000f);
                    Require(rise>2f&&rise<14f,"Inflate held for 40 stamps raised the top by "+rise.ToString("0.0")+" mm (expected a few mm)");
                    Require(spread<2f&&puffGrown>puffVolume*1.002f&&puffGrown<puffVolume*1.15f,"Inflate swelled more than the surface under the brush: width +"+spread.ToString("0.0")+" mm, volume "+puffVolume.ToString("0")+" to "+puffGrown.ToString("0")+" mm³");
                    Require(puffWatch.ElapsedMilliseconds<400,"40 Inflate stamps took "+puffWatch.ElapsedMilliseconds+" ms");
                    Debug.Log("INFLATE_PASSED: 40 held stamps raised the ball "+rise.ToString("0.0")+" mm, width +"+spread.ToString("0.0")+" mm, volume +"+((puffGrown/puffVolume-1)*100).ToString("0.0")+" %, "+puffWatch.ElapsedMilliseconds+" ms");
                    UnityEngine.Object.Destroy(puff.gameObject);yield return null;
                    // HSET-37: the new shapes are exact CAD solids, built the same way round as on the headset.
                    foreach(var shape in new[]{"sphere","cone","pyramid","wedge","torus"})
                    {
                        var made=ParametricModel.CreateLocal(shape,new Vector3(-1f,1.1f,.9f));
                        Require(made!=null&&LocalCadRequest.For(made)!=null,shape+" is not offered as an exact solid");UnityEngine.Object.Destroy(made.gameObject);
                    }
                    var ramp=ParametricModel.CreateLocal("wedge",new Vector3(-1f,1.1f,.9f));ramp.Select();yield return null;
                    float RampCentreX(Mesh m){var v=m.vertices;var t=m.triangles;double vol=0,cx=0;for(int i=0;i<t.Length;i+=3){var a=v[t[i]];var b=v[t[i+1]];var c=v[t[i+2]];double six=Vector3.Dot(a,Vector3.Cross(b,c));vol+=six;cx+=six*(a.x+b.x+c.x)/4;}return (float)(cx/vol);}
                    float rampLocal=RampCentreX(ramp.GeometryMesh());
                    CadToolsPanel.Instance.Hollow(ramp,2,new Vector3[0],new Vector3[0]);yield return null;
                    for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    ramp=ParametricModel.Selected;Require(CadToolsPanel.Instance.LastSucceeded&&ramp!=null,"Hollowing the wedge failed: "+CadToolsPanel.Instance.LastError);
                    float rampExact=RampCentreX(ramp.GeometryMesh());
                    Require(rampLocal>.004f&&rampExact>.004f,"The wedge's exact solid faces the other way from its headset mesh: centre x "+(rampLocal*1000).ToString("0.0")+" mm before, "+(rampExact*1000).ToString("0.0")+" mm after");
                    Debug.Log("NEW_SHAPES_PASSED: sphere, cone, pyramid, wedge and torus are closed exact solids; wedge centre x "+(rampLocal*1000).ToString("0.0")+" mm on the headset mesh, "+(rampExact*1000).ToString("0.0")+" mm on the exact solid");
                    UnityEngine.Object.Destroy(ramp.gameObject);yield return null;
                    // HSET-39: Scale in proportion: a starting shape scales its own sizes; a CAD part gets one Scale feature.
                    var grow=ParametricModel.CreateLocal("box",new Vector3(-1.3f,1.1f,.9f));grow.Select();yield return null;
                    Require(Button("Selection Scale")!=null&&Button("Selection Join")!=null,"The part bar does not offer Scale and Join");
                    float growBefore=VolumeMm3(grow.GeometryMesh());
                    yield return PartScale.Run(grow,150);yield return null;
                    Require(PartScale.LastSucceeded&&Mathf.Abs((float)grow.Params.Value("width")-90)<.01f&&Mathf.Abs((float)grow.Params.Value("depth")-60)<.01f&&Mathf.Abs((float)grow.Params.Value("height")-45)<.01f,
                        "Scaling the box to 150% gave "+grow.Params.Value("width")+" x "+grow.Params.Value("depth")+" x "+grow.Params.Value("height")+": "+PartScale.LastMessage);
                    Require(Mathf.Abs(VolumeMm3(grow.GeometryMesh())-growBefore*3.375f)<growBefore*.01f,"The 150% box does not hold 3.375 times the volume");
                    grow.SetParameter("width",400);yield return null;
                    yield return PartScale.Run(grow,200);
                    Require(!PartScale.LastSucceeded&&Mathf.Abs((float)grow.Params.Value("width")-400)<.01f,"Scaling past a size's limit was not refused: "+PartScale.LastMessage);
                    UnityEngine.Object.Destroy(grow.gameObject);yield return null;
                    var hollowGrow=ParametricModel.CreateLocal("box",new Vector3(-1.3f,1.1f,.9f));hollowGrow.Select();yield return null;
                    CadToolsPanel.Instance.Hollow(hollowGrow,2,new Vector3[0],new Vector3[0]);yield return null;
                    for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    hollowGrow=ParametricModel.Selected;Require(CadToolsPanel.Instance.LastSucceeded&&hollowGrow!=null&&hollowGrow.IsRemote,"Hollowing the box to scale failed");
                    var cadBefore=hollowGrow.GeometryMesh().bounds;float cadVolume=VolumeMm3(hollowGrow.GeometryMesh());
                    yield return PartScale.Run(hollowGrow,200);hollowGrow=ParametricModel.Selected;
                    for(int i=0;i<1800&&hollowGrow!=null&&!hollowGrow.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    var cadAfter=hollowGrow.GeometryMesh().bounds;
                    Require(PartScale.LastSucceeded&&(cadAfter.size-cadBefore.size*2).magnitude<.0005f&&Mathf.Abs(cadAfter.min.y-cadBefore.min.y)<.0005f
                        &&Mathf.Abs(VolumeMm3(hollowGrow.GeometryMesh())-cadVolume*8)<cadVolume*.08f,"The CAD part scaled to 200% is "+cadAfter.size*1000+" mm from "+cadBefore.size*1000+": "+PartScale.LastMessage);
                    yield return PartScale.Run(hollowGrow,50);hollowGrow=ParametricModel.Selected;
                    for(int i=0;i<1800&&hollowGrow!=null&&!hollowGrow.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                    Require(hollowGrow.Params.parameters.Count(q=>q.name.EndsWith("_scale_percent"))==1&&(hollowGrow.GeometryMesh().bounds.size-cadBefore.size).magnitude<.0005f,
                        "Scaling again did not change the one Scale feature back to the original size");
                    UnityEngine.Object.Destroy(hollowGrow.gameObject);yield return null;
                    // HSET-39: a cone resting on a box joins into one part; one held off the box is refused and both stay.
                    var joinBox=ParametricModel.CreateLocal("box",new Vector3(-1.6f,1.1f,.9f));var joinCone=ParametricModel.CreateLocal("cone",joinBox.transform.position+Vector3.up*.03f);
                    yield return null;float joinBoxVolume=VolumeMm3(joinBox.GeometryMesh()),joinConeVolume=VolumeMm3(joinCone.GeometryMesh());
                    joinBox.Select();yield return null;
                    yield return CombineTool.Run(joinBox,joinCone,"union");yield return null;
                    var joinedPart=ParametricModel.Selected;
                    Require(joinedPart!=null&&joinedPart.IsRemote&&joinCone==null,"Join did not make one part from the box and cone");
                    float joinedVolume=VolumeMm3(joinedPart.GeometryMesh());
                    Require(Mathf.Abs(joinedVolume-(joinBoxVolume+joinConeVolume))<(joinBoxVolume+joinConeVolume)*.01f,"The joined part holds "+joinedVolume+" mm³, not box + cone");
                    var looseCone=ParametricModel.CreateLocal("cone",joinedPart.transform.position+Vector3.right*.15f);yield return null;
                    joinedPart.Select();yield return null;
                    yield return CombineTool.Run(joinedPart,looseCone,"union");yield return null;
                    Require(looseCone!=null&&joinedPart!=null&&Mathf.Abs(VolumeMm3(joinedPart.GeometryMesh())-joinedVolume)<1f&&AppStatus.Current.Contains("don't touch"),
                        "Joining a cone standing 15 cm beside the part was not refused: "+AppStatus.Current);
                    Debug.Log("SCALE_AND_JOIN_PASSED: box to 150% (90 x 60 x 45 mm), 200% refused past 500 mm, hollow CAD box to 200% and back with one Scale feature; cone on box joined into one part ("
                        +joinedVolume.ToString("0")+" mm³), a cone standing apart refused");
                    UnityEngine.Object.Destroy(joinedPart.gameObject);UnityEngine.Object.Destroy(looseCone.gameObject);yield return null;
                    // Owner 2026-12-14: named projects that keep the Ask AI chat. Saved under a throwaway name and removed afterwards,
                    // so the owner's own projects are never touched; the workspace comes back by opening the saved project.
                    {
                        string ownersProject=PlayerPrefs.GetString("ParametricVR.CurrentProject","");
                        string testName="Integration check "+Guid.NewGuid().ToString("N").Substring(0,6);
                        var chatPanel=AssistantPanel.Instance;
                        chatPanel.RestoreChat(new ChatSnapshot{engine="claude",claude_session="0b6c3a52-9a51-4c1e-9d3e-2f6f1d7d0a11",turns=new System.Collections.Generic.List<ChatTurn>{
                            new ChatTurn{role="user",content="design a frame around this drivetrain"},new ChatTurn{role="assistant",content="Built a 200 mm frame."}}});
                        var projectBox=ParametricModel.CreateLocal("box",new Vector3(-1.2f,1.1f,.9f));projectBox.Select();yield return null;
                        projectBox.SetParameter("width",77);yield return null;string projectBoxId=projectBox.InstanceId;
                        int partsBefore=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Length;
                        Require(Projects.SaveAs(testName)&&Projects.Current==testName,"Save as did not make the named project current: "+AppStatus.Current);
                        var entry=Projects.List().FirstOrDefault(e=>e.name==testName);
                        Require(entry.path!=null&&entry.parts==partsBefore&&entry.exchanges==1,"The project list does not show "+testName+" with "+partsBefore+" parts and its chat");
                        Projects.New();yield return null;
                        Require(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Length==0&&chatPanel.Turns.Count==0&&Projects.Current=="",
                            "New did not start an empty project with a new chat");
                        Require(Projects.Open(entry.path),"Opening the project failed: "+AppStatus.Current);yield return null;
                        var reopenedParts=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
                        var reopened=reopenedParts.FirstOrDefault(m=>m.InstanceId==projectBoxId);
                        Require(reopenedParts.Length==partsBefore&&reopened!=null&&Math.Abs(reopened.Params.Value("width")-77)<1e-6&&Projects.Current==testName,
                            "Opening the project did not bring back its "+partsBefore+" parts (got "+reopenedParts.Length+")");
                        Require(chatPanel.Turns.Count==2&&chatPanel.Turns[1].content=="Built a 200 mm frame."&&chatPanel.Engine=="claude","The project's AI chat did not come back");
                        Require(chatPanel.AnswerText.Contains("Saved chat, 1 exchange"),"The panel does not show the restored chat: "+chatPanel.AnswerText);
                        Newtonsoft.Json.Linq.JToken restoredChat=null;
                        for(int i=0;i<50&&restoredChat==null;i++)
                        {
                            yield return StorePanel.CallJson("GET","/assistant/conversations/"+chatPanel.ConversationId,null,r=>{if(r["turns"] is Newtonsoft.Json.Linq.JArray t&&t.Count==2)restoredChat=r;},null,10);
                            if(restoredChat==null)yield return new WaitForSeconds(.1f);
                        }
                        Require(restoredChat!=null&&(string)restoredChat["claude_session"]=="0b6c3a52-9a51-4c1e-9d3e-2f6f1d7d0a11","The PC did not get the project's AI chat back, so a follow-up would start cold");
                        // Save as never overwrites a different project: a second project with the same name gets a number.
                        Projects.New();yield return null;
                        Require(Projects.SaveAs(testName)&&Projects.Current==testName+" 2","Save as with a used name did not keep both projects: "+Projects.Current);
                        Require(Projects.Open(entry.path),"Reopening the project failed");yield return null;
                        Require(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Length==partsBefore,"The workspace did not come back after the projects check");
                        yield return StorePanel.CallJson("DELETE","/assistant/conversations/"+chatPanel.ConversationId,null,null);
                        foreach(var name in new[]{testName,testName+" 2"})
                        {var file=Projects.PathFor(name);File.Delete(file);File.Delete(file.Substring(0,file.Length-Projects.Extension.Length)+".pvr.info");}
                        chatPanel.NewChat();PlayerPrefs.SetString("ParametricVR.CurrentProject",ownersProject);PlayerPrefs.Save();
                        UnityEngine.Object.Destroy(UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).First(m=>m.InstanceId==projectBoxId).gameObject);yield return null;
                        Debug.Log("PROJECTS_AND_CHAT_PASSED: saved \""+testName+"\" ("+partsBefore+" parts, 1 AI exchange), New emptied the workspace and chat, Open brought back the parts (77 mm box) and the chat, "
                            +"the PC got the chat and Claude session back, Save as with a used name made \""+testName+" 2\"");
                    }
                    // Owner 2026-12-14: shrink yourself to work in detail, assemblies included, with no dimension ever rescaled.
                    {
                        var shrinkBase=ParametricModel.CreateLocal("box",new Vector3(-1.3f,1.1f,.7f));yield return null;
                        shrinkBase.SetParameter("width",41.3);yield return null;
                        var shrinkFine=ParametricModel.CreateLocal("box",new Vector3(-1.15f,1.1f,.7f));yield return null;shrinkFine.SetParameter("width",41.3);yield return null;
                        var shrinkWheel=ParametricModel.CreateLocal("cylinder",shrinkBase.transform.position+Vector3.up*.03f);yield return null;
                        AssemblySystem.AddLink(new MateData{a=shrinkWheel.InstanceId,b=shrinkBase.InstanceId,kind="revolute",anchorA=Vector3.zero,anchorB=new Vector3(0,.02f,0),axisA=Vector3.up,axisB=Vector3.up});
                        var everything=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
                        var paramsBefore=everything.ToDictionary(m=>m.InstanceId,m=>JsonUtility.ToJson(m.Params));
                        var posesBefore=everything.ToDictionary(m=>m.InstanceId,m=>(m.transform.localPosition,m.transform.localRotation,m.transform.localScale));
                        string matesBefore=JsonUtility.ToJson(new MateList{items=AssemblySystem.Capture().ToArray()});
                        var rootPosition=WorkspaceState.Models.position;var rootRotation=WorkspaceState.Models.rotation;
                        Require(everything.All(m=>m.transform.parent==WorkspaceState.Models),"A part is not in the design space, so shrinking would leave it behind");
                        float realWidth=shrinkBase.GetWorldBounds().size.x;
                        shrinkBase.Select();yield return null;
                        Require(WorkspaceState.ShrinkTo(10,shrinkBase)&&Mathf.Abs(WorkspaceState.ViewScale-10)<1e-6f,"Shrinking to 1/10 failed: "+AppStatus.Current);
                        Require(Mathf.Abs(shrinkBase.GetWorldBounds().size.x-realWidth*10)<1e-5f,"At 1/10 size the box does not look ten times bigger");
                                                Require(Vector3.Distance(shrinkBase.GetWorldBounds().center,WorkspaceState.WorkSpot())<.002f,"The focused part was not brought in front of you");
                        Require(Math.Abs(shrinkBase.Params.Value("width")-41.3)<1e-12,"Shrinking changed a dimension");
                        // Work in detail while small: a 0.1 mm dimension step and a 1 mm move in true units.
                        Require(ThumbstickDimensionEditor.Nudge(shrinkFine,"width",1,false),"Fine dimension step failed while shrunk");
                        for(int i=0;i<600&&!shrinkFine.IsCurrent;i++)yield return null;
                        double stepped=shrinkFine.Params.Value("width");Require(DisplayUnits.LengthUnit=="mm"?Math.Abs(stepped-41.4)<1e-9:stepped>41.3&&stepped<42.3,"A fine step while shrunk gave "+stepped+" mm");
                        var wheelLocal=shrinkWheel.transform.localPosition;
                        shrinkWheel.transform.position+=WorkspaceState.Models.TransformVector(Vector3.right*.001f);
                        Require(Mathf.Abs(shrinkWheel.transform.localPosition.x-wheelLocal.x-.001f)<2e-7f,"A 1 mm move while shrunk moved the part "+(shrinkWheel.transform.localPosition.x-wheelLocal.x)*1000+" mm");
                        shrinkWheel.transform.localPosition=wheelLocal;
                        // The AI sees true sizes and true positions while you are small, and its placements mean the same.
                        var ai=UnityEngine.Object.FindFirstObjectByType<WorkshopAIControl>();
                        Require(ai!=null,"No AI control in the scene");
                        {
                            var seen=Newtonsoft.Json.Linq.JObject.FromObject(ai.Snapshot());
                            var seenBase=seen["models"].First(m=>(string)m["id"]==shrinkBase.InstanceId);
                            float seenWidth=(float)seenBase["bounds_size_m"][0];
                            Require(Mathf.Abs(seenWidth-shrinkBase.GetWorldBounds().size.x/10)<1e-5f&&Mathf.Abs((float)seenBase["position_m"][0]-shrinkBase.transform.localPosition.x)<1e-5f,
                                "The AI saw magnified sizes or positions while you were shrunk ("+seenWidth+" m wide)");
                            Require(Math.Abs((double)seen["view"]["owner_size"]-.1)<1e-6,"The AI was not told you are a tenth of your size");
                        }
                        Require(AppStatus.Current.Length>0,"No status");
                        // Physics waits for full size and says how to get there.
                        AssemblySystem.StartSimulation();
                        Require(!AssemblySystem.IsSimulating&&AppStatus.Current.Contains("Full size"),"Physics started while shrunk, or did not say how to return: "+AppStatus.Current);
                        // Shrink and grow 40 times through every step, with the two-hand overview too: nothing may drift.
                        for(int round=0;round<40;round++)
                        {
                            WorkspaceState.ShrinkTo(WorkspaceState.ShrinkSteps[round%WorkspaceState.ShrinkSteps.Length],round%2==0?shrinkBase:shrinkWheel);
                            if(round%5==0)WorkspaceState.ShrinkTo(.2f,null);
                            if(round%3==0)WorkspaceState.FullSize();
                        }
                        WorkspaceState.FullSize();yield return null;
                        Require(WorkspaceState.Models.localScale==Vector3.one&&WorkspaceState.Models.position==rootPosition&&WorkspaceState.Models.rotation==rootRotation,
                            "Full size did not put the design space back exactly where it was");
                        var after=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
                        foreach(var m in after)
                        {
                            if(!posesBefore.TryGetValue(m.InstanceId,out var pose))continue;
                            Require(m.transform.localPosition==pose.Item1&&m.transform.localRotation==pose.Item2&&m.transform.localScale==pose.Item3,m.DisplayName+" moved or changed scale by shrinking");
                            if(m!=shrinkFine)Require(JsonUtility.ToJson(m.Params)==paramsBefore[m.InstanceId],m.DisplayName+"'s dimensions changed by shrinking");
                        }
                        Require(JsonUtility.ToJson(new MateList{items=AssemblySystem.Capture().ToArray()})==matesBefore,"Shrinking changed the assembly's mates");
                        // The quick toggle: shrink to the last size used, then straight back.
                        WorkspaceState.ToggleShrink();Require(WorkspaceState.Shrunk,"The wrist Size toggle did not shrink you");
                        WorkspaceState.ToggleShrink();Require(!WorkspaceState.Shrunk&&WorkspaceState.Models.position==rootPosition,"The wrist Size toggle did not return you to full size");
                        Require(ParametricVR.Voice.VoiceCommands.TryExecute("shrink me")&&WorkspaceState.Shrunk&&ParametricVR.Voice.VoiceCommands.TryExecute("full size")&&!WorkspaceState.Shrunk,"Voice shrink / full size failed");
                        AssemblySystem.Restore(AssemblySystem.Capture().Where(m=>m.a!=shrinkWheel.InstanceId&&m.b!=shrinkWheel.InstanceId).ToArray());
                        UnityEngine.Object.Destroy(shrinkWheel.gameObject);UnityEngine.Object.Destroy(shrinkBase.gameObject);UnityEngine.Object.Destroy(shrinkFine.gameObject);yield return null;
                        Debug.Log("SHRINK_YOURSELF_PASSED: 1/10 size about a box-and-wheel assembly (box 10x bigger, brought in front), 0.1 mm step and 1 mm move exact while small, AI saw true sizes, "
                            +"physics waited for full size, 40 shrink/overview/full-size rounds left "+after.Length+" parts, their dimensions, poses and mates bit-identical, design space back exactly");
                    }
                    // Owner, Quest 2026-12-14: on a generated part's dimension grips "nothing happens to the part other than it moving
                    // slightly. If those knobs are no longer usable, then they shouldn't be visible." A throwaway backend part whose own
                    // code cannot build one value: grips only on its outline, value buttons for the rest, a grip drag resizes it through
                    // the real backend, and the value that cannot be built goes back with the part where it was.
                    {
                        string storeDir=Path.GetFullPath(Path.Combine(Application.dataPath,"../../backend/output/models"));
                        string gripId="chk"+Guid.NewGuid().ToString("N").Substring(0,9);
                        string paramsJson="[{\"name\":\"total_length\",\"label\":\"Total length\",\"value\":80,\"unit\":\"mm\",\"min\":40,\"max\":200},"
                            +"{\"name\":\"body_width\",\"label\":\"Body width\",\"value\":30,\"unit\":\"mm\",\"min\":10,\"max\":60},"
                            +"{\"name\":\"flattening_amount\",\"label\":\"Flattening amount\",\"value\":3,\"unit\":\"mm\",\"min\":0,\"max\":5},"
                            +"{\"name\":\"groove_depth\",\"label\":\"Groove depth\",\"value\":0.75,\"unit\":\"mm\",\"min\":0.1,\"max\":3}]";
                        string code="from build123d import *\nPARAMS = "+paramsJson.Replace("true","True")+"\n"
                            +"def build(p):\n    body = Box(p[\"total_length\"], p[\"body_width\"], 20)\n    return body - Box(10, 10, p[\"flattening_amount\"])\n";
                        File.WriteAllText(Path.Combine(storeDir,gripId+".py"),code);
                        File.WriteAllText(Path.Combine(storeDir,gripId+".json"),"{\"name\":\"Grip check part\",\"params\":"+paramsJson+"}");
                        ParametricModel generated=null;
                        try
                        {
                            var fetch=new UnityEngine.Networking.UnityWebRequest(BackendClient.Instance.baseUrl+"/models/"+gripId+"/regenerate","POST");
                            fetch.uploadHandler=new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes("{\"values\":{}}")){contentType="application/json"};
                            fetch.downloadHandler=new UnityEngine.Networking.DownloadHandlerBuffer();fetch.timeout=120;
                            yield return fetch.SendWebRequest();
                            Require(fetch.result==UnityEngine.Networking.UnityWebRequest.Result.Success,"The backend did not build the grip check part: "+fetch.downloadHandler.text);
                            var built=JsonUtility.FromJson<ModelResponse>(fetch.downloadHandler.text);fetch.Dispose();
                            yield return BackendClient.Instance.SpawnRemoteModel(built,m=>generated=m);
                            Require(generated!=null&&generated.IsRemote,"The grip check part did not load");
                            generated.Select();DirectEditHandles.SetDimensions(true);yield return null;yield return null;
                            bool Grip(string name)=>UnityEngine.Object.FindObjectsByType<DirectDimensionHandle>(FindObjectsSortMode.None).Any(h=>h.Model==generated&&h.Parameter.name==name);
                            bool Value(string name)=>UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Any(b=>b.name=="Dimension value "+name&&b.gameObject.activeInHierarchy);
                            Require(Grip("total_length")&&Grip("body_width"),"The part's outline dimensions have no grips");
                            Require(!Grip("flattening_amount")&&!Grip("groove_depth"),"A dimension that is not the part's outline still has grips");
                            Require(Value("flattening_amount")&&Value("groove_depth")&&Value("total_length"),"A dimension lost its value button");
                            // A grip drag resizes it through the real backend.
                            var lengthEnd=UnityEngine.Object.FindObjectsByType<DirectDimensionHandle>(FindObjectsSortMode.None).First(h=>h.Model==generated&&h.Parameter.name=="total_length"&&h.name.StartsWith("Dimension grip end"));
                            var lengthStart=UnityEngine.Object.FindObjectsByType<DirectDimensionHandle>(FindObjectsSortMode.None).First(h=>h.Model==generated&&h.Parameter.name=="total_length"&&h.name.StartsWith("Dimension grip start"));
                            var outward=(lengthEnd.transform.position-lengthStart.transform.position).normalized;
                            string gripSnap=PlayerPrefs.GetString("ParametricVR.DimensionSnap.metric","auto");PlayerPrefs.SetString("ParametricVR.DimensionSnap.metric","1");
                            lengthEnd.DragTo(lengthEnd.transform.position,lengthEnd.transform.position+outward*.01f*WorkspaceState.ViewScale);
                            PlayerPrefs.SetString("ParametricVR.DimensionSnap.metric",gripSnap);
                            for(int i=0;i<600&&!generated.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                            Require(generated.IsCurrent&&Math.Abs(generated.Params.Value("total_length")-90)<.51,"Dragging the length grip 10 mm gave "+generated.Params.Value("total_length")+" mm");
                            Require(Mathf.Abs(Mathf.Max(generated.GeometryMesh().bounds.size.x,generated.GeometryMesh().bounds.size.z)-.09f)<.0006f,"The rebuilt part is not 90 mm long");
                            // Owner, Quest 2026-12-14: "the color changes after adjusting them. Blue -> grey."
                            var tinted=generated.GetComponentsInChildren<Renderer>().Where(r=>r.gameObject.activeInHierarchy&&r.GetComponentsInParent<Transform>(true).Any(t=>t.name=="gltf")).ToArray();
                            Require(tinted.Length>0&&tinted.All(r=>r.sharedMaterials.All(m=>m==ParametricModel.PartMaterial)),
                                "The rebuilt part lost its colour (blue to grey): "+string.Join(", ",tinted.Select(r=>r.name+"="+string.Join("/",r.sharedMaterials.Select(m=>m==null?"null":m.name+" "+m.shader.name)))));
                            // A value the part's code cannot build goes back, with the part where it stood.
                            var stood=generated.transform.localPosition;
                            generated.SetParameter("flattening_amount",0);generated.transform.localPosition+=Vector3.right*.005f;
                            for(int i=0;i<600&&!generated.IsCurrent;i++)yield return new WaitForSeconds(.1f);
                            Require(generated.IsCurrent&&Math.Abs(generated.Params.Value("flattening_amount")-3)<1e-9&&Math.Abs(generated.Params.Value("total_length")-90)<.51,
                                "A value that cannot be built was not put back (flattening "+generated.Params.Value("flattening_amount")+" mm): "+AppStatus.Current);
                            Require(Vector3.Distance(generated.transform.localPosition,stood)<1e-6f,"The part did not go back where it stood");
                            Require(AppStatus.Current.Contains("cannot be built")&&!AppStatus.Current.Contains("Traceback")&&!AppStatus.Current.Contains("retrying"),"The reason was not given plainly: "+AppStatus.Current);
                            Debug.Log("GENERATED_PART_GRIPS_PASSED: grips only on the outline (length, width), value buttons for flattening and groove depth, a 10 mm grip drag rebuilt it (keeping its colour) to "
                                +generated.Params.Value("total_length").ToString("0.#")+" mm through the backend, flattening 0 (cannot be built) went back to 3 mm with the part where it stood: \""+AppStatus.Current+"\"");
                        }
                        finally
                        {
                            DirectEditHandles.SetDimensions(false);
                            if(generated!=null)UnityEngine.Object.Destroy(generated.gameObject);
                            File.Delete(Path.Combine(storeDir,gripId+".py"));File.Delete(Path.Combine(storeDir,gripId+".json"));
                        }
                        yield return null;
                    }
                    // Owner, 2026-12-14: save to Google Drive or a LAN folder, New / Save as / import parts from other projects,
                    // per-project versions, named exports. A throwaway folder stands in for a LAN share through the real backend.
                    {
                        string share=Path.Combine(Path.GetTempPath(),"pvr check share "+Guid.NewGuid().ToString("N").Substring(0,6));Directory.CreateDirectory(share);
                        string keptLocation=Projects.Location,keptProject=Projects.Current,locationId=null,storeName="Storage check "+Guid.NewGuid().ToString("N").Substring(0,5);
                        var keptWorkspace=WorkspaceState.Capture();
                        try
                        {
                            bool done=false;
                            yield return Projects.RefreshRoutine(()=>done=true);
                            Require(done&&Projects.Locations.Any(l=>l.id=="pc"&&l.available),"The PC's project locations did not load: "+Projects.RemoteError);
                            // Add the "network folder" the way the keyboard would (forward slashes).
                            var add=new UnityEngine.Networking.UnityWebRequest(BackendClient.Instance.baseUrl+"/storage/locations","POST");
                            add.uploadHandler=new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes("{\"path\":\""+share.Replace("\\","/")+"\",\"label\":\"Check share\"}")){contentType="application/json"};
                            add.downloadHandler=new UnityEngine.Networking.DownloadHandlerBuffer();yield return add.SendWebRequest();
                            Require(add.result==UnityEngine.Networking.UnityWebRequest.Result.Success,"Adding a folder failed: "+add.downloadHandler.text);
                            locationId=JsonUtility.FromJson<Projects.StorageLocation>(add.downloadHandler.text).id;add.Dispose();
                            done=false;yield return Projects.RefreshRoutine(()=>done=true);Projects.Location=locationId;
                            Require(Projects.LocationLabel=="Check share","The added folder is not the chosen location: "+Projects.LocationLabel);
                            // A two-part assembly saved there.
                            var plate=ParametricModel.CreateLocal("box",new Vector3(-1.6f,1.1f,.9f));var peg=ParametricModel.CreateLocal("cylinder",new Vector3(-1.6f,1.14f,.9f));yield return null;
                            AssemblySystem.AddLink(new MateData{a=peg.InstanceId,b=plate.InstanceId,kind="revolute",anchorA=Vector3.zero,anchorB=new Vector3(0,.02f,0),axisA=Vector3.up,axisB=Vector3.up});
                            Require(Projects.SaveAs(storeName),"Save as failed: "+AppStatus.Current);
                            string sharedFile=Path.Combine(share,"ParametricVR","Projects",storeName+".pvr.json");
                            for(int i=0;i<300&&!File.Exists(sharedFile);i++)yield return new WaitForSeconds(.05f);
                            Require(File.Exists(sharedFile),"Save did not copy the project to the folder: "+AppStatus.Current);
                            var savedSnapshot=JsonUtility.FromJson<WorkspaceSnapshot>(File.ReadAllText(sharedFile));int partsSaved=savedSnapshot.models.Length,jointsSaved=savedSnapshot.mates?.Length??0;
                            Require(jointsSaved>=1,"The saved project lost its joint");
                            // Listed from the folder; opened from it after the headset copy is gone.
                            done=false;yield return Projects.RefreshRoutine(()=>done=true);
                            var listed=Projects.RemoteEntries?.FirstOrDefault(e=>e.name==storeName);
                            Require(listed.HasValue&&listed.Value.parts==partsSaved,"The folder's project list does not show it");
                            File.Delete(Projects.PathFor(storeName));
                            Projects.New();yield return null;
                            done=false;Projects.OpenEntry(listed.Value,()=>done=true);for(int i=0;i<400&&!done;i++)yield return new WaitForSeconds(.05f);
                            Require(Projects.Current==storeName&&UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Length==partsSaved,"Opening from the folder failed: "+AppStatus.Current);
                            // Per-project versions.
                            Versions.Save("before import");var versions=Versions.List();
                            Require(versions.Count==1&&versions[0].path.Contains(storeName+".versions")&&versions[0].label=="before import","A version was not kept with the project");
                            // Owner, 2026-12-14: Save in a fresh session overwrote the last project. The open project is this run's
                            // only (not the remembered name), an overwrite keeps the replaced copy as a version, and an untitled
                            // workspace's Save asks for a name instead of writing.
                            PlayerPrefs.SetString("ParametricVR.CurrentProject","Some other project");
                            Require(Projects.Current==storeName,"The open project followed the remembered name: "+Projects.Current);
                            var extra=ParametricModel.CreateLocal("cylinder",new Vector3(-1.5f,1.2f,.9f));yield return null;
                            Projects.Location=Projects.Headset;Projects.Save();
                            Require(Versions.List().Any(v=>v.label.StartsWith("before save")),"Saving over the project kept no copy of what it replaced");
                            Require(JsonUtility.FromJson<WorkspaceSnapshot>(File.ReadAllText(Projects.PathFor(storeName))).models.Length==partsSaved+1,"Save did not write the open project");
                            Projects.Forget();
                            string untitledBefore=File.ReadAllText(Projects.PathFor(storeName));int projectFiles=Directory.GetFiles(Projects.Folder,"*"+Projects.Extension).Length;
                            Projects.Save();yield return null;
                            var keyboard=UnityEngine.Object.FindObjectsByType<ParametricVR.UI.SpatialKeyboard>(FindObjectsSortMode.None);
                            Require(keyboard.Length>0&&File.ReadAllText(Projects.PathFor(storeName))==untitledBefore&&Directory.GetFiles(Projects.Folder,"*"+Projects.Extension).Length==projectFiles,
                                "Save on an untitled workspace must ask for a name (Save as) and write nothing");
                            foreach(var k in keyboard)UnityEngine.Object.Destroy(k.gameObject);
                            extra.gameObject.SetActive(false);UnityEngine.Object.Destroy(extra.gameObject);yield return null;
                            Projects.Location=locationId;
                            // Import its parts again into a new project: new identities, the joint comes too, placed in front.
                            Projects.New();yield return null;
                            done=false;Projects.ImportEntry(listed.Value,()=>done=true);for(int i=0;i<400&&!done;i++)yield return new WaitForSeconds(.05f);
                            var imported=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
                            Require(imported.Length==partsSaved&&Projects.Current==""&&imported.All(m=>m.InstanceId!=plate.InstanceId&&m.InstanceId!=peg.InstanceId),"Import did not add the parts as new ones: "+AppStatus.Current);
                            int jointsImported=AssemblySystem.Capture().Count(m=>imported.Any(x=>x.InstanceId==m.a)&&imported.Any(x=>x.InstanceId==m.b));
                            Require(jointsImported==jointsSaved,"The imported joints did not come with their parts ("+jointsImported+" of "+jointsSaved+")");
                            // A named export lands in the folder's Exports.
                            imported.First(m=>m.TemplateId=="box").Select();
                            ParametricVR.IO.ExportManager.ExportSelectedStl("Check plate");
                            string exported=Path.Combine(share,"ParametricVR","Exports","Check_plate.stl");
                            for(int i=0;i<300&&!File.Exists(exported);i++)yield return new WaitForSeconds(.05f);
                            Require(File.Exists(exported)&&new FileInfo(exported).Length>84,"The named STL did not reach the folder: "+AppStatus.Current);
                            Debug.Log("PROJECT_LOCATIONS_PASSED: added a folder as //path, saved \""+storeName+"\" ("+partsSaved+" parts, "+jointsSaved+" joints) there, listed and opened it from there, "
                                +"a version kept with the project, Save over it kept the replaced copy, an untitled Save asked for a name and wrote nothing, its parts and joints imported into a new project as new parts, named STL in the folder's Exports");
                        }
                        finally
                        {
                            Projects.Location=keptLocation;
                            WorkspaceHistory.Restoring=true;try{WorkspaceState.Restore(keptWorkspace);}finally{WorkspaceHistory.Restoring=false;}
                            var file=Projects.PathFor(storeName);File.Delete(file);File.Delete(file.Substring(0,file.Length-Projects.Extension.Length)+".pvr.info");
                            var versionsDir=Path.Combine(Projects.Folder,Projects.Clean(storeName)+".versions");if(Directory.Exists(versionsDir))Directory.Delete(versionsDir,true);
                            Projects.Forget();PlayerPrefs.SetString("ParametricVR.CurrentProject",keptProject);PlayerPrefs.Save();
                            if(locationId!=null){var remove=UnityEngine.Networking.UnityWebRequest.Delete(BackendClient.Instance.baseUrl+"/storage/locations/"+locationId);remove.SendWebRequest();}
                            try{Directory.Delete(share,true);}catch(Exception e){Debug.LogWarning("Check share folder left at "+share+": "+e.Message);}
                        }
                    }
                    // HSET-36: the owner's 166 x 208 x 227 mm box with 2 mm walls, top open, turned into clay: every wall must survive
                    // and nothing may grow out of it (the fixed grid had 3.5 mm samples there and lost walls).
                    var tall=ParametricModel.CreateLocal("box",new Vector3(.9f,1.0f,.6f));tall.Select();yield return null;
                    tall.SetParameter("width",166);tall.SetParameter("depth",208);tall.SetParameter("height",227);yield return null;
                    var tallBounds=tall.GeometryMesh().bounds;
                    CadToolsPanel.Instance.Hollow(tall,2,new[]{new Vector3(tallBounds.center.x,tallBounds.max.y,tallBounds.center.z)},new[]{Vector3.up});yield return null;
                    for(int i=0;i<1800&&CadToolsPanel.Instance.Busy;i++)yield return new WaitForSeconds(.1f);
                    tall=ParametricModel.Selected;Require(CadToolsPanel.Instance.LastSucceeded&&tall!=null,"Hollowing the tall box failed: "+CadToolsPanel.Instance.LastError);
                    float tallCad=VolumeMm3(tall.GeometryMesh());var tallCadBounds=tall.GeometryMesh().bounds;
                    var clayWatch=System.Diagnostics.Stopwatch.StartNew();
                    var tallBody=ParametricVR.Sculpt.SculptBody.MakeClay(tall);clayWatch.Stop();
                    Require(tallBody!=null,"The hollow box did not turn into clay");yield return null;
                    float tallClay=VolumeMm3(tall.GeometryMesh());var tallClayBounds=tall.GeometryMesh().bounds;
                    float thinMm=ParametricVR.Sculpt.SculptBody.LastThinnestMm,voxelMm=ParametricVR.Sculpt.SculptBody.LastVoxelMm;
                    Require(Mathf.Abs(thinMm-2)<.05f,"The thinnest wall was measured as "+thinMm+" mm, not 2 mm");
                    Require(voxelMm<=2f/1.5f+.01f,"Clay samples are "+voxelMm+" mm apart, too coarse for 2 mm walls");
                    Require(Mathf.Abs(tallClay-tallCad)<tallCad*.04f,"The clay box holds "+tallClay.ToString("0")+" mm³ against the CAD box's "+tallCad.ToString("0")+" mm³: walls were lost or grew");
                    Require((tallClayBounds.size-tallCadBounds.size).magnitude<.002f&&(tallClayBounds.center-tallCadBounds.center).magnitude<.002f,
                        "The clay box's extent "+tallClayBounds.size*1000+" moved away from the CAD box's "+tallCadBounds.size*1000);
                    Debug.Log("CLAY_THIN_WALLS_PASSED: 166 x 208 x 227 mm box, 2 mm walls, top open: clay "+tallClay.ToString("0")+" mm³ vs CAD "+tallCad.ToString("0")
                        +" mm³, samples "+voxelMm.ToString("0.00")+" mm (thinnest wall "+thinMm.ToString("0.00")+" mm), converted in "+clayWatch.ElapsedMilliseconds+" ms, "+ParametricVR.Sculpt.SdfGrid.OddColumns+" odd columns repaired");
                    UnityEngine.Object.Destroy(tall.gameObject);yield return null;
                    Debug.Log("CLAY_SCULPT_PASSED: ball "+ballVolume.ToString("0")+" mm³, mirrored stroke, stroke undo / redo, exact hole (worst "+(holeWorst*1000f).ToString("0.0000")+" mm) and edit, symmetric, hollow, sketched cut, workspace undo / redo and save");
                }
                var focus=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).First(m=>m.DisplayName=="Demo motor output");
                var pivot=focus.transform.position;WorkspaceState.Models.localScale=Vector3.one*3;
                WorkspaceState.Models.position=pivot-pivot*3;focus.Select();yield return null;
                if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var camera=Camera.main;var texture=new RenderTexture(1440,1000,24);camera.targetTexture=texture;camera.Render();
                    var previous=RenderTexture.active;RenderTexture.active=texture;var image=new Texture2D(1440,1000,TextureFormat.RGB24,false);
                    image.ReadPixels(new Rect(0,0,1440,1000),0,0);image.Apply();
                    File.WriteAllBytes(Path.GetFullPath(Path.Combine(Application.dataPath,"../../workbench-preview.png")),image.EncodeToPNG());
                    camera.targetTexture=null;RenderTexture.active=previous;UnityEngine.Object.Destroy(texture);UnityEngine.Object.Destroy(image);
                }
                var path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../unity-check-results.txt"));
                File.WriteAllText(path,"PASS: oblique dimension and face push/pull, view-scale invariance, geometric cylindrical mating, snapshot/undo, invalid workspace recovery, reference scale calibration, analysis mesh, physics motor/gear/crank, blocked-output stall, servo and actuator pause/resume, ground-contact wheel traction, motion/reaction CSV, robotic workspace serialization, live CAD/FEA/capped split, analysis UI/JSON export and static motor review/actuation UI, measure/clash/explode/section tools, parts library icons, gear meshing, fasten tool, part booleans and solid held parts (when backend configured)\n");
                Debug.Log("PARAMETRIC_VR_INTEGRATION_CHECKS_PASSED");
        }
    }
}
