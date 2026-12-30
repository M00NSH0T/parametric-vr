using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;
using UnityEngine.Networking;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Gear meshing and gear-train ratios (owner: "Gearing ratios are something I'd like to
    /// intuitively be able to calculate in here"). Pick a driver gear, then the gear it drives:
    /// the backend checks the pair (same module and pressure angle, hands, tip clearance) and
    /// returns the centre distance and ratio; parallel external and internal pairs are snapped
    /// to that distance with their teeth interleaved, coupled for the physics preview, and
    /// labelled with the ratio. Describe() reads the whole train from the selected gear.
    /// </summary>
    public static class GearMesh
    {
        public static bool Picking { get; private set; }
        public static float InputRpm=3000,InputTorqueNm=.1f;
        static ParametricModel _driver;
        /// <summary>Per coupled pair (driver id → driven id): the backend's mesh answer.</summary>
        static readonly Dictionary<(string,string),JObject> Results=new Dictionary<(string,string),JObject>();
        static readonly Dictionary<(string,string),TextMesh> Labels=new Dictionary<(string,string),TextMesh>();

        public static bool IsGear(ParametricModel m)=>m!=null&&(m.LibraryKind.StartsWith("gear")||(m.LibraryKind.StartsWith("print_")&&m.LibraryKind.EndsWith("_gear"))||m.LibraryKind=="spur_gear"||m.TemplateId=="spur_gear");
        public static void Begin()
        {
            AssemblySystem.PickingMate=false;DirectEditHandles.Enabled=false;FastenTool.Cancel();MeasureTool.Cancel();Picking=true;
            _driver=IsGear(ParametricModel.Selected)?ParametricModel.Selected:null;
            AppStatus.Set(_driver==null?"Gear mesh: point at the driving gear and pull the trigger":"Gear mesh: now pick the gear that "+_driver.DisplayName+" drives");
        }
        public static void Cancel(){Picking=false;_driver=null;}
        /// <summary>Pointer hook: consumes the click while picking gears.</summary>
        public static bool TryPick(ParametricModel model)
        {
            if(!Picking||model==null)return false;
            if(!IsGear(model)){AppStatus.Set(model.DisplayName+" is not a library gear · pick a gear (Library → Motion → gears)");return true;}
            if(_driver==null||_driver==model){_driver=model;model.Select();AppStatus.Set("Driver: "+model.DisplayName+" · now pick the gear it drives");return true;}
            var driver=_driver;Picking=false;_driver=null;
            BackendClient.Instance?.StartCoroutine(Mesh(driver,model));
            return true;
        }
        static JObject Part(ParametricModel m)
        {
            var values=new JObject();foreach(var p in m.Params.parameters)values[p.name]=p.value;
            return new JObject{["kind"]=string.IsNullOrEmpty(m.LibraryKind)?"gear_spur":m.LibraryKind,["values"]=values};
        }
        static IEnumerator Post(string route,JObject body,System.Action<JObject> done)
        {
            using var request=new UnityWebRequest(BackendClient.Instance.baseUrl.TrimEnd('/')+route,"POST");
            request.uploadHandler=new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body.ToString(Newtonsoft.Json.Formatting.None)));
            request.downloadHandler=new DownloadHandlerBuffer();request.SetRequestHeader("Content-Type","application/json");request.timeout=30;
            yield return request.SendWebRequest();
            if(request.result!=UnityWebRequest.Result.Success){AppStatus.Set("Gear check failed: "+BackendClient.ErrorText(request));yield break;}
            done(JObject.Parse(request.downloadHandler.text));
        }
        /// <summary>Checks a pair and, when it meshes, snaps b to a, couples them and labels the ratio (the Fits palette).</summary>
        public static IEnumerator MeshPair(ParametricModel driver,ParametricModel driven)=>Mesh(driver,driven);
        static IEnumerator Mesh(ParametricModel a,ParametricModel b)
        {
            JObject result=null;
            yield return Post("/gearing/mesh",new JObject{["driver"]=Part(a),["driven"]=Part(b)},r=>result=r);
            if(result==null||a==null||b==null)yield break;
            if(!(bool)result["ok"]){AppStatus.Set("These gears do not mesh: "+string.Join("; ",result["issues"].Select(i=>(string)i)));Haptics.Pulse(.6f,.12f);yield break;}
            float ratio=(float)result["ratio"],centre=(float)result["centre_distance_mm"],shaftAngle=(float)result["shaft_angle_deg"];
            bool reverses=(bool)result["reverses"];
            WorkspaceHistory.Record();
            if(Mathf.Abs(shaftAngle)<.5f&&!b.IsLocked)Snap(a,b,centre*.001f,reverses);
            else AppStatus.Set("Crossed-axis pair checked · place it by hand (snapping covers parallel gears)");
            if(reverses)RobotDrives.AddGear(a.InstanceId,b.InstanceId,ratio);
            Results[(a.InstanceId,b.InstanceId)]=result;Label(a,b,result);
            Haptics.Pulse(.9f,.06f);
            var notes=new List<string>{$"{ratio:0.###} : 1",$"centre {centre:0.##} mm",reverses?"turns the other way":"same direction",$"{(float)result["efficiency"]*100:0}% efficient"};
            if(result["travel_per_rev_mm"]!=null)notes.Add($"{(float)result["travel_per_rev_mm"]:0.#} mm per turn");
            if(result["self_locking"]!=null&&(bool)result["self_locking"])notes.Add("self-locking");
            AppStatus.Set("Meshed · "+string.Join(" · ",notes));
        }
        /// <summary>Put b beside a at the centre distance on parallel axes, bases level, with a
        /// tooth space of b facing a tooth of a. Gear teeth sit at CAD +X (Unity local −X) at phase 0.</summary>
        static void Snap(ParametricModel a,ParametricModel b,float centreMetres,bool external)
        {
            float scale=WorkspaceState.ViewScale;var axis=a.transform.up;
            b.transform.rotation=Quaternion.FromToRotation(b.transform.up,axis)*b.transform.rotation;
            var offset=b.transform.position-a.transform.position;var across=Vector3.ProjectOnPlane(offset,axis);
            if(across.sqrMagnitude<1e-8f)across=a.transform.right;across.Normalize();
            // An internal ring's centre sits on the other side of the pinion.
            b.transform.position=a.transform.position+across*(external?1:-1)*centreMetres*scale;
            if(!external)return;
            int za=Teeth(a),zb=Teeth(b);if(za<3||zb<3)return;
            float pa=360f/za,pb=360f/zb;
            float phaseA=Vector3.SignedAngle(across,a.transform.TransformDirection(Vector3.left),axis);
            float ahead=Mathf.Repeat(phaseA,pa);
            // b's tooth space faces a's tooth: mirrored across the contact, scaled by the tooth counts.
            float target=180f-ahead*za/zb+pb*.5f;
            float phaseB=Vector3.SignedAngle(across,b.transform.TransformDirection(Vector3.left),axis);
            float turn=Mathf.Repeat(target-phaseB,pb);
            b.transform.rotation=Quaternion.AngleAxis(turn,axis)*b.transform.rotation;
        }
        static int Teeth(ParametricModel m)=>Mathf.RoundToInt((float)(m.Params.Get("teeth")?.value??0));
        static void Label(ParametricModel a,ParametricModel b,JObject result)
        {
            var key=(a.InstanceId,b.InstanceId);
            if(!Labels.TryGetValue(key,out var label)||label==null)
            {
                label=ParametricVR.UI.UI3D.Label(null,Vector3.zero,"",9,TextAnchor.MiddleCenter,ParametricVR.UI.UI3D.RunTint);
                label.gameObject.name="Gear ratio label";label.gameObject.AddComponent<GearLabel>().Init(a,b);Labels[key]=label;
            }
            label.text=$"{(float)result["ratio"]:0.##} : 1";
        }

        /// <summary>The train starting at <paramref name="start"/>: each meshed stage, gears on one
        /// shaft (same group) turning together, with speed, torque and direction.</summary>
        public static string Describe(ParametricModel start)
        {
            if(!IsGear(start))return "Select the input gear to read its train.\n\nMesh two gears: Ratios → Mesh, then pick the driver and the driven gear.\nInput "+InputRpm.ToString("0")+" rpm · "+InputTorqueNm.ToString("0.###")+" N·m";
            var byId=Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).ToDictionary(m=>m.InstanceId);
            var lines=new System.Text.StringBuilder();lines.Append("Input ").Append(start.DisplayName).Append(" · ").Append(InputRpm.ToString("0")).Append(" rpm · ").Append(InputTorqueNm.ToString("0.###")).Append(" N·m\n");
            var seen=new HashSet<string>{start.InstanceId};var frontier=new Queue<(ParametricModel gear,float speed,float torque,int sign,float eff)>();
            frontier.Enqueue((start,InputRpm,InputTorqueNm,1,1));int stages=0;float endSpeed=InputRpm,endEff=1;int endSign=1;
            while(frontier.Count>0&&stages<12)
            {
                var (gear,speed,torque,sign,eff)=frontier.Dequeue();
                // gears fixed to the same shaft (grouped) share speed
                if(!string.IsNullOrEmpty(gear.GroupId))foreach(var mate in byId.Values.Where(m=>m.GroupId==gear.GroupId&&IsGear(m)&&seen.Add(m.InstanceId)))frontier.Enqueue((mate,speed,torque,sign,eff));
                foreach(var link in RobotDrives.GearLinks.Where(g=>g.a==gear.InstanceId&&!seen.Contains(g.b)))
                {
                    if(!byId.TryGetValue(link.b,out var driven))continue;seen.Add(link.b);stages++;
                    float stageEff=Results.TryGetValue((link.a,link.b),out var r)?(float)r["efficiency"]:.98f;
                    float s=speed/link.ratio,t=torque*link.ratio*stageEff;
                    lines.Append("→ ").Append(driven.DisplayName).Append("  ").Append(link.ratio.ToString("0.##")).Append(":1  ").Append(s.ToString("0.#")).Append(" rpm  ").Append(t.ToString("0.###")).Append(" N·m  ").Append(-sign>0?"same way":"reversed").Append('\n');
                    frontier.Enqueue((driven,s,t,-sign,eff*stageEff));endSpeed=s;endEff=eff*stageEff;endSign=-sign;
                }
            }
            if(stages==0)lines.Append("Not meshed yet · Ratios → Mesh, then pick the gear it drives");
            else lines.Append("Overall ").Append((InputRpm/Mathf.Max(endSpeed,1e-4f)).ToString("0.##")).Append(" : 1 · ").Append((endEff*100).ToString("0")).Append("% efficient · output ").Append(endSign>0?"same way as input":"reversed");
            return lines.ToString();
        }
    }

    /// <summary>Keeps a ratio label floating between two meshed gears, facing the user.</summary>
    public class GearLabel : MonoBehaviour
    {
        ParametricModel _a,_b;
        public void Init(ParametricModel a,ParametricModel b){_a=a;_b=b;}
        void LateUpdate()
        {
            if(_a==null||_b==null){Destroy(gameObject);return;}
            transform.position=(_a.transform.position+_b.transform.position)*.5f+_a.transform.up*.03f*WorkspaceState.ViewScale;
            if(RigRefs.Head!=null)transform.rotation=Quaternion.LookRotation(transform.position-RigRefs.Head.position,Vector3.up);
        }
    }

    /// <summary>Short controller vibration on the tool (right) hand: snaps, mates, refusals.</summary>
    public static class Haptics
    {
        public static void Pulse(float amplitude,float seconds,bool left=false)
        {
            if(!RigRefs.IsXR||BackendClient.Instance==null)return;
            BackendClient.Instance.StartCoroutine(Run(amplitude,seconds,left?OVRInput.Controller.LTouch:OVRInput.Controller.RTouch));
        }
        static IEnumerator Run(float amplitude,float seconds,OVRInput.Controller hand)
        {
            OVRInput.SetControllerVibration(.6f,amplitude,hand);yield return new WaitForSeconds(seconds);OVRInput.SetControllerVibration(0,0,hand);
        }
    }
}
