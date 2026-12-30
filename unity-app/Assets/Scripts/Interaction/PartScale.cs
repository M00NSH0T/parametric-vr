using System.Collections;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Scale a part in proportion (owner, 2026-12-13: "there should also be a way to scale shapes up while maintaining their
    /// proportions"). A starting shape that is not yet CAD scales its own sizes, so Width still reads the true width. A CAD
    /// part (with features, joins or sketches whose sizes are frozen in its history) gets a Scale feature about its base centre;
    /// scaling again changes that feature rather than stacking another. Clay, scans and library hardware are left alone.
    /// </summary>
    public static class PartScale
    {
        public static bool Busy { get; private set; }
        public static bool LastSucceeded { get; private set; }
        public static string LastMessage { get; private set; }

        public static void Prompt(ParametricModel model)
        {
            if(model==null){AppStatus.Set("Select the part to scale first");return;}
            if(!CanScale(model,out string why)){AppStatus.Set(why);return;}
            DimensionNumpad.Prompt("Scale (%) · 200 doubles it",100,"%",percent=>Start(model,percent));
        }
        public static void Start(ParametricModel model,float percent){if(BackendClient.Instance!=null)BackendClient.Instance.StartCoroutine(Run(model,percent));}

        static bool CanScale(ParametricModel model,out string why)
        {
            why=null;
            if(model.IsLocked)why=model.DisplayName+" is locked · unlock it first";
            else if(Sculpt.SculptBody.Of(model)!=null)why="Clay can't be scaled yet · scale the part before sculpting it";
            else if(!string.IsNullOrEmpty(model.HardwareId))why="Library hardware keeps its standard size";
            else if(!model.IsRemote&&LocalCadRequest.For(model)==null)why=model.DisplayName+" is a reference mesh, not CAD, so it can't be scaled";
            return why==null;
        }
        static void Done(bool ok,string message){LastSucceeded=ok;LastMessage=message;AppStatus.Set(message);}

        public static IEnumerator Run(ParametricModel model,float percent)
        {
            LastSucceeded=false;LastMessage=null;
            if(Busy){Done(false,"Still scaling the last part");yield break;}
            if(model==null){Done(false,"Select the part to scale first");yield break;}
            if(!CanScale(model,out string why)){Done(false,why);yield break;}
            if(percent<=0){Done(false,"Scale must be above 0%");yield break;}
            if(Mathf.Abs(percent-100)<1e-4f){Done(true,"Scale unchanged");yield break;}
            float f=percent/100f;Busy=true;
            try
            {
                for(int i=0;i<1800&&model!=null&&!model.IsCurrent;i++)yield return null;
                if(model==null){Done(false,"The part was removed");yield break;}
                if(!model.IsRemote)
                {
                    // A starting shape: every size in mm grows by the same factor, inside each size's limits.
                    var sizes=model.Params.parameters.Where(p=>p.unit=="mm"&&p.value>0).ToList();
                    double most=double.MaxValue,least=0;
                    foreach(var p in sizes){most=System.Math.Min(most,p.max/p.value);least=System.Math.Max(least,p.min/p.value);}
                    if(f>most+1e-9||f<least-1e-9)
                    {Done(false,"This part can go from "+Mathf.CeilToInt((float)least*100)+"% to "+Mathf.FloorToInt((float)most*100)+"% (each size has its own limit)");yield break;}
                    WorkspaceHistory.Record();
                    foreach(var p in sizes){Variables.Bind(model,p.name,null);model.SetParameter(p.name,System.Math.Round(p.value*f,3));}
                    Done(true,"Scaled to "+percent.ToString("0.#")+"% · "+string.Join(" · ",sizes.Take(3).Select(p=>p.label+" "+UnitsUtil.Format((float)p.value,"mm"))));
                    yield break;
                }
                // A CAD part: change its last Scale feature, or add one.
                int last=-1;foreach(var p in model.Params.parameters){var m=System.Text.RegularExpressions.Regex.Match(p.name,@"^op(\d+)_");if(m.Success)last=Mathf.Max(last,int.Parse(m.Groups[1].Value));}
                var existing=last<0?null:model.Params.Get("op"+last+"_scale_percent");
                if(existing!=null)
                {
                    double next=System.Math.Round(existing.value*f,3);
                    if(next<existing.min||next>existing.max){Done(false,"That would be "+next.ToString("0.#")+"% of the original; the limit is "+existing.min+"% to "+existing.max+"%");yield break;}
                    WorkspaceHistory.Record();Variables.Bind(model,existing.name,null);model.SetParameter(existing.name,next);
                    Done(true,"Scaled to "+next.ToString("0.#")+"% of its size before scaling · History has the Scale");yield break;
                }
                ModelResponse result=null;string error=null;int revision=model.Revision;
                AppStatus.Set("Scaling "+model.DisplayName+" to "+percent.ToString("0.#")+"%…");
                yield return ServiceClient.Call<ModelResponse>("POST","/cad/models/"+model.RemoteId+"/operations",new{operation="scale",percent},r=>result=r,e=>error=e,180);
                if(result==null){Done(false,"Scale failed: "+error);yield break;}
                if(model==null||model.Revision!=revision){Done(false,"The part changed while scaling");yield break;}
                WorkspaceHistory.Record();
                yield return BackendClient.Instance.ReplaceLocalWithCad(model,result,revision);
                Done(true,"Scaled to "+percent.ToString("0.#")+"% · exact CAD · History has the Scale · X undoes");
            }
            finally{Busy=false;}
        }
    }
}
