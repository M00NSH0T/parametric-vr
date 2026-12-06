using System.Collections;
using System.Globalization;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Net;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Saved views (survey V17: Gravity Sketch Viewpoints, named 1:1 state): four slots holding
    /// where the design space sits, how it is turned and how big it is. Kept between sessions.
    /// </summary>
    public static class SavedViews
    {
        public const int Slots=4;
        static string Key(int slot)=>"ParametricVR.View"+slot;
        public static bool Has(int slot)=>PlayerPrefs.HasKey(Key(slot));
        public static void Save(int slot)
        {
            var m=WorkspaceState.Models;if(m==null)return;
            var p=m.position;var r=m.rotation;float s=m.localScale.x;
            PlayerPrefs.SetString(Key(slot),string.Join(",",new[]{p.x,p.y,p.z,r.x,r.y,r.z,r.w,s}.Select(v=>v.ToString("R",CultureInfo.InvariantCulture))));
            PlayerPrefs.Save();AppStatus.Set("View "+(slot+1)+" saved");
        }
        public static void Go(int slot)
        {
            var m=WorkspaceState.Models;if(m==null)return;
            if(!Has(slot)){AppStatus.Set("View "+(slot+1)+" is empty · Save it first");return;}
            if(AssemblySystem.IsSimulating){AppStatus.Set("Pause physics before changing the view");return;}
            var v=PlayerPrefs.GetString(Key(slot)).Split(',').Select(t=>float.Parse(t,CultureInfo.InvariantCulture)).ToArray();
            if(v.Length<8)return;
            var position=new Vector3(v[0],v[1],v[2]);var rotation=new Quaternion(v[3],v[4],v[5],v[6]);float scale=v[7];
            var runner=BackendClient.Instance;
            if(runner==null){m.SetPositionAndRotation(position,rotation);m.localScale=Vector3.one*scale;}
            else runner.StartCoroutine(Glide(m,position,rotation,scale));
            AppStatus.Set("View "+(slot+1)+(Mathf.Abs(scale-1)<.001f?" · 1 : 1":" · scale "+scale.ToString("0.##")));
        }
        static IEnumerator Glide(Transform m,Vector3 position,Quaternion rotation,float scale)
        {
            var p0=m.position;var r0=m.rotation;float s0=m.localScale.x;
            for(float t=0;t<1;t+=Time.unscaledDeltaTime/.5f)
            {
                if(m==null)yield break;float k=Mathf.SmoothStep(0,1,t);
                m.SetPositionAndRotation(Vector3.Lerp(p0,position,k),Quaternion.Slerp(r0,rotation,k));m.localScale=Vector3.one*Mathf.Lerp(s0,scale,k);yield return null;
            }
            if(m!=null){m.SetPositionAndRotation(position,rotation);m.localScale=Vector3.one*scale;}
        }
    }
}
