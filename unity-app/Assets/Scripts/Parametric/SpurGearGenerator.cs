using System.Collections.Generic;
using UnityEngine;

namespace ParametricVR.Parametric
{
    // Sampled involute flanks with a simple root, for mechanism layout.
    // Manufacturing fillets, undercut, backlash and tooth-contact stress are not modeled.
    public class SpurGearGenerator : IModelGenerator
    {
        public string TemplateId => "spur_gear";
        public bool IsLocal => true;
        public ParameterSet CreateDefaultParameters()=>new ParameterSet{parameters=new List<ParameterDef>{
            new ParameterDef("teeth","Teeth",20,"count",12,80,1),
            new ParameterDef("module","Module",1,"mm",.25,5),
            new ParameterDef("height","Thickness",8,"mm",1,50),
            new ParameterDef("bore_diameter","Bore diameter",6,"mm",.5,100),
            new ParameterDef("pressure_angle","Pressure angle",20,"deg",14.5,30)}};
        public Mesh Generate(ParameterSet p)
        {
            int teeth=Mathf.RoundToInt((float)p.Get("teeth").value);
            float module=p.Meters("module"),pitch=module*teeth*.5f,root=module*(teeth-2.5f)*.5f,outer=pitch+module;
            float phi=(float)p.Get("pressure_angle").value*Mathf.Deg2Rad,baseRadius=pitch*Mathf.Cos(phi),start=Mathf.Max(root,baseRadius);
            float Half(float radius){float angle=Mathf.Acos(Mathf.Clamp(baseRadius/radius,-1,1));return Mathf.PI/(2*teeth)+Mathf.Tan(phi)-phi-(Mathf.Tan(angle)-angle);}
            float bore=p.Meters("bore_diameter")*.5f,h=p.Meters("height");
            var outline=new List<Vector2>();var innerOutline=new List<Vector2>();
            void Point(float radius,float angle)
            {
                var point=new Vector2(Mathf.Cos(angle)*radius,Mathf.Sin(angle)*radius);
                if(outline.Count==0||(outline[outline.Count-1]-point).sqrMagnitude>1e-16f)
                {
                    outline.Add(point);
                    // Reuse the exact angular sample at radial transitions so
                    // the cap and bore share a closed edge, without float cracks.
                    innerOutline.Add(new Vector2(Mathf.Cos(angle)*bore,Mathf.Sin(angle)*bore));
                }
            }
            for(int tooth=0;tooth<teeth;tooth++)
            {
                float center=tooth*2*Mathf.PI/teeth;
                // Join the valley to the involute with a straight root
                // transition. A repeated angle at two radii makes cap T-junctions.
                Point(root,center-Mathf.PI/teeth);
                for(int s=0;s<=6;s++){float r=Mathf.Lerp(start,outer,s/6f);Point(r,center-Half(r));}
                Point(outer,center);
                for(int s=6;s>=0;s--){float r=Mathf.Lerp(start,outer,s/6f);Point(r,center+Half(r));}
            }
            var vertices=new List<Vector3>();var triangles=new List<int>();
            void Triangle(Vector3 a,Vector3 b,Vector3 c)
            {
                // Radial root/flank transitions have no cap area. Do not export
                // their collapsed triangles or send them to physics/analysis.
                if(Vector3.Cross(b-a,c-a).sqrMagnitude<=1e-20f)return;
                int index=vertices.Count;vertices.Add(a);vertices.Add(b);vertices.Add(c);
                triangles.Add(index);triangles.Add(index+1);triangles.Add(index+2);
            }
            for(int i=0;i<outline.Count;i++)
            {
                var a=outline[i];var b=outline[(i+1)%outline.Count];
                var ao=new Vector3(a.x,0,a.y);var bo=new Vector3(b.x,0,b.y);
                var ia=innerOutline[i];var ib=innerOutline[(i+1)%outline.Count];
                var ai=new Vector3(ia.x,0,ia.y);var bi=new Vector3(ib.x,0,ib.y);var up=Vector3.up*h;
                Triangle(ao,ao+up,bo);Triangle(bo,ao+up,bo+up);
                Triangle(ai,bi,ai+up);Triangle(bi,bi+up,ai+up);
                Triangle(ai,ao,bo);Triangle(ai,bo,bi);
                Triangle(ai+up,bo+up,ao+up);Triangle(ai+up,bi+up,bo+up);
            }
            var mesh=new Mesh();mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
    }
}
