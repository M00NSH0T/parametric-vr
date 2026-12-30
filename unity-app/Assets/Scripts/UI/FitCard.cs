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
    /// The fit card (LAB-14..17). When a part goes onto a shaft or into a bore (rides it and is let go, snaps, or is added
    /// from Fits project), or is let go at a shaft it does not fit, a card beside it says how the sizes fit in real-world
    /// terms, what the part does there (Turns / Slides / Locked, defaulted by kind: bearings turn, set-screw parts lock,
    /// plain bores turn), and offers standard sizes that would fit. With two parts selected, Mate opens the card with the
    /// mates their shapes allow instead of asking for surface picks.
    /// </summary>
    public class FitCard : MonoBehaviour
    {
        public static FitCard Current;
        public Fits.Pair Pair;public ParametricModel Moving;public JObject Report;public string Error;
        /// <summary>The card's buttons by caption (for checks and the AI).</summary>
        public readonly List<(string label,Action action)> Actions=new List<(string,Action)>();
        List<(string label,Action action)> _suggestions;
        const float W=.3f;float _closeAt;

        // ---------------------------------------------------------------- when it appears
        /// <summary>Called after a held part is let go (after the release snap).</summary>
        public static void AfterRelease(ParametricModel released)
        {
            if(released==null||BackendClient.Instance==null||AssemblySystem.IsSimulating)return;
            var members=SpatialSelection.Members(released);
            var ride=GrabContact.TakeLastRide();var misfit=GrabContact.TakeLastMisfit();var snap=AssemblySystem.LastSnap;
            bool snapped=snap.moving!=null&&snap.frame==Time.frameCount&&members.Contains(snap.moving);
            ParametricModel moving=null,other=null;
            if(snapped){moving=snap.moving;other=snap.target;}
            else if(ride.held!=null&&members.Contains(ride.held)){moving=ride.held;other=ride.other;}
            else if(misfit.held!=null&&members.Contains(misfit.held)){moving=misfit.held;other=misfit.other;}
            if(moving==null||other==null)return;
            // A part slid along a shaft it was already on shows the card only when the fit needs attention.
            BackendClient.Instance.StartCoroutine(Check(moving,other,snapped,snapped||misfit.held!=null));
        }
        /// <summary>Fetches the fit report for the pair the two parts make and shows it; applies the kind's default mate
        /// to a mate just made when applyDefault is set; shows nothing when the fit is fine and showIfOk is not set.</summary>
        public static IEnumerator Check(ParametricModel moving,ParametricModel other,bool applyDefault,bool showIfOk=true)
        {
            var pair=Fits.Find(moving,other,true)??Fits.Find(moving,other,false);if(pair==null)yield break;
            JObject report=null;string error=null;
            yield return Fetch(pair,r=>report=r,e=>error=e);
            if(moving==null||other==null)yield break;
            if(report!=null&&applyDefault)
            {
                var mate=Fits.MateBetween(pair.pin,pair.bore);string kind=(string)report["default_mate"];
                if(mate!=null&&!string.IsNullOrEmpty(kind)&&mate.kind!=kind&&mate.kind!="slider"&&(string)report["status"]!="blocked")
                {
                    mate.kind=kind;mate.hasReference=false;
                    AppStatus.Set(moving.DisplayName+" on "+other.DisplayName+": "+(string)report["relation"]+((string)report["why"] is string why&&why.Length>0?" ("+why+")":""));
                }
            }
            if(report!=null&&!showIfOk&&(string)report["status"]=="ok")yield break;
            var card=Open(moving);card.Pair=pair;card.Report=report;card.Error=error;card.Render();
        }
        /// <summary>Mate with two parts selected: the mates their shapes allow, best first.</summary>
        public static void Suggest(ParametricModel a,ParametricModel b)
        {
            float Size(ParametricModel m){var s=m.GetWorldBounds().size;return s.x*s.y*s.z;}
            var moving=a.IsLocked||(!b.IsLocked&&Size(b)<Size(a))?b:a;var other=moving==a?b:a;
            var options=new List<(string,Action)>();
            var pair=Fits.Find(moving,other,false);
            if(pair!=null)
            {
                string size=UnitsUtil.Format((moving==pair.bore?pair.pinRadius:pair.boreRadius)*2000,"mm");
                options.Add((moving==pair.bore?"Onto its "+size+" shaft":"Into its "+size+" bore",()=>{
                    WorkspaceHistory.Record();Fits.Mate(pair,moving,"revolute");
                    BackendClient.Instance?.StartCoroutine(Check(moving,other,true));}));
            }
            options.Add(("Faces flush, locked",()=>{
                WorkspaceHistory.Record();
                if(Fits.Flush(moving,other)){Fits.Lock(moving,other);AppStatus.Set(moving.DisplayName+" flush against "+other.DisplayName+" and locked · X undoes");}
                else AppStatus.Set("No face of "+other.DisplayName+" faces "+moving.DisplayName+"; move it beside a face first");
                Current?.Close();}));
            options.Add(("Lock as they are",()=>{WorkspaceHistory.Record();Fits.Lock(moving,other);AppStatus.Set(moving.DisplayName+" locked to "+other.DisplayName+" where it is · X undoes");Current?.Close();}));
            options.Add(("Pick surfaces…",()=>{Current?.Close();AssemblySystem.BeginMatePick("auto");}));
            var card=Open(moving);card.Moving=moving;card.Pair=null;card.Report=null;card._suggestions=options;
            card._title=moving.DisplayName+" + "+other.DisplayName;card.Render();
        }
        string _title;

        static IEnumerator Fetch(Fits.Pair pair,Action<JObject> done,Action<string> failed)
        {
            if(BackendClient.Instance==null){failed("No server connection");yield break;}
            using var request=new UnityWebRequest(BackendClient.Instance.baseUrl.TrimEnd('/')+"/components/fit","POST");
            request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(Fits.Request(pair).ToString(Newtonsoft.Json.Formatting.None)));
            request.downloadHandler=new DownloadHandlerBuffer();request.SetRequestHeader("Content-Type","application/json");request.timeout=20;
            yield return request.SendWebRequest();
            if(request.result!=UnityWebRequest.Result.Success){failed(BackendClient.ErrorText(request));yield break;}
            try{done(JObject.Parse(request.downloadHandler.text));}catch(Exception e){failed("Unreadable fit report: "+e.Message);}
        }

        // ---------------------------------------------------------------- the card
        static FitCard Open(ParametricModel moving)
        {
            if(Current!=null)Destroy(Current.gameObject);
            var go=new GameObject("Fit card");Current=go.AddComponent<FitCard>();Current.Moving=moving;
            var bounds=moving.GetWorldBounds();
            var head=RigRefs.Head!=null?RigRefs.Head.position:Camera.main!=null?Camera.main.transform.position:bounds.center-Vector3.forward;
            var toward=(head-bounds.center);toward.y=0;toward=toward.sqrMagnitude>1e-6f?toward.normalized:Vector3.back;
            var side=Vector3.Cross(Vector3.up,toward).normalized;
            go.transform.position=bounds.center+toward*Mathf.Min(.12f,Vector3.Distance(head,bounds.center)*.3f)+side*(bounds.extents.magnitude+W*.55f)+Vector3.up*.03f;
            go.transform.rotation=Quaternion.LookRotation(go.transform.position-head,Vector3.up);
            Current._closeAt=Time.unscaledTime+45;
            return Current;
        }
        public void Close(){if(Current==this)Current=null;if(this!=null)Destroy(gameObject);}
        void Update(){if(Time.unscaledTime>_closeAt||Moving==null)Close();}

        bool _details;
        static readonly Color Good=new Color(.45f,.95f,.55f),Bad=new Color(1f,.45f,.4f),Warn=new Color(1f,.78f,.3f),Soft=new Color(.7f,.76f,.84f);
        /// <summary>What each relation means for the part, in the owner's terms.</summary>
        static string Meaning(string kind)=>kind switch{
            "revolute"=>"Turns: it spins on the shaft but goes wherever the shaft goes. To slide it along or off, hold the shaft in your other hand.",
            "cylindrical"=>"Slides: it spins and slides along the shaft, and stops at its ends. Pull it sideways and the shaft comes too.",
            "slider"=>"Slides: it slides along the shaft without turning. Pull it sideways and the shaft comes too.",
            "fixed"=>"Locked: it and the shaft move as one piece (set screw, press fit or glue).",
            _=>"Not attached: it moves on its own. Pick one to attach it to the shaft."};
        void Render()
        {
            foreach(Transform child in transform)Destroy(child.gameObject);
            Actions.Clear();_closeAt=Time.unscaledTime+45;
            var content=new GameObject("Content").transform;content.SetParent(transform,false);
            float left=-W*.5f+.014f;float y=-.016f;
            void Text(string text,float size,Color color,int width,int lines)
            {
                foreach(var line in Wrap(text,width).Take(lines)){UI3D.Label(content,new Vector3(left,y,-.003f),line,size,TextAnchor.MiddleLeft,color);y-=size*.0021f+.0022f;}
            }
            string title=_title;
            if(Report!=null)title=(string)Report["title"];else if(_suggestions==null&&Pair!=null)title=Pair.bore.DisplayName+" on "+Pair.pin.DisplayName;
            UI3D.Label(content,new Vector3(left,y,-.003f),Clip(title??"Fit",52),5.2f,TextAnchor.MiddleLeft,Soft);
            UI3D.IconButton(content,new Vector3(W*.5f-.016f,y-.002f,-.003f),new Vector2(.022f,.022f),"cancel","",Close,UI3D.EditTint);
            y-=.02f;
            if(_suggestions!=null)
            {
                Text("Ways to join these two:",7f,UI3D.TextColor,48,1);
                foreach(var (label,action) in _suggestions){y-=.004f;Row(content,ref y,label,action,true);}
            }
            else if(Report==null)Text("Could not check the fit: "+(Error??"no answer"),6f,Warn,58,3);
            else
            {
                string status=(string)Report["status"];var color=status=="ok"?Good:status=="blocked"?Bad:Warn;
                Text((string)Report["verdict"]??(string)Report["summary"],10f,color,30,1);
                Text((string)Report["plain"]??(string)Report["summary"],5.6f,UI3D.TextColor,58,3);
                y-=.004f;
                var pair=Pair;var moving=Moving;
                if(pair!=null&&status!="blocked")
                {
                    var mate=Fits.MateBetween(pair.pin,pair.bore);string kind=mate?.kind;
                    Text("On the shaft it:",5.4f,Soft,58,1);
                    float bw=(W-.028f-.012f)/3;y-=.014f;int i=0;
                    foreach(var (caption,k) in new[]{("Turns","revolute"),("Slides","cylindrical"),("Locked","fixed")})
                    {
                        string chosen=k;
                        Action act=()=>{
                            WorkspaceHistory.Record();Fits.SetKind(pair,moving,chosen);Render();
                            AppStatus.Set(moving.DisplayName+" · "+Meaning(chosen));StopDemo();_demo=StartCoroutine(Demo(pair,chosen));};
                        var x=left+bw*.5f+i*(bw+.006f);bool on=kind==k||(k=="cylindrical"&&kind=="slider");
                        var button=UI3D.Button(content,new Vector3(x,y,-.003f),new Vector2(bw,.026f),caption,act);
                        button.SetSelected(on);Actions.Add((caption,act));
                        if(on)UI3D.Quad(content,new Vector3(x,y-.0165f,-.003f),new Vector2(bw,.0035f),UI3D.Accent,"Chosen");
                        i++;
                    }
                    y-=.024f;
                    Text(Meaning(kind),5f,kind==null?Warn:UI3D.TextColor,64,3);
                    if(mate!=null){y-=.002f;Row(content,ref y,"Detach (move it on its own)",()=>{WorkspaceHistory.Record();AssemblySystem.RemoveMate(mate);AppStatus.Set(moving.DisplayName+" detached from "+pair.Other(moving).DisplayName+" · X undoes");Render();},true);}
                }
                var fixes=(JArray)Report["fixes"];
                if(fixes.Count>0)
                {
                    y-=.006f;Text(status=="ok"?"Other sizes that fit:":"Sizes that fit:",5.4f,Soft,58,1);
                    foreach(JObject fix in fixes){var f=fix;y-=.002f;Row(content,ref y,(string)f["label"],()=>BackendClient.Instance?.StartCoroutine(ApplyFix(f)),false);}
                }
                y-=.004f;
                Row(content,ref y,_details?"Hide the tolerance details":"Why? (real-world tolerances)",()=>{_details=!_details;Render();},true);
                if(_details){y-=.004f;foreach(var note in (JArray)Report["notes"]){Text((string)note,4.4f,Soft,80,6);y-=.003f;}}
            }
            float height=-y+.01f;
            UI3D.Quad(transform,new Vector3(0,-height*.5f,.001f),new Vector2(W,height),UI3D.PanelColor,"Panel");
            content.localPosition=Vector3.zero;
        }
        /// <summary>Shows what a relation means on the part itself: it spins once (Turns), slides along and back (Slides),
        /// or both lift together (Locked), then everything is put back exactly.</summary>
        IEnumerator Demo(Fits.Pair pair,string kind)
        {
            if(pair?.pin==null||pair.bore==null||GrabContact.IsHeld(pair.pin)||GrabContact.IsHeld(pair.bore))yield break;
            float Size(ParametricModel m){var e=m.GetWorldBounds().size;return e.x*e.y*e.z;}
            var spinner=Size(pair.bore)<=Size(pair.pin)?pair.bore:pair.pin;var shaft=pair.Other(spinner);
            var parts=kind=="fixed"?new[]{spinner,shaft}:new[]{spinner};
            var start=parts.Select(m=>(m,m.transform.position,m.transform.rotation)).ToArray();_demoStart=start;
            var axis=shaft.transform.TransformDirection(shaft==pair.pin?pair.pinAxis:pair.boreAxis).normalized;
            var centre=spinner.transform.TransformPoint(spinner==pair.bore?pair.boreCentre:pair.pinCentre);
            float scale=Mathf.Max(WorkspaceState.ViewScale,1e-4f);
            float travel=Mathf.Min(.01f*scale,Mathf.Abs(Fits.Length(pair.pin,pair.pinAxis)-Fits.Length(pair.bore,pair.boreAxis))*.5f);
            const float T=1.1f;
            for(float t=0;t<T;t+=Time.unscaledDeltaTime)
            {
                if(GrabContact.IsHeld(spinner)||GrabContact.IsHeld(shaft)||AssemblySystem.IsSimulating)break;
                float f=t/T;float wave=Mathf.Sin(f*Mathf.PI);
                foreach(var (m,p,r) in start)
                {
                    if(m==null)continue;
                    if(kind=="fixed"){m.transform.SetPositionAndRotation(p+Vector3.up*.006f*scale*wave,r);continue;}
                    var turn=Quaternion.AngleAxis((kind=="revolute"?360:180)*Mathf.SmoothStep(0,1,f),axis);
                    var slide=kind=="revolute"?Vector3.zero:axis*travel*Mathf.Sin(f*2*Mathf.PI);
                    m.transform.SetPositionAndRotation(centre+turn*(p-centre)+slide,turn*r);
                }
                yield return null;
            }
            _demo=null;StopDemo();
        }
        Coroutine _demo;(ParametricModel m,Vector3 p,Quaternion r)[] _demoStart;
        /// <summary>Ends a running demonstration and puts its parts back exactly (unless a hand has taken them).</summary>
        public void StopDemo()
        {
            if(_demo!=null){StopCoroutine(_demo);_demo=null;}
            if(_demoStart==null)return;
            foreach(var (m,p,r) in _demoStart)if(m!=null&&!GrabContact.IsHeld(m))m.transform.SetPositionAndRotation(p,r);
            _demoStart=null;Physics.SyncTransforms();
        }
        void OnDestroy(){StopDemo();if(Current==this)Current=null;}
        void Row(Transform parent,ref float y,string label,Action action,bool wide)
        {
            y-=.016f;
            UI3D.Button(parent,new Vector3(0,y,-.003f),new Vector2(W-.028f,.026f),Clip(label,52),action);
            Actions.Add((label,action));
            y-=.016f;
        }
        /// <summary>Changes the shaft or the bored part to the suggested size, waits for the rebuild, seats it again and re-checks.</summary>
        IEnumerator ApplyFix(JObject fix)
        {
            var pair=Pair;var moving=Moving;if(pair==null||moving==null)yield break;var other=pair.Other(moving);
            var target=(string)fix["side"]=="pin"?pair.pin:pair.bore;
            WorkspaceHistory.Record();
            foreach(var v in ((JObject)fix["values"]).Properties())
            {
                var p=target.Params.Get(v.Name);if(p==null)continue;double mm=(double)v.Value;
                target.SetParameter(v.Name,DisplayUnits.IsLength(p.unit)?mm/1000/UnitsUtil.ToMeters(1,p.unit):mm);
            }
            AppStatus.Set("Changing "+target.DisplayName+": "+(string)fix["label"]+"…");Close();
            for(int i=0;i<900&&target!=null&&!target.IsCurrent;i++)yield return new WaitForSeconds(.1f);
            yield return null;if(moving==null||other==null)yield break;Physics.SyncTransforms();
            if(Fits.MateBetween(moving,other)==null)AssemblySystem.TrySnap(moving);
            yield return Check(moving,other,true);
        }
        /// <summary>Presses the card's button whose caption starts with this text (checks and the AI). False when none.</summary>
        public bool Press(string start)
        {
            var hit=Actions.FirstOrDefault(a=>a.label.StartsWith(start,StringComparison.OrdinalIgnoreCase));
            if(hit.action==null)return false;hit.action();return true;
        }
        static string Clip(string text,int max)=>text.Length<=max?text:text.Substring(0,max-1)+"…";
        static IEnumerable<string> Wrap(string text,int width)
        {
            var line=new StringBuilder();
            foreach(var word in text.Split(' '))
            {
                if(line.Length>0&&line.Length+1+word.Length>width){yield return line.ToString();line.Clear();}
                if(line.Length>0)line.Append(' ');line.Append(word);
            }
            if(line.Length>0)yield return line.ToString();
        }
    }
}
