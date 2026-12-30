using System.Collections.Generic;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Wall thicknesses around a sketched rectangular cut, and setting them (owner, 2026-12-13: "make a cut, but then set the
    /// thickness of each wall to be equal to eachother, and set the dimension to a specific number", e.g. a square or
    /// rectangular pipe). A wall is the distance from an edge of the cut rectangle to the part's outside along the sketch's own
    /// x and y directions, measured over the depth the cut reaches. Equal walls resize the rectangle and move it to the middle
    /// so all four walls are the given thickness; one wall can also be set on its own, keeping the opposite one.
    /// <para>Sketch frame as the CAD runtime builds it (cad_ops_runtime.sketch_plane): origin (x, y, z) mm, z along the
    /// normal (nx, ny, nz), x along (xx, xy, xz) made perpendicular to it, y = z × x; the rectangle is centred on the origin,
    /// width along x, length along y. Part-local Unity metres map to the CAD frame as (-x, -z, y) × 1000.</para>
    /// </summary>
    public static class CutWalls
    {
        public const int Left=0,Right=1,Bottom=2,Top=3;
        public static readonly string[] Names={"left","right","bottom","top"};

        public struct Frame{public Vector3 origin,x,y,n;public float width,length,depth;public float uMin,uMax,vMin,vMax;}

        static Vector3 ToCad(Vector3 local)=>new Vector3(-local.x,-local.z,local.y)*1000f;
        static float Value(ParametricModel model,string name)=>(float)(model.Params.Get(name)?.value??0);

        /// <summary>A rectangular sketched cut (a profile feature pushed into the part).</summary>
        public static bool Applies(ParametricModel model,string prefix)
        {
            if(model==null||string.IsNullOrEmpty(prefix))return false;
            foreach(var f in new[]{"width","length","extrude","x","y","z","nx","ny","nz"})if(model.Params.Get(prefix+f)==null)return false;
            return Value(model,prefix+"extrude")<0;
        }

        /// <summary>The cut's sketch frame and the part's extent around it (mm, in the sketch's x / y).</summary>
        public static bool Measure(ParametricModel model,string prefix,out Frame frame)
        {
            frame=default;if(!Applies(model,prefix))return false;
            var mesh=model.GeometryMesh();if(mesh==null||mesh.vertexCount<4)return false;
            var n=new Vector3(Value(model,prefix+"nx"),Value(model,prefix+"ny"),Value(model,prefix+"nz"));if(n.sqrMagnitude<1e-12f)return false;n.Normalize();
            var x=model.Params.Get(prefix+"xx")!=null?new Vector3(Value(model,prefix+"xx"),Value(model,prefix+"xy"),Value(model,prefix+"xz")):Vector3.right;
            x-=n*Vector3.Dot(x,n);
            if(x.sqrMagnitude<1e-12f)x=Vector3.Cross(Mathf.Abs(n.z)<.9f?Vector3.forward:Vector3.right,n);
            x.Normalize();var y=Vector3.Cross(n,x);
            var origin=new Vector3(Value(model,prefix+"x"),Value(model,prefix+"y"),Value(model,prefix+"z"));
            float depth=Mathf.Abs(Value(model,prefix+"extrude"));
            frame=new Frame{origin=origin,x=x,y=y,n=n,width=Value(model,prefix+"width"),length=Value(model,prefix+"length"),depth=depth};
            // The part's outside over the depth the cut reaches (all of it if nothing lies there).
            var verts=mesh.vertices;bool any=false;
            for(int pass=0;pass<2&&!any;pass++)
            {
                float uMin=float.MaxValue,uMax=float.MinValue,vMin=float.MaxValue,vMax=float.MinValue;
                foreach(var local in verts)
                {
                    var d=ToCad(local)-origin;float h=Vector3.Dot(d,n);
                    if(pass==0&&(h>.05f||h<-depth-.05f))continue;
                    float u=Vector3.Dot(d,x),v=Vector3.Dot(d,y);
                    uMin=Mathf.Min(uMin,u);uMax=Mathf.Max(uMax,u);vMin=Mathf.Min(vMin,v);vMax=Mathf.Max(vMax,v);any=true;
                }
                if(any){frame.uMin=uMin;frame.uMax=uMax;frame.vMin=vMin;frame.vMax=vMax;}
            }
            return any;
        }

        /// <summary>The four walls (left, right, bottom, top) in mm.</summary>
        public static float[] Walls(Frame f)=>new[]{-f.width/2-f.uMin,f.uMax-f.width/2,-f.length/2-f.vMin,f.vMax-f.length/2};

        /// <summary>Short text for the bar: "Walls 3 · 3 · 2.5 · 2.5 mm" (left, right, bottom, top).</summary>
        public static string Describe(ParametricModel model,string prefix)
        {
            if(!Measure(model,prefix,out var f))return null;var w=Walls(f);
            bool equal=Mathf.Abs(w[0]-w[1])<.01f&&Mathf.Abs(w[0]-w[2])<.01f&&Mathf.Abs(w[0]-w[3])<.01f;
            return equal?"Walls all "+UnitsUtil.Format(w[0],"mm"):"Walls "+UnitsUtil.Format(w[0],"mm")+" · "+UnitsUtil.Format(w[1],"mm")+" · "+UnitsUtil.Format(w[2],"mm")+" · "+UnitsUtil.Format(w[3],"mm");
        }

        /// <summary>Every wall the same thickness (mm): the cut is resized and centred.</summary>
        public static bool SetEqual(ParametricModel model,string prefix,float wallMm,out string message)
        {
            if(!Measure(model,prefix,out var f)){message="This is not a rectangular cut";return false;}
            return Apply(model,prefix,f,f.uMin+wallMm,f.uMax-wallMm,f.vMin+wallMm,f.vMax-wallMm,out message,"All walls "+UnitsUtil.Format(wallMm,"mm"));
        }

        /// <summary>One wall (Left, Right, Bottom or Top) to a thickness (mm), keeping the opposite wall.</summary>
        public static bool SetOne(ParametricModel model,string prefix,int wall,float wallMm,out string message)
        {
            if(!Measure(model,prefix,out var f)){message="This is not a rectangular cut";return false;}
            float u0=-f.width/2,u1=f.width/2,v0=-f.length/2,v1=f.length/2;
            if(wall==Left)u0=f.uMin+wallMm;else if(wall==Right)u1=f.uMax-wallMm;else if(wall==Bottom)v0=f.vMin+wallMm;else v1=f.vMax-wallMm;
            return Apply(model,prefix,f,u0,u1,v0,v1,out message,char.ToUpper(Names[wall][0])+Names[wall].Substring(1)+" wall "+UnitsUtil.Format(wallMm,"mm"));
        }

        /// <summary>A hole, slot, pin or sketched shape: anything placed by a point and a direction.</summary>
        public static bool CanCentre(ParametricModel model,string prefix)
        {
            if(model==null||string.IsNullOrEmpty(prefix))return false;
            foreach(var f in new[]{"x","y","z","nx","ny","nz"})if(model.Params.Get(prefix+f)==null)return false;
            return true;
        }

        /// <summary>Centre a hole, slot, pin or sketched shape on the face it sits on (owner, Quest 2026-12-14: "I really had a
        /// hard time getting a hole I was trying to add to be centered"): its point moves to the middle of the part's outline in
        /// the feature's plane, both ways across it.</summary>
        public static bool CentreOnFace(ParametricModel model,string prefix,out string message)
        {
            message="Nothing to centre";if(!CanCentre(model,prefix))return false;
            if(model.IsLocked){message=model.DisplayName+" is locked · unlock it first";return false;}
            var mesh=model.GeometryMesh();if(mesh==null||mesh.vertexCount<3){message="The part has no shape yet";return false;}
            var n=new Vector3(Value(model,prefix+"nx"),Value(model,prefix+"ny"),Value(model,prefix+"nz"));if(n.sqrMagnitude<1e-12f)return false;n.Normalize();
            var origin=new Vector3(Value(model,prefix+"x"),Value(model,prefix+"y"),Value(model,prefix+"z"));
            var x=Vector3.Cross(Mathf.Abs(n.z)<.9f?Vector3.forward:Vector3.right,n).normalized;var y=Vector3.Cross(n,x);
            float uMin=float.MaxValue,uMax=float.MinValue,vMin=float.MaxValue,vMax=float.MinValue;bool any=false;
            foreach(var local in mesh.vertices)
            {
                var d=ToCad(local)-origin;if(Mathf.Abs(Vector3.Dot(d,n))>.05f)continue;
                float u=Vector3.Dot(d,x),v=Vector3.Dot(d,y);uMin=Mathf.Min(uMin,u);uMax=Mathf.Max(uMax,u);vMin=Mathf.Min(vMin,v);vMax=Mathf.Max(vMax,v);any=true;
            }
            if(!any){message="The face it sits on was not found";return false;}
            var centre=origin+x*((uMin+uMax)/2)+y*((vMin+vMax)/2);
            if((centre-origin).sqrMagnitude<1e-6f){message="Already centred on the face";return true;}
            float R(float mm)=>Mathf.Round(mm*1000f)/1000f;
            WorkspaceHistory.Record();
            foreach(var (name,value) in new[]{(prefix+"x",R(centre.x)),(prefix+"y",R(centre.y)),(prefix+"z",R(centre.z))}){Variables.Bind(model,name,null);model.SetParameter(name,value);}
            message="Centred on the face ("+UnitsUtil.Format(uMax-uMin,"mm")+" × "+UnitsUtil.Format(vMax-vMin,"mm")+")"+(model.IsCurrent?"":" · rebuilding");return true;
        }

        static bool Apply(ParametricModel model,string prefix,Frame f,float u0,float u1,float v0,float v1,out string message,string done)
        {
            float width=u1-u0,length=v1-v0;
            if(width<.2f||length<.2f){message="Those walls leave no opening (the part is "+UnitsUtil.Format(f.uMax-f.uMin,"mm")+" × "+UnitsUtil.Format(f.vMax-f.vMin,"mm")+" there)";return false;}
            if(model.IsLocked){message=model.DisplayName+" is locked · unlock it first";return false;}
            var centre=f.origin+f.x*((u0+u1)/2)+f.y*((v0+v1)/2);
            float R(float mm)=>Mathf.Round(mm*1000f)/1000f;
            WorkspaceHistory.Record();
            var values=new List<(string,float)>{(prefix+"width",R(width)),(prefix+"length",R(length)),(prefix+"x",R(centre.x)),(prefix+"y",R(centre.y)),(prefix+"z",R(centre.z))};
            foreach(var (name,value) in values){Variables.Bind(model,name,null);model.SetParameter(name,value);}
            message=done+" · opening "+UnitsUtil.Format(width,"mm")+" × "+UnitsUtil.Format(length,"mm")+(model.IsCurrent?"":" · rebuilding");return true;
        }
    }
}
