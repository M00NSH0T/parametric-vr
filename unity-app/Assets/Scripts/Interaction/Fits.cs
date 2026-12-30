using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Pin-and-bore pairs between two parts and the mates that come from them (owner, 2026-12-20: "I'd like most mates to
    /// just happen due to physical fit when practical, or for this to recommend mates based on geometry if there's no way
    /// around it. But there may be cases where I need a hard mate. like putting a pin in a shaft coupler"). The backend
    /// (/components/fit) says how the sizes fit in real-world terms; this side finds the cylinders, puts one part on the
    /// other's axis, and makes, changes or locks the mate.
    /// </summary>
    public static class Fits
    {
        public class Pair
        {
            public ParametricModel pin,bore;public Vector3 pinCentre,pinAxis,boreCentre,boreAxis;
            /// <summary>Radii in real metres; the parameters that set them (null when none does).</summary>
            public float pinRadius,boreRadius;public string pinParam,boreParam;
            /// <summary>Axis angle (degrees), the pin's distance from the bore's axis and their overlap along it (world metres).</summary>
            public float angle,off,overlap;
            public ParametricModel Other(ParametricModel m)=>m==pin?bore:pin;
        }
        static float Scale=>Mathf.Max(WorkspaceState.ViewScale,1e-4f);
        public static float Length(ParametricModel m,Vector3 localAxis)
        {var s=Vector3.Scale(m.GeometryMesh().bounds.size,m.transform.lossyScale);return Mathf.Abs(localAxis.x)*s.x+Mathf.Abs(localAxis.y)*s.y+Mathf.Abs(localAxis.z)*s.z;}

        /// <summary>The best pin of one part and bore of the other, sizes within half of each other; when coaxial is set,
        /// only a pair already on one axis (within 15 degrees, a bore radius, and touching along it).</summary>
        public static Pair Find(ParametricModel a,ParametricModel b,bool coaxial)
        {
            if(a==null||b==null||a==b||a.GeometryMesh()==null||b.GeometryMesh()==null)return null;
            float scale=Scale;Pair best=null;float bestScore=float.MaxValue;
            var theirs=AssemblySystem.Cylinders(b);
            foreach(var (ac,aa,ar,ah) in AssemblySystem.Cylinders(a))foreach(var (bc,ba,br,bh) in theirs)
            {
                if(ah==bh)continue;
                float ra=ar*a.transform.lossyScale.x/scale,rb=br*b.transform.lossyScale.x/scale;
                float pin=ah?rb:ra,bore=ah?ra:rb;
                if(Mathf.Abs(bore-pin)>.5f*Mathf.Max(bore,pin))continue;
                var p=new Pair{pin=ah?b:a,bore=ah?a:b,pinCentre=ah?bc:ac,pinAxis=ah?ba:aa,boreCentre=ah?ac:bc,boreAxis=ah?aa:ba,pinRadius=pin,boreRadius=bore};
                Measure(p);
                if(coaxial&&(p.angle>15||p.off>Mathf.Max(bore,pin)*scale+.001f*scale||p.overlap<-.004f*scale))continue;
                float score=Mathf.Abs(bore-pin)/Mathf.Max(bore,1e-6f)*4+p.angle/15+p.off/(Mathf.Max(bore,.001f)*scale)+Mathf.Max(0,-p.overlap)/scale*100;
                if(score<bestScore){bestScore=score;best=p;}
            }
            if(best!=null){best.pinParam=Param(best.pin,best.pinRadius);best.boreParam=Param(best.bore,best.boreRadius);}
            return best;
        }
        public static void Measure(Pair p)
        {
            var a=p.bore.transform.TransformDirection(p.boreAxis).normalized;var o=p.bore.transform.TransformPoint(p.boreCentre);
            var d=p.pin.transform.TransformDirection(p.pinAxis).normalized;var c=p.pin.transform.TransformPoint(p.pinCentre);
            p.angle=Vector3.Angle(d,a);p.angle=Mathf.Min(p.angle,180-p.angle);
            p.off=Vector3.ProjectOnPlane(c-o,a).magnitude;
            p.overlap=(Length(p.pin,p.pinAxis)+Length(p.bore,p.boreAxis))*.5f-Mathf.Abs(Vector3.Dot(c-o,a));
        }
        /// <summary>The diameter parameter that gives this radius (real metres), or null.</summary>
        public static string Param(ParametricModel m,float radius)
        {
            string any=null;
            foreach(var p in m.Params.parameters)
            {
                if(!DisplayUnits.IsLength(p.unit))continue;
                if(Mathf.Abs(UnitsUtil.ToMeters(p.value,p.unit)*.5f-radius)>2e-6f)continue;
                if(p.name.Contains("diameter"))return p.name;any??=p.name;
            }
            return any;
        }
        static JObject Side(ParametricModel m,float radius,string param)
        {
            var values=new JObject();
            foreach(var p in m.Params.parameters)values[p.name]=DisplayUnits.IsLength(p.unit)?Math.Round(UnitsUtil.ToMeters(p.value,p.unit)*1000,4):p.value;
            return new JObject{["name"]=m.DisplayName,["kind"]=m.LibraryKind??"",["template"]=m.TemplateId??"",["values"]=values,["param"]=param??"",["diameter_mm"]=Math.Round(radius*2000,4)};
        }
        /// <summary>The /components/fit request for a pair.</summary>
        public static JObject Request(Pair p)=>new JObject{["pin"]=Side(p.pin,p.pinRadius,p.pinParam),["bore"]=Side(p.bore,p.boreRadius,p.boreParam)};

        /// <summary>What moves with the part: its group or multi-selection, but never the part it is being put on
        /// (both selected for Mate), and alone when that part is in the same group.</summary>
        static IEnumerable<ParametricModel> Group(ParametricModel moving,ParametricModel other)
        {var members=SpatialSelection.Members(moving);return members.Contains(other)?new[]{moving}:members;}
        public static MateData MateBetween(ParametricModel a,ParametricModel b)=>a==null||b==null?null:
            AssemblySystem.Links.LastOrDefault(m=>(m.a==a.InstanceId&&m.b==b.InstanceId)||(m.a==b.InstanceId&&m.b==a.InstanceId));
        /// <summary>Puts the moving part (with its group) on the other's axis — its axis turned onto it, its centre on it,
        /// kept where it is along it but within the other part — and gives the two a mate of this kind (replacing theirs).</summary>
        public static MateData Mate(Pair p,ParametricModel moving,string kind,bool align=true)
        {
            var other=p.Other(moving);bool movingPin=moving==p.pin;
            var mc=movingPin?p.pinCentre:p.boreCentre;var ma=movingPin?p.pinAxis:p.boreAxis;
            var oc=movingPin?p.boreCentre:p.pinCentre;var oa=movingPin?p.boreAxis:p.pinAxis;
            var axis=other.transform.TransformDirection(oa).normalized;var origin=other.transform.TransformPoint(oc);
            var direction=moving.transform.TransformDirection(ma).normalized;
            if(Vector3.Dot(direction,axis)<0){axis=-axis;oa=-oa;}
            if(align)
            {
                var centre=moving.transform.TransformPoint(mc);var turn=Quaternion.FromToRotation(direction,axis);
                float half=Length(other,oa)*.5f;float along=Mathf.Clamp(Vector3.Dot(centre-origin,axis),-half,half);
                var target=origin+axis*along;
                foreach(var member in Group(moving,other))
                    if(member!=null)member.transform.SetPositionAndRotation(target+turn*(member.transform.position-centre),turn*member.transform.rotation);
                Physics.SyncTransforms();
            }
            var old=MateBetween(moving,other);if(old!=null)AssemblySystem.RemoveMate(old);
            var mate=new MateData{a=moving.InstanceId,b=other.InstanceId,kind=kind,anchorA=mc,axisA=ma,axisB=oa,
                anchorB=other.transform.InverseTransformPoint(moving.transform.TransformPoint(mc))};
            AssemblySystem.AddMate(mate);Measure(p);
            return mate;
        }
        /// <summary>Change how the pair is joined (Turns, Slides, Locked): the existing mate's kind, or a new coaxial mate.</summary>
        public static MateData SetKind(Pair p,ParametricModel moving,string kind)
        {
            var mate=MateBetween(p.pin,p.bore);
            if(mate!=null&&(mate.kind=="revolute"||mate.kind=="cylindrical"||mate.kind=="slider"||mate.kind=="fixed")){mate.kind=kind;mate.hasReference=false;return mate;}
            return Mate(p,moving,kind);
        }
        /// <summary>A hard mate holding the two exactly as they sit (FixedJoint-like in the physics run).</summary>
        public static MateData Lock(ParametricModel moving,ParametricModel other)
        {
            var old=MateBetween(moving,other);if(old!=null)AssemblySystem.RemoveMate(old);
            var centre=moving.GeometryMesh().bounds.center;
            var mate=new MateData{a=moving.InstanceId,b=other.InstanceId,kind="fixed",anchorA=centre,axisA=Vector3.up,
                anchorB=other.transform.InverseTransformPoint(moving.transform.TransformPoint(centre)),axisB=other.transform.InverseTransformDirection(moving.transform.up).normalized};
            AssemblySystem.AddMate(mate);return mate;
        }
        /// <summary>Slides the moving part (with its group) straight along one of the other part's own axes until the facing
        /// faces of their boxes touch, choosing the nearest face they overlap across. False when no face faces it.</summary>
        public static bool Flush(ParametricModel moving,ParametricModel other)
        {
            var ob=other.GeometryMesh().bounds;var mb=moving.GeometryMesh().bounds;
            Vector3 min=Vector3.positiveInfinity,max=Vector3.negativeInfinity;
            for(int i=0;i<8;i++)
            {
                var corner=new Vector3((i&1)==0?mb.min.x:mb.max.x,(i&2)==0?mb.min.y:mb.max.y,(i&4)==0?mb.min.z:mb.max.z);
                var local=other.transform.InverseTransformPoint(moving.transform.TransformPoint(corner));min=Vector3.Min(min,local);max=Vector3.Max(max,local);
            }
            float best=float.PositiveInfinity;Vector3 move=Vector3.zero;var centre=(min+max)*.5f;
            for(int k=0;k<3;k++)
            {
                int u=(k+1)%3,v=(k+2)%3;
                if(Mathf.Min(max[u],ob.max[u])-Mathf.Max(min[u],ob.min[u])<=0||Mathf.Min(max[v],ob.max[v])-Mathf.Max(min[v],ob.min[v])<=0)continue;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    if((centre[k]-ob.center[k])*sign<=0)continue;
                    float gap=sign>0?min[k]-ob.max[k]:ob.min[k]-max[k];
                    float travel=Mathf.Abs(gap)*other.transform.lossyScale[k];
                    if(travel<best){best=travel;var step=Vector3.zero;step[k]=-gap*sign;move=other.transform.TransformVector(step);}
                }
            }
            if(float.IsPositiveInfinity(best))return false;
            foreach(var member in Group(moving,other))if(member!=null)member.transform.position+=move;
            Physics.SyncTransforms();return true;
        }
    }
}
