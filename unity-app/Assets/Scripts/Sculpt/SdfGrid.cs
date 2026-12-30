using System;
using System.Collections.Generic;
using UnityEngine;

namespace ParametricVR.Sculpt
{
    /// <summary>
    /// Clay as a signed distance field on a regular grid in the part's own frame (metres): negative inside, positive outside,
    /// clamped to ±<see cref="Band"/>. This is how Substance 3D Modeler (and Medium before it) store clay, and it lets exact CAD
    /// shapes (holes, pins, sketched prisms) be laid on top as maths rather than mesh booleans, so they stay precise.
    /// </summary>
    public sealed class SdfGrid
    {
        public const float BandVoxels=8f;
        public readonly int Nx,Ny,Nz;public readonly float Voxel;public readonly Vector3 Origin;public readonly float Band;
        public readonly float[] D;
        public SdfGrid(int nx,int ny,int nz,float voxel,Vector3 origin)
        {
            Nx=nx;Ny=ny;Nz=nz;Voxel=voxel;Origin=origin;Band=voxel*BandVoxels;D=new float[nx*ny*nz];
            for(int i=0;i<D.Length;i++)D[i]=Band;
        }
        public SdfGrid Clone(){var g=new SdfGrid(Nx,Ny,Nz,Voxel,Origin);Array.Copy(D,g.D,D.Length);return g;}
        public void CopyFrom(SdfGrid other){Array.Copy(other.D,D,D.Length);}
        public int I(int x,int y,int z)=>x+Nx*(y+Ny*z);
        public Vector3 Pos(int x,int y,int z)=>new Vector3(Origin.x+x*Voxel,Origin.y+y*Voxel,Origin.z+z*Voxel);
        public Bounds Bounds=>new Bounds(Origin+new Vector3(Nx-1,Ny-1,Nz-1)*(Voxel*.5f),new Vector3(Nx-1,Ny-1,Nz-1)*Voxel);

        /// <summary>Trilinear value at a part-local point; outside the grid counts as empty space.</summary>
        public float Sample(Vector3 p)=>Sample(D,p);
        public float Sample(float[] field,Vector3 p)
        {
            float gx=(p.x-Origin.x)/Voxel,gy=(p.y-Origin.y)/Voxel,gz=(p.z-Origin.z)/Voxel;
            if(gx<0||gy<0||gz<0||gx>Nx-1||gy>Ny-1||gz>Nz-1)return Band;
            int x=Mathf.Min((int)gx,Nx-2),y=Mathf.Min((int)gy,Ny-2),z=Mathf.Min((int)gz,Nz-2);
            float fx=gx-x,fy=gy-y,fz=gz-z;int i=I(x,y,z),sy=Nx,sz=Nx*Ny;
            float c00=field[i]+(field[i+1]-field[i])*fx,c10=field[i+sy]+(field[i+sy+1]-field[i+sy])*fx;
            float c01=field[i+sz]+(field[i+sz+1]-field[i+sz])*fx,c11=field[i+sz+sy]+(field[i+sz+sy+1]-field[i+sz+sy])*fx;
            float c0=c00+(c10-c00)*fy,c1=c01+(c11-c01)*fy;return c0+(c1-c0)*fz;
        }
        /// <summary>Index box of the cells within <paramref name="radius"/> of a point, clipped to the grid. False when outside.</summary>
        public bool Box(Vector3 lo,Vector3 hi,out Vector3Int a,out Vector3Int b)
        {
            a=new Vector3Int(Mathf.Max(0,Mathf.FloorToInt((lo.x-Origin.x)/Voxel)),Mathf.Max(0,Mathf.FloorToInt((lo.y-Origin.y)/Voxel)),Mathf.Max(0,Mathf.FloorToInt((lo.z-Origin.z)/Voxel)));
            b=new Vector3Int(Mathf.Min(Nx-1,Mathf.CeilToInt((hi.x-Origin.x)/Voxel)),Mathf.Min(Ny-1,Mathf.CeilToInt((hi.y-Origin.y)/Voxel)),Mathf.Min(Nz-1,Mathf.CeilToInt((hi.z-Origin.z)/Voxel)));
            return a.x<=b.x&&a.y<=b.y&&a.z<=b.z;
        }

