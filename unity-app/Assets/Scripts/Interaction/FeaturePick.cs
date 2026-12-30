using System.Collections.Generic;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Edges and faces of the selected part (owner, Quest test 2026-12-06: "I should be able to select edges and have the
    /// rounding and beveling tools show up in a context menu. Or select a [plane] and be able to either extrude or cut from
    /// that place"; "I want to be able to round any edges i want easily"). With a part selected, the ray lights the edge under
    /// it (within about a centimetre as seen) or else the face under it, and the trigger picks it. Edges add up (clicking a
    /// picked edge again drops it); a face replaces them. The selection bar then offers Round and Bevel for edges and
    /// Extrude, Cut and Hole for a face.
    /// <para>Edges come from the part's own mesh: triangle edges where the surface turns by more than 30°, so the facets of a
    /// tessellated cylinder do not count but its rim does. Vertices are welded by position first, because glTF splits them at
    /// hard edges. A picked edge is the chain of such segments that carry on smoothly: a whole straight edge, or a whole
    /// circle. The backend rounds the exact B-rep edge nearest each picked point (operations with edges "picked").</para>
    /// </summary>
    public class FeaturePick : MonoBehaviour
    {
        public static FeaturePick Instance{get;private set;}
        /// <summary>The part the picks belong to; null when nothing is picked.</summary>
        public static ParametricModel Model{get;private set;}
        /// <summary>One point on each picked edge, exactly on the edge, in part-local metres.</summary>
        public static readonly List<Vector3> EdgePoints=new List<Vector3>();
        public static bool HasFace{get;private set;}
        /// <summary>The picked face is curved (the side of a cylinder or a bore), so a ring groove can go round it.</summary>
        public static bool FaceRound{get;private set;}
        /// <summary>The newest picked face's point and outward normal, part-local (Extrude, Cut, Hole and Groove use it).</summary>
        public static Vector3 FacePoint,FaceNormal;
        /// <summary>Every picked face, oldest first (part-local point and outward normal): Round, Bevel, Pull and Hollow use them all.</summary>
        public static readonly List<Vector3> FacePoints=new List<Vector3>(),FaceNormals=new List<Vector3>();
        public static int FaceCount=>FacePoints.Count;
        readonly List<HashSet<int>> _faceRegions=new List<HashSet<int>>();
        /// <summary>Changes with every pick, so the selection bar knows to rebuild.</summary>
        public static int Version{get;private set;}
        public static bool HasEdges=>EdgePoints.Count>0;
        /// <summary>The edge or face under the ray right now (for tests and hints): "edge", "face" or "".</summary>
        public static string Hovering{get;private set;}="";
        /// <summary>Only faces can be picked (the Hollow step: edges near the ray are ignored so any face can be tapped).</summary>
        public static bool FacesOnly;
        const float SharpDegrees=30f,ChainDegrees=35f;const int MaxTriangles=150000;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create(){var go=new GameObject("Feature pick");DontDestroyOnLoad(go);go.AddComponent<FeaturePick>();}

        // ---- mesh analysis, cached per mesh ----
        sealed class Graph
        {
            public Mesh Source;public Vector3[] P;public int[] Tri;public Vector3[] Normal;
            public int[] SourceTri;public Vector3[] SourceNormal; // unwelded, for the smooth normal under the ray
            public readonly List<Vector2Int> Sharp=new List<Vector2Int>();          // feature segments (welded vertex pairs)
            public readonly Dictionary<long,Vector2Int> EdgeTris=new Dictionary<long,Vector2Int>(); // triangles on each welded edge (-1 = none)
            public readonly HashSet<long> SharpKeys=new HashSet<long>();
            public List<int>[] AtVertex;                                             // feature segments meeting at each vertex
            public int Duplicates,Open;                                              // repeated triangles skipped; edges with one triangle
            public readonly Dictionary<int,float> Width=new Dictionary<int,float>();  // narrower extent of each triangle's face (cached)
        }
        /// <summary>Unit vector for any length above 1e-12 (Unity's normalized gives zero below 1e-5: a 3 x 3 mm triangle in metres).</summary>
        static Vector3 Unit(Vector3 v){float m=v.magnitude;return m>1e-12f?v/m:Vector3.zero;}
        static long Key(int a,int b)=>a<b?((long)a<<32)|(uint)b:((long)b<<32)|(uint)a;
        Graph _graph;

        Graph For(ParametricModel model)
        {
            var mesh=model!=null?model.GeometryMesh():null;if(mesh==null)return null;
            if(_graph!=null&&_graph.Source==mesh)return _graph;
            _graph=Analyse(mesh);return _graph;
        }
        static Graph Analyse(Mesh mesh)
        {
            if(!mesh.isReadable)return null;
            var verts=mesh.vertices;var tris=mesh.triangles;if(tris.Length/3>MaxTriangles||tris.Length<3)return null;
            var g=new Graph{Source=mesh};var weld=new Dictionary<Vector3Int,int>();var map=new int[verts.Length];var pos=new List<Vector3>();
            for(int i=0;i<verts.Length;i++)
            {
                // Weld corners closer than 0.01 mm. Neighbouring cells are searched too: rounding alone split corners that
                // straddle a cell boundary, which left open edges that then read as sharp.
                var v=verts[i];var k=new Vector3Int(Mathf.FloorToInt(v.x*1e5f),Mathf.FloorToInt(v.y*1e5f),Mathf.FloorToInt(v.z*1e5f));
                int id=-1;
                if(!weld.TryGetValue(k,out id))
                {
                    id=-1;
                    for(int dx=-1;dx<=1&&id<0;dx++)for(int dy=-1;dy<=1&&id<0;dy++)for(int dz=-1;dz<=1&&id<0;dz++)
                        if(weld.TryGetValue(new Vector3Int(k.x+dx,k.y+dy,k.z+dz),out int near)&&(pos[near]-v).sqrMagnitude<1e-10f)id=near;
                    if(id<0){id=pos.Count;pos.Add(v);}
                    weld[k]=id;
                }
                map[i]=id;
            }
            g.P=pos.ToArray();int n=tris.Length/3;g.Tri=new int[tris.Length];g.Normal=new Vector3[n];
            g.SourceTri=tris;var normals=mesh.normals;g.SourceNormal=normals.Length==verts.Length?normals:null;
            var extra=new HashSet<long>();var seen=new HashSet<(int,int,int)>();
            for(int t=0;t<n;t++)
            {
                int a=map[tris[3*t]],b=map[tris[3*t+1]],c=map[tris[3*t+2]];g.Tri[3*t]=a;g.Tri[3*t+1]=b;g.Tri[3*t+2]=c;
                var cross=Vector3.Cross(g.P[b]-g.P[a],g.P[c]-g.P[a]);if(a==b||b==c||a==c||cross.sqrMagnitude<1e-20f)continue; // degenerate: ignored
                g.Normal[t]=Unit(cross); // not .normalized: it returns zero below 1e-5, i.e. for most CAD triangles in metres
                // A triangle repeated (either winding, e.g. a double-sided copy or a submesh combined twice) is still clickable
                // but adds no edges: counted twice it made every edge look like three faces met there.
                int lo=Mathf.Min(a,Mathf.Min(b,c)),hi=Mathf.Max(a,Mathf.Max(b,c)),mid=a+b+c-lo-hi;
                if(!seen.Add((lo,mid,hi))){g.Duplicates++;continue;}
                foreach(var key in new[]{Key(a,b),Key(b,c),Key(c,a)})
                {
                    if(!g.EdgeTris.TryGetValue(key,out var pair))g.EdgeTris[key]=new Vector2Int(t,-1);
                    else if(pair.y<0)g.EdgeTris[key]=new Vector2Int(pair.x,t);
                    else extra.Add(key); // three or more faces on one edge: always an edge
                }
            }
            float cos=Mathf.Cos(SharpDegrees*Mathf.Deg2Rad);
            g.AtVertex=new List<int>[g.P.Length];
            foreach(var e in g.EdgeTris)
            {
                if(e.Value.y<0)g.Open++;
                bool sharp=extra.Contains(e.Key)||e.Value.y<0||Vector3.Dot(g.Normal[e.Value.x],g.Normal[e.Value.y])<cos;
                if(!sharp)continue;
                int a=(int)(e.Key>>32),b=(int)(e.Key&0xffffffff);int s=g.Sharp.Count;g.Sharp.Add(new Vector2Int(a,b));g.SharpKeys.Add(e.Key);
                (g.AtVertex[a]??=new List<int>()).Add(s);(g.AtVertex[b]??=new List<int>()).Add(s);
            }
            return g;
        }
        /// <summary>The ordered vertices of the smooth chain through feature segment <paramref name="start"/>, and whether it closes.</summary>
        static List<int> Chain(Graph g,int start,out bool closed,HashSet<int> segments)
        {
            segments.Clear();segments.Add(start);closed=false;
            var forward=new List<int>{g.Sharp[start].x,g.Sharp[start].y};var backward=new List<int>();
            float cos=Mathf.Cos(ChainDegrees*Mathf.Deg2Rad);
            for(int side=0;side<2&&!closed;side++)
            {
                var list=side==0?forward:backward;int prev=side==0?g.Sharp[start].x:g.Sharp[start].y,at=side==0?g.Sharp[start].y:g.Sharp[start].x;
                for(int guard=0;guard<4096;guard++)
                {
                    var dir=Unit(g.P[at]-g.P[prev]);int best=-1,bestOther=-1;float bestDot=cos;
                    if(g.AtVertex[at]!=null)foreach(int s in g.AtVertex[at])
                    {
                        if(segments.Contains(s))continue;
                        int other=g.Sharp[s].x==at?g.Sharp[s].y:g.Sharp[s].x;float d=Vector3.Dot(dir,Unit(g.P[other]-g.P[at]));
                        if(d>bestDot){bestDot=d;best=s;bestOther=other;}
                    }
                    if(best<0)break;
                    segments.Add(best);
                    if(side==0&&bestOther==g.Sharp[start].x){closed=true;break;} // came round to the start: a loop
                    list.Add(bestOther);prev=at;at=bestOther;
                }
            }
            backward.Reverse();backward.AddRange(forward);return backward;
        }
        static Vector3 Closest(Vector3 a,Vector3 b,Vector3 p)
        {
            var ab=b-a;float t=ab.sqrMagnitude<1e-14f?0:Mathf.Clamp01(Vector3.Dot(p-a,ab)/ab.sqrMagnitude);return a+ab*t;
        }

        // ---- what the ray is on ----
        struct Target{public bool edge;public int segment,triangle;public Vector3 point,normal;}

        bool Resolve(ParametricModel model,RaycastHit hit,out Target target)
        {
            target=default;var g=For(model);if(g==null||hit.collider==null||hit.collider.GetComponentInParent<ParametricModel>()!=model)return false;
            var t=model.transform;var p=t.InverseTransformPoint(hit.point);float scale=Mathf.Max(1e-6f,t.lossyScale.x);
            // Within about 1.2 % of the reach as seen (3 to 12 mm), the nearest edge wins over the face.
            // About 0.7° of ray wobble, at least 1.5 mm (held close) so a face between two near edges can still be picked.
            float tolerance=Mathf.Clamp(hit.distance*.012f,.0015f,.012f)/scale;int nearest=-1;Vector3 on=p;
            int tri=hit.collider is MeshCollider mc&&mc.sharedMesh==g.Source?hit.triangleIndex:-1;
            bool onFace=tri>=0&&tri*3<g.Tri.Length&&g.Normal[tri]!=Vector3.zero;
            // A narrow face (the side of a thin plate or flange) keeps its middle: edges win only within 30 % of its width
            // (owner, Quest 2026-12-14: faces of a new flange could not be picked; gap review cause 1b).
            if(onFace)tolerance=Mathf.Min(tolerance,FaceWidth(g,tri)*.3f);
            float best=tolerance;
            for(int s=0;s<g.Sharp.Count;s++)
            {
                var q=Closest(g.P[g.Sharp[s].x],g.P[g.Sharp[s].y],p);float d=(q-p).magnitude;
                if(d<best){best=d;nearest=s;on=q;}
            }
            if(nearest>=0&&!FacesOnly){target=new Target{edge=true,segment=nearest,point=on,triangle=-1};return true;}
            if(!onFace)return false;
            target=new Target{edge=false,triangle=tri,point=p,normal=SurfaceNormal(g,tri,hit.barycentricCoordinate)};return true;
        }
        /// <summary>The surface normal under the ray: the mesh's smooth normals blended across the triangle, so a hole drilled into
        /// a round side goes in square to the true surface rather than to a facet (several degrees off). Within 2° of a part axis
        /// it snaps to the axis.</summary>
        static Vector3 SurfaceNormal(Graph g,int tri,Vector3 bary)
        {
            var n=g.Normal[tri];
            if(g.SourceNormal!=null)
            {
                var s=bary.x*g.SourceNormal[g.SourceTri[3*tri]]+bary.y*g.SourceNormal[g.SourceTri[3*tri+1]]+bary.z*g.SourceNormal[g.SourceTri[3*tri+2]];
                if(s.sqrMagnitude>1e-8f&&Vector3.Dot(s.normalized,n)>.5f)n=s.normalized;
            }
            for(int a=0;a<3;a++)if(Mathf.Abs(n[a])>.9994f){var axis=Vector3.zero;axis[a]=Mathf.Sign(n[a]);return axis;}
            return n;
        }
        /// <summary>Triangles of the face through <paramref name="start"/>. A flat face is the coplanar triangles around it (within
        /// 1° and 0.1 mm); a curved face is everything reached without crossing a feature edge. The flat answer wins unless it
        /// is a sliver of the smooth one (under 15 % of its area, as one facet strip of a tessellated cylinder is), so the top of a
        /// part with rounded edges stays the top and does not run on over the rounds.</summary>
        /// <summary>True when the face's facets turn through more than 10°: a curved face, not a flat one.</summary>
        static bool IsRound(Graph g,List<int> region)
        {
            if(region.Count<3)return false;var n0=g.Normal[region[0]];
            foreach(var t in region)if(g.Normal[t]!=Vector3.zero&&Vector3.Dot(g.Normal[t],n0)<.985f)return true;
            return false;
        }
        /// <summary>The hole, slot, pin or sketched shape whose surface passes through a picked point (part-local metres), newest
        /// first, as its parameter prefix ("op3_hole_"), or null: desktop CAD's "click the geometry to edit the feature that made it".
        /// Patterned copies (bolt circles, copies round the centre, mirrors) are left to History.</summary>
        public static string FeatureAt(ParametricModel model,Vector3 local)
        {
            if(model==null)return null;var p=new Vector3(-local.x,-local.z,local.y)*1000f; // glTF (-x,z,-y) back to CAD mm
            var features=ParametricVR.UI.PartsLibraryPanel.Features(model);
            for(int i=features.Count-1;i>=0;i--)
            {
                var f=features[i];if(!f.enabled)continue;
                if(f.operation!="hole"&&f.operation!="pocket"&&f.operation!="boss"&&f.operation!="profile")continue;
                float V(string n,float d=0){var q=model.Params.Get(f.prefix+n);return q!=null?(float)q.value:d;}
                if(V("count",1)>1||V("repeat",1)>1||V("mirror")>0)continue;
                var n3=new Vector3(V("nx"),V("ny"),V("nz"));if(n3.sqrMagnitude<1e-6f)continue;n3.Normalize();
                var d=p-new Vector3(V("x"),V("y"),V("z"));float t=Vector3.Dot(d,n3),r=(d-t*n3).magnitude;const float tol=.6f;
                if(f.operation=="hole")
                {
                    float rad=V("diameter")*.5f,depth=V("depth"),head=V("head_diameter")*.5f;
                    if(t>tol||(depth>0&&t<-depth-tol))continue;
                    if(Mathf.Abs(r-rad)<tol||(depth>0&&Mathf.Abs(t+depth)<tol&&r<=rad+tol)||(head>0&&r<=head+tol&&t>=-Mathf.Max(V("head_depth"),head-rad)-tol))return f.prefix;
                }
                else if(f.operation=="pocket")
                {
                    float half=Mathf.Max(V("length"),V("width"))*.5f,depth=V("depth");
                    if(t<=-.2f&&(depth<=0||t>=-depth-tol)&&r<=half+tol)return f.prefix;
                }
                else if(f.operation=="boss")
                {
                    float rad=V("diameter")*.5f,h=V("height");
                    if(t>=.2f&&t<=h+tol&&(Mathf.Abs(r-rad)<tol||(Mathf.Abs(t-h)<tol&&r<=rad+tol)))return f.prefix;
                }
                else
                {
                    float e=V("extrude");if(t<Mathf.Min(0,e)-tol||t>Mathf.Max(0,e)+tol||Mathf.Abs(t)<.2f)continue; // not on the face it was drawn on
                    if(model.Params.Get(f.prefix+"diameter")!=null){if(r<=V("diameter")*.5f+tol)return f.prefix;continue;}
                    if(model.Params.Get(f.prefix+"width")==null)continue;
                    var xd=new Vector3(V("xx",1),V("xy"),V("xz"));xd=(xd-Vector3.Dot(xd,n3)*n3).normalized;var yd=Vector3.Cross(n3,xd);
                    if(Mathf.Abs(Vector3.Dot(d,xd))<=V("width")*.5f+tol&&Mathf.Abs(Vector3.Dot(d,yd))<=V("length")*.5f+tol)return f.prefix;
                }
            }
            return null;
        }
        /// <summary>For diagnosis: the nearest sharp (pickable) edge to a part-local point, its distance (mm) and the angle between
        /// its two facets.</summary>
        public static string NearestEdge(ParametricModel model,Vector3 local)
        {
            var g=model!=null?Instance?.For(model):null;if(g==null)return "no graph";float best=float.MaxValue;int s=-1;
            for(int i=0;i<g.Sharp.Count;i++){float d=(Closest(g.P[g.Sharp[i].x],g.P[g.Sharp[i].y],local)-local).magnitude;if(d<best){best=d;s=i;}}
            if(s<0)return "no sharp edges";var pair=g.EdgeTris[Key(g.Sharp[s].x,g.Sharp[s].y)];
            float angle=pair.y<0?-1:Vector3.Angle(g.Normal[pair.x],g.Normal[pair.y]);
            return "nearest sharp edge "+(best*1000f).ToString("0.00")+" mm away, facets "+(angle<0?"open":angle.ToString("0")+"°")+", "+g.Sharp.Count+" sharp segments, "+g.P.Length+" vertices, "+(g.Tri.Length/3)+" triangles ("+g.Duplicates+" repeated), "+g.Open+" open edges";
        }
        /// <summary>The narrower extent of the face through <paramref name="tri"/> (part metres), cached for the whole face.</summary>
        static float FaceWidth(Graph g,int tri)
        {
            if(g.Width.TryGetValue(tri,out var known))return known;
            var region=Region(g,tri);var n=g.Normal[tri];
            var u=Vector3.Cross(n,Mathf.Abs(n.x)<.9f?Vector3.right:Vector3.up).normalized;var v=Vector3.Cross(n,u);
            float u0=float.MaxValue,u1=float.MinValue,v0=float.MaxValue,v1=float.MinValue;
            foreach(var t in region)for(int j=0;j<3;j++){var q=g.P[g.Tri[3*t+j]];float du=Vector3.Dot(q,u),dv=Vector3.Dot(q,v);u0=Mathf.Min(u0,du);u1=Mathf.Max(u1,du);v0=Mathf.Min(v0,dv);v1=Mathf.Max(v1,dv);}
            float width=region.Count>0?Mathf.Min(u1-u0,v1-v0):float.MaxValue;
            foreach(var t in region)g.Width[t]=width;g.Width[tri]=width;return width;
        }
        /// <summary>Bounds (part metres) of the flat face of <paramref name="model"/> through a point on it with the given
        /// normal: the face's own triangles, so a flange on a plate gives the flange, not the whole part.</summary>
        public static bool FaceBounds(ParametricModel model,Vector3 local,Vector3 normal,out Bounds bounds)
        {
            bounds=default;if(Instance==null||model==null)return false;var g=Instance.For(model);if(g==null)return false;
            normal=normal.normalized;int found=-1;float nearest=float.MaxValue;
            for(int t=0;t<g.Tri.Length/3;t++)
            {
                if(Vector3.Dot(g.Normal[t],normal)<.999f)continue;
                Vector3 a=g.P[g.Tri[3*t]],b=g.P[g.Tri[3*t+1]],c=g.P[g.Tri[3*t+2]];
                if(Mathf.Abs(Vector3.Dot(normal,local-a))>1e-4f)continue;
                if(Vector3.Dot(Vector3.Cross(b-a,local-a),normal)>=-1e-12f&&Vector3.Dot(Vector3.Cross(c-b,local-b),normal)>=-1e-12f&&Vector3.Dot(Vector3.Cross(a-c,local-c),normal)>=-1e-12f){found=t;break;}
                float d=((a+b+c)/3f-local).sqrMagnitude;if(d<nearest){nearest=d;found=t;}
            }
            if(found<0)return false;
            var region=Region(g,found);if(region.Count==0)return false;
            bounds=new Bounds(g.P[g.Tri[3*region[0]]],Vector3.zero);
            foreach(var t in region)for(int j=0;j<3;j++)bounds.Encapsulate(g.P[g.Tri[3*t+j]]);
            return true;
        }
        static List<int> Region(Graph g,int start)
        {
            var n0=g.Normal[start];float d0=Vector3.Dot(n0,g.P[g.Tri[3*start]]);
            var flat=Grow(g,start,t=>Vector3.Dot(g.Normal[t],n0)>.99985f&&Mathf.Abs(Vector3.Dot(n0,g.P[g.Tri[3*t]])-d0)<1e-4f);
            var smooth=Grow(g,start,t=>g.Normal[t]!=Vector3.zero);
            return Area(g,flat)>=.15f*Area(g,smooth)?flat:smooth;
        }
        static List<int> Grow(Graph g,int start,System.Func<int,bool> accept)
        {
            var seen=new HashSet<int>{start};var queue=new Queue<int>();queue.Enqueue(start);var result=new List<int>();
            while(queue.Count>0&&result.Count<MaxTriangles)
            {
                int t=queue.Dequeue();result.Add(t);
                for(int k=0;k<3;k++)
                {
                    long key=Key(g.Tri[3*t+k],g.Tri[3*t+(k+1)%3]);if(g.SharpKeys.Contains(key)||!g.EdgeTris.TryGetValue(key,out var pair))continue;
                    int other=pair.x==t?pair.y:pair.x;if(other>=0&&seen.Add(other)&&accept(other))queue.Enqueue(other);
                }
            }
            return result;
        }
        static float Area(Graph g,List<int> triangles)
        {
            float sum=0;foreach(int t in triangles)sum+=Vector3.Cross(g.P[g.Tri[3*t+1]]-g.P[g.Tri[3*t]],g.P[g.Tri[3*t+2]]-g.P[g.Tri[3*t]]).magnitude*.5f;return sum;
        }

        // ---- picks ----
        sealed class PickedEdge{public HashSet<int> segments;public List<int> chain;public bool closed;public Vector3 point;public LineRenderer line;}
        readonly List<PickedEdge> _edges=new List<PickedEdge>();
        readonly HashSet<int> _scratch=new HashSet<int>();
        int _pickRevision;

        /// <summary>Pointer hook: a click on the part that is already selected picks the edge or face under the ray.</summary>
        public static bool TryClick(ParametricModel model,RaycastHit hit)
        {
            var self=Instance;if(self==null||model==null||!ReferenceEquals(model,ParametricModel.Selected)||Blocked)return false;
            if(!self.Resolve(model,hit,out var target))return false;
            self.Pick(model,target);return true;
        }
        /// <summary>Test and AI hook: pick the edge or face at a world point on the selected part, as a click there would.</summary>
        public static bool PickAt(Vector3 worldPoint,Vector3 worldNormal,float standoff=.05f)
        {
            var model=ParametricModel.Selected;if(model==null||Instance==null)return false;
            var ray=new Ray(worldPoint+worldNormal.normalized*standoff,-worldNormal.normalized);
            var hits=Physics.RaycastAll(ray,standoff*2);System.Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance)); // nearest first
            foreach(var hit in hits)if(hit.collider.GetComponentInParent<ParametricModel>()==model)return TryClick(model,hit);
            return false;
        }
        void Pick(ParametricModel model,Target target)
        {
            if(!ReferenceEquals(Model,model)){Clear();Model=model;_pickRevision=model.Revision;}
            var g=For(model);
            if(target.edge)
            {
                if(HasFace)ClearFaces();
                int existing=_edges.FindIndex(e=>e.segments.Contains(target.segment));
                if(existing>=0){if(_edges[existing].line!=null)Destroy(_edges[existing].line.gameObject);_edges.RemoveAt(existing);}
                else
                {
                    var segments=new HashSet<int>();var chain=Chain(g,target.segment,out bool closed,segments);
                    var edge=new PickedEdge{segments=segments,chain=chain,closed=closed,point=target.point};
                    edge.line=NewLine("Picked edge",PickColor,.0032f);DrawChain(edge.line,g,chain,closed);_edges.Add(edge);
                }
                EdgePoints.Clear();foreach(var e in _edges)EdgePoints.Add(e.point);
                Haptics.Pulse(.45f,.02f);
                AppStatus.Set(EdgePoints.Count==0?"No edges picked":EdgePoints.Count+(EdgePoints.Count==1?" edge":" edges")+" picked · Round or Bevel on the bar · click more edges to add them, a picked one again to drop it");
            }
            else
            {
                // Faces add up like edges: another face joins the pick, a picked face again drops it.
                ClearEdges();
                int existing=_faceRegions.FindIndex(r=>r.Contains(target.triangle));
                if(existing>=0){_faceRegions.RemoveAt(existing);FacePoints.RemoveAt(existing);FaceNormals.RemoveAt(existing);}
                else{_faceRegions.Add(new HashSet<int>(Region(g,target.triangle)));FacePoints.Add(target.point);FaceNormals.Add(target.normal.normalized);}
                HasFace=FacePoints.Count>0;Haptics.Pulse(.45f,.02f);
                if(HasFace)
                {
                    FacePoint=FacePoints[FacePoints.Count-1];FaceNormal=FaceNormals[FaceNormals.Count-1];
                    var newest=new List<int>(_faceRegions[_faceRegions.Count-1]);FaceRound=IsRound(g,newest);
                    var all=new List<int>();foreach(var r in _faceRegions)all.AddRange(r);
                    FillFace(_pickedMesh,g,all,model.transform.lossyScale.x);_picked.gameObject.SetActive(true);
                }
                else{FaceRound=false;_picked.gameObject.SetActive(false);}
                int n=FacePoints.Count;
                AppStatus.Set(n==0?"No faces picked":n>1?n+" faces picked · Round, Bevel, Pull and Hollow use them all; Extrude, Cut and Hole the last · click a picked face again to drop it"
                    :FaceRound?"Round face picked · Groove cuts a ring round it; Extrude, Cut or Hole work from here too · click more faces to add them"
                    :"Face picked · Extrude or Cut a shape from here, drill a Hole, or Hollow · click more faces to add them");
            }
            if(!HasEdges&&!HasFace)Model=null;
            Version++;
        }
        void ClearEdges(){foreach(var e in _edges)if(e.line!=null)Destroy(e.line.gameObject);_edges.Clear();EdgePoints.Clear();}
        /// <summary>Drop every pick (the bar's Clear, a new selection, a rebuilt part).</summary>
        public static void ClearPicks(){if(Instance!=null&&(Model!=null||HasEdges||HasFace)){Instance.Clear();Version++;}}
        void Clear(){ClearEdges();ClearFaces();Model=null;}
        void ClearFaces(){HasFace=false;FaceRound=false;FacePoints.Clear();FaceNormals.Clear();_faceRegions.Clear();if(_picked!=null)_picked.gameObject.SetActive(false);}

        /// <summary>The picked face's point and normal in the world (for Extrude, Cut and Hole).</summary>
        public static bool FaceWorld(out Vector3 point,out Vector3 normal)
        {
            point=normal=Vector3.zero;if(Model==null||!HasFace)return false;
            point=Model.transform.TransformPoint(FacePoint);normal=Model.transform.TransformDirection(FaceNormal).normalized;return true;
        }
        /// <summary>A round or bevel size that shows: a tenth of the part's smallest size, in 0.5 mm steps, 0.5 to 10 mm.</summary>
        public static float DefaultSizeMm(ParametricModel model)
        {
            var mesh=model!=null?model.GeometryMesh():null;if(mesh==null)return 1;var s=mesh.bounds.size*1000f;
            float smallest=Mathf.Min(s.x,Mathf.Min(s.y,s.z));return Mathf.Clamp(Mathf.Round(smallest*.1f*2f)/2f,.5f,10f);
        }

        // ---- visuals ----
        static readonly Color HoverColor=new Color(.35f,.85f,1f,.95f),PickColor=new Color(1f,.62f,.15f,1f);
        Transform _root;LineRenderer _hoverLine;MeshRenderer _hoverFace,_picked;Mesh _hoverMesh,_pickedMesh;Material _lineMat;
        int _hoverKey=int.MinValue;readonly HashSet<int> _hoverRegion=new HashSet<int>();

        void Awake()
        {
            Instance=this;_root=new GameObject("Feature pick highlights").transform;_root.SetParent(transform,false);
            _lineMat=new Material(Shader.Find("Sprites/Default"));
            _hoverLine=NewLine("Edge under the ray",HoverColor,.0026f);_hoverLine.enabled=false;
            _hoverFace=NewFace("Face under the ray",new Color(.35f,.85f,1f,.22f),out _hoverMesh);
            _picked=NewFace("Picked face",new Color(1f,.62f,.15f,.33f),out _pickedMesh);
        }
        LineRenderer NewLine(string name,Color color,float width)
        {
            var line=new GameObject(name).AddComponent<LineRenderer>();line.transform.SetParent(_root,false);line.useWorldSpace=false;
            line.sharedMaterial=_lineMat;line.startColor=line.endColor=color;line.startWidth=line.endWidth=width;line.numCapVertices=2;return line;
        }
        MeshRenderer NewFace(string name,Color color,out Mesh mesh)
        {
            var go=new GameObject(name);go.transform.SetParent(_root,false);mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
            go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=new Material(Shader.Find("Sprites/Default")){color=color};
            go.SetActive(false);return r;
        }
        static void DrawChain(LineRenderer line,Graph g,List<int> chain,bool closed)
        {
            line.loop=closed;line.positionCount=chain.Count;for(int i=0;i<chain.Count;i++)line.SetPosition(i,g.P[chain[i]]);
        }
        static void FillFace(Mesh mesh,Graph g,List<int> region,float scale)
        {
            // Lifted 0.4 mm (as seen) off the surface, and drawn from both sides.
            float lift=.0004f/Mathf.Max(1e-6f,scale);
            var v=new List<Vector3>(region.Count*3);var idx=new List<int>(region.Count*6);
            foreach(int t in region)
            {
                int i=v.Count;var n=g.Normal[t]*lift;v.Add(g.P[g.Tri[3*t]]+n);v.Add(g.P[g.Tri[3*t+1]]+n);v.Add(g.P[g.Tri[3*t+2]]+n);
                idx.Add(i);idx.Add(i+1);idx.Add(i+2);idx.Add(i);idx.Add(i+2);idx.Add(i+1);
            }
            mesh.Clear();mesh.SetVertices(v);mesh.SetTriangles(idx,0);mesh.RecalculateBounds();
        }

        /// <summary>Picking pauses while another tool owns the trigger, a part is held or physics runs.</summary>
        static bool Blocked=>AssemblySystem.IsSimulating||SpatialSelection.Multi||SketchTool.Active||PathCopy.Active||SectionView.Held||Gizmo.Active
            ||FastenTool.Picking||GearMesh.Picking||MeasureTool.Picking||CombineTool.Picking||AssemblySystem.PickingMate||DirectEditHandles.Enabled
            ||(CadToolsPanel.Instance!=null&&CadToolsPanel.Instance.Placing!=null)||EngineeringPanel.PickingBoundary||RoboticsPanel.PickingPivot
            ||DimensionNumpad.IsOpen||ControllerToolbelt.QuickOpen||DirectDimensionHandle.Dragging;

        void LateUpdate()
        {
            var selected=ParametricModel.Selected;if(selected==null)selected=null;
            // A new selection, a deleted part, or a rebuilt part (its edges moved): the picks no longer apply.
            if(Model==null&&(HasEdges||HasFace))ClearPicks();
            else if(Model!=null&&(!ReferenceEquals(selected,Model)||Model.Revision!=_pickRevision))ClearPicks();
            if(Model!=null){_root.SetPositionAndRotation(Model.transform.position,Model.transform.rotation);_root.localScale=Model.transform.lossyScale;}
            Hover(selected);
        }
        void Hover(ParametricModel selected)
        {
            string hovering="";int key=int.MinValue;Target target=default;
            if(selected!=null&&!Blocked&&!selected.IsLocked)
            {
                var ray=PointerManager.LastRay;
                if(ray.direction!=Vector3.zero&&Physics.Raycast(ray,out var hit,6f)&&hit.collider.GetComponentInParent<UIButton>()==null&&Resolve(selected,hit,out target))
                {hovering=target.edge?"edge":"face";key=target.edge?target.segment:-2-target.triangle;}
            }
            Hovering=hovering;
            if(hovering=="face"&&_hoverKey<=-2&&_hoverRegion.Contains(target.triangle))key=_hoverKey; // still on the face already lit
            if(selected!=null&&Model==null){_root.SetPositionAndRotation(selected.transform.position,selected.transform.rotation);_root.localScale=selected.transform.lossyScale;}
            if(key==_hoverKey)return;
            _hoverKey=key;var g=selected!=null?For(selected):null;
            _hoverLine.enabled=false;_hoverFace.gameObject.SetActive(false);_hoverRegion.Clear();
            if(g==null||hovering=="")return;
            if(target.edge){var chain=Chain(g,target.segment,out bool closed,_scratch);DrawChain(_hoverLine,g,chain,closed);_hoverLine.enabled=true;}
            else
            {
                var region=Region(g,target.triangle);_hoverRegion.UnionWith(region);FillFace(_hoverMesh,g,region,selected.transform.lossyScale.x);_hoverFace.gameObject.SetActive(true);
            }
        }
        void OnDestroy(){if(Instance==this)Instance=null;}
    }
}
