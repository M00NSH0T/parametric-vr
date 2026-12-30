using System.Collections.Generic;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Exact-shape contact between two parts without convex hulls (owner, 2026-12-20: "make it so
    /// I can't move a part through another, unless there's a hole or other geometry large enough
    /// for that to happen"). Each closed part carries a point shell: its vertices, points along
    /// its edges and points spread over its faces, each with the outward normal there. A point of
    /// one part that lies inside the other (found by a ray that leaves the other part through the
    /// back of one of its faces) is an overlap; the part then moves in the one direction that frees
    /// all of them with the least travel (Solve). Holes, bores, slots and gear gaps are real on
    /// both parts, so a held gear slides onto a shaft but stops at its web. Resolution: features
    /// narrower than the point spacing (about 1/90 of the part, at least 0.4 mm) can slip
    /// between points; contacts shallower than 0.02 mm are ignored.
    /// </summary>
    public static class SolidContact
    {
        public class Shell
        {
            public Vector3[] points,normals,vertices;public int[] triangles;public bool closed;public float spacing;
        }
        public struct Contact{public Vector3 direction;public float depth;}
        static readonly Dictionary<Mesh,Shell> Shells=new Dictionary<Mesh,Shell>();
        /// <summary>Most points per part shell.</summary>
        public static int Budget=2000;
        /// <summary>Contacts shallower than this (real metres) are resting, not overlapping.</summary>
        public const float Skin=.00002f;

        public static Shell For(Mesh mesh)
        {
            if(mesh==null)return null;
            if(Shells.TryGetValue(mesh,out var cached))return cached;
            if(Shells.Count>256){var dead=new List<Mesh>();foreach(var key in Shells.Keys)if(key==null)dead.Add(key);foreach(var key in dead)Shells.Remove(key);}
            var shell=Build(mesh);Shells[mesh]=shell;return shell;
        }
        static Shell Build(Mesh mesh)
        {
            var v=mesh.vertices;var t=mesh.triangles;var shell=new Shell{vertices=v,triangles=t};
            if(v.Length<4||t.Length<12){shell.points=new Vector3[0];shell.normals=new Vector3[0];return shell;}
            // Weld split vertices (CAD meshes split them at sharp edges) so edges and closure are by position.
            var weld=new int[v.Length];var index=new Dictionary<Vector3Int,int>();var unique=new List<Vector3>();
            float q=1e6f;
            for(int i=0;i<v.Length;i++)
            {
                var k=new Vector3Int(Mathf.RoundToInt(v[i].x*q),Mathf.RoundToInt(v[i].y*q),Mathf.RoundToInt(v[i].z*q));
                if(!index.TryGetValue(k,out int u)){u=unique.Count;index[k]=u;unique.Add(v[i]);}
                weld[i]=u;
            }
            var normal=new Vector3[unique.Count];var edges=new Dictionary<long,(int count,Vector3 normal)>();
            double volume=0;float area=0;var faceNormals=new Vector3[t.Length/3];var faceAreas=new float[t.Length/3];
            for(int f=0;f<t.Length;f+=3)
            {
                int a=weld[t[f]],b=weld[t[f+1]],c=weld[t[f+2]];if(a==b||b==c||a==c)continue;
                var cross=Vector3.Cross(unique[b]-unique[a],unique[c]-unique[a]);float twice=cross.magnitude;if(twice<1e-14f)continue;
                var n=cross/twice;faceNormals[f/3]=n;faceAreas[f/3]=twice*.5f;area+=twice*.5f;
                volume+=Vector3.Dot(unique[a],Vector3.Cross(unique[b],unique[c]));
                normal[a]+=cross;normal[b]+=cross;normal[c]+=cross;
                foreach(var (x,y) in new[]{(a,b),(b,c),(c,a)})
                {
                    long key=x<y?((long)x<<32)|(uint)y:((long)y<<32)|(uint)x;
                    edges.TryGetValue(key,out var e);edges[key]=(e.count+1,e.normal+n);
                }
            }
            int open=0;foreach(var e in edges.Values)if(e.count!=2)open++;
            shell.closed=volume>0&&open<=Mathf.Max(0,edges.Count/200);
            // Spacing: about 1/90 of the part, coarsened until the shell fits the budget.
            float size=mesh.bounds.size.magnitude;float s=Mathf.Max(size/90f,.0004f);
            float edgeLength=0;foreach(var key in edges.Keys)edgeLength+=(unique[(int)(key>>32)]-unique[(int)(key&0xffffffff)]).magnitude;
            while(unique.Count+edgeLength/s+area/(s*s)>Budget&&s<size)s*=1.25f;
            shell.spacing=s;
            var points=new List<Vector3>(Budget+unique.Count);var normals=new List<Vector3>(Budget+unique.Count);
            for(int i=0;i<unique.Count;i++){if(normal[i].sqrMagnitude<1e-20f)continue;points.Add(unique[i]);normals.Add(normal[i].normalized);}
            foreach(var pair in edges)
            {
                var a=unique[(int)(pair.Key>>32)];var b=unique[(int)(pair.Key&0xffffffff)];int n=Mathf.FloorToInt((b-a).magnitude/s);if(n<1||pair.Value.normal.sqrMagnitude<1e-12f)continue;
                var en=pair.Value.normal.normalized;for(int k=1;k<=n;k++){points.Add(Vector3.Lerp(a,b,k/(n+1f)));normals.Add(en);}
            }
            int sample=0;
            for(int f=0;f<t.Length;f+=3)
            {
                int count=Mathf.FloorToInt(faceAreas[f/3]/(s*s));if(count<1)continue;
                var a=unique[weld[t[f]]];var b=unique[weld[t[f+1]]];var c=unique[weld[t[f+2]]];
                for(int k=0;k<count;k++,sample++)
                {
                    // Halton (2, 3) points mapped uniformly onto the triangle.
                    float r1=Mathf.Sqrt(Halton(sample+1,2)),r2=Halton(sample+1,3);
                    points.Add((1-r1)*a+r1*(1-r2)*b+r1*r2*c);normals.Add(faceNormals[f/3]);
                }
            }
            shell.points=points.ToArray();shell.normals=normals.ToArray();return shell;
        }
        static float Halton(int i,int b){float f=1,r=0;while(i>0){f/=b;r+=f*(i%b);i/=b;}return r;}

        /// <summary>True when both parts have closed shells, so exact contact applies.</summary>
        public static bool Exact(ParametricModel a,ParametricModel b)
        {
            var sa=For(a!=null?a.GeometryMesh():null);var sb=For(b!=null?b.GeometryMesh():null);
            return sa!=null&&sb!=null&&sa.closed&&sb.closed&&sa.points.Length>0&&sb.points.Length>0;
        }
        static int _rayMode=-1; // 1: Collider.Raycast reports back faces; 0: use scene queries
        static readonly RaycastHit[] Hits=new RaycastHit[32];
        /// <summary>A point of one part found inside another. Moving part A along d frees it when a
        /// ray from the point along sign*d leaves the containing part (A's own points move with A;
        /// B's points move the other way relative to A).</summary>
        public struct Probe
        {
            public Vector3 point,suggested;public float depth,sign,reach;public MeshCollider collider;public Shell shell;
        }
        /// <summary>Add the points where parts A and B overlap, each with the way out its own surface suggests.</summary>
        public static void Collect(ParametricModel a,ParametricModel b,List<Probe> probes)
        {
            var ma=a.GeometryMesh();var mb=b.GeometryMesh();var sa=For(ma);var sb=For(mb);
            var ca=a.GetComponent<MeshCollider>();var cb=b.GetComponent<MeshCollider>();
            if(sa==null||sb==null||ca==null||cb==null||!ca.enabled||!cb.enabled)return;
            var ba=a.GetWorldBounds();var bb=b.GetWorldBounds();if(!ba.Intersects(bb))return;
            var region=new Bounds();region.SetMinMax(Vector3.Max(ba.min,bb.min),Vector3.Min(ba.max,bb.max));
            // Real metres to world metres (the design space is scaled while shrunk).
            float scale=Mathf.Max(ParametricVR.Core.WorkspaceState.ViewScale,1e-4f);
            region.Expand(Skin*2*scale);
            bool previous=Physics.queriesHitBackfaces;Physics.queriesHitBackfaces=true;
            try
            {
                if(_rayMode<0)_rayMode=ProbeRayMode();
                Points(sa,a.transform,cb,sb,b.GetWorldBounds(),region,1,Skin*scale,probes);
                Points(sb,b.transform,ca,sa,a.GetWorldBounds(),region,-1,Skin*scale,probes);
            }
            finally{Physics.queriesHitBackfaces=previous;}
        }
        static void Points(Shell shell,Transform own,MeshCollider otherCollider,Shell otherShell,Bounds otherBounds,Bounds region,float sign,float skin,List<Probe> probes)
        {
            float reach=otherBounds.size.magnitude+skin;
            for(int i=0;i<shell.points.Length;i++)
            {
                var p=own.TransformPoint(shell.points[i]);if(!region.Contains(p))continue;
                var n=own.TransformDirection(shell.normals[i]);
                // Inside the other part when a ray into this part's material leaves the other part through the back of a face.
                if(!Exit(otherCollider,otherShell,p,-n,reach,out float depth)||depth<=skin)continue;
                // Confirm with a second ray across the first: a point truly inside leaves through a back face every way.
                if(!Exit(otherCollider,otherShell,p,Vector3.Cross(n,Mathf.Abs(n.y)<.9f?Vector3.up:Vector3.right).normalized,reach,out _))continue;
                // A's point leaves along -n when A moves along -n; B's point leaves along -n when A moves along +n.
                probes.Add(new Probe{point=p,suggested=-n*sign,depth=depth,sign=sign,reach=reach,collider=otherCollider,shell=otherShell});
            }
        }
        /// <summary>How far part A must move along d to take this point out (infinite when no exit is found).</summary>
        static float Needed(Probe probe,Vector3 d,float cap)
        {
            return Exit(probe.collider,probe.shell,probe.point,d*probe.sign,Mathf.Min(cap,probe.reach),out float t)?t:float.PositiveInfinity;
        }
        static readonly Vector3 Skew=new Vector3(.00173f,.00291f,.00137f);
        static bool Exit(MeshCollider collider,Shell shell,Vector3 p,Vector3 direction,float reach,out float distance)
        {
            distance=0;RaycastHit hit;
            // Tilt the ray a hair so it never runs along a face (a point lying in the plane of a part's
            // end face would graze its triangles edge-on and hit an arbitrary one).
            direction=(direction+Skew).normalized;
            if(_rayMode==1){if(!collider.Raycast(new Ray(p,direction),out hit,reach))return false;}
            else
            {
                int count=Physics.RaycastNonAlloc(p,direction,Hits,reach,1<<collider.gameObject.layer,QueryTriggerInteraction.Ignore);
                int found=-1;for(int i=0;i<count;i++)if(Hits[i].collider==collider&&(found<0||Hits[i].distance<Hits[found].distance))found=i;
                if(found<0)return false;hit=Hits[found];
            }
            // The face's own winding decides front or back (hit normals may be flipped toward the ray).
            int tri=hit.triangleIndex;var t=shell.triangles;var v=shell.vertices;
            if(tri<0||tri*3+2>=t.Length)return false;
            var tr=collider.transform;
            var faceNormal=Vector3.Cross(tr.TransformPoint(v[t[tri*3+1]])-tr.TransformPoint(v[t[tri*3]]),tr.TransformPoint(v[t[tri*3+2]])-tr.TransformPoint(v[t[tri*3]]));
            if(Vector3.Dot(faceNormal,direction)<=0)return false;
            distance=hit.distance;return true;
        }
        /// <summary>Does Collider.Raycast honour queriesHitBackfaces? Tested once on a cube from inside.</summary>
        static int ProbeRayMode()
        {
            var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);cube.name="Contact ray probe";
            int mode=0;
            try
            {
                Object.DestroyImmediate(cube.GetComponent<BoxCollider>());var collider=cube.AddComponent<MeshCollider>();
                collider.sharedMesh=cube.GetComponent<MeshFilter>().sharedMesh;cube.transform.position=new Vector3(0,-500,0);Physics.SyncTransforms();
                mode=collider.Raycast(new Ray(cube.transform.position,Vector3.right),out _,2)?1:0;
            }
            finally{Object.DestroyImmediate(cube);}
            Debug.Log("[ParametricVR] Exact contact rays: "+(mode==1?"collider queries":"scene queries"));
            return mode;
        }
        static readonly List<Vector3> Candidates=new List<Vector3>();
        /// <summary>The single move of part A that frees every overlapping point with the least travel:
        /// candidate directions are the ways out the surfaces suggest (deepest first) plus the extra
        /// directions given (both parts' axes); each is scored by the farthest any point must travel
        /// along it, using up to 48 sampled points, and the best is measured over all points.
        /// Points each taking their own shortest exit would pull in opposite directions (a wall
        /// pressed into a shaft leaves sideways from the crescent's two tips).</summary>
        public static Vector3 Solve(List<Probe> probes,IEnumerable<Vector3> extra,out float deepest)
        {
            deepest=0;if(probes.Count==0)return Vector3.zero;
            bool previous=Physics.queriesHitBackfaces;Physics.queriesHitBackfaces=true;
            try
            {
                foreach(var p in probes)deepest=Mathf.Max(deepest,p.depth);
                Candidates.Clear();
                var order=new List<int>(probes.Count);for(int i=0;i<probes.Count;i++)order.Add(i);
                order.Sort((x,y)=>probes[y].depth.CompareTo(probes[x].depth));
                foreach(int i in order){var d=probes[i].suggested.normalized;if(AddCandidate(d)&&Candidates.Count>=10)break;}
                if(extra!=null)foreach(var d in extra)AddCandidate(d.normalized);
                // Score each direction on a sample (the 16 deepest points and up to 32 spread over the rest),
                // then measure the three best over every point and keep the shortest.
                int stride=Mathf.Max(1,probes.Count/32);var sample=new List<int>();
                for(int i=0;i<Mathf.Min(16,order.Count);i++)sample.Add(order[i]);
                for(int i=0;i<probes.Count;i+=stride)sample.Add(i);
                var scored=new List<(float score,Vector3 d)>();float cut=deepest*6+Skin;
                foreach(var d in Candidates)
                {
                    // Directions needing more than twice the best so far are dropped early.
                    float worst=0;foreach(int i in sample){worst=Mathf.Max(worst,Needed(probes[i],d,cut));if(worst>=cut)break;}
                    if(worst<cut){scored.Add((worst,d));cut=Mathf.Min(cut,worst*2+Skin);}
                }
                if(scored.Count==0)return Vector3.zero;
                scored.Sort((x,y)=>x.score.CompareTo(y.score));
                // The full measure uses the 64 deepest points and up to 192 spread over the rest.
                var check=new List<int>();for(int i=0;i<Mathf.Min(64,order.Count);i++)check.Add(order[i]);
                int spread=Mathf.Max(1,probes.Count/192);for(int i=0;i<probes.Count;i+=spread)check.Add(i);
                float best=float.PositiveInfinity;Vector3 bestDirection=Vector3.zero;
                for(int c=0;c<Mathf.Min(3,scored.Count);c++)
                {
                    var d=scored[c].d;float worst=0;
                    foreach(int i in check){worst=Mathf.Max(worst,Needed(probes[i],d,best));if(worst>=best)break;}
                    if(worst<best){best=worst;bestDirection=d;}
                }
                if(float.IsPositiveInfinity(best))return scored[0].d*scored[0].score;
                return bestDirection*best;
            }
            finally{Physics.queriesHitBackfaces=previous;}
        }
        static bool AddCandidate(Vector3 d)
        {
            if(d.sqrMagnitude<.5f)return false;
            foreach(var c in Candidates)if(Vector3.Dot(c,d)>.985f)return false;
            Candidates.Add(d);return true;
        }
        /// <summary>Axes of a part, both ways (candidate escape directions).</summary>
        public static IEnumerable<Vector3> Axes(Transform t){yield return t.right;yield return -t.right;yield return t.up;yield return -t.up;yield return t.forward;yield return -t.forward;}
        /// <summary>World move that takes part A out of part B (zero when apart).</summary>
        public static Vector3 Separation(ParametricModel a,ParametricModel b,out float deepest)
        {
            var list=new List<Probe>();Collect(a,b,list);
            return Solve(list,System.Linq.Enumerable.Concat(Axes(a.transform),Axes(b.transform)),out deepest);
        }
        /// <summary>Hull-probe fallback for open meshes: the move satisfying every contact.</summary>
        public static Vector3 SolveContacts(List<Contact> contacts)
        {
            var x=Vector3.zero;
            for(int pass=0;pass<12;pass++)
            {
                bool changed=false;
                foreach(var c in contacts){float gap=c.depth-Vector3.Dot(x,c.direction);if(gap>1e-7f){x+=c.direction*gap;changed=true;}}
                if(!changed)break;
            }
            return x;
        }
    }
}
