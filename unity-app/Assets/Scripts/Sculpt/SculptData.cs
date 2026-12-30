using System;
using System.Collections.Generic;
using UnityEngine;

namespace ParametricVR.Sculpt
{
    /// <summary>Clay brushes (names after Shapelab's and Substance 3D Modeler's): Clay builds up, Carve digs, Smooth relaxes,
    /// Move drags, Flatten presses toward a plane, Inflate swells the surface.</summary>
    public enum Brush{Clay=0,Carve=1,Smooth=2,Move=3,Flatten=4,Inflate=5}

    /// <summary>One brush stroke in the part's frame (metres). Replayed in order on the shape below it, so changing that shape's
    /// CAD sizes re-sculpts the same strokes onto it.</summary>
    [Serializable] public class SculptStroke
    {
        public int brush;public float radius,strength;
        /// <summary>Live mirror at the time of the stroke: bit 1 X, 2 Y, 4 Z (about the clay's mirror centre).</summary>
        public int mirror;
        /// <summary>x, y, z of each brush stamp.</summary>
        public List<float> points=new List<float>();
        /// <summary>Move: dx, dy, dz for each stamp. Flatten: the plane (nx, ny, nz, ox, oy, oz) once.</summary>
        public List<float> extra=new List<float>();
        public int Count=>points.Count/3;
        public Vector3 Point(int i)=>new Vector3(points[3*i],points[3*i+1],points[3*i+2]);
        public Vector3 Extra(int i)=>new Vector3(extra[3*i],extra[3*i+1],extra[3*i+2]);
    }

    /// <summary>An exact feature laid on the clay after the sculpting (like a Substance Modeler primitive or a ZBrush live boolean):
    /// evaluated as maths each time, so a hole stays exactly round and its sizes stay editable. Part frame, metres.</summary>
    [Serializable] public class ClayFeature
    {
        /// <summary>hole, pin, profile, mirror or hollow.</summary>
        public string kind;public bool enabled=true;
        /// <summary>Point on the surface and its outward normal (profile: plane origin and normal; mirror: plane point and normal).</summary>
        public Vector3 p,n;
        /// <summary>Profile plane axes (u, v) in the part frame.</summary>
        public Vector3 u,v;
        /// <summary>Hole / pin diameter and hole depth (0 = through), pin height; hollow wall thickness. Metres.</summary>
        public float diameter,depth,height,thickness;
        /// <summary>Profile: signed depth (+ out of the plane, - into it); cutOut keeps a + depth a cut.</summary>
        public float extrude;public bool cutOut;
        /// <summary>Profile: a circle (centre u, v and radius in circle) or a polygon (u, v pairs).</summary>
        public float[] circle=new float[0];public List<float> outline=new List<float>();
        /// <summary>Hollow: open where picked (px, py, pz, nx, ny, nz per opening; the wall beyond each plane is removed).</summary>
        public List<float> openings=new List<float>();
        public string Title=>kind=="hole"?"Hole":kind=="pin"?"Pin":kind=="profile"?(extrude<0||cutOut?"Sketch cut":"Sketch shape"):kind=="mirror"?"Mirror":"Hollow";
    }

    [Serializable] public class SculptData
    {
        public int version=1;
        /// <summary>Grid detail: samples along the padded part's longest side.</summary>
        public int cells=96;
        /// <summary>Centre the live mirror reflects about (part frame).</summary>
        public Vector3 mirrorCentre;
        /// <summary>The shape the clay started from (CAD tessellation at the time), so the strokes can be replayed.</summary>
        public Core.MeshData baseMesh=new Core.MeshData();
        public List<SculptStroke> strokes=new List<SculptStroke>();
        public List<ClayFeature> features=new List<ClayFeature>();
    }

