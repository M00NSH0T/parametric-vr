using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Measure tool (common to every CAD tool in the 2026-12-06 survey; persistent rulers as in
    /// Gravity Sketch and ShapesXR). Trigger on a part sets the first point, trigger again sets the
    /// second; points snap to corners within 5 mm and to hole centres. Each ruler stays, follows
    /// the parts it is pinned to and reads in the current display units, with ΔX/ΔY/ΔZ in CAD axes,
    /// the gap between parallel faces and the angle between the two faces.
    /// </summary>
    public static class MeasureTool
    {
        public static bool Picking { get; private set; }
        static ParametricModel _firstModel;static Vector3 _firstLocal,_firstNormalLocal;
        static readonly List<Ruler> Rulers=new List<Ruler>();
        public static int RulerCount{get{Rulers.RemoveAll(r=>r==null);return Rulers.Count;}}
        public static Ruler Last{get{Rulers.RemoveAll(r=>r==null);return Rulers.LastOrDefault();}}

        public static void Begin()
        {
            AssemblySystem.PickingMate=false;FastenTool.Cancel();GearMesh.Cancel();CombineTool.Cancel();
            Picking=true;_firstModel=null;
            AppStatus.Set("Measure: trigger on the first point (snaps to corners and hole centres) · Measure again to clear rulers");
        }
        public static void Cancel(){Picking=false;_firstModel=null;}
        public static void Toggle(){if(Picking&&RulerCount>0){Clear();Cancel();AppStatus.Set("Rulers cleared");}else Begin();}
        public static void Clear(){foreach(var r in Rulers)if(r!=null)Object.Destroy(r.gameObject);Rulers.Clear();}

        /// <summary>Pointer hook: consumes the click while measuring.</summary>
        public static bool TryPick(ParametricModel model,Vector3 point,Vector3 normal)
        {
            if(!Picking||model==null)return false;
            point=Snap(model,point,ref normal,out string snapped);
            if(_firstModel==null)
            {
                _firstModel=model;_firstLocal=model.transform.InverseTransformPoint(point);_firstNormalLocal=model.transform.InverseTransformDirection(normal);
                Haptics.Pulse(.3f,.03f);AppStatus.Set("First point"+snapped+" on "+model.DisplayName+" · trigger on the second point");return true;
            }
            var ruler=new GameObject("Ruler").AddComponent<Ruler>();
            ruler.Init(_firstModel,_firstLocal,_firstNormalLocal,model,model.transform.InverseTransformPoint(point),model.transform.InverseTransformDirection(normal));
            Rulers.Add(ruler);_firstModel=null;Haptics.Pulse(.6f,.05f);
            AppStatus.Set(ruler.Describe()+" · trigger again for another ruler");
            return true;
        }

        /// <summary>Corner (mesh vertex within 5 mm) or hole centre (within the hole radius + 2 mm).</summary>
        public static Vector3 Snap(ParametricModel model,Vector3 point,ref Vector3 normal,out string kind)
        {
            float scale=WorkspaceState.ViewScale;kind="";
            foreach(var hole in FastenTool.Holes(model))
            {
                var onPlane=point-Vector3.Project(point-hole.point,hole.normal);
                if(Vector3.Distance(onPlane,hole.point)<hole.diameter*.5f*.001f*scale+Mathf.Min(.003f,.006f*scale)){kind=" (hole centre)";normal=hole.normal;return hole.point;}
            }
            var mesh=model.GeometryMesh();if(mesh==null)return point;
            var local=model.transform.InverseTransformPoint(point);float best=float.MaxValue;Vector3 bestVertex=local;
            foreach(var v in mesh.vertices){float d=(v-local).sqrMagnitude;if(d<best){best=d;bestVertex=v;}}
            var world=model.transform.TransformPoint(bestVertex);
            if(Vector3.Distance(world,point)<Mathf.Min(.006f,.012f*scale)){kind=" (corner)";return world;}
            return point;
        }
    }

    /// <summary>One persistent measurement between two pinned points.</summary>
    public class Ruler : MonoBehaviour
    {
        ParametricModel _a,_b;Vector3 _pa,_pb,_na,_nb;LineRenderer _line;TextMesh _label;Transform _endA,_endB,_chip;
        public float DistanceMm=>Vector3.Distance(A,B)/WorkspaceState.ViewScale*1000;
        Vector3 A=>_a.transform.TransformPoint(_pa);Vector3 B=>_b.transform.TransformPoint(_pb);
        public void Init(ParametricModel a,Vector3 pa,Vector3 na,ParametricModel b,Vector3 pb,Vector3 nb)
        {
            _a=a;_b=b;_pa=pa;_pb=pb;_na=na;_nb=nb;
            _line=gameObject.AddComponent<LineRenderer>();_line.material=UI3D.ColorMaterial(UI3D.Accent);_line.positionCount=2;_line.useWorldSpace=true;
            _line.startWidth=_line.endWidth=.0015f;_line.numCapVertices=2;
            _endA=End();_endB=End();
            _label=UI3D.Label(transform,Vector3.zero,"",8,TextAnchor.LowerCenter,UI3D.Accent);_label.gameObject.name="Ruler label";
            // Tape measure that drives geometry (Tinkercad ruler): Set types a distance and moves the second part to it.
            _chip=new GameObject("Ruler set").transform;_chip.SetParent(transform,false);
            UI3D.Button(_chip,Vector3.zero,new Vector2(.04f,.018f),"Set",PromptDistance);
            LateUpdate();
        }
        Transform End()
        {
            var dot=GameObject.CreatePrimitive(PrimitiveType.Sphere);Destroy(dot.GetComponent<Collider>());dot.name="Ruler end";
            dot.transform.SetParent(transform,false);dot.transform.localScale=Vector3.one*.004f;dot.GetComponent<Renderer>().sharedMaterial=UI3D.ColorMaterial(UI3D.Accent);return dot.transform;
        }
        static string Length(float mm)
        {
            string unit=DisplayUnits.LengthUnit;double v=DisplayUnits.Convert(mm,"mm",unit);
            return unit=="in"?v.ToString("0.000")+" in":unit=="mm"?v.ToString("0.0")+" mm":v.ToString("0.###")+" "+unit;
        }
        /// <summary>Distance, CAD-axis deltas, face gap when the faces are parallel, and the angle between the faces.</summary>
        public string Describe()
        {
            if(_a==null||_b==null)return "";
            var model=_a.transform;var d=model.InverseTransformVector(B-A)/WorkspaceState.ViewScale*1000;var cad=new Vector3(-d.x,-d.z,d.y);
            string text=Length(DistanceMm)+"  ΔX "+Length(Mathf.Abs(cad.x))+"  ΔY "+Length(Mathf.Abs(cad.y))+"  ΔZ "+Length(Mathf.Abs(cad.z));
            var na=_a.transform.TransformDirection(_na).normalized;var nb=_b.transform.TransformDirection(_nb).normalized;
            float angle=Vector3.Angle(na,-nb);
            if(angle<.5f||angle>179.5f)text+="  · faces "+Length(Mathf.Abs(Vector3.Dot(B-A,na))/WorkspaceState.ViewScale*1000)+" apart";
            else text+="  · faces at "+(180-Vector3.Angle(na,nb)).ToString("0.#")+"°";
            return text;
        }
        void LateUpdate()
        {
            if(_a==null||_b==null){Destroy(gameObject);return;}
            Vector3 a=A,b=B;_line.SetPosition(0,a);_line.SetPosition(1,b);_endA.position=a;_endB.position=b;
            _label.transform.position=(a+b)*.5f+Vector3.up*.012f;
            if(RigRefs.Head!=null)_label.transform.rotation=Quaternion.LookRotation(_label.transform.position-RigRefs.Head.position,Vector3.up);
            _label.text=Length(DistanceMm);
            _chip.position=_label.transform.position+Vector3.up*.018f;_chip.rotation=_label.transform.rotation;
        }
        void PromptDistance()
        {
            string unit=DisplayUnits.LengthUnit;
            DimensionNumpad.Prompt("Distance between the ruler ends",(float)DisplayUnits.Convert(DistanceMm,"mm",unit),unit,v=>SetDistance((float)DisplayUnits.Convert(v,unit,"mm")));
        }
        /// <summary>Moves the second part (or the first, if the second is anchored) along the ruler so its ends are <paramref name="mm"/> apart.</summary>
        public bool SetDistance(float mm)
        {
            if(_a==null||_b==null)return false;
            var mover=!_b.IsLocked&&_b!=_a?_b:!_a.IsLocked&&_a!=_b?_a:null;
            if(mover==null||AssemblySystem.IsSimulating){AppStatus.Set("Measure between two free parts to set the distance (pause physics)");return false;}
            var along=(B-A);if(along.sqrMagnitude<1e-12f){AppStatus.Set("The ruler has no direction");return false;}
            float delta=(mm-DistanceMm)*.001f*WorkspaceState.ViewScale;var move=along.normalized*delta*(mover==_b?1:-1);
            WorkspaceHistory.Record();foreach(var m in SpatialSelection.Members(mover))m.transform.position+=move;Physics.SyncTransforms();
            AppStatus.Set(mover.DisplayName+" moved · "+Length(mm)+" apart");return true;
        }
    }

    /// <summary>
    /// Exploded view: every part slides out from its assembly's centre (fastened groups spread
    /// along their stack, screws back out along their axis) and slides home again. Parts moved
    /// while exploded keep that move when collapsed. Running physics collapses it first.
    /// </summary>
    public static class ExplodeView
    {
        public static bool Exploded { get; private set; }
        static readonly Dictionary<ParametricModel,Vector3> Offsets=new Dictionary<ParametricModel,Vector3>();
        static Coroutine _motion;

        public static void Toggle(){if(Exploded)Collapse();else Explode();}
        public static void Explode(float factor=1)
        {
            if(Exploded||!Prepare(factor))return;
            Exploded=true;Animate(1);AppStatus.Set("Exploded view · "+Offsets.Count+" parts moved apart · Explode again to put them back");
        }
        /// <summary>Two-hand explode (survey V14): the parts take their exploded offsets without moving; <see cref="SetAmount"/>
        /// then follows the hands (0 = assembled, 1 = the Explode button's spread, at most 2). Already exploded: continues from there.</summary>
        public static bool BeginGesture()
        {
            if(_motion!=null&&BackendClient.Instance!=null){BackendClient.Instance.StopCoroutine(_motion);_motion=null;if(!Exploded){Apply(0);Offsets.Clear();}}
            if(Exploded)return true;
            if(!Prepare(1))return false;
            Exploded=true;return true;
        }
        /// <summary>How far apart the parts are now (0 assembled, 1 the Explode button's spread).</summary>
        public static float Amount=>_applied;
        public static void SetAmount(float amount){if(Exploded)Apply(Mathf.Clamp(amount,0,2));}
        /// <summary>End the gesture: nearly closed snaps shut, otherwise the parts stay as far apart as they were let go.</summary>
        public static void EndGesture()
        {
            if(!Exploded)return;
            if(_applied<.12f){Apply(0);Offsets.Clear();Exploded=false;AppStatus.Set("Parts back in place");}
            else AppStatus.Set("Exploded view · "+Offsets.Count+" parts apart · both hands again, or Explode, to put them back");
        }
        /// <summary>Exploded offsets for every free part (groups spread along their stack, screws back out).</summary>
        static bool Prepare(float factor)
        {
            if(AssemblySystem.IsSimulating)AssemblySystem.StopSimulation();
            var parts=Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Where(p=>!p.IsLocked).ToArray();
            if(parts.Length<2){AppStatus.Set("Explode needs two or more free parts");return false;}
            if(_motion!=null&&BackendClient.Instance!=null){BackendClient.Instance.StopCoroutine(_motion);_motion=null;Apply(0);}
            float scale=WorkspaceState.ViewScale;
            var centres=parts.ToDictionary(p=>p,p=>p.GetWorldBounds().center);
            var overall=centres.Values.Aggregate(Vector3.zero,(s,c)=>s+c)/parts.Length;
            var groups=parts.GroupBy(p=>string.IsNullOrEmpty(p.GroupId)?p.InstanceId:p.GroupId).ToArray();
            Offsets.Clear();
            foreach(var group in groups)
            {
                var members=group.ToArray();var centre=members.Aggregate(Vector3.zero,(s,p)=>s+centres[p])/members.Length;
                var groupOffset=(centre-overall)*.6f*factor;
                float span=members.Length>1?members.Max(p=>p.GetWorldBounds().size.magnitude):0;
                foreach(var p in members)
                {
                    var offset=groupOffset;
                    if(members.Length>1)
                    {
                        if(FastenTool.IsScrew(p))offset+=p.transform.up*((float)p.Params.Get("height").value*.001f*scale+.02f*scale)*factor;
                        else{var away=centres[p]-centre;offset+=(away.sqrMagnitude<1e-8f?Vector3.up*span*.3f:away*1.2f)*factor;}
                    }
                    if(offset.sqrMagnitude>1e-10f)Offsets[p]=offset;
                }
            }
            return true;
        }
        public static void Collapse(bool instantly=false)
        {
            if(!Exploded)return;Exploded=false;
            if(instantly){if(_motion!=null&&BackendClient.Instance!=null)BackendClient.Instance.StopCoroutine(_motion);foreach(var o in Offsets)if(o.Key!=null)o.Key.transform.position-=o.Value*_applied;_applied=0;Offsets.Clear();Physics.SyncTransforms();return;}
            Animate(0);AppStatus.Set("Parts back in place");
        }
        static float _applied;
        static void Animate(float target)
        {
            var runner=BackendClient.Instance;
            if(runner==null){Apply(target);if(target==0)Offsets.Clear();return;}
            if(_motion!=null)runner.StopCoroutine(_motion);
            _motion=runner.StartCoroutine(Move(target));
        }
        static IEnumerator Move(float target)
        {
            float start=_applied;
            for(float t=0;t<1;t+=Time.unscaledDeltaTime/.45f){Apply(Mathf.Lerp(start,target,Mathf.SmoothStep(0,1,t)));yield return null;}
            Apply(target);if(target==0)Offsets.Clear();_motion=null;
        }
        static void Apply(float amount)
        {
            float delta=amount-_applied;_applied=amount;
            foreach(var o in Offsets)if(o.Key!=null)o.Key.transform.position+=o.Value*delta;
            Physics.SyncTransforms();
        }
    }

    /// <summary>
    /// Interference report between placed parts (the clash check every desktop CAD tool has).
    /// Samples each part's corners and face centres and tests them against the other part's exact
    /// collision mesh by ray parity, so concave parts and holes are handled. Contact (flush faces)
    /// is not a clash. A fastened screw inside its tapped hole is reported as expected thread
    /// engagement, not as an error. Clashes are marked with red dots.
    /// </summary>
    public static class ClashCheck
    {
        public struct Clash{public ParametricModel a,b;public int points;public float depthMm;public bool expected;public Vector3 at;}
        public static bool Running { get; private set; }
        public static List<Clash> Last=new List<Clash>();
        static GameObject _markers;
        static readonly Vector3[] Directions={new Vector3(.267f,.534f,.802f).normalized,new Vector3(-.801f,.267f,.535f).normalized,new Vector3(.535f,-.802f,.267f).normalized};

        public static void Run(){if(!Running&&BackendClient.Instance!=null)BackendClient.Instance.StartCoroutine(Check());}
        public static IEnumerator Check(ParametricModel[] only=null)
        {
            Running=true;
            try
            {
                if(_markers!=null)Object.Destroy(_markers);
                Last=new List<Clash>();Physics.SyncTransforms();
                var parts=(only??Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None)).Where(p=>p!=null&&Colliders(p).Length>0).ToArray();
                float scale=WorkspaceState.ViewScale,tolerance=.25f*.001f*scale;
                int pairs=0;
                for(int i=0;i<parts.Length;i++)for(int j=i+1;j<parts.Length;j++)
                {
                    var a=parts[i];var b=parts[j];if(a==null||b==null)continue;
                    var ba=a.GetWorldBounds();var bb=b.GetWorldBounds();ba.Expand(-2*tolerance);bb.Expand(-2*tolerance);
                    if(!ba.Intersects(bb))continue;pairs++;
                    var (countA,depthA,atA)=Inside(a,b,tolerance);var (countB,depthB,atB)=Inside(b,a,tolerance);
                    if(countA+countB==0){if(pairs%4==0)yield return null;continue;}
                    bool expected=(FastenTool.IsScrew(a)||FastenTool.IsScrew(b))&&AssemblySystem.Links.Any(m=>m.kind=="fixed"&&((m.a==a.InstanceId&&m.b==b.InstanceId)||(m.a==b.InstanceId&&m.b==a.InstanceId)));
                    Last.Add(new Clash{a=a,b=b,points=countA+countB,depthMm=Mathf.Max(depthA,depthB)/scale*1000,expected=expected,at=depthA>=depthB?atA:atB});
                    yield return null;
                }
                var real=Last.Where(c=>!c.expected).ToList();
                _markers=new GameObject("Clash markers");
                foreach(var c in real)
                {
                    var dot=GameObject.CreatePrimitive(PrimitiveType.Sphere);Object.Destroy(dot.GetComponent<Collider>());dot.name="Clash";
                    dot.transform.SetParent(_markers.transform,true);dot.transform.position=c.at;dot.transform.localScale=Vector3.one*.008f;
                    dot.GetComponent<Renderer>().sharedMaterial=UI3D.ColorMaterial(UI3D.DangerTint);
                }
                if(_markers!=null&&BackendClient.Instance!=null)BackendClient.Instance.StartCoroutine(ClearLater(_markers,30));
                int threads=Last.Count-real.Count;
                if(real.Count==0)AppStatus.Set("No interference between "+parts.Length+" parts"+(threads>0?" · "+threads+" screw thread engagement"+(threads==1?"":"s")+" (expected)":""));
                else{Haptics.Pulse(.8f,.1f);AppStatus.Set(real.Count+" clash"+(real.Count==1?"":"es")+": "+string.Join(" · ",real.Take(4).Select(c=>c.a.DisplayName+" × "+c.b.DisplayName+" "+c.depthMm.ToString("0.#")+" mm"))+(real.Count>4?" …":"")+" (red dots)");}
            }
            finally{Running=false;}
        }
        static IEnumerator ClearLater(GameObject markers,float seconds){yield return new WaitForSeconds(seconds);if(markers!=null)Object.Destroy(markers);}
        static Collider[] Colliders(ParametricModel m)=>m.GetComponentsInChildren<Collider>().Where(c=>c.enabled&&!c.isTrigger&&c.gameObject.layer!=2).ToArray();

        /// <summary>Points of <paramref name="a"/> inside <paramref name="b"/> by more than the tolerance: count, deepest, where.</summary>
        static (int count,float depth,Vector3 at) Inside(ParametricModel a,ParametricModel b,float tolerance)
        {
            var mesh=a.GeometryMesh();var colliders=Colliders(b);if(mesh==null||colliders.Length==0)return (0,0,Vector3.zero);
            var vertices=mesh.vertices;var triangles=mesh.triangles;var bounds=b.GetWorldBounds();bounds.Expand(tolerance*2);
            var samples=new List<Vector3>(vertices.Length+triangles.Length/3);
            foreach(var v in vertices)samples.Add(v);
            for(int t=0;t+2<triangles.Length;t+=3)samples.Add((vertices[triangles[t]]+vertices[triangles[t+1]]+vertices[triangles[t+2]])/3);
            int stride=Mathf.Max(1,samples.Count/2400);int count=0;float deepest=0;Vector3 at=Vector3.zero;
            float reach=bounds.size.magnitude+.01f;
            for(int s=0;s<samples.Count;s+=stride)
            {
                var p=a.transform.TransformPoint(samples[s]);if(!bounds.Contains(p))continue;
                int votes=0;float depth=float.MaxValue;
                foreach(var d in Directions)
                {
                    var start=p+d*reach;
                    int entries=Crossings(colliders,start,-d,reach,out float lastEntry);
                    int exits=Crossings(colliders,p,d,reach,out _);
                    if(entries-exits==1){votes++;depth=Mathf.Min(depth,reach-lastEntry);}
                }
                if(votes>=2&&depth>tolerance){count++;if(depth>deepest){deepest=depth;at=p;}}
            }
            return (count,deepest,at);
        }
        /// <summary>Front faces of the colliders crossed along a ray; also the distance of the last one.</summary>
        static int Crossings(Collider[] colliders,Vector3 origin,Vector3 direction,float length,out float last)
        {
            int count=0;last=0;
            foreach(var c in colliders)
            {
                var o=origin;float travelled=0;
                for(int k=0;k<64&&travelled<length;k++)
                {
                    if(!c.Raycast(new Ray(o,direction),out var hit,length-travelled))break;
                    count++;travelled+=hit.distance;last=Mathf.Max(last,travelled);
                    travelled+=1e-5f;o=origin+direction*travelled;
                }
            }
            return count;
        }
    }
}
