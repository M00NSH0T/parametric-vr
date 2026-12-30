using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Net;
using ParametricVR.Voice;
using UnityEngine;

namespace ParametricVR.UI
{
    /// <summary>
    /// Ask AI (owner, Quest 2026-12-08): "I can ask it anything - 'what are 10mm in inches' to 'please design a fully
    /// functional drone for me from a raspberry pi'". Questions go to the backend assistant (/assistant), which answers or
    /// builds in this workspace with the product tools; the panel shows the question, the steps it is taking, and the
    /// reply, paged when long. Talk records speech (it sends after a pause), Type opens the keyboard, Stop ends a running
    /// request, New chat forgets the conversation. Follow-ups ("make it bigger") carry the earlier exchange.
    /// The engine button picks who answers (owner, 2026-12-14): Claude (Claude Code on the PC, on the owner's own
    /// Claude plan) or OpenAI (per-call key); the backend's default comes first. The conversation is saved in the open
    /// project and put back when the project is opened (Projects.CaptureChat / RestoreChat), Claude's session included.
    /// Without any AI on the PC a typed or spoken request falls back to the older single-part generator.
    /// </summary>
    public class AssistantPanel : MonoBehaviour
    {
        public static AssistantPanel Instance;
        const float W=.62f,H=.56f;
        const int LineChars=58,PageLines=9;
        GameObject _content;TextMesh _question,_steps,_answer,_pageLabel;UIButton _talk,_prev,_next,_engineButton;
        string _conversation="",_job,_engine="",_session="";JObject _state;int _page;bool _placed;
        readonly List<string> _pages=new List<string>();
        readonly List<string> _engines=new List<string>();
        readonly List<ChatTurn> _turns=new List<ChatTurn>();
        /// <summary>Questions and replies of the current conversation, oldest first (what a project saves).</summary>
        public IReadOnlyList<ChatTurn> Turns=>_turns;
        public string Engine=>_engine;
        public string ConversationId=>_conversation;
        /// <summary>The latest request as the backend reports it (question, status, steps, reply, error).</summary>
        public JObject State=>_state;
        public bool Busy=>_job!=null;
        public int PageCount=>_pages.Count;
        public string AnswerText=>_answer!=null?_answer.text:"";
        public string StepsText=>_steps!=null?_steps.text:"";

