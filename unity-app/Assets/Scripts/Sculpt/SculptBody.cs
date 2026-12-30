using System;
using System.Collections.Generic;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Sculpt
{
    /// <summary>
    /// The clay layer of a part (owner request 2026-12-06: "make a shape using geometric features, then just start molding it like
    /// clay ... mold a piece of clay in VR, then drill a precise hole through it"). The part keeps its own CAD history underneath;
    /// this component turns that shape into a distance field, replays the recorded brush strokes on it, then lays the exact clay
    /// features (holes, pins, sketched cuts and extrusions, mirror, hollow) over it. Editing the part's CAD sizes re-sculpts the
    /// same strokes onto the new shape. Selection, picking, physics and export all use the finished clay mesh.
    /// </summary>
    public class SculptBody : MonoBehaviour
    {
        public SculptData Data{get;private set;}=new SculptData();
        public ParametricModel Model{get;private set;}
        /// <summary>Base field (the part's own shape), sculpted field, and finished field (sculpt plus features; the sculpted
        /// field itself when there are no features).</summary>
        SdfGrid _base,_sculpt;float[] _final;
        readonly Dictionary<int,Mesh> _chunks=new Dictionary<int,Mesh>();readonly Dictionary<int,MeshRenderer> _chunkRenderers=new Dictionary<int,MeshRenderer>();
        readonly HashSet<int> _dirty=new HashSet<int>();
        Transform _root;MeshFilter _combinedFilter;MeshRenderer _combinedRenderer;Mesh _combined;
        bool _live;string _json;
        const int CS=16;int _cx,_cy,_cz;

        public static bool IsClay(ParametricModel model)=>model!=null&&model.GetComponent<SculptBody>()!=null;
        public static SculptBody Of(ParametricModel model)=>model!=null?model.GetComponent<SculptBody>():null;
        public bool HasGrid=>_sculpt!=null;
        public float Voxel=>_sculpt!=null?_sculpt.Voxel:0;
        public Bounds GridBounds=>_sculpt!=null?_sculpt.Bounds:new Bounds();
        /// <summary>Triangles in the finished clay mesh (tests, status).</summary>
        public int TriangleCount=>_combined!=null?(int)(_combined.GetIndexCount(0)/3):0;

        // ---------- creation, save and load ----------

        /// <summary>Turn a part into clay: its current shape becomes the base the strokes are pressed into.</summary>
        public static SculptBody MakeClay(ParametricModel model)
        {
            if(model==null)return null;var existing=Of(model);if(existing!=null)return existing;
            var mesh=model.BaseMesh;if(mesh==null||!mesh.isReadable||mesh.vertexCount<3){AppStatus.Set("This part has no solid shape to sculpt");return null;}
            var body=model.gameObject.AddComponent<SculptBody>();body.Model=model;
            body.Data=new SculptData{baseMesh=MeshData.FromMesh(mesh),mirrorCentre=mesh.bounds.center};
            string warning=body.ChooseCells(mesh);
            if(!body.BuildAll()){Destroy(body);model.ShowClay(null);return null;}
            if(warning!=null)AppStatus.Set(warning);
            return body;
        }
        public static string Save(ParametricModel model){var body=Of(model);if(body==null)return null;return body._json??=JsonUtility.ToJson(body.Data);}
        public static SculptData Parse(string json)
        {
            if(string.IsNullOrEmpty(json))return null;
            try{var data=JsonUtility.FromJson<SculptData>(json);return data!=null&&data.baseMesh!=null&&!data.baseMesh.IsEmpty?data:null;}
            catch(Exception){return null;}
        }
        /// <summary>Restore (undo, load, copy): the finished mesh comes from the cache when this exact clay was built before.</summary>
        public static SculptBody Attach(ParametricModel model,SculptData data,string json)
        {
            if(model==null||data==null)return null;
            var body=model.gameObject.AddComponent<SculptBody>();body.Model=model;body.Data=data;body._json=json;
            if(json!=null&&Cache.TryGetValue(json,out var cached)){body.ShowCombined(cached.ToMesh());return body;}
            body.BuildAll();return body;
        }
        /// <summary>Finished clay meshes by saved data, so undo and redo (which rebuild every part) do not re-sculpt.</summary>
        static readonly Dictionary<string,MeshArrays> Cache=new Dictionary<string,MeshArrays>();static readonly Queue<string> CacheOrder=new Queue<string>();
        sealed class MeshArrays
        {
            public Vector3[] v,n;public int[] t;
            public Mesh ToMesh(){var m=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32,name="Clay"};m.vertices=v;m.normals=n;m.triangles=t;m.RecalculateBounds();return m;}
        }
        void Remember()
        {
            if(_combined==null)return;var key=Save(Model);if(key==null||Cache.ContainsKey(key))return;
            Cache[key]=new MeshArrays{v=_combined.vertices,n=_combined.normals,t=_combined.triangles};CacheOrder.Enqueue(key);
            while(CacheOrder.Count>12)Cache.Remove(CacheOrder.Dequeue());
        }

        void Awake(){Model=GetComponent<ParametricModel>();}
        void OnEnable(){if(Model==null)Model=GetComponent<ParametricModel>();if(Model!=null)Model.Regenerated+=OnBaseChanged;}
        void OnDisable(){if(Model!=null)Model.Regenerated-=OnBaseChanged;}
        void OnDestroy()
        {
            foreach(var m in _chunks.Values)if(m!=null)Destroy(m);
            if(_combined!=null)Destroy(_combined);if(_root!=null)Destroy(_root.gameObject);
            if(Model!=null)Model.ShowClay(null);
        }
        /// <summary>The part's CAD sizes changed (or it was rebuilt): press the same strokes into the new shape.</summary>
        void OnBaseChanged()
        {
            var mesh=Model.BaseMesh;if(mesh==null||!mesh.isReadable||mesh.vertexCount<3)return;
            Data.baseMesh=MeshData.FromMesh(mesh);_json=null;_base=null;_undo.Clear();_redo.Clear();string warning=ChooseCells(mesh);BuildAll();
            if(warning!=null)AppStatus.Set(warning);
        }
        /// <summary>HSET-36: clay detail fine enough for the part's thinnest wall. A 2 mm wall on a 227 mm box fell between the
        /// 3.5 mm samples of the old fixed grid and vanished. Returns a warning when the budget cannot hold the wall.</summary>
        string ChooseCells(Mesh mesh)
        {
            int cells=SdfGrid.CellsFor(mesh.vertices,mesh.triangles,96,out float thinnest,out float voxel);Data.cells=cells;
            LastThinnestMm=float.IsInfinity(thinnest)?0:thinnest*1000;LastVoxelMm=voxel*1000;
            if(!float.IsInfinity(thinnest)&&voxel>thinnest/1.2f)
                return "Clay detail at this size is "+LastVoxelMm.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+" mm, coarser than the "
                    +LastThinnestMm.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+" mm walls, so they may break up · Undo brings the part back";
            return null;
        }
        /// <summary>The thinnest wall found and the sample spacing chosen at the last conversion (mm), for checks and status.</summary>
        public static float LastThinnestMm,LastVoxelMm;

        // ---------- building ----------

        /// <summary>Base field from the base mesh, every stroke replayed, features laid on, every chunk meshed.</summary>
        public bool BuildAll()
        {
            var mesh=Data.baseMesh;if(mesh==null||mesh.IsEmpty)return false;
            if(_base==null)
            {
                var verts=new Vector3[mesh.vertices.Length/3];
                for(int i=0;i<verts.Length;i++)verts[i]=new Vector3(mesh.vertices[3*i],mesh.vertices[3*i+1],mesh.vertices[3*i+2]);
                _base=SdfGrid.FromMesh(verts,mesh.triangles,Mathf.Clamp(Data.cells,32,1200));
            }
            if(_base==null){AppStatus.Set("Could not turn this shape into clay");return false;}
            _sculpt=_base.Clone();
            foreach(var stroke in Data.strokes)Replay(stroke,null);
            _cx=(_sculpt.Nx-2)/CS+1;_cy=(_sculpt.Ny-2)/CS+1;_cz=(_sculpt.Nz-2)/CS+1;
            _final=null;RefreshFinal(null);
            foreach(var m in _chunks.Values)if(m!=null)Destroy(m);_chunks.Clear();_dirty.Clear();
            foreach(var r in _chunkRenderers.Values)if(r!=null)Destroy(r.gameObject);_chunkRenderers.Clear();
            MarkAll();FlushAll();return true;
        }
        int Key(int x,int y,int z)=>x+_cx*(y+_cy*z);
        /// <summary>The finished field over a part-local box (all of it when null): the sculpted values with the features applied.</summary>
        void RefreshFinal(Bounds? region)
        {
            var g=_sculpt;
            if(!ClayFeatures.Any(Data.features)){_final=g.D;return;}
            if(_final==null||ReferenceEquals(_final,g.D)||_final.Length!=g.D.Length){_final=new float[g.D.Length];region=null;}
            Vector3Int a=Vector3Int.zero,b=new Vector3Int(g.Nx-1,g.Ny-1,g.Nz-1);
            if(region is Bounds r&&!g.Box(r.min,r.max,out a,out b))return;
            int count=Data.features.Count;Func<Vector3,float> sample=g.Sample;
            for(int z=a.z;z<=b.z;z++)for(int y=a.y;y<=b.y;y++)for(int x=a.x;x<=b.x;x++)
                _final[g.I(x,y,z)]=Mathf.Clamp(ClayFeatures.Eval(Data.features,count,g.Pos(x,y,z),sample),-g.Band,g.Band);
        }
        /// <summary>A sculpted region changed: refresh it (and its images through any Mirror feature, which copy it) and mark it for meshing.</summary>
        void Touch(Bounds region)
        {
            var regions=new List<Bounds>{region};
            foreach(var f in Data.features)
            {
                if(!f.enabled||f.kind!="mirror")continue;int n=regions.Count;
                for(int i=0;i<n;i++)regions.Add(ReflectBounds(regions[i],f.p,f.n));
            }
            foreach(var r in regions){RefreshFinal(r);MarkDirty(r);}
        }
        static Bounds ReflectBounds(Bounds b,Vector3 p,Vector3 n)
        {
            float m=n.magnitude;if(m<1e-12f)return b;n/=m;var result=new Bounds();bool first=true;
            for(int k=0;k<8;k++)
            {
                var c=new Vector3((k&1)==0?b.min.x:b.max.x,(k&2)==0?b.min.y:b.max.y,(k&4)==0?b.min.z:b.max.z);c-=2*Vector3.Dot(c-p,n)*n;
                if(first){result=new Bounds(c,Vector3.zero);first=false;}else result.Encapsulate(c);
            }
            return result;
        }
        /// <summary>The finished clay's distance anywhere (trilinear sculpt, exact features).</summary>
        public float Eval(Vector3 p)=>ClayFeatures.Any(Data.features)?ClayFeatures.Eval(Data.features,Data.features.Count,p,_sculpt.Sample):_sculpt.Sample(p);
        public Vector3 Gradient(Vector3 p)
        {
            float h=_sculpt.Voxel*.5f;
            return new Vector3(Eval(p+new Vector3(h,0,0))-Eval(p-new Vector3(h,0,0)),Eval(p+new Vector3(0,h,0))-Eval(p-new Vector3(0,h,0)),Eval(p+new Vector3(0,0,h))-Eval(p-new Vector3(0,0,h)))/(2*h);
        }
        /// <summary>Where a part-local ray first meets the finished clay (sphere tracing); false when it misses.</summary>
        public bool Raycast(Vector3 origin,Vector3 direction,float maxDistance,out Vector3 hit)
        {
            hit=default;if(!HasGrid)return false;float m=direction.magnitude;if(m<1e-12f)return false;direction/=m;
            var box=_sculpt.Bounds;if(!box.IntersectRay(new Ray(origin,direction),out float enter))return false;
            float t=Mathf.Max(0,enter),stop=Mathf.Min(maxDistance,enter+box.size.magnitude);
            for(int k=0;k<400&&t<stop;k++)
            {
                var p=origin+direction*t;float d=Eval(p);
                if(d<_sculpt.Voxel*.05f){hit=p;return true;}
                t+=Mathf.Max(d*.9f,_sculpt.Voxel*.25f);
            }
            return false;
        }
        void MarkDirty(Bounds region)
        {
            var g=_sculpt;var lo=region.min-Vector3.one*g.Voxel*2;var hi=region.max+Vector3.one*g.Voxel*2;
            if(!g.Box(lo,hi,out var a,out var b))return;
            int x0=Mathf.Max(0,(a.x-1)/CS),y0=Mathf.Max(0,(a.y-1)/CS),z0=Mathf.Max(0,(a.z-1)/CS);
            for(int z=z0;z<=Mathf.Min(_cz-1,b.z/CS);z++)for(int y=y0;y<=Mathf.Min(_cy-1,b.y/CS);y++)for(int x=x0;x<=Mathf.Min(_cx-1,b.x/CS);x++)_dirty.Add(Key(x,y,z));
        }
        void MarkAll(){for(int z=0;z<_cz;z++)for(int y=0;y<_cy;y++)for(int x=0;x<_cx;x++)_dirty.Add(Key(x,y,z));}
        /// <summary>Mesh every dirty chunk now and refresh the part's mesh (tests, stroke ends, feature edits).</summary>
        public void FlushAll()
        {
            foreach(var k in _dirty)RemeshChunk(k);_dirty.Clear();
            Combine();
        }
        // Owner, 2026-12-13: "the sculpting is very lagged ... i touch an area and a few seconds later the action takes hold".
        // Every stroke end used to remesh exactly, weld every chunk into one mesh, re-cook the part's collider and serialise
        // the clay; on the headset that stalled for seconds. While sculpting, the chunks nearest the brush are now remeshed
        // first, within a few milliseconds per frame, with cheap vertices; the exact mesh, collider and save happen once,
        // when sculpting ends (Done).
        Vector3 _focus;readonly List<int> _order=new List<int>();
        const double LiveBudgetMs=5;
        public int DirtyCount=>_dirty.Count;
        void Update()
        {
            SyncMaterial();
            if(!_live||_dirty.Count==0)return;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            _order.Clear();_order.AddRange(_dirty);
            if(_order.Count>1)_order.Sort((a,b)=>ChunkDistance(a).CompareTo(ChunkDistance(b)));
            foreach(var k in _order)
            {
                RemeshChunk(k,false);_dirty.Remove(k);
                if(clock.Elapsed.TotalMilliseconds>LiveBudgetMs)break;
            }
        }
        float ChunkDistance(int key)
        {
            int cz=key/(_cx*_cy),cy=key/_cx%_cy,cx=key%_cx;
            var centre=_sculpt.Pos(cx*CS+CS/2,cy*CS+CS/2,cz*CS+CS/2);return (centre-_focus).sqrMagnitude;
        }

        // ---------- surface nets meshing ----------

        static readonly int[,] Edges={{0,1},{2,3},{4,5},{6,7},{0,2},{1,3},{4,6},{5,7},{0,4},{1,5},{2,6},{3,7}};
        void RemeshChunk(int key,bool exact=true)
        {
            var g=_sculpt;var f=_final;
            int cz=key/(_cx*_cy),cy=key/_cx%_cy,cx=key%_cx;
            int x0=cx*CS,y0=cy*CS,z0=cz*CS,x1=Mathf.Min(x0+CS,g.Nx-1),y1=Mathf.Min(y0+CS,g.Ny-1),z1=Mathf.Min(z0+CS,g.Nz-1);
            // Vertices for this chunk's cells and one layer of cells below it on each axis (shared with the neighbour, computed
            // identically there, so the welded mesh has no cracks).
            int vx0=Mathf.Max(0,x0-1),vy0=Mathf.Max(0,y0-1),vz0=Mathf.Max(0,z0-1);int sx=x1-vx0,sy=y1-vy0,sz=z1-vz0;
            var ids=new int[Mathf.Max(0,sx*sy*sz)];var verts=new List<Vector3>();var normals=new List<Vector3>();var tris=new List<int>();
            var c=new float[8];
            for(int z=vz0;z<z1;z++)for(int y=vy0;y<y1;y++)for(int x=vx0;x<x1;x++)
            {
                int mask=0;
                for(int k=0;k<8;k++){c[k]=f[g.I(x+(k&1),y+((k>>1)&1),z+((k>>2)&1))];if(c[k]<0)mask|=1<<k;}
                int slot=(x-vx0)+sx*((y-vy0)+sy*(z-vz0));
                if(mask==0||mask==255){ids[slot]=-1;continue;}
                var sum=Vector3.zero;int crossings=0;
                for(int e=0;e<12;e++)
                {
                    int a=Edges[e,0],b=Edges[e,1];if((c[a]<0)==(c[b]<0))continue;
                    float t=c[a]/(c[a]-c[b]);
                    var pa=new Vector3(a&1,(a>>1)&1,(a>>2)&1);var pb=new Vector3(b&1,(b>>1)&1,(b>>2)&1);
                    sum+=pa+(pb-pa)*t;crossings++;
                }
                var p=g.Pos(x,y,z)+sum/crossings*g.Voxel;Vector3 n;
                if(exact)p=Project(p,out n);
                else
                {
                    // The cell's own trilinear gradient: no extra field samples (live strokes).
                    n=new Vector3(c[1]-c[0]+c[3]-c[2]+c[5]-c[4]+c[7]-c[6],c[2]-c[0]+c[3]-c[1]+c[6]-c[4]+c[7]-c[5],c[4]-c[0]+c[5]-c[1]+c[6]-c[2]+c[7]-c[3]);
                    float len=n.magnitude;n=len>1e-9f?n/len:Vector3.up;
                }
                ids[slot]=verts.Count;verts.Add(p);normals.Add(n);
            }
            int Id(int x,int y,int z)=>x<vx0||y<vy0||z<vz0?-1:ids[(x-vx0)+sx*((y-vy0)+sy*(z-vz0))];
            for(int z=z0;z<z1;z++)for(int y=y0;y<y1;y++)for(int x=x0;x<x1;x++)
            {
                bool inside=f[g.I(x,y,z)]<0;
                for(int axis=0;axis<3;axis++)
                {
                    int ex=axis==0?1:0,ey=axis==1?1:0,ez=axis==2?1:0;
                    if((f[g.I(x+ex,y+ey,z+ez)]<0)==inside)continue;
                    int ua=(axis+1)%3,va=(axis+2)%3;
                    int ux=ua==0?1:0,uy=ua==1?1:0,uz=ua==2?1:0,wx=va==0?1:0,wy=va==1?1:0,wz=va==2?1:0;
                    int i0=Id(x,y,z),i1=Id(x-ux,y-uy,z-uz),i2=Id(x-ux-wx,y-uy-wy,z-uz-wz),i3=Id(x-wx,y-wy,z-wz);
                    if(i0<0||i1<0||i2<0||i3<0)continue;
                    // The cells go round the edge counter-clockwise about +axis, so (i0,i1,i2) faces +axis: outward when the
                    // lower corner is inside (Unity's front face is Cross(b-a, c-a)).
                    if(inside){tris.Add(i0);tris.Add(i1);tris.Add(i2);tris.Add(i0);tris.Add(i2);tris.Add(i3);}
                    else{tris.Add(i0);tris.Add(i2);tris.Add(i1);tris.Add(i0);tris.Add(i3);tris.Add(i2);}
                }
            }
            if(!_chunks.TryGetValue(key,out var mesh)||mesh==null){mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32,name="Clay chunk"};_chunks[key]=mesh;}
            mesh.Clear();mesh.SetVertices(verts);mesh.SetNormals(normals);mesh.SetTriangles(tris,0);mesh.RecalculateBounds();
            if(_live)ChunkRenderer(key).enabled=tris.Count>0;
        }
        /// <summary>Settle a surface-nets vertex onto the finished surface (two Newton steps), so exact features land exactly.</summary>
        Vector3 Project(Vector3 p,out Vector3 normal)
        {
            float limit=_sculpt.Voxel*.5f;
            for(int k=0;k<2;k++)
            {
                float d=Eval(p);var grad=Gradient(p);float g2=grad.sqrMagnitude;if(g2<1e-8f)break;
                var step=grad*(d/g2);float s=step.magnitude;if(s>limit)step*=limit/s;p-=step;
            }
            var gr=Gradient(p);float m=gr.magnitude;normal=m>1e-6f?gr/m:Vector3.up;return p;
        }
        /// <summary>All chunks as one welded mesh: the part's collider (selection, picking, physics, export).</summary>
        void Combine()
        {
            var verts=new List<Vector3>();var normals=new List<Vector3>();var tris=new List<int>();var weld=new Dictionary<Vector3,int>();
            foreach(var entry in _chunks)
            {
                var m=entry.Value;if(m==null||m.vertexCount==0)continue;var v=m.vertices;var n=m.normals;var t=m.triangles;var map=new int[v.Length];
                for(int i=0;i<v.Length;i++){if(!weld.TryGetValue(v[i],out int id)){id=verts.Count;weld[v[i]]=id;verts.Add(v[i]);normals.Add(n[i]);}map[i]=id;}
                foreach(var i in t)tris.Add(map[i]);
            }
            var mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32,name="Clay"};
            mesh.SetVertices(verts);mesh.SetNormals(normals);mesh.SetTriangles(tris,0);mesh.RecalculateBounds();
            ShowCombined(mesh);Remember();
        }
        void EnsureRoot()
        {
            if(_root!=null)return;
            _root=new GameObject("Clay").transform;_root.SetParent(transform,false);
            var go=new GameObject("Clay mesh");go.transform.SetParent(_root,false);
            _combinedFilter=go.AddComponent<MeshFilter>();_combinedRenderer=go.AddComponent<MeshRenderer>();_combinedRenderer.sharedMaterial=PartMaterial();
        }
        /// <summary>The part's own material (its colour), from its base or imported visuals.</summary>
        Material PartMaterial()
        {
            foreach(var r in GetComponentsInChildren<Renderer>(true))
                if((_root==null||!r.transform.IsChildOf(_root))&&r.sharedMaterial!=null&&!(r is LineRenderer))return r.sharedMaterial;
            var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)shader=Shader.Find("Standard");
            return new Material(shader){color=new Color(.78f,.62f,.5f)};
        }
        void SyncMaterial()
        {
            if(_combinedRenderer==null)return;var m=PartMaterial();if(m==null||m==_combinedRenderer.sharedMaterial)return;
            _combinedRenderer.sharedMaterial=m;foreach(var r in _chunkRenderers.Values)if(r!=null)r.sharedMaterial=m;
        }
        void ShowCombined(Mesh mesh)
        {
            EnsureRoot();var old=_combined;_combined=mesh;_combinedFilter.sharedMesh=mesh;
            _combinedRenderer.enabled=!_live;if(Model==null)Model=GetComponent<ParametricModel>();Model.ShowClay(mesh);if(old!=null&&old!=mesh)Destroy(old);
        }
        MeshRenderer ChunkRenderer(int key)
        {
            if(_chunkRenderers.TryGetValue(key,out var r)&&r!=null)return r;
            EnsureRoot();var go=new GameObject("Clay chunk "+key);go.transform.SetParent(_root,false);
            go.AddComponent<MeshFilter>().sharedMesh=_chunks[key];r=go.AddComponent<MeshRenderer>();r.sharedMaterial=_combinedRenderer.sharedMaterial;
            _chunkRenderers[key]=r;return r;
        }
        /// <summary>Live sculpting shows the chunks (each remeshed as the brush passes); otherwise the one combined mesh shows.</summary>
        public void SetLive(bool live)
        {
            if(live&&!HasGrid)BuildAll();
            _live=live;EnsureRoot();
            if(live){foreach(var entry in _chunks)ChunkRenderer(entry.Key).enabled=entry.Value!=null&&entry.Value.vertexCount>0;_combinedRenderer.enabled=false;}
            else
            {
                if(HasGrid){MarkAll();FlushAll();}
                foreach(var r in _chunkRenderers.Values)if(r!=null)Destroy(r.gameObject);_chunkRenderers.Clear();
                _combinedRenderer.enabled=true;
            }
        }

        // ---------- brushes ----------

        SculptStroke _stroke;Dictionary<int,float[]> _saved;
        readonly List<(SculptStroke stroke,Dictionary<int,float[]> before)> _undo=new List<(SculptStroke,Dictionary<int,float[]>)>();
        readonly List<SculptStroke> _redo=new List<SculptStroke>();
        public int UndoCount=>_undo.Count;public int RedoCount=>_redo.Count;public bool Stroking=>_stroke!=null;
        public void BeginStroke(Brush brush,float radius,float strength,int mirror)
        {
            if(!HasGrid)BuildAll();
            _stroke=new SculptStroke{brush=(int)brush,radius=Mathf.Max(radius,_sculpt.Voxel*1.2f),strength=strength,mirror=mirror};_saved=new Dictionary<int,float[]>();
        }
        /// <summary>One brush stamp at a part-local point (Move: delta is the drag since the last stamp; Flatten: the plane is taken
        /// at the first stamp from the surface there). A point on the side a Mirror feature discards is moved to the kept side.</summary>
        public void Stamp(Vector3 centre,Vector3 delta)
        {
            if(_stroke==null)return;
            for(int i=Data.features.Count-1;i>=0;i--)
            {
                var f=Data.features[i];if(!f.enabled||f.kind!="mirror")continue;var n=f.n;float m=n.magnitude;if(m<1e-12f)continue;n/=m;
                float s=Vector3.Dot(centre-f.p,n);if(s<0){centre-=2*s*n;delta-=2*Vector3.Dot(delta,n)*n;}
            }
            if((Brush)_stroke.brush==Brush.Flatten&&_stroke.extra.Count==0)
            {
                float d=_sculpt.Sample(centre);var n=SculptGradient(centre);n=n.sqrMagnitude>1e-12f?n/n.magnitude:Vector3.up;
                var o=centre-n*d; // the surface point under the brush
                _stroke.extra.AddRange(new[]{n.x,n.y,n.z,o.x,o.y,o.z});
            }
            _stroke.points.AddRange(new[]{centre.x,centre.y,centre.z});
            if((Brush)_stroke.brush==Brush.Move)_stroke.extra.AddRange(new[]{delta.x,delta.y,delta.z});
            ApplyStamp(_stroke,_stroke.Count-1,_saved);
        }
        public void EndStroke()
        {
            if(_stroke==null)return;
            if(_stroke.Count>0){Data.strokes.Add(_stroke);_undo.Add((_stroke,_saved));if(_undo.Count>30)_undo.RemoveAt(0);_redo.Clear();_json=null;}
            _stroke=null;_saved=null;
            if(HasOpenings()){RefreshFinal(null);MarkAll();}
            Settle();
        }
        bool HasOpenings(){foreach(var f in Data.features)if(f.enabled&&f.kind=="hollow"&&f.openings.Count>0)return true;return false;}
        public bool Undo()
        {
            if(_undo.Count==0)return false;var last=_undo[_undo.Count-1];_undo.RemoveAt(_undo.Count-1);
            int index=Data.strokes.LastIndexOf(last.stroke);if(index>=0)Data.strokes.RemoveAt(index);
            foreach(var block in last.before)Restore(block.Key,block.Value);
            _redo.Add(last.stroke);_json=null;if(HasOpenings()){RefreshFinal(null);MarkAll();}Settle();return true;
        }
        public bool Redo()
        {
            if(_redo.Count==0)return false;var stroke=_redo[_redo.Count-1];_redo.RemoveAt(_redo.Count-1);
            var saved=new Dictionary<int,float[]>();Replay(stroke,saved);Data.strokes.Add(stroke);_undo.Add((stroke,saved));_json=null;
            if(HasOpenings()){RefreshFinal(null);MarkAll();}Settle();return true;
        }
        /// <summary>Live: the brush's chunks follow in Update; otherwise mesh everything now.</summary>
        void Settle(){if(!_live)FlushAll();}
        void Replay(SculptStroke stroke,Dictionary<int,float[]> saved){for(int i=0;i<stroke.Count;i++)ApplyStamp(stroke,i,saved);}
        Vector3 SculptGradient(Vector3 p)
        {
            float h=_sculpt.Voxel;var g=_sculpt;
            return new Vector3(g.Sample(p+new Vector3(h,0,0))-g.Sample(p-new Vector3(h,0,0)),g.Sample(p+new Vector3(0,h,0))-g.Sample(p-new Vector3(0,h,0)),g.Sample(p+new Vector3(0,0,h))-g.Sample(p-new Vector3(0,0,h)));
        }
        Vector3 Reflect(Vector3 p,int m){var c=Data.mirrorCentre;if((m&1)!=0)p.x=2*c.x-p.x;if((m&2)!=0)p.y=2*c.y-p.y;if((m&4)!=0)p.z=2*c.z-p.z;return p;}
        static Vector3 ReflectDir(Vector3 d,int m){if((m&1)!=0)d.x=-d.x;if((m&2)!=0)d.y=-d.y;if((m&4)!=0)d.z=-d.z;return d;}
        void ApplyStamp(SculptStroke s,int index,Dictionary<int,float[]> saved)
        {
            var brush=(Brush)s.brush;var c=s.Point(index);var delta=brush==Brush.Move&&s.extra.Count>=3*(index+1)?s.Extra(index):Vector3.zero;
            Vector3 pn=Vector3.up,po=c;if(brush==Brush.Flatten&&s.extra.Count>=6){pn=new Vector3(s.extra[0],s.extra[1],s.extra[2]);po=new Vector3(s.extra[3],s.extra[4],s.extra[5]);}
            // Every mirror image: none, then each combination of the stroke's live mirror axes.
            for(int m=0;m<8;m++)
            {
                if((m&~s.mirror)!=0)continue;
                StampOnce(brush,Reflect(c,m),s.radius,s.strength,ReflectDir(delta,m),ReflectDir(pn,m),Reflect(po,m),saved);
            }
        }
        int BlocksX=>(_sculpt.Nx+CS-1)/CS;int BlocksY=>(_sculpt.Ny+CS-1)/CS;
        /// <summary>Keep a copy of a 16³ block of the sculpted field the first time a stroke touches it (for undo).</summary>
        void Keep(Dictionary<int,float[]> saved,int bx,int by,int bz)
        {
            int key=bx+BlocksX*(by+BlocksY*bz);if(saved.ContainsKey(key))return;var g=_sculpt;var copy=new float[CS*CS*CS];
            for(int z=0;z<CS;z++)for(int y=0;y<CS;y++)for(int x=0;x<CS;x++)
            {
                int gx=bx*CS+x,gy=by*CS+y,gz=bz*CS+z;if(gx>=g.Nx||gy>=g.Ny||gz>=g.Nz)continue;copy[x+CS*(y+CS*z)]=g.D[g.I(gx,gy,gz)];
            }
            saved[key]=copy;
        }
        void Restore(int key,float[] copy)
        {
            var g=_sculpt;int bx=key%BlocksX,by=key/BlocksX%BlocksY,bz=key/(BlocksX*BlocksY);
            for(int z=0;z<CS;z++)for(int y=0;y<CS;y++)for(int x=0;x<CS;x++)
            {
                int gx=bx*CS+x,gy=by*CS+y,gz=bz*CS+z;if(gx>=g.Nx||gy>=g.Ny||gz>=g.Nz)continue;g.D[g.I(gx,gy,gz)]=copy[x+CS*(y+CS*z)];
            }
            var lo=g.Pos(bx*CS,by*CS,bz*CS);var region=new Bounds();region.SetMinMax(lo,lo+Vector3.one*(CS*g.Voxel));Touch(region);
        }
        static float MinNeighbour(SdfGrid g,int x,int y,int z)
        {
            float m=float.MaxValue;
            if(x>0)m=Mathf.Min(m,g.D[g.I(x-1,y,z)]);if(x<g.Nx-1)m=Mathf.Min(m,g.D[g.I(x+1,y,z)]);
            if(y>0)m=Mathf.Min(m,g.D[g.I(x,y-1,z)]);if(y<g.Ny-1)m=Mathf.Min(m,g.D[g.I(x,y+1,z)]);
            if(z>0)m=Mathf.Min(m,g.D[g.I(x,y,z-1)]);if(z<g.Nz-1)m=Mathf.Min(m,g.D[g.I(x,y,z+1)]);
            return m;
        }
        static float MaxNeighbour(SdfGrid g,int x,int y,int z)
        {
            float m=float.MinValue;
            if(x>0)m=Mathf.Max(m,g.D[g.I(x-1,y,z)]);if(x<g.Nx-1)m=Mathf.Max(m,g.D[g.I(x+1,y,z)]);
            if(y>0)m=Mathf.Max(m,g.D[g.I(x,y-1,z)]);if(y<g.Ny-1)m=Mathf.Max(m,g.D[g.I(x,y+1,z)]);
            if(z>0)m=Mathf.Max(m,g.D[g.I(x,y,z-1)]);if(z<g.Nz-1)m=Mathf.Max(m,g.D[g.I(x,y,z+1)]);
            return m;
        }
        void StampOnce(Brush brush,Vector3 c,float r,float strength,Vector3 delta,Vector3 pn,Vector3 po,Dictionary<int,float[]> saved)
        {
            var g=_sculpt;float reach=r+delta.magnitude;_focus=c;
            if(!g.Box(c-Vector3.one*reach,c+Vector3.one*reach,out var a,out var b))return;
            if(saved!=null)for(int z=a.z/CS;z<=b.z/CS;z++)for(int y=a.y/CS;y<=b.y/CS;y++)for(int x=a.x/CS;x<=b.x/CS;x++)Keep(saved,x,y,z);
            // Smooth and Move read the field as it was before this stamp.
            float[] old=null;int ox=a.x,oy=a.y,oz=a.z,nx=b.x-a.x+1,ny=b.y-a.y+1,nz=b.z-a.z+1;
            if(brush==Brush.Smooth||brush==Brush.Move)
            {
                old=new float[nx*ny*nz];
                for(int z=0;z<nz;z++)for(int y=0;y<ny;y++)for(int x=0;x<nx;x++)old[x+nx*(y+ny*z)]=g.D[g.I(ox+x,oy+y,oz+z)];
            }
            float Old(int x,int y,int z)
            {
                x=Mathf.Clamp(x,0,g.Nx-1);y=Mathf.Clamp(y,0,g.Ny-1);z=Mathf.Clamp(z,0,g.Nz-1);
                int lx=x-ox,ly=y-oy,lz=z-oz;
                return lx>=0&&ly>=0&&lz>=0&&lx<nx&&ly<ny&&lz<nz?old[lx+nx*(ly+ny*lz)]:g.D[g.I(x,y,z)];
            }
            float OldSample(Vector3 q)
            {
                float gx=(q.x-g.Origin.x)/g.Voxel,gy=(q.y-g.Origin.y)/g.Voxel,gz=(q.z-g.Origin.z)/g.Voxel;
                int x=Mathf.FloorToInt(gx),y=Mathf.FloorToInt(gy),z=Mathf.FloorToInt(gz);float fx=gx-x,fy=gy-y,fz=gz-z;
                float c00=Mathf.Lerp(Old(x,y,z),Old(x+1,y,z),fx),c10=Mathf.Lerp(Old(x,y+1,z),Old(x+1,y+1,z),fx);
                float c01=Mathf.Lerp(Old(x,y,z+1),Old(x+1,y,z+1),fx),c11=Mathf.Lerp(Old(x,y+1,z+1),Old(x+1,y+1,z+1),fx);
                return Mathf.Lerp(Mathf.Lerp(c00,c10,fy),Mathf.Lerp(c01,c11,fy),fz);
            }
            float band=g.Band,voxel=g.Voxel;
            for(int z=a.z;z<=b.z;z++)for(int y=a.y;y<=b.y;y++)for(int x=a.x;x<=b.x;x++)
            {
                var p=g.Pos(x,y,z);float d=(p-c).magnitude;if(d>=r)continue;
                float t=d/r;float w=(1-t*t)*(1-t*t);int i=g.I(x,y,z);float s=g.D[i];
                switch(brush)
                {
                    case Brush.Clay:{float blob=d-r*.6f;s+=(Mathf.Min(s,blob)-s)*strength*w;break;}
                    case Brush.Carve:{float blob=d-r*.6f;s+=(Mathf.Max(s,-blob)-s)*strength*w;break;}
                    case Brush.Inflate:
                    {
                        // HSET-38: the old uniform s -= k lowered every sample in the ball, so after a dozen stamps the empty space
                        // inside the brush crossed zero all at once (a ball of clay and a long remesh). Now only samples near the
                        // surface move; the rest only take the distance through a neighbour, so the front advances step by step.
                        float amount=Mathf.Abs(strength)*Mathf.Max(voxel*.6f,r*.03f)*w;
                        if(strength>=0){if(s<band*.5f)s-=amount;else s=Mathf.Min(s,MinNeighbour(g,x,y,z)+voxel);}
                        else{if(s>-band*.5f)s+=amount;else s=Mathf.Max(s,MaxNeighbour(g,x,y,z)-voxel);}
                        break;
                    }
                    case Brush.Smooth:
                    {
                        float avg=(Old(x-1,y,z)+Old(x+1,y,z)+Old(x,y-1,z)+Old(x,y+1,z)+Old(x,y,z-1)+Old(x,y,z+1))/6f;
                        s+=(avg-s)*Mathf.Clamp01(strength)*w;break;
                    }
                    case Brush.Flatten:{float target=Mathf.Clamp(Vector3.Dot(p-po,pn),-band,band);s+=(target-s)*Mathf.Clamp01(strength)*w*.5f;break;}
                    case Brush.Move:s=OldSample(p-delta*w);break;
                }
                g.D[i]=Mathf.Clamp(s,-band,band);
            }
            Touch(new Bounds(c,Vector3.one*(2*reach)));
        }

        // ---------- exact features ----------

        /// <summary>Add an exact feature on top of the clay (undoable through the workspace history).</summary>
        public void AddFeature(ClayFeature feature)
        {
            if(!HasGrid)BuildAll();
            WorkspaceHistory.Record();Data.features.Add(feature);_json=null;Rebuild();
        }
        /// <summary>A drilled hole: part-local point on the surface, outward normal, diameter and depth (0: through), metres.</summary>
        public void AddHole(Vector3 point,Vector3 normal,float diameter,float depth)
        {
            AddFeature(new ClayFeature{kind="hole",p=point,n=Unit(normal),diameter=diameter,depth=depth});
            AppStatus.Set("Drilled an exact Ø"+Mm(diameter)+(depth>0?" × "+Mm(depth):" through")+" hole in the clay · click its wall to change it");
        }
        public void AddPin(Vector3 point,Vector3 normal,float diameter,float height)
        {
            AddFeature(new ClayFeature{kind="pin",p=point,n=Unit(normal),diameter=diameter,height=height});
            AppStatus.Set("Added an exact Ø"+Mm(diameter)+" × "+Mm(height)+" pin to the clay · click it to change it");
        }
        /// <summary>Hollow the clay to a wall (metres); each given face (part-local point and outward normal) is left open.</summary>
        public bool AddHollow(float thickness,IList<Vector3> points,IList<Vector3> normals)
        {
            if(!HasGrid)BuildAll();
            float max=MaxWall;
            if(thickness>max){AppStatus.Set("Clay walls can be up to "+Mm(max)+" thick at this detail");return false;}
            var feature=new ClayFeature{kind="hollow",thickness=thickness};
            int n=points!=null&&normals!=null?Mathf.Min(points.Count,normals.Count):0;
            for(int i=0;i<n;i++){var u=Unit(normals[i]);feature.openings.AddRange(new[]{points[i].x,points[i].y,points[i].z,u.x,u.y,u.z});}
            AddFeature(feature);
            AppStatus.Set("Hollowed the clay to a "+Mm(thickness)+" wall"+(n==0?", sealed":" with "+n+(n==1?" open face":" open faces"))+" · click the wall to change it");
            return true;
        }
        /// <summary>Make the clay symmetric across a plane (part-local point and normal): the side the normal points to is kept and
        /// copied onto the other. Later strokes on either side land on the kept side, so both stay the same.</summary>
        public void AddMirror(Vector3 point,Vector3 normal)
        {
            AddFeature(new ClayFeature{kind="mirror",p=point,n=Unit(normal)});
            AppStatus.Set("Clay is now symmetric across the plane · sculpt either side; Remove it from the Sculpt bar's Features");
        }
        public void RemoveFeature(int index)
        {
            if(index<0||index>=Data.features.Count)return;WorkspaceHistory.Record();Data.features[index].enabled=false;_json=null;Rebuild();
        }
        /// <summary>The enabled feature whose surface passes through a part-local point (a picked face); -1 when none.</summary>
        public int FeatureAt(Vector3 local)
        {
            if(!HasGrid)return -1;float tol=Mathf.Max(_sculpt.Voxel*.6f,.0003f);
            int i=ClayFeatures.At(Data.features,local,tol);if(i>=0)return i;
            // A hollow's wall: the point lies on the inner surface (the clay shrunk by the wall).
            for(int k=Data.features.Count-1;k>=0;k--)
            {
                var f=Data.features[k];if(!f.enabled||f.kind!="hollow")continue;
                float inner=ClayFeatures.Eval(Data.features,k,local,_sculpt.Sample)+f.thickness;if(Mathf.Abs(inner)<tol)return k;
            }
            return -1;
        }
        /// <summary>Change one value of a feature (metres): diameter, depth (0 through), height, extrude (size of the push or
        /// pull, its direction kept) or thickness.</summary>
        public bool SetValue(int index,string field,float value)
        {
            if(index<0||index>=Data.features.Count)return false;var f=Data.features[index];
            if(!float.IsFinite(value)||value<0||value>10f||value<=0&&field!="depth"){AppStatus.Set(field=="depth"?"Enter a depth of 0 (through) or more":"Enter a size above zero");return false;}
            if(field=="thickness"&&value>MaxWall){AppStatus.Set("Clay walls can be up to "+Mm(MaxWall)+" thick at this detail");return false;}
            WorkspaceHistory.Record();
            switch(field)
            {
                case "diameter":if(f.kind=="profile"&&f.circle.Length==3)f.circle[2]=value*.5f;else f.diameter=value;break;
                case "depth":f.depth=value;break;
                case "height":f.height=value;break;
                case "extrude":f.extrude=(f.extrude<0?-1:1)*value;break;
                case "thickness":f.thickness=value;break;
                default:return false;
            }
            _json=null;Rebuild();return true;
        }
        /// <summary>A feature's size changed: lay the features on again and remesh.</summary>
        public void Rebuild()
        {
            if(!HasGrid){BuildAll();return;}
            _json=null;_final=null;RefreshFinal(null);MarkAll();FlushAll();
        }
        /// <summary>Thickest wall the clay can hollow at this detail (the field is only kept this far inside the surface).</summary>
        public float MaxWall=>HasGrid?_sculpt.Band-_sculpt.Voxel*1.5f:0;
        static Vector3 Unit(Vector3 v){float m=v.magnitude;return m>1e-12f?v/m:Vector3.up;}
        static string Mm(float metres)=>UnitsUtil.Format(metres*1000f,"mm");
    }
}
