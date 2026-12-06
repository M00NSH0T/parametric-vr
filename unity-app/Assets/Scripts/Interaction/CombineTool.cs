using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Booleans between parts (survey: Tinkercad hole shapes, Fusion/Onshape Combine, SketchUp
    /// Procedural Subtract). Select the part to keep, choose Join, Cut or Intersect, then pull the
    /// trigger on the other part: it is merged into, cut out of or intersected with the kept part
    /// and removed. The result stays exact CAD; the boolean is a history feature whose mode can be
    /// changed later (History → Values), and X undoes it.
    /// </summary>
    public static class CombineTool
    {
        public static bool Picking { get; private set; }
        public static bool Busy { get; private set; }
        static ParametricModel _keep;static string _mode="union";

        public static void Begin(string mode)
        {
            AssemblySystem.PickingMate=false;FastenTool.Cancel();GearMesh.Cancel();MeasureTool.Cancel();
            var selected=ParametricModel.Selected;_mode=mode;
            if(selected==null){Picking=false;AppStatus.Set("Select the part to keep, then choose "+Verb(mode));return;}
            _keep=selected;Picking=true;
            AppStatus.Set(Verb(mode)+" "+_keep.DisplayName+": point at the part to "+(mode=="cut"?"cut away":mode=="intersect"?"intersect with":"join on")+" and pull the trigger · it is used up");
        }
        public static void Cancel(){Picking=false;_keep=null;}
        static string Verb(string mode)=>mode=="cut"?"Cut":mode=="intersect"?"Intersect":"Join";

        /// <summary>Pointer hook: consumes the click while picking the second part.</summary>
        public static bool TryPick(ParametricModel model)
        {
            if(!Picking||model==null)return false;
            if(model==_keep){AppStatus.Set("Pick the other part");return true;}
            Picking=false;var keep=_keep;_keep=null;
            if(keep==null){AppStatus.Set("The kept part was removed");return true;}
            BackendClient.Instance?.StartCoroutine(Run(keep,model,_mode));return true;
        }

        static Vector3 ToCad(Vector3 u)=>new Vector3(-u.x,-u.z,u.y);
        static Vector3 ToUnity(Vector3 c)=>new Vector3(-c.x,c.z,-c.y);
        /// <summary>The tool part's CAD frame in the kept part's CAD frame: 3x4 row-major, mm.</summary>
        public static float[] Matrix(ParametricModel keep,ParametricModel tool)
        {
            var turn=Quaternion.Inverse(keep.transform.rotation)*tool.transform.rotation;
            var t=ToCad(keep.transform.InverseTransformPoint(tool.transform.position))*1000;
            var c0=ToCad(turn*ToUnity(Vector3.right));var c1=ToCad(turn*ToUnity(Vector3.up));var c2=ToCad(turn*ToUnity(Vector3.forward));
            return new[]{c0.x,c1.x,c2.x,t.x, c0.y,c1.y,c2.y,t.y, c0.z,c1.z,c2.z,t.z};
        }

        public static IEnumerator Run(ParametricModel keep,ParametricModel tool,string mode)
        {
            if(Busy){AppStatus.Set("Still combining the last parts");yield break;}
            if(AssemblySystem.IsSimulating){AppStatus.Set("Pause physics before combining parts");yield break;}
            if(keep.IsLocked||tool.IsLocked){AppStatus.Set("Unanchor both parts to combine them");yield break;}
            if(!keep.IsCurrent||!tool.IsCurrent){AppStatus.Set("Wait for the parts to finish rebuilding");yield break;}
            Busy=true;
            try
            {
                AppStatus.Set(Verb(mode)+"ing "+keep.DisplayName+" and "+tool.DisplayName+"…");
                string keepId=null,toolId=null,error=null;
                yield return RemoteId(keep,id=>keepId=id,e=>error=e);
                if(keepId!=null)yield return RemoteId(tool,id=>toolId=id,e=>error=e);
                if(keepId==null||toolId==null){AppStatus.Set(Verb(mode)+" failed: "+error);yield break;}
                var values=tool.Params.parameters.ToDictionary(p=>p.name,p=>(float)p.value);
                ModelResponse result=null;int revision=keep.Revision;var matrix=Matrix(keep,tool);
                yield return ServiceClient.Call<ModelResponse>("POST","/cad/models/"+keepId+"/combine",new{tool_id=toolId,tool_values=values,mode,matrix},r=>result=r,e=>error=e,240);
                if(result==null){AppStatus.Set(Verb(mode)+" failed: "+error);yield break;}
                WorkspaceHistory.Record();
                yield return BackendClient.Instance.ReplaceLocalWithCad(keep,result,revision);
                if(tool!=null){tool.gameObject.SetActive(false);Object.Destroy(tool.gameObject);}
                Haptics.Pulse(.7f,.06f);
                AppStatus.Set(result.name+" · exact CAD · History lists the "+Verb(mode).ToLowerInvariant()+" · X undoes");
            }
            finally{Busy=false;}
        }
        /// <summary>The part's stored CAD id; a local template is converted first (the part itself is left as it is).</summary>
        static IEnumerator RemoteId(ParametricModel part,System.Action<string> done,System.Action<string> failed)
        {
            if(part.IsRemote&&!string.IsNullOrEmpty(part.RemoteId)){done(part.RemoteId);yield break;}
            string body=LocalCadRequest.For(part);if(body==null){failed(part.DisplayName+" is a reference mesh, not CAD");yield break;}
            ModelResponse converted=null;string error=null;
            yield return ServiceClient.Call<ModelResponse>("POST","/models/local",Newtonsoft.Json.Linq.JObject.Parse(body),r=>converted=r,e=>error=e,120);
            if(converted==null){failed("could not convert "+part.DisplayName+" to CAD ("+error+")");yield break;}
            done(converted.model_id);
        }
    }
}