        void Awake()
        {
            Instance=this;
            Projects.CaptureChat=CaptureChat;Projects.RestoreChat=RestoreChat;
        }
        void Start()
        {
            _content=new GameObject("Ask AI");_content.transform.SetParent(transform,false);PanelDock.Register(_content);PanelDragHandle.Create(_content.transform,H*.5f);
            UI3D.Quad(_content.transform,Vector3.zero,new Vector2(W,H),UI3D.PanelColor);
            UI3D.Label(_content.transform,new Vector3(-W*.5f+.025f,H*.5f-.03f,-.003f),"ASK AI  ·  anything, or what to build",8);
            float y=H*.5f-.095f;
            _talk=UI3D.IconButton(_content.transform,new Vector3(-.235f,y,-.005f),new Vector2(.11f,.085f),"mic","Talk",Talk,UI3D.RunTint);_talk.gameObject.name="Ask AI talk";
            UI3D.IconButton(_content.transform,new Vector3(-.115f,y,-.005f),new Vector2(.11f,.085f),"sketch","Type",Type,UI3D.CreateTint).gameObject.name="Ask AI type";
            UI3D.IconButton(_content.transform,new Vector3(.005f,y,-.005f),new Vector2(.11f,.085f),"cancel","Stop",Stop,UI3D.DangerTint).gameObject.name="Ask AI stop";
            UI3D.IconButton(_content.transform,new Vector3(.125f,y,-.005f),new Vector2(.11f,.085f),"back","New chat",NewChat,UI3D.ViewTint).gameObject.name="Ask AI new chat";
            _engineButton=UI3D.IconButton(_content.transform,new Vector3(.245f,y,-.005f),new Vector2(.11f,.085f),"assistant","AI",NextEngine,UI3D.EditTint);_engineButton.gameObject.name="Ask AI engine";
            _question=UI3D.Label(_content.transform,new Vector3(-W*.5f+.025f,y-.07f,-.003f),"",6.5f,TextAnchor.UpperLeft,new Color(.7f,.8f,.95f));
            _steps=UI3D.Label(_content.transform,new Vector3(-W*.5f+.025f,y-.11f,-.003f),"",5.5f,TextAnchor.UpperLeft,new Color(.75f,.85f,.75f));
            _answer=UI3D.Label(_content.transform,new Vector3(-W*.5f+.025f,y-.2f,-.003f),"",7,TextAnchor.UpperLeft);
            _prev=UI3D.Button(_content.transform,new Vector3(.17f,-H*.5f+.03f,-.005f),new Vector2(.06f,.04f),"<",()=>Turn(-1));
            _next=UI3D.Button(_content.transform,new Vector3(.27f,-H*.5f+.03f,-.005f),new Vector2(.06f,.04f),">",()=>Turn(1));
            _pageLabel=UI3D.Label(_content.transform,new Vector3(.22f,-H*.5f+.03f,-.003f),"",5.5f,TextAnchor.MiddleCenter);
            VoiceInput.ListeningChanged+=OnListening;
            Render();
            _content.SetActive(false);
            StartCoroutine(LoadEngines());
        }
        IEnumerator LoadEngines()
        {
            JToken status=null;yield return StorePanel.CallJson("GET","/assistant/status",null,r=>status=r,null,15);
            _engines.Clear();
            if(status?["engines"] is JArray list)foreach(var e in list)_engines.Add((string)e);
            if(string.IsNullOrEmpty(_engine)||!_engines.Contains(_engine))_engine=(string)status?["engine"]??"";
            ShowEngine();
        }
        static string EngineLabel(string engine)=>engine=="claude"?"Claude":engine=="openai"?"OpenAI":"AI";
        void ShowEngine(){if(_engineButton!=null)_engineButton.Caption=EngineLabel(_engine);}
        /// <summary>Switches between the engines the PC offers (Claude on the owner's plan, OpenAI per call).</summary>
        public void NextEngine()
        {
            if(_engines.Count==0){StartCoroutine(LoadEngines());AppStatus.Set("Checking which AI the PC offers…");return;}
            int i=_engines.IndexOf(_engine);_engine=_engines[(i+1)%_engines.Count];ShowEngine();
            AppStatus.Set("Ask AI: "+EngineLabel(_engine)+(_engine=="claude"?" (your Claude plan, on the PC)":_engine=="openai"?" (OpenAI key, billed per use)":""));
        }
        void OnDestroy(){VoiceInput.ListeningChanged-=OnListening;}
        void OnListening(bool on)
        {
            if(_talk==null)return;_talk.Caption=on?"Send":"Talk";_talk.SetSelected(on);
            if(on&&(_state==null||(string)_state["status"]!="working"))SetAnswer("Listening… speak, then pause. Tap Send to send now.");
        }

        /// <summary>Opens the panel; the first time it floats beside the view at reading size rather than on the hand.</summary>
        public void Show()
        {
            if(_content==null)return;
            if(!_content.activeSelf)PanelDock.Toggle(_content);
            if(!_placed){_placed=true;var anchor=_content.GetComponent<ControllerPaletteAnchor>();if(anchor!=null){anchor.SetPinned(false,true);anchor.PlaceBesideView();}}
        }
        public void Talk(){Show();if(VoiceInput.Instance!=null)VoiceInput.Instance.Toggle();else AppStatus.Set("Microphone input is not running");}
        public void Type()
        {
            Show();
            SpatialKeyboard.Open("Ask anything, or describe what to build","",text=>{if(!string.IsNullOrWhiteSpace(text))Ask(text.Trim());});
        }
        public void Ask(string text)
        {
            Show();
            if(_job!=null)StartCoroutine(StopJob(_job));
            StartCoroutine(AskRoutine(text));
        }
        public void Stop(){if(_job!=null)StartCoroutine(StopJob(_job));else if(VoiceInput.Instance!=null&&VoiceInput.Instance.Listening)VoiceInput.Instance.Toggle();}
        public void NewChat()
        {
            if(_job!=null)StartCoroutine(StopJob(_job));
            if(_conversation!="")StartCoroutine(StorePanel.CallJson("DELETE","/assistant/conversations/"+_conversation,null,null));
            _conversation="";_session="";_turns.Clear();_state=null;_job=null;Render();AppStatus.Set("New AI conversation");
        }

