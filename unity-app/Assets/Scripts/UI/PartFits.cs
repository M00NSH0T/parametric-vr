using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;
using UnityEngine.Networking;

namespace ParametricVR.UI
{
    /// <summary>
    /// Standard parts that fit the project (owner, 2026-12-20: "if I'm using 1/8th shafts, I'd be able to see 1/8th in shaft
    /// couplers, bearings, and gears that have the correct bore hole ... compatible gears that would mate with it. The pallet
    /// would also include parts already in there so I can add more of them"). The backend reads the shaft sizes and gears
    /// (POST /components/compatible); this side lists the project's own parts, builds a chosen suggestion and puts it where it
    /// belongs: a gear meshed with its partner (GearMesh: centre distance, teeth interleaved, coupled), a bore slid onto a
    /// free spot of its shaft (or a shaft through a bore) and mated by the release snap.
    /// </summary>
    public static class PartFits
    {
        /// <summary>One distinct part already in the project and how many there are.</summary>
        public class Existing{public string key,name,kind,glyph;public int count;public ParametricModel sample;}

        public static string Key(ParametricModel m)
        {
            var values=string.Join(",",m.Params.parameters.Select(p=>p.name+"="+Math.Round(p.value,3)));
            return (string.IsNullOrEmpty(m.LibraryKind)?m.TemplateId:m.LibraryKind)+"|"+values+"|"+m.RemoteId?.Length;
        }
        public static List<Existing> InProject()
        {
            var list=new List<Existing>();
            foreach(var m in UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.InstanceID))
            {
                if(!m.gameObject.activeInHierarchy)continue;
                var key=Key(m);var found=list.FirstOrDefault(e=>e.key==key);
                if(found!=null){found.count++;continue;}
                list.Add(new Existing{key=key,name=m.DisplayName,kind=string.IsNullOrEmpty(m.LibraryKind)?null:m.LibraryKind,glyph=Glyph(m.TemplateId),count=1,sample=m});
            }
            return list;
        }
        static string Glyph(string template)
        {
            switch((template??"").ToLowerInvariant()){case "cylinder":return "circle";case "spur_gear":return "gear";case "box":case "rounded_box":return "cube";default:return "duplicate";}
        }
        /// <summary>Another one of an existing part, beside it (the Duplicate tool).</summary>
        public static void AddAnother(Existing existing)
        {
            if(existing?.sample==null){AppStatus.Set("That part is no longer in the project");return;}
            existing.sample.Select();WorkbenchPanel.DuplicateSelected();
        }

