using System;
using System.Collections;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace ParametricVR.UI
{
    [Serializable] public class BoundaryPlane {public float[] point,normal;}
    [Serializable] public class EngineeringRequest
    {
        // resolution 0 = automatic grid (finest within the server's time budget).
        public string kind;public MeshData mesh;public int revision,resolution;
        // A named material sends null E / Poisson (omitted) so the server uses the material's values.
        public double? young_pa=3e9;public float? poisson=.35f;public string material;
        public float[] force_n={0,-1,0};public BoundaryPlane support,load;
        public float density_kg_m3=1.225f,viscosity_m2_s=.000015f,speed_m_s=.02f;public int iterations=1000;
    }
    [Serializable] public class EngineeringResult
    {
        public string kind,method,scalar_unit,limitations,material;
        public string[] warnings;
        public float[] positions,scalars,stress,strain,nodes,displacements,vectors,pressure_pa,reaction_n,force_n;
        public float max_stress_pa,peak_stress_at_support_pa,safety_factor,yield_pa,max_displacement_m,relative_residual,relative_change,mesh_spacing_m,volume_error;
        public float drag_n,drag_coefficient,blockage,frontal_area_m2;
        public bool converged,auto_resolution;public int revision,iterations,resolution,cells_across_thinnest;
    }
    [Serializable] public class EngineeringJob {public string job_id,status,error;public EngineeringResult result;}
    [Serializable] class SavedAnalysis {public string model_id,name,job_id;public EngineeringRequest configuration;public EngineeringResult result;}
    public class EngineeringPanel : MonoBehaviour
    {
        public static EngineeringPanel Instance;
        static int _picking;
        /// <summary>A click on a part is wanted for a load, support or probe.</summary>
        public static bool PickingBoundary=>_picking!=0;
        static string _owner;
        static BoundaryPlane _support,_load;
        TextMesh _info;GameObject _content,_overlay;bool _busy;
        ParametricModel _resultModel;int _resultRevision;
        EngineeringRequest _settings=new EngineeringRequest();
        EngineeringResult _result;
        bool _strainView;
        EngineeringRequest _resultRequest;
        string _jobId;
        void Awake(){Instance=this;}
        void Start()
        {
            _content=new GameObject("Analysis controls");_content.transform.SetParent(transform,false);
            PanelDock.Register(_content);PanelDragHandle.Create(_content.transform,.28f);
            UI3D.Quad(_content.transform,new Vector3(0,-.04f,0),new Vector2(.44f,.68f),UI3D.PanelColor);
            UI3D.Label(_content.transform,new Vector3(-.20f,.245f,-.003f),"Engineering previews",9);
            Button(-.105f,.19f,"Pick support",()=>{_picking=1;AppStatus.Set("Select a surface to fix in the FEA model");});
            Button(.105f,.19f,"Pick load face",()=>{_picking=2;AppStatus.Set("Select the surface carrying the FEA force");});
            Button(-.105f,.14f,"Material",CycleMaterial);
            Button(.105f,.14f,"Grid",()=>{int i=Array.IndexOf(Grids,_settings.resolution);_settings.resolution=Grids[(i+1)%Grids.Length];Refresh();});
            Button(-.105f,.09f,"Force N",()=>SpatialKeyboard.Open("Local force X,Y,Z in N",string.Join(",",Array.ConvertAll(_settings.force_n,v=>v.ToString(System.Globalization.CultureInfo.InvariantCulture))),text=>
            {
                var parts=text.Split(',');var values=new float[3];
                if(parts.Length!=3){AppStatus.Set("Enter three comma-separated force components");return;}
                for(int i=0;i<3;i++)if(!float.TryParse(parts[i],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out values[i])||!float.IsFinite(values[i])||Mathf.Abs(values[i])>1e7f){AppStatus.Set("Enter finite forces with magnitude no more than 10000000 N per component");return;}
                if(Magnitude(values)<1e-9f){AppStatus.Set("Enter a nonzero load");return;}_settings.force_n=values;Refresh();
            }));
            Button(.105f,.09f,"Force axis",()=>{var f=_settings.force_n;_settings.force_n=new[]{f[2],f[0],f[1]};Refresh();});
            Button(-.105f,.04f,"Run stress/strain",()=>Run("fea"));Button(.105f,.04f,"Run fluid flow",()=>Run("cfd"));
            Button(-.105f,-.01f,"Flow speed x2",()=>{_settings.speed_m_s=_settings.speed_m_s>=.32f?.01f:_settings.speed_m_s*2;Refresh();});
            // Water at 20 C: 998 kg/m3, kinematic viscosity 1.0e-6 m2/s (the old preset used the
            // dynamic viscosity 1e-3 Pa s as if it were kinematic: a fluid 1000x too thick).
            Button(.105f,-.01f,"Air / water",()=>{bool air=_settings.density_kg_m3<2;_settings.density_kg_m3=air?998:1.225f;_settings.viscosity_m2_s=air?1e-6f:.000015f;Refresh();});
            Button(-.105f,-.06f,"Clear boundaries",()=>{bool any=_support!=null||_load!=null;_support=_load=null;_owner=null;Refresh();AppStatus.Set(any?"Picked support and load cleared; the defaults apply":"No picked support or load to clear; the defaults apply");});
            Button(.105f,-.06f,"Clear result",()=>{if(_overlay!=null){Destroy(_overlay);AppStatus.Set("Analysis result cleared");}else AppStatus.Set("No analysis result to clear");});
            Button(-.105f,-.11f,"Stress / strain",()=>{_strainView=!_strainView;if(_resultModel!=null&&_result!=null)RenderResult(_resultModel,_result);AppStatus.Set((_strainView?"Showing strain":"Showing stress")+(_result!=null?"":" once a stress analysis has run"));});
            Button(.105f,-.11f,"Probe field",()=>{_picking=3;AppStatus.Set("Select a point on the analyzed part to inspect its field");});
            Button(-.105f,-.16f,"Save analysis",SaveAnalysis);
            Button(.105f,-.16f,"Iterations +",()=>{_settings.iterations=_settings.iterations>=4000?1000:_settings.iterations*2;Refresh();});
            _info=UI3D.Label(_content.transform,new Vector3(-.20f,-.23f,-.003f),"",6);Refresh();
            _content.SetActive(false);
        }
        static float Magnitude(float[] v)=>new Vector3(v[0],v[1],v[2]).magnitude;
        static readonly int[] Grids={0,8,16,32,48};
        // Mirrors backend analysis.MATERIALS (names must match); E for display only.
        static readonly (string name,double young,double yield)[] Materials={
            ("PLA",3.5e9,50e6),("PETG",2.1e9,48e6),("ABS",2.2e9,40e6),("Nylon PA12",1.7e9,45e6),
            ("Aluminium 6061-T6",68.9e9,276e6),("Mild steel",200e9,250e6),("Stainless 304",193e9,215e6)};
        int _material=-1;
        void CycleMaterial()
        {
            _material=_material+1>=Materials.Length?-1:_material+1;
            if(_material<0){_settings.material=null;_settings.young_pa=3e9;_settings.poisson=.35f;}
            else{_settings.material=Materials[_material].name;_settings.young_pa=null;_settings.poisson=null;}
            Refresh();
        }
        string MaterialText=>_material<0?"Generic plastic, E 3 GPa (no yield: no safety factor)":
            $"{Materials[_material].name}, E {Materials[_material].young/1e9:0.#} GPa, yield {Materials[_material].yield/1e6:0} MPa";
        void Button(float x,float y,string text,Action action)=>UI3D.Button(_content.transform,new Vector3(x,y,-.004f),new Vector2(.195f,.039f),text,action);
        public void Toggle(){PanelDock.Toggle(_content);}
        public static void PickBoundary(ParametricModel model,Vector3 point,Vector3 normal)
        {
            if(_picking==0)return;
            if(_picking==3){_picking=0;Instance?.Probe(model,point);return;}
            if(_owner!=model.InstanceId){_owner=model.InstanceId;_support=_load=null;}
            var p=model.transform.InverseTransformPoint(point);var n=model.transform.InverseTransformDirection(normal).normalized;
            var plane=new BoundaryPlane{point=new[]{p.x,p.y,p.z},normal=new[]{n.x,n.y,n.z}};
            if(_picking==1)_support=plane;else _load=plane;_picking=0;Instance?.Refresh();
            AppStatus.Set("Analysis surface selected in the part's local frame");
        }
        void Refresh()
        {
            if(_info==null)return;
            string grid=_settings.resolution==0?"auto":_settings.resolution.ToString();
            string fluid=_settings.density_kg_m3<2?"air":"water";
            _info.text=$"{MaterialText}\nGrid {grid} | Force ({_settings.force_n[0]:0.##}, {_settings.force_n[1]:0.##}, {_settings.force_n[2]:0.##}) N\n"+
                $"Flow +local X {_settings.speed_m_s:0.###} m/s {fluid} | up to {_settings.iterations} steps\n"+(_support==null?"Default support: minimum local X":"Picked support")+"\n"+(_load==null?"Default load: maximum local X":"Picked load")+
                "\nLinear-elastic voxel FEA / laminar voxel flow.\nPreview: validate before engineering use.";
        }
        void Run(string kind)
        {
            var model=ParametricModel.Selected;if(model==null){AppStatus.Set("Select a part first");return;}
            if(_busy){AppStatus.Set("An analysis is already running");return;}
            if(!model.IsCurrent){AppStatus.Set("Wait for CAD rebuild");return;}
            _settings.kind=kind;_settings.mesh=MeshData.FromMesh(model.GeometryMesh());_settings.revision=model.Revision;
            _settings.support=_owner==model.InstanceId?_support:null;_settings.load=_owner==model.InstanceId?_load:null;
            // Freeze the request/settings for the job while controls remain editable.
            var request=JsonConvert.DeserializeObject<EngineeringRequest>(JsonConvert.SerializeObject(_settings));
            StartCoroutine(Analyze(model,request));
        }
        IEnumerator Analyze(ParametricModel model,EngineeringRequest request)
        {
            _busy=true;EngineeringJob job=null;bool failed=false;AppStatus.Set("Submitting "+request.kind+" analysis...");
            yield return ServiceClient.Call<EngineeringJob>("POST","/analysis",request,r=>job=r,e=>failed=true);
            if(failed||job==null){_busy=false;yield break;}
            for(int poll=0;poll<900;poll++)
            {
                yield return new WaitForSeconds(1);
                yield return ServiceClient.Call<EngineeringJob>("GET","/jobs/"+job.job_id,null,r=>job=r,e=>failed=true);
                if(failed)break;
                if(job.status=="failed"){AppStatus.Set(job.error);break;}
                if(job.status!="completed")continue;
                if(model==null||model.Revision!=request.revision){AppStatus.Set("Analysis result stale: the geometry changed");break;}
                _jobId=job.job_id;_resultRequest=request;RenderResult(model,job.result);break;
            }
            _busy=false;
        }
        void SaveAnalysis()
        {
            if(_result==null||_resultModel==null||_resultRevision!=_resultModel.Revision){AppStatus.Set("Run a current analysis first");return;}
            try
            {
                string directory=Path.Combine(Application.persistentDataPath,"exports");Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory,"analysis-"+_jobId+".json"),JsonConvert.SerializeObject(new SavedAnalysis{model_id=_resultModel.InstanceId,name=_resultModel.DisplayName,job_id=_jobId,configuration=_resultRequest,result=_result},Formatting.Indented));
                AppStatus.Set("Analysis input, fields and settings saved to exports/analysis-"+_jobId+".json");
            }catch(Exception e){AppStatus.Set("Analysis save failed: "+e.Message);}
        }
        void RenderResult(ParametricModel model,EngineeringResult result)
        {
            if(result==null||result.positions==null)return;
            _result=result;
            if(_overlay!=null)Destroy(_overlay);
            _overlay=new GameObject("Engineering result — "+result.scalar_unit);
            _overlay.transform.SetParent(WorkspaceState.Models,false);
            _resultModel=model;_resultRevision=model.Revision;
            var field=Field(result);float max=0;foreach(float value in field)max=Mathf.Max(max,value);
            Mesh mesh;
            if(result.kind=="fea")
            {
                mesh=Instantiate(model.GeometryMesh());var points=mesh.vertices;var colors=new Color[points.Length];
                float cell=Mathf.Max(result.mesh_spacing_m,.000001f);
                var buckets=new Dictionary<Vector3Int,List<int>>();
                for(int i=0;i<field.Length;i++){var key=Vector3Int.FloorToInt(Sample(result,i)/cell);if(!buckets.TryGetValue(key,out var list)){list=new List<int>();buckets[key]=list;}list.Add(i);}
                for(int i=0;i<points.Length;i++)
                {
                    var key=Vector3Int.FloorToInt(points[i]/cell);float distance=float.PositiveInfinity;int nearest=0;
                    for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++)
                    if(buckets.TryGetValue(key+new Vector3Int(x,y,z),out var list))foreach(int sample in list)
                    {float d=(Sample(result,sample)-points[i]).sqrMagnitude;if(d<distance){distance=d;nearest=sample;}}
                    colors[i]=Color.Lerp(new Color(.1f,.3f,1),Color.red,max>0?field[nearest]/max:0);
                    points[i]=mesh.bounds.center+(points[i]-mesh.bounds.center)*1.003f;
                }
                mesh.vertices=points;mesh.colors=colors;
            }
            else
            {
                var points=new Vector3[field.Length*2];var colors=new Color[points.Length];var indices=new int[points.Length];
                for(int i=0;i<field.Length;i++)
                {
                    var velocity=new Vector3(result.vectors[i*3],result.vectors[i*3+1],result.vectors[i*3+2]);
                    points[i*2]=Sample(result,i);points[i*2+1]=points[i*2]+velocity/Mathf.Max(max,1e-9f)*result.mesh_spacing_m*1.5f;
                    colors[i*2]=colors[i*2+1]=Color.Lerp(Color.cyan,Color.red,max>0?field[i]/max:0);indices[i*2]=i*2;indices[i*2+1]=i*2+1;
                }
                mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.vertices=points;mesh.colors=colors;mesh.SetIndices(indices,MeshTopology.Lines,0);
            }
            mesh.RecalculateBounds();
            _overlay.AddComponent<MeshFilter>().sharedMesh=mesh;
            _overlay.AddComponent<MeshRenderer>().sharedMaterial=new Material(Shader.Find("Sprites/Default"));
            string summary=result.kind=="fea"?
                $"Max von Mises {result.max_stress_pa/1e6:0.##} MPa (clamped face {result.peak_stress_at_support_pa/1e6:0.##}); displacement {result.max_displacement_m*1000:0.####} mm"+
                    (result.safety_factor>0?$"; safety factor {result.safety_factor:0.##} vs yield ({result.material})":""):
                $"Drag {result.drag_n:0.###E+0} N, Cd {result.drag_coefficient:0.##} (frontal {result.frontal_area_m2*1e4:0.##} cm2, blockage {result.blockage*100:0} %); "+
                    $"{(result.converged?"settled":"not settled")} after {result.iterations} steps";
            string unit=result.kind=="fea"&&_strainView?"strain (unitless)":result.scalar_unit;
            string warnings=result.warnings!=null&&result.warnings.Length>0?"\n! "+Wrap(string.Join(" ",result.warnings),48):"";
            string grid=$"Grid {(result.auto_resolution?"auto ":"")}{result.resolution} ({result.mesh_spacing_m*1000:0.##} mm cells)";
            _info.text=Wrap(summary,48)+warnings+"\nBlue 0 → red "+max.ToString("0.###E+0")+" "+unit+"\n"+grid+"\n"+Wrap(result.limitations,48);
            AppStatus.Set(summary);
        }
        static Vector3 Sample(EngineeringResult r,int i)=>new Vector3(r.positions[i*3],r.positions[i*3+1],r.positions[i*3+2]);
        float[] Field(EngineeringResult result)
        {
            if(result.kind!="fea"||!_strainView)return result.scalars;
            return EquivalentStrain(result);
        }
        static float[] EquivalentStrain(EngineeringResult result)
        {
            var values=new float[result.scalars.Length];
            for(int i=0;i<values.Length;i++)
            {
                int j=i*6;float mean=(result.strain[j]+result.strain[j+1]+result.strain[j+2])/3;
                float sum=0;for(int k=0;k<3;k++)sum+=Mathf.Pow(result.strain[j+k]-mean,2);
                for(int k=3;k<6;k++)sum+=.5f*result.strain[j+k]*result.strain[j+k];
                values[i]=Mathf.Sqrt(2f/3*sum);
            }return values;
        }
        void Probe(ParametricModel model,Vector3 point)
        {
            if(_result==null||model!=_resultModel||model.Revision!=_resultRevision){AppStatus.Set("Run an analysis on this part first");return;}
            var local=model.transform.InverseTransformPoint(point);int nearest=0;float best=float.PositiveInfinity;
            for(int i=0;i<_result.scalars.Length;i++){float d=(Sample(_result,i)-local).sqrMagnitude;if(d<best){best=d;nearest=i;}}
            string text=_result.kind=="fea"?$"Probe: von Mises {_result.scalars[nearest]:0.###E+0} Pa; equivalent strain {EquivalentStrain(_result)[nearest]:0.###E+0}":
                $"Probe: speed {_result.scalars[nearest]:0.###E+0} m/s; pressure {_result.pressure_pa[nearest]:0.###E+0} Pa";
            AppStatus.Set(text);
        }
        static string Wrap(string value,int width)
        {if(value==null)return "";var result="";int count=0;foreach(string word in value.Split(' ')){if(count+word.Length>width){result+="\n";count=0;}result+=word+" ";count+=word.Length+1;}return result;}
        void LateUpdate()
        {
            if(_overlay==null)return;
            if(_resultModel==null||_resultRevision!=_resultModel.Revision){Destroy(_overlay);AppStatus.Set("Analysis visualization cleared: geometry changed");return;}
            _overlay.transform.SetPositionAndRotation(_resultModel.transform.position,_resultModel.transform.rotation);
            _overlay.transform.localScale=Vector3.one;
        }
    }
}