        ChatSnapshot CaptureChat()=>new ChatSnapshot{conversation_id=_conversation,engine=_engine,claude_session=_session,
            turns=_turns.Select(t=>new ChatTurn{role=t.role,content=t.content}).ToList()};
        /// <summary>Puts back the conversation saved in a project: the backend gets its turns (and Claude's session) under a
        /// fresh id, so the next question carries everything said before; the panel shows the last exchange.</summary>
        public void RestoreChat(ChatSnapshot chat)
        {
            if(_job!=null)StartCoroutine(StopJob(_job));
            _job=null;_turns.Clear();_session="";_conversation="";_state=null;
            if(chat?.turns!=null)_turns.AddRange(chat.turns.Where(t=>t!=null&&(t.role=="user"||t.role=="assistant")&&t.content!=null));
            if(!string.IsNullOrEmpty(chat?.engine))_engine=chat.engine;ShowEngine();
            if(_turns.Count>0)
            {
                _conversation=System.Guid.NewGuid().ToString("N");_session=chat.claude_session??"";
                var body=new{turns=_turns.Select(t=>new{t.role,t.content}).ToArray(),claude_session=_session,engine=_engine};
                if(isActiveAndEnabled)StartCoroutine(StorePanel.CallJson("PUT","/assistant/conversations/"+_conversation,body,null,e=>AppStatus.Set("AI chat not restored on the PC: "+e)));
                var lastQuestion=_turns.LastOrDefault(t=>t.role=="user")?.content??"";var lastReply=_turns.LastOrDefault(t=>t.role=="assistant")?.content??"";
                _state=new JObject{["question"]=lastQuestion,["status"]="done",["steps"]=new JArray(),
                    ["reply"]="(Saved chat, "+_turns.Count/2+" exchange"+(_turns.Count/2==1?"":"s")+". Ask a follow-up to carry on.)\n"+lastReply};
            }
            _page=0;Render();
        }

        IEnumerator AskRoutine(string text)
        {
            _state=new JObject{["question"]=text,["status"]="working",["steps"]=new JArray(),["thinking"]=true};_page=0;Render();
            JToken started=null;string failure=null;
            var runtime=FindFirstObjectByType<WorkshopAIControl>();
            yield return StorePanel.CallJson("POST","/assistant",new{text,conversation_id=_conversation,runtime_id=runtime!=null?runtime.RuntimeId:"",engine=_engine,project=Projects.Current},r=>started=r,e=>failure=e,30);
            if(!(started is JObject job))
            {
                _state["status"]="failed";_state["error"]=failure??"The assistant did not answer";Render();
                // No AI key on the PC (or an older backend): make the part with the single-part generator instead.
                if(failure!=null&&(failure.Contains("OpenAI key")||failure.Contains("Not Found"))&&BackendClient.Instance!=null)
                {_state["error"]=failure+" · trying the part generator instead";Render();yield return BackendClient.Instance.GenerateFromPrompt(text);}
                yield break;
            }
            string id=(string)job["job_id"];_job=id;_conversation=(string)job["conversation_id"]??"";_state=job;Render();
            while(_job==id)
            {
                yield return new WaitForSecondsRealtime(.75f);
                JToken latest=null;yield return StorePanel.CallJson("GET","/assistant/"+id,null,r=>latest=r,null,20);
                if(_job!=id)yield break;
                if(latest is JObject state){_state=state;Render();if((string)state["status"]!="working")break;}
            }
            if(_job==id)_job=null;
            string reply=(string)_state?["reply"];
            if((string)_state?["status"]=="done"&&!string.IsNullOrEmpty(reply))
            {
                _turns.Add(new ChatTurn{role="user",content=text});_turns.Add(new ChatTurn{role="assistant",content=reply});
                if(!string.IsNullOrEmpty((string)_state["claude_session"]))_session=(string)_state["claude_session"];
                if(!string.IsNullOrEmpty((string)_state["engine"]))_engine=(string)_state["engine"];
            }
            if(!string.IsNullOrEmpty(reply))AppStatus.Set("AI: "+reply.Split('\n')[0]);
            else if(!string.IsNullOrEmpty((string)_state?["error"]))AppStatus.Set((string)_state["error"]);
            Haptics.Pulse(.35f,.05f);
        }
        IEnumerator StopJob(string id)
        {
            if(_job==id)_job=null;
            yield return StorePanel.CallJson("POST","/assistant/"+id+"/stop",null,null);
            if(_state!=null&&(string)_state["job_id"]==id&&(string)_state["status"]=="working"){_state["status"]="stopped";Render();}
        }

        /// <summary>Shows a backend request state (also used by the integration checks without a live AI call).</summary>
        public void ShowState(JObject state){_state=state;_page=0;Render();}