    /// <summary>Signed distance of the exact clay features, composed in order over the sculpted field.</summary>
    public static class ClayFeatures
    {
        public static bool Any(List<ClayFeature> features){foreach(var f in features)if(f.enabled)return true;return false;}
        /// <summary>The finished clay's distance at p: the sculpted field (sample) with every enabled feature applied in order.</summary>
        public static float Eval(List<ClayFeature> features,int count,Vector3 p,Func<Vector3,float> sample)
        {
            if(count==0)return sample(p);
            var f=features[count-1];
            if(!f.enabled)return Eval(features,count-1,p,sample);
            switch(f.kind)
            {
                case "mirror":
                {
                    // Keep the side the normal points to and copy it onto the other side.
                    var n=f.n;float nm=n.magnitude;if(nm<1e-12f)return Eval(features,count-1,p,sample);n/=nm;float s=Vector3.Dot(p-f.p,n);
                    return Eval(features,count-1,s<0?p-2*s*n:p,sample);
                }
                case "hollow":
                {
                    // The void is the clay shrunk by the wall. Each open face carries the void's cross-section just under that
                    // face straight out through it (a CAD shell's open face): the side walls run right up to the old face.
                    float t=f.thickness,d=Eval(features,count-1,p,sample),hole=d+t;
                    for(int k=0;k+5<f.openings.Count;k+=6)
                    {
                        var o=new Vector3(f.openings[k],f.openings[k+1],f.openings[k+2]);var on=new Vector3(f.openings[k+3],f.openings[k+4],f.openings[k+5]);
                        float m=on.magnitude;if(m<1e-12f)continue;on/=m;
                        float h=Vector3.Dot(p-o,on),h0=-t*1.05f;
                        if(h>h0)hole=Mathf.Min(hole,Eval(features,count-1,p-on*(h-h0),sample)+t);
                    }
                    return Mathf.Max(d,-hole);
                }
                case "hole":return Mathf.Max(Eval(features,count-1,p,sample),-Hole(f,p));
                case "pin":return Mathf.Min(Eval(features,count-1,p,sample),Pin(f,p));
                case "profile":
                {
                    float d=Eval(features,count-1,p,sample),prism=Prism(f,p);
                    return f.extrude>0&&!f.cutOut?Mathf.Min(d,prism):Mathf.Max(d,-prism);
                }
            }
            return Eval(features,count-1,p,sample);
        }
        /// <summary>A drilled hole: from just outside the surface along -n, depth deep (0: through everything).</summary>
        public static float Hole(ClayFeature f,Vector3 p)
        {
            var a=-f.n.normalized;var q=p-f.p;float h=Vector3.Dot(q,a);float radial=(q-a*h).magnitude-f.diameter*.5f;
            float start=-Mathf.Max(f.diameter,.002f),end=f.depth>0?f.depth:10f;
            return Mathf.Max(radial,Mathf.Max(h-end,start-h));
        }
        /// <summary>A pin standing out of the surface along n, sunk a little into it so it joins.</summary>
        public static float Pin(ClayFeature f,Vector3 p)
        {
            var a=f.n.normalized;var q=p-f.p;float h=Vector3.Dot(q,a);float radial=(q-a*h).magnitude-f.diameter*.5f;
            float sink=Mathf.Max(f.diameter*.5f,.002f);
            return Mathf.Max(radial,Mathf.Max(h-f.height,-sink-h));
        }
        /// <summary>The sketched shape pulled along the plane normal over the signed depth (just past the plane on the far side, so a
        /// cut starts outside the surface and an extrusion starts inside it).</summary>
        public static float Prism(ClayFeature f,Vector3 p)
        {
            var q=p-f.p;float h=Vector3.Dot(q,f.n.normalized);float pu=Vector3.Dot(q,f.u),pv=Vector3.Dot(q,f.v);
            float flat=f.circle.Length==3?new Vector2(pu-f.circle[0],pv-f.circle[1]).magnitude-f.circle[2]:Polygon(f.outline,pu,pv);
            const float lead=.0005f;float lo,hi;
            if(f.extrude>0&&!f.cutOut){lo=-lead;hi=f.extrude;}else if(f.extrude>0){lo=0;hi=f.extrude;}else{lo=f.extrude;hi=lead;}
            return Mathf.Max(flat,Mathf.Max(lo-h,h-hi));
        }
        /// <summary>Signed distance to a simple polygon (u, v pairs), negative inside (Inigo Quilez's polygon distance).</summary>
        public static float Polygon(List<float> uv,float px,float py)
        {
            int n=uv.Count/2;if(n<3)return 1;
            float dx=px-uv[0],dy=py-uv[1];float d=dx*dx+dy*dy;float s=1;
            for(int i=0,j=n-1;i<n;j=i,i++)
            {
                float ex=uv[2*j]-uv[2*i],ey=uv[2*j+1]-uv[2*i+1],wx=px-uv[2*i],wy=py-uv[2*i+1];
                float t=Mathf.Clamp01((wx*ex+wy*ey)/Mathf.Max(1e-12f,ex*ex+ey*ey));float bx=wx-ex*t,by=wy-ey*t;d=Mathf.Min(d,bx*bx+by*by);
                bool c1=py>=uv[2*i+1],c2=py<uv[2*j+1],c3=ex*wy>ey*wx;
                if((c1&&c2&&c3)||(!c1&&!c2&&!c3))s=-s;
            }
            return s*Mathf.Sqrt(d);
        }
        /// <summary>The feature whose own surface passes through p (within tol), newest first; -1 when none.</summary>
        public static int At(List<ClayFeature> features,Vector3 p,float tol)
        {
            for(int i=features.Count-1;i>=0;i--)
            {
                var f=features[i];if(!f.enabled)continue;
                float d=f.kind=="hole"?Hole(f,p):f.kind=="pin"?Pin(f,p):f.kind=="profile"?Prism(f,p):float.MaxValue;
                if(Mathf.Abs(d)<tol)return i;
            }
            return -1;
        }
    }
}
