using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Screws that make their own holes (owner: "place screws and have the holes automatically get
    /// added and the mates in the model fixed in an intelligent way"). A screw is placed by picking a
    /// face with the Fasten tool, or by standing it upright on a face and letting go. Every part on
    /// its axis within its length is drilled: a clearance hole where the screw passes through, a
    /// tap-drill blind hole where its tip ends, an existing hole reused when the pick lands on one.
    /// The screw seats on the face, is fixed to each part it holds, and they move as one group; a nut
    /// is added when the screw comes out of the far side. Undo (X) restores the parts.
    /// </summary>
    public static class FastenTool
    {
        public static bool Picking { get; private set; }
        public static bool AutoFasten=true;
        public static bool Busy { get; private set; }
        static ParametricModel _screw;

        public static bool IsScrew(ParametricModel m)=>m!=null&&m.Params.Get("thread_diameter")!=null&&m.Params.Get("height")!=null;
        public static void Begin()
        {
            AssemblySystem.PickingMate=false;DirectEditHandles.Enabled=false;GearMesh.Cancel();MeasureTool.Cancel();
            var selected=ParametricModel.Selected;
            if(!IsScrew(selected))
            {
                Picking=false;PartsLibraryPanel.Instance?.ShowCategory("Fasteners","Screws & bolts");
                AppStatus.Set("Fasten: add a screw (pick a size, Add), then choose Fasten again · or stand a screw on a face and let go");return;
            }
            _screw=selected;Picking=true;
            AppStatus.Set("Fasten "+_screw.DisplayName+": point at the face it goes into and pull the trigger");
        }
        public static void Cancel(){Picking=false;_screw=null;}
        /// <summary>Fill holes (SOLIDWORKS Smart Fasteners, Inventor pattern-driven components): a
        /// copy of a fastened screw goes into every other empty hole of the same size, entered from
        /// the same side, in the part it holds; each copy is fastened like the first.</summary>
        public static void Replicate(ParametricModel screw)
        {
            if(!IsScrew(screw)||string.IsNullOrEmpty(screw.LibraryKind)){AppStatus.Set("Select a fastened library screw, then Fill holes");return;}
            if(Busy){AppStatus.Set("Still fastening the last screw");return;}
            if(AssemblySystem.IsSimulating){AppStatus.Set("Pause physics before fastening");return;}
            BackendClient.Instance?.StartCoroutine(ReplicateRoutine(screw));
        }
        static IEnumerator ReplicateRoutine(ParametricModel screw)
        {
            float scale=WorkspaceState.ViewScale,d=(float)screw.Params.Get("thread_diameter").value;
            var axis=screw.transform.up;
            var hit=FirstPartHit(new Ray(screw.transform.position+axis*.001f*scale,-axis),.01f*scale,screw);
            if(hit==null){AppStatus.Set("Fasten this screw first (stand it in a hole), then Fill holes");yield break;}
            var target=hit.Value.Item1;float clearance=Clearance(d),tap=TapDrill(d),near=d*.6f*.001f*scale;
            var screws=Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Where(IsScrew).ToList();
            var holes=Holes(target).Where(h=>(Mathf.Abs(h.diameter-clearance)<.15f||Mathf.Abs(h.diameter-tap)<.15f)&&Vector3.Angle(h.normal,axis)<10
                &&!screws.Any(s=>Vector3.Distance(s.transform.position,h.point)<near)).ToList();
            if(holes.Count==0){AppStatus.Set("No other empty ⌀"+clearance.ToString("0.#")+" holes in "+target.DisplayName+" facing this way");yield break;}
            var values=screw.Params.parameters.Where(p=>!p.name.StartsWith("op")).ToDictionary(p=>p.name,p=>(float)p.value);
            string kind=screw.LibraryKind,targetId=target.InstanceId;int filled=0;
            foreach(var hole in holes)
            {
                ModelResponse made=null;
                yield return ServiceClient.Call<ModelResponse>("POST","/components",new{kind,values},r=>made=r,null,120);
                if(made==null)continue;
                ParametricModel copy=null;yield return BackendClient.Instance.SpawnRemoteModel(made,m=>copy=m);
                target=Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m.InstanceId==targetId);
                if(copy==null||target==null)continue;
                copy.transform.SetPositionAndRotation(hole.point,Quaternion.FromToRotation(copy.transform.up,hole.normal)*copy.transform.rotation);Physics.SyncTransforms();
                yield return Fasten(copy,target,hole.point,hole.normal);filled++;
            }
            AppStatus.Set("Filled "+filled+" hole"+(filled==1?"":"s")+" with "+screw.DisplayName+" · X undoes each");
        }
        /// <summary>Pointer hook: consumes the click while the tool waits for a face.</summary>
        public static bool TryPlace(ParametricModel model,Vector3 point,Vector3 normal)
        {
            if(!Picking||model==null)return false;
            if(model==_screw){AppStatus.Set("Point at the part the screw goes into");return true;}
            Picking=false;var screw=_screw;_screw=null;
            if(screw==null){AppStatus.Set("The screw was removed");return true;}
            Run(screw,model,point,normal);return true;
        }
        /// <summary>A released screw standing on a face (within 25° of its normal, tip within reach of it) fastens itself.</summary>
        public static void TryAutoFasten(ParametricModel screw)
        {
            if(!AutoFasten||Busy||!IsScrew(screw)||screw.IsLocked)return;
            float scale=WorkspaceState.ViewScale,length=(float)screw.Params.Get("height").value*.001f*scale;
            var axis=screw.transform.up;var start=screw.transform.position+axis*.001f*scale;
            var hit=FirstPartHit(new Ray(start,-axis),length+.008f*scale,screw);
            if(hit==null)return;
            var (target,point,normal)=hit.Value;
            if(Vector3.Angle(normal,axis)>25)return;
            Run(screw,target,point,normal);
        }
        static (ParametricModel,Vector3,Vector3)? FirstPartHit(Ray ray,float distance,ParametricModel ignore)
        {
            foreach(var hit in Physics.RaycastAll(ray,distance,~(1<<2),QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance))
            {var model=hit.collider.GetComponentInParent<ParametricModel>();if(model!=null&&model!=ignore)return (model,hit.point,hit.normal);}
            return null;
        }
        static void Run(ParametricModel screw,ParametricModel target,Vector3 point,Vector3 normal)
        {
            if(Busy){AppStatus.Set("Still fastening the last screw");return;}
            if(AssemblySystem.IsSimulating){AppStatus.Set("Pause physics before fastening");return;}
            BackendClient.Instance?.StartCoroutine(Fasten(screw,target,point,normal));
        }

        // ------------------------------------------------------------------ sizes
        static readonly (float d,float pitch,float clearance)[] Metric={(1.6f,.35f,1.8f),(2,.4f,2.4f),(2.5f,.45f,2.9f),(3,.5f,3.4f),(4,.7f,4.5f),(5,.8f,5.5f),(6,1,6.6f),(8,1.25f,9),(10,1.5f,11),(12,1.75f,13.5f),(16,2,17.5f),(20,2.5f,22),(24,3,26)};
        /// <summary>ISO 273 medium clearance hole.</summary>
        public static float Clearance(float d){var row=Metric.OrderBy(r=>Mathf.Abs(r.d-d)).First();return Mathf.Abs(row.d-d)<.15f?row.clearance:d*1.1f+.1f;}
        /// <summary>Tap drill (major diameter minus coarse pitch); also a good self-tapping hole in printed plastic.</summary>
        public static float TapDrill(float d){var row=Metric.OrderBy(r=>Mathf.Abs(r.d-d)).First();return Mathf.Abs(row.d-d)<.15f?d-row.pitch:d*.85f;}

        static Vector3 CadPoint(ParametricModel m,Vector3 world){var p=m.transform.InverseTransformPoint(world);return new Vector3(-p.x,-p.z,p.y)*1000;}
        static Vector3 CadDirection(ParametricModel m,Vector3 world){var d=m.transform.InverseTransformDirection(world).normalized;return new Vector3(-d.x,-d.z,d.y);}
        static Vector3 WorldPoint(ParametricModel m,Vector3 cad)=>m.transform.TransformPoint(new Vector3(-cad.x,cad.z,-cad.y)*.001f);
        static Vector3 WorldDirection(ParametricModel m,Vector3 cad)=>m.transform.TransformDirection(new Vector3(-cad.x,cad.z,-cad.y)).normalized;

        /// <summary>Holes already in a part (placed hole features op{n}_hole_*), in world space.</summary>
        public static IEnumerable<(Vector3 point,Vector3 normal,float diameter)> Holes(ParametricModel m)
        {
            foreach(var x in m.Params.parameters.Where(p=>p.name.StartsWith("op")&&p.name.EndsWith("_hole_x")))
            {
                string prefix=x.name.Substring(0,x.name.Length-1);
                double V(string field)=>m.Params.Get(prefix+field)?.value??0;
                if(m.Params.Get(prefix+"enabled") is ParameterDef enabled&&enabled.value<.5)continue;
                yield return (WorldPoint(m,new Vector3((float)V("x"),(float)V("y"),(float)V("z"))),WorldDirection(m,new Vector3((float)V("nx"),(float)V("ny"),(float)V("nz"))),(float)V("diameter"));
            }
        }

        static IEnumerator Fasten(ParametricModel screw,ParametricModel target,Vector3 point,Vector3 normal)
        {
            Busy=true;
            try
            {
                float scale=WorkspaceState.ViewScale,d=(float)screw.Params.Get("thread_diameter").value,lengthMm=(float)screw.Params.Get("height").value;
                bool flush=screw.LibraryKind.Contains("countersunk");
                normal.Normalize();
                // Land on an existing hole near the pick instead of drilling a second one beside it.
                var existing=Holes(target).Where(h=>Vector3.Distance(h.point,point)<Mathf.Max(3,d)*.001f*scale).OrderBy(h=>Vector3.Distance(h.point,point)).FirstOrDefault();
                if(existing.diameter>0){point=existing.point;normal=existing.normal;}
                var inward=-normal;float tip=lengthMm*.001f*scale;
                // Every part on the axis: where the screw enters it and where it would leave it.
                var origin=point+normal*.0005f*scale;float reach=tip+.03f*scale;
                var entries=new Dictionary<ParametricModel,float>();
                foreach(var hit in Physics.RaycastAll(new Ray(origin,inward),reach,~(1<<2),QueryTriggerInteraction.Ignore))
                {var m=hit.collider.GetComponentInParent<ParametricModel>();if(m==null||m==screw)continue;float at=hit.distance-.0005f*scale;if(!entries.TryGetValue(m,out var e)||at<e)entries[m]=Mathf.Max(0,at);}
                if(!entries.ContainsKey(target))entries[target]=0;
                var far=origin+inward*reach;var exits=new Dictionary<ParametricModel,float>();
                foreach(var hit in Physics.RaycastAll(new Ray(far,normal),reach,~(1<<2),QueryTriggerInteraction.Ignore))
                {var m=hit.collider.GetComponentInParent<ParametricModel>();if(m==null||m==screw)continue;float at=reach-hit.distance-.0005f*scale;if(!exits.TryGetValue(m,out var e)||at>e)exits[m]=at;}
                var stack=entries.Where(e=>e.Value<tip).OrderBy(e=>e.Value).Select(e=>(part:e.Key,entry:e.Value,exit:exits.TryGetValue(e.Key,out var x)?x:float.PositiveInfinity)).ToList();
                if(stack.Any(s=>s.part.IsLocked)){AppStatus.Set("Unanchor the parts to fasten them (anchored parts are not drilled)");}
                stack=stack.Where(s=>!s.part.IsLocked).ToList();
                if(stack.Count==0){AppStatus.Set("Nothing under the screw to fasten");yield break;}
                WorkspaceHistory.Record();
                // Seat the screw: CAD z = 0 is the underside of the head (bd_warehouse convention).
                screw.transform.rotation=Quaternion.FromToRotation(screw.transform.up,normal)*screw.transform.rotation;
                screw.transform.position=point;
                var report=new List<string>();var fixedIds=new List<string>();bool threadEnds=false;
                foreach(var layer in stack)
                {
                    var part=layer.part;string id=part.InstanceId;
                    bool through=layer.exit<=tip;threadEnds|=!through;
                    float diameter=through?Clearance(d):TapDrill(d),depth=through?0:(tip-layer.entry)/scale*1000+1;
                    var entryPoint=point+inward*layer.entry;
                    bool drilled=Holes(part).Any(h=>Vector3.Distance(h.point,entryPoint)<Mathf.Max(1,d*.3f)*.001f*scale&&h.diameter>=diameter-.05f);
                    if(!drilled)
                    {
                        string error=null;yield return Drill(part,entryPoint,normal,diameter,depth,e=>error=e);
                        if(error!=null){report.Add(part.DisplayName+": "+error);}
                        else report.Add((through?"clearance ⌀":"tapped ⌀")+diameter.ToString("0.#")+(through?"":" × "+depth.ToString("0.#"))+" in "+part.DisplayName);
                    }
                    else report.Add("existing hole in "+part.DisplayName);
                    fixedIds.Add(id);
                }
                // Fix the screw to each part it holds and make them one group.
                var byId=Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).ToDictionary(m=>m.InstanceId);
                if(screw==null){yield break;}
                string group=fixedIds.Select(i=>byId.TryGetValue(i,out var m)?m.GroupId:null).FirstOrDefault(g=>!string.IsNullOrEmpty(g))??System.Guid.NewGuid().ToString("N");
                screw.GroupId=group;
                foreach(var id in fixedIds)
                {
                    if(!byId.TryGetValue(id,out var part))continue;part.GroupId=group;
                    AssemblySystem.AddMate(new MateData{a=screw.InstanceId,b=id,kind="fixed",anchorA=Vector3.zero,anchorB=part.transform.InverseTransformPoint(screw.transform.position),
                        axisA=Vector3.up,axisB=part.transform.InverseTransformDirection(normal)});
                }
                Haptics.Pulse(1,.08f);
                // Through bolt: add a nut on the far side when enough thread sticks out.
                var last=stack.Last();
                if(!threadEnds&&!flush&&(tip-last.exit)/scale*1000>=.8f*d)
                {
                    ModelResponse nut=null;
                    yield return ServiceClient.Call<ModelResponse>("POST","/components",new{kind="std_hex_nut",values=new Dictionary<string,float>{{"bore_diameter",d}}},r=>nut=r,null,120);
                    if(nut!=null)
                    {
                        ParametricModel made=null;yield return BackendClient.Instance.SpawnRemoteModel(nut,m=>made=m);
                        if(made!=null)
                        {
                            made.transform.rotation=Quaternion.FromToRotation(made.transform.up,-normal)*made.transform.rotation;
                            var exitPoint=point+inward*last.exit;
                            made.transform.position+=exitPoint-made.transform.position;
                            // move it so its near face sits on the exit face
                            var b=made.GetWorldBounds();float half=Vector3.Dot(b.extents,new Vector3(Mathf.Abs(inward.x),Mathf.Abs(inward.y),Mathf.Abs(inward.z)));
                            made.transform.position+=inward*(Vector3.Dot(exitPoint-b.center,inward)+half);
                            made.GroupId=group;
                            AssemblySystem.AddMate(new MateData{a=made.InstanceId,b=screw.InstanceId,kind="fixed",anchorA=Vector3.zero,anchorB=screw.transform.InverseTransformPoint(made.transform.position),axisA=Vector3.up,axisB=Vector3.up});
                            report.Add("nut added");
                        }
                    }
                }
                screw.Select();
                AppStatus.Set("Fastened "+screw.DisplayName+" · "+string.Join(" · ",report)+" · fixed together (X to undo)");
            }
            finally{Busy=false;}
        }

        /// <summary>One hole feature on a part (converted to exact CAD first if it is a local template).</summary>
        static IEnumerator Drill(ParametricModel part,Vector3 worldPoint,Vector3 worldNormal,float diameter,float depth,System.Action<string> failed)
        {
            string id=part.InstanceId;
            if(!part.IsRemote)
            {
                string body=LocalCadRequest.For(part);if(body==null){failed("reference mesh, not drilled");yield break;}
                ModelResponse converted=null;string error=null;
                yield return ServiceClient.Call<ModelResponse>("POST","/models/local",Newtonsoft.Json.Linq.JObject.Parse(body),r=>converted=r,e=>error=e,120);
                if(converted==null){failed("could not convert to CAD ("+error+")");yield break;}
                yield return BackendClient.Instance.ReplaceLocalWithCad(part,converted,part.Revision);
                part=Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m.InstanceId==id);
                if(part==null||!part.IsRemote){failed("could not convert to CAD");yield break;}
            }
            if(!part.IsCurrent){failed("still rebuilding");yield break;}
            int revision=part.Revision;var p=CadPoint(part,worldPoint);var n=CadDirection(part,worldNormal);
            ModelResponse result=null;string message=null;
            yield return ServiceClient.Call<ModelResponse>("POST","/cad/models/"+part.RemoteId+"/operations",new{operation="hole",diameter_mm=diameter,depth_mm=depth,
                point_mm=new[]{Round(p.x),Round(p.y),Round(p.z)},normal=new[]{n.x,n.y,n.z}},r=>result=r,e=>message=e,180);
            if(result==null){failed(message??"hole failed");yield break;}
            yield return BackendClient.Instance.ReplaceLocalWithCad(part,result,revision);
        }
        static float Round(float mm)=>Mathf.Round(mm*100)/100;
    }
}