        /// <summary>The grid for a closed mesh (part-local metres): the longest side of the padded box gets
        /// <paramref name="cells"/> samples; the padding (a quarter of the part, at least ten samples) leaves room to add clay.</summary>
        public static SdfGrid FromMesh(Vector3[] verts,int[] tris,int cells)
        {
            if(verts==null||tris==null||verts.Length<3||tris.Length<3)return null;
            var lo=verts[0];var hi=verts[0];foreach(var v in verts){lo=Vector3.Min(lo,v);hi=Vector3.Max(hi,v);}
            var size=hi-lo;float longest=Mathf.Max(size.x,Mathf.Max(size.y,size.z));if(longest<1e-5f)return null;
            float voxel=Mathf.Max(.00025f,longest*1.5f/cells);float margin=Margin(longest,voxel);
            var origin=lo-Vector3.one*margin;var span=size+Vector3.one*(2*margin);
            var g=new SdfGrid(Mathf.CeilToInt(span.x/voxel)+1,Mathf.CeilToInt(span.y/voxel)+1,Mathf.CeilToInt(span.z/voxel)+1,voxel,origin);
            g.Fill(verts,tris);return g;
        }

        /// <summary>Room left round the part to add clay: a quarter of the part, at least ten samples and at most 24, so a fine grid
        /// for thin walls does not spend its samples on empty space. For the default 96 cells this is the old quarter.</summary>
        static float Margin(float longest,float voxel)=>Mathf.Max(voxel*10f,Mathf.Min(longest*.25f,voxel*24f));
        /// <summary>The most samples a clay grid may have (about 32 MB a field; the clay keeps two or three).</summary>
        public const long MaxSamples=8_000_000;
        /// <summary>Columns of the last conversion whose crossings did not pair up (taken from a neighbour), for checks.</summary>
        public static int OddColumns;
        public static long SamplesFor(Vector3 size,int cells)
        {
            float longest=Mathf.Max(size.x,Mathf.Max(size.y,size.z));if(longest<1e-5f)return 0;
            float voxel=Mathf.Max(.00025f,longest*1.5f/cells);float margin=Margin(longest,voxel);
            return (long)(Mathf.CeilToInt((size.x+2*margin)/voxel)+1)*(Mathf.CeilToInt((size.y+2*margin)/voxel)+1)*(Mathf.CeilToInt((size.z+2*margin)/voxel)+1);
        }
        /// <summary>The grid size for a shape: fine enough that its thinnest wall holds at least 1.5 samples across (so no wall
        /// falls between samples and vanishes), never coarser than <paramref name="baseCells"/>, within <see cref="MaxSamples"/>.
        /// <paramref name="thinnest"/> is the thinnest wall found (metres, infinity if none) and <paramref name="voxel"/> the
        /// sample spacing chosen.</summary>
        public static int CellsFor(Vector3[] verts,int[] tris,int baseCells,out float thinnest,out float voxel)
        {
            thinnest=ThinnestWall(verts,tris);var lo=verts[0];var hi=verts[0];foreach(var v in verts){lo=Vector3.Min(lo,v);hi=Vector3.Max(hi,v);}
            var size=hi-lo;float longest=Mathf.Max(size.x,Mathf.Max(size.y,size.z));
            int cells=baseCells;
            if(!float.IsInfinity(thinnest)&&longest>1e-5f)cells=Mathf.Max(baseCells,Mathf.CeilToInt(longest*1.5f/(thinnest/1.5f)));
            while(cells>baseCells&&SamplesFor(size,cells)>MaxSamples)cells=Mathf.Max(baseCells,(int)(cells*.97f));
            voxel=Mathf.Max(.00025f,longest*1.5f/cells);return cells;
        }
        /// <summary>The thinnest wall of a closed mesh: from sampled triangles, a ray straight in from the face to the next surface
        /// (Moller-Trumbore against every triangle). Infinity when nothing is found.</summary>
        public static float ThinnestWall(Vector3[] verts,int[] tris)
        {
            int count=tris.Length/3;if(count==0)return float.PositiveInfinity;
            // Which way the winding faces: positive enclosed volume means cross(b-a, c-a) points out.
            double volume=0;for(int t=0;t<count;t++){var a=verts[tris[3*t]];var b=verts[tris[3*t+1]];var c=verts[tris[3*t+2]];volume+=Vector3.Dot(a,Vector3.Cross(b,c));}
            float outward=volume>=0?1:-1;
            int samples=Mathf.Clamp((int)(4_000_000L/Mathf.Max(1,count)),32,512);int step=Mathf.Max(1,count/samples);
            float best=float.PositiveInfinity;
            for(int s=0;s<count;s+=step)
            {
                var a=verts[tris[3*s]];var b=verts[tris[3*s+1]];var c=verts[tris[3*s+2]];var n=Vector3.Cross(b-a,c-a)*outward;
                if(n.sqrMagnitude<1e-18f)continue;n.Normalize();
                var origin=(a+b+c)/3f;var dir=-n;
                for(int t=0;t<count;t++)
                {
                    if(t==s)continue;
                    var p0=verts[tris[3*t]];var e1=verts[tris[3*t+1]]-p0;var e2=verts[tris[3*t+2]]-p0;
                    var h=Vector3.Cross(dir,e2);float det=Vector3.Dot(e1,h);if(det>-1e-12f&&det<1e-12f)continue;
                    float inv=1f/det;var q=origin-p0;float u=Vector3.Dot(q,h)*inv;if(u<0||u>1)continue;
                    var r=Vector3.Cross(q,e1);float v=Vector3.Dot(dir,r)*inv;if(v<0||u+v>1)continue;
                    float d=Vector3.Dot(e2,r)*inv;if(d>1e-6f&&d<best)best=d; // skip the face itself and faces in its plane
                }
            }
            return best;
        }