        void Render()
        {
            if(_answer==null)return;
            if(_state==null)
            {
                _question.text="";_steps.text="";
                SetAnswer("Tap Talk (or the mic by your left hand) and ask anything:\n“What is 10 mm in inches?”\n“Design a drone around a Raspberry Pi.”\n“Make this bracket 20 % thicker.”");
                return;
            }
            _question.text=Clip(Wrap("You: "+(string)_state["question"],LineChars+8),2);
            var steps=_state["steps"] as JArray??new JArray();string status=(string)_state["status"];
            var shown=steps.Skip(Mathf.Max(0,steps.Count-4)).Select(s=>((string)s["status"]=="failed"?"x  ":(string)s["status"]=="running"?">  ":"+  ")+(string)s["text"]).ToList();
            if(steps.Count>4)shown.Insert(0,(steps.Count-4)+" earlier steps");
            if(status=="working"&&((bool?)_state["thinking"]??false))shown.Add(">  thinking…");
            _steps.text=string.Join("\n",shown);
            float stepHeight=Mathf.Min(shown.Count,5)*.0095f;
            _answer.transform.localPosition=new Vector3(_answer.transform.localPosition.x,H*.5f-.205f-stepHeight,-.003f);
            string body=status=="failed"?"Couldn't finish: "+(string)_state["error"]:status=="stopped"?"Stopped."+((string)_state["reply"] is string r&&r.Length>0&&r!="Stopped."?"\n"+r:""):
                status=="working"?((string)_state["note"] is string n&&n.Length>0?n:steps.Count==0?"Thinking…":"Working on it…"):(string)_state["reply"]??"";
            SetAnswer(body,Mathf.Max(4,PageLines-Mathf.Min(shown.Count,5)+2));
        }
        void SetAnswer(string text,int lines=PageLines)
        {
            _pages.Clear();var all=Wrap(text??"",LineChars).Split('\n');
            for(int i=0;i<all.Length;i+=lines)_pages.Add(string.Join("\n",all.Skip(i).Take(lines)));
            if(_pages.Count==0)_pages.Add("");
            _page=Mathf.Clamp(_page,0,_pages.Count-1);
            _answer.text=_pages[_page];
            bool paged=_pages.Count>1;_prev.gameObject.SetActive(paged);_next.gameObject.SetActive(paged);_pageLabel.text=paged?(_page+1)+" / "+_pages.Count:"";
        }
        void Turn(int step){_page=Mathf.Clamp(_page+step,0,Mathf.Max(0,_pages.Count-1));if(_pages.Count>0){_answer.text=_pages[_page];_pageLabel.text=(_page+1)+" / "+_pages.Count;}}

        static string Clip(string text,int lines){var parts=text.Split('\n');return parts.Length<=lines?text:string.Join("\n",parts.Take(lines))+"…";}
        /// <summary>Wraps at spaces to <paramref name="width"/> characters, keeping the text's own line breaks.</summary>
        public static string Wrap(string text,int width)
        {
            var output=new List<string>();
            foreach(var paragraph in (text??"").Replace("\r","").Split('\n'))
            {
                var line="";
                foreach(var word in paragraph.Split(' '))
                {
                    var w=word;
                    while(w.Length>width){if(line.Length>0){output.Add(line);line="";}output.Add(w.Substring(0,width));w=w.Substring(width);}
                    if(line.Length>0&&line.Length+1+w.Length>width){output.Add(line);line=w;}
                    else line=line.Length==0?w:line+" "+w;
                }
                output.Add(line);
            }
            return string.Join("\n",output);
        }
    }

    /// <summary>
    /// The always-visible microphone beside the left controller (owner, Quest 2026-12-08: "I'd like an icon to click on"
    /// rather than an unlabeled A button). Point the right ray at it (or poke it) and pull the trigger: it starts listening,
    /// turns green and says Send; it sends by itself when you pause. It sits to the left of a pinned palette, facing the head.
    /// </summary>
    public class AssistantMicButton : MonoBehaviour
    {
        UIButton _button;
        void Start()
        {
            _button=UI3D.IconButton(transform,Vector3.zero,new Vector2(.055f,.055f),"mic","Ask AI",()=>{AssistantPanel.Instance?.Talk();Haptics.Pulse(.4f,.03f);},UI3D.RunTint);
            _button.gameObject.name="Ask AI microphone";
            VoiceInput.ListeningChanged+=OnListening;
        }
        void OnDestroy(){VoiceInput.ListeningChanged-=OnListening;}
        void OnListening(bool on){if(_button==null)return;_button.Caption=on?"Send":"Ask AI";_button.SetSelected(on);}
        void LateUpdate()
        {
            bool show=RigRefs.IsXR&&RigRefs.LeftHand!=null&&RigRefs.Head!=null&&RigRefs.LeftHand.position.sqrMagnitude>.01f&&!WristMenu.Open;
            if(_button!=null&&_button.gameObject.activeSelf!=show)_button.gameObject.SetActive(show);
            if(!show)return;
            var head=RigRefs.Head;var right=Vector3.ProjectOnPlane(head.right,Vector3.up).normalized;
            transform.position=RigRefs.LeftHand.position+Vector3.up*.035f-right*.13f;
            transform.rotation=Quaternion.LookRotation(transform.position-head.position,Vector3.up);
        }
    }
}