        // ------------------------------------------------------------------ ask the backend
        /// <summary>The project's parts as the compatibility route reads them (lengths in mm).</summary>
        public static JArray ProjectParts()
        {
            var parts=new JArray();
            foreach(var m in UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.InstanceID))
            {
                if(!m.gameObject.activeInHierarchy)continue;
                var values=new JObject();
                foreach(var p in m.Params.parameters)
                    values[p.name]=DisplayUnits.IsLength(p.unit)?Math.Round(UnitsUtil.ToMeters(p.value,p.unit)*1000,4):p.value;
                parts.Add(new JObject{["id"]=m.InstanceId,["name"]=m.DisplayName,["kind"]=m.LibraryKind??"",["template"]=m.TemplateId??"",["values"]=values});
            }
            return parts;
        }
        public static IEnumerator Fetch(Action<JObject> done,Action<string> failed)
        {
            if(BackendClient.Instance==null){failed("No server connection");yield break;}
            using var request=new UnityWebRequest(BackendClient.Instance.baseUrl.TrimEnd('/')+"/components/compatible","POST");
            var body=new JObject{["parts"]=ProjectParts()}.ToString(Newtonsoft.Json.Formatting.None);
            request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));request.downloadHandler=new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type","application/json");request.timeout=30;
            yield return request.SendWebRequest();
            if(request.result!=UnityWebRequest.Result.Success){failed(BackendClient.ErrorText(request));yield break;}
            JObject result=null;try{result=JObject.Parse(request.downloadHandler.text);}catch(Exception e){failed("Unreadable answer: "+e.Message);yield break;}
            done(result);
        }

        // ------------------------------------------------------------------ build and place a suggestion
        /// <summary>Builds the suggested part, then meshes it with the gear or seats it on the shaft the group is about.</summary>
        public static IEnumerator Add(JObject group,JObject item,Action<ParametricModel> created=null)
        {
            string kind=(string)item["kind"];var values=new Dictionary<string,float>();
            if(item["values"] is JObject chosen)foreach(var value in chosen.Properties())values[value.Name]=(float)value.Value;
            AppStatus.Set("Building "+(string)item["title"]+" · "+(string)item["label"]+"…");
            ModelResponse response=null;
            yield return ServiceClient.Call<ModelResponse>("POST","/components",new{kind,values},r=>response=r,null,180);
            if(response==null)yield break;
            WorkspaceHistory.Record();ParametricModel part=null;
            yield return BackendClient.Instance.SpawnRemoteModel(response,m=>part=m);
            if(part==null)yield break;
            var target=Model((string)group["target_id"]);
            if(target!=null&&target!=part)
            {
                if((string)item["role"]=="gear"&&(string)group["role"]=="gear"&&GearMesh.IsGear(target))yield return GearMesh.MeshPair(target,part);
                else if(group["diameter_mm"]!=null&&Seat(target,part,(float)group["diameter_mm"]/1000f))
                {AppStatus.Set((string)item["title"]+" on "+target.DisplayName+" · "+AppStatus.Current);BackendClient.Instance.StartCoroutine(FitCard.Check(part,target,true));}
            }
            part.Select();created?.Invoke(part);
        }
        static ParametricModel Model(string id)=>string.IsNullOrEmpty(id)?null:UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m.InstanceId==id);

        /// <summary>Puts a part's matching bore on a shaft (or its pin through a bore) of the given diameter, at the first
        /// free place along the shaft, then lets the release snap mate them. Returns false when either has no such cylinder.</summary>
        public static bool Seat(ParametricModel target,ParametricModel part,float diameter)
        {
            float scale=Mathf.Max(WorkspaceState.ViewScale,1e-4f);
            if(!Match(target,diameter,null,out var tc,out var ta,out bool targetHole)||!Match(part,diameter,!targetHole,out var pc,out var pa,out _))return false;
            var axis=target.transform.TransformDirection(ta).normalized;var centre=target.transform.TransformPoint(tc);
            var partAxis=part.transform.TransformDirection(pa).normalized;
            part.transform.rotation=Quaternion.FromToRotation(partAxis,axis)*part.transform.rotation;Physics.SyncTransforms();
            float along=0;
            if(!targetHole)
            {
                // Along a shaft: from one end toward the other, the first spot clear of other parts on it.
                float shaft=Extent(target,ta),length=Extent(part,pa);float travel=Mathf.Max(0,(shaft-length)*.5f-.001f*scale);
                var others=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Where(m=>m!=target&&m!=part&&m.gameObject.activeInHierarchy).ToArray();
                along=travel;
                for(int i=0;i<=10;i++)
                {
                    float t=travel-i*travel*.2f;if(t<-travel-1e-6f)break;
                    Place(part,pc,centre+axis*t);
                    var bounds=part.GetWorldBounds();bounds.Expand(-.0005f*scale);
                    if(!others.Any(o=>o.GetWorldBounds().Intersects(bounds))){along=t;break;}
                }
            }
            Place(part,pc,centre+axis*along);Physics.SyncTransforms();
            if(!AssemblySystem.TrySnap(part))AppStatus.Set(part.DisplayName+" placed on "+target.DisplayName+" (not mated: Mate them if needed)");
            return true;
        }
        static void Place(ParametricModel part,Vector3 localCentre,Vector3 world){part.transform.position+=world-part.transform.TransformPoint(localCentre);Physics.SyncTransforms();}
        /// <summary>A cylinder of the part with this diameter (a hole when hole is true, a pin when false, either when null).</summary>
        static bool Match(ParametricModel model,float diameter,bool? hole,out Vector3 centre,out Vector3 axis,out bool isHole)
        {
            centre=default;axis=Vector3.up;isHole=false;float best=.00015f;bool found=false;
            float scale=Mathf.Max(WorkspaceState.ViewScale,1e-4f);
            foreach(var (c,a,r,h) in AssemblySystem.Cylinders(model))
            {
                if(hole.HasValue&&h!=hole.Value)continue;
                float error=Mathf.Abs(r*model.transform.lossyScale.x/scale*2-diameter);
                // Prefer a pin (the shaft itself) over a bore of the same size on the target.
                if(!hole.HasValue&&h)error+=.00005f;
                if(error<best){best=error;centre=c;axis=a;isHole=h;found=true;}
            }
            return found;
        }
        static float Extent(ParametricModel m,Vector3 localAxis)
        {var s=Vector3.Scale(m.GeometryMesh().bounds.size,m.transform.lossyScale);return Mathf.Abs(localAxis.x)*s.x+Mathf.Abs(localAxis.y)*s.y+Mathf.Abs(localAxis.z)*s.z;}
    }
}