        /// <summary>Distances near each triangle (exact within 1.5 samples), carried out to the band by a chamfer pass, signed by
        /// counting surface crossings along each Z column (a closed mesh is inside where the count below is odd).</summary>
        void Fill(Vector3[] verts,int[] tris)
        {
            var u=D;float near=Voxel*1.5f;
            for(int t=0;t+2<tris.Length;t+=3)
            {
                var a=verts[tris[t]];var b=verts[tris[t+1]];var c=verts[tris[t+2]];
                var lo=Vector3.Min(a,Vector3.Min(b,c))-Vector3.one*near;var hi=Vector3.Max(a,Vector3.Max(b,c))+Vector3.one*near;
                if(!Box(lo,hi,out var i0,out var i1))continue;
                for(int z=i0.z;z<=i1.z;z++)for(int y=i0.y;y<=i1.y;y++)for(int x=i0.x;x<=i1.x;x++)
                {
                    float d=(ClosestOnTriangle(Pos(x,y,z),a,b,c)-Pos(x,y,z)).magnitude;int i=I(x,y,z);if(d<u[i])u[i]=d;
                }
            }
            Chamfer(u);
            // Sign: crossings of each column (x, y) with the surface, the column nudged off any vertex or edge.
            var hits=new List<float>[Nx*Ny];const float nudgeX=1.37e-7f,nudgeY=2.71e-7f;
            for(int t=0;t+2<tris.Length;t+=3)
            {
                var a=verts[tris[t]];var b=verts[tris[t+1]];var c=verts[tris[t+2]];
                // A face along the column (the walls and the open rim of a hollow box) is never crossed by it, but rounding gives
                // its projection a sliver of area that can count a false crossing and fill the rest of the column (HSET-36 flange).
                var normal=Vector3.Cross(b-a,c-a);if(Mathf.Abs(normal.z)<=1e-5f*normal.magnitude)continue;
                var lo=Vector3.Min(a,Vector3.Min(b,c));var hi=Vector3.Max(a,Vector3.Max(b,c));
                int x0=Mathf.Max(0,Mathf.CeilToInt((lo.x-Origin.x)/Voxel)),x1=Mathf.Min(Nx-1,Mathf.FloorToInt((hi.x-Origin.x)/Voxel));
                int y0=Mathf.Max(0,Mathf.CeilToInt((lo.y-Origin.y)/Voxel)),y1=Mathf.Min(Ny-1,Mathf.FloorToInt((hi.y-Origin.y)/Voxel));
                for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
                {
                    double px=Origin.x+x*Voxel+nudgeX,py=Origin.y+y*Voxel+nudgeY;
                    double d1=(b.x-a.x)*(py-a.y)-(b.y-a.y)*(px-a.x),d2=(c.x-b.x)*(py-b.y)-(c.y-b.y)*(px-b.x),d3=(a.x-c.x)*(py-c.y)-(a.y-c.y)*(px-c.x);
                    if(!((d1>0&&d2>0&&d3>0)||(d1<0&&d2<0&&d3<0)))continue;
                    double area=d1+d2+d3;if(Math.Abs(area)<1e-30)continue;
                    float hz=(float)((d2*a.z+d3*b.z+d1*c.z)/area); // barycentric weights: d2 for a, d3 for b, d1 for c
                    (hits[x+Nx*y]??=new List<float>()).Add(hz);
                }
            }
            // A closed surface is crossed an even number of times. A column with an odd count (a ray through a crack or a
            // vertex the nudge did not clear) takes its inside from the nearest good column instead of filling to the grid's end.
            var odd=new List<int>();
            for(int y=0;y<Ny;y++)for(int x=0;x<Nx;x++)
            {
                var column=hits[x+Nx*y];if(column==null)continue;
                if((column.Count&1)==1){odd.Add(x+Nx*y);continue;}
                column.Sort();int k=0;
                for(int z=0;z<Nz;z++)
                {
                    float pz=Origin.z+z*Voxel;while(k<column.Count&&column[k]<pz)k++;
                    if((k&1)==1){int i=I(x,y,z);u[i]=-u[i];}
                }
            }
            OddColumns=odd.Count;
            foreach(int key in odd)
            {
                int x=key%Nx,y=key/Nx,src=-1;
                for(int r=1;r<=3&&src<0;r++)
                    for(int dy=-r;dy<=r&&src<0;dy++)for(int dx=-r;dx<=r&&src<0;dx++)
                    {
                        int qx=x+dx,qy=y+dy;if(qx<0||qy<0||qx>=Nx||qy>=Ny)continue;
                        var other=hits[qx+Nx*qy];if(other==null||(other.Count&1)==0)src=qx+Nx*qy;
                    }
                if(src<0)continue;int sx=src%Nx,sy=src/Nx;
                for(int z=0;z<Nz;z++){int i=I(x,y,z);if(u[I(sx,sy,z)]<0)u[i]=-Mathf.Abs(u[i]);}
            }
        }
        /// <summary>Two-pass 3-D chamfer distance (weights 1, √2, √3 samples) from the exact near-surface values out to the band.</summary>
        void Chamfer(float[] u)
        {
            float w1=Voxel,w2=Voxel*1.4142f,w3=Voxel*1.7321f;
            for(int pass=0;pass<2;pass++)
            {
                int s=pass==0?1:-1;
                int zs=pass==0?0:Nz-1,ze=pass==0?Nz:-1,ys=pass==0?0:Ny-1,ye=pass==0?Ny:-1,xs=pass==0?0:Nx-1,xe=pass==0?Nx:-1;
                for(int z=zs;z!=ze;z+=s)for(int y=ys;y!=ye;y+=s)for(int x=xs;x!=xe;x+=s)
                {
                    int i=I(x,y,z);float best=u[i];
                    for(int dz=-1;dz<=0;dz++)for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)
                    {
                        if(dz==0&&(dy>0||dy==0&&dx>=0))continue; // only neighbours already visited in this sweep
                        int qx=x+dx*s,qy=y+dy*s,qz=z+dz*s;if(qx<0||qy<0||qz<0||qx>=Nx||qy>=Ny||qz>=Nz)continue;
                        int m=Mathf.Abs(dx)+Mathf.Abs(dy)+Mathf.Abs(dz);float c=u[I(qx,qy,qz)]+(m==1?w1:m==2?w2:w3);if(c<best)best=c;
                    }
                    u[i]=Mathf.Min(best,Band);
                }
            }
        }
        /// <summary>Closest point on triangle abc to p (Ericson, Real-Time Collision Detection 5.1.5).</summary>
        public static Vector3 ClosestOnTriangle(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
        {
            Vector3 ab=b-a,ac=c-a,ap=p-a;float d1=Vector3.Dot(ab,ap),d2=Vector3.Dot(ac,ap);if(d1<=0&&d2<=0)return a;
            Vector3 bp=p-b;float d3=Vector3.Dot(ab,bp),d4=Vector3.Dot(ac,bp);if(d3>=0&&d4<=d3)return b;
            float vc=d1*d4-d3*d2;if(vc<=0&&d1>=0&&d3<=0){float v=d1/(d1-d3);return a+v*ab;}
            Vector3 cp=p-c;float d5=Vector3.Dot(ab,cp),d6=Vector3.Dot(ac,cp);if(d6>=0&&d5<=d6)return c;
            float vb=d5*d2-d1*d6;if(vb<=0&&d2>=0&&d6<=0){float w=d2/(d2-d6);return a+w*ac;}
            float va=d3*d6-d5*d4;if(va<=0&&(d4-d3)>=0&&(d5-d6)>=0){float w=(d4-d3)/((d4-d3)+(d5-d6));return b+w*(c-b);}
            float denom=1f/(va+vb+vc);float vv=vb*denom,ww=vc*denom;return a+ab*vv+ac*ww;
        }
    }
}
