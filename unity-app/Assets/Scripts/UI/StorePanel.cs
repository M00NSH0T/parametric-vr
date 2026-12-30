using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;
using UnityEngine.Networking;

namespace ParametricVR.UI
{
    /// <summary>
    /// Parts from shops: read a product page (or its spec sheet) on the backend, see the
    /// price and the dimensions found, import the part as an editable library model, and
    /// save it to the owner's library. Saved parts list cheapest first within a category;
    /// the backend re-reads every saved link's price weekly. Links can be typed or pasted
    /// here, or sent from the PC or phone at the backend's /shop page.
    /// </summary>
    public class StorePanel : MonoBehaviour
    {
        public static StorePanel Instance;
        GameObject _content,_view;TextMesh _info,_title;
        JObject _draft;JArray _saved=new JArray();JObject _pick;int _page;bool _busy;string _mode="draft";
        public bool Busy=>_busy;
        public JObject Draft=>_draft;
        public JArray Saved=>_saved;
        /// <summary>Latest known price by link and hardware id, for parts lists and labels.</summary>
        public static readonly Dictionary<string,(float price,string currency)> Prices=new Dictionary<string,(float,string)>();
        public static readonly Dictionary<string,(float price,string currency)> HardwarePrices=new Dictionary<string,(float,string)>();
        static readonly Regex Url=new Regex(@"https?://\S+");

        void Awake(){Instance=this;}
        void Start()
        {
            _content=new GameObject("Store parts");_content.transform.SetParent(transform,false);PanelDock.Register(_content);PanelDragHandle.Create(_content.transform,.27f);
            UI3D.Quad(_content.transform,Vector3.zero,new Vector2(.60f,.53f),UI3D.PanelColor);
            _title=UI3D.Label(_content.transform,new Vector3(-.27f,.232f,-.003f),"STORE PARTS  /  PRICES",10);
            var tabs=new (string,Action)[]{("Paste link",PasteLink),("From PC",()=>StartCoroutine(Inbox())),("Spec sheet",AskSpecSheet),("Saved",()=>StartCoroutine(LoadSaved())),("Prices now",()=>StartCoroutine(RefreshPrices()))};
            for(int i=0;i<tabs.Length;i++){var t=tabs[i];UI3D.Button(_content.transform,new Vector3(-.24f+i*.12f,.174f,-.005f),new Vector2(.11f,.037f),t.Item1,t.Item2);}
            _info=UI3D.Label(_content.transform,new Vector3(-.27f,-.15f,-.004f),"Paste a shop link, or send one from the PC",5.5f);
            _content.SetActive(false);
        }

        public void Show(string mode="draft")
        {
            if(_content==null)return;
            if(!_content.activeSelf)PanelDock.Toggle(_content);
            if(mode=="saved")StartCoroutine(LoadSaved());else if(mode=="inbox")StartCoroutine(Inbox());else Render();
            StartCoroutine(LoadPrices());
        }

        // ------------------------------------------------------------------ requests
        public static IEnumerator CallJson(string method,string route,object body,Action<JToken> success,Action<string> failure=null,int timeout=90)
        {
            if(BackendClient.Instance==null){failure?.Invoke("Backend not initialized");yield break;}
            using var request=new UnityWebRequest(BackendClient.Instance.baseUrl.TrimEnd('/')+route,method);
            request.downloadHandler=new DownloadHandlerBuffer();request.timeout=timeout;
            if(body!=null){request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(body,new JsonSerializerSettings{NullValueHandling=NullValueHandling.Ignore})));request.SetRequestHeader("Content-Type","application/json");}
            yield return request.SendWebRequest();
            if(request.result!=UnityWebRequest.Result.Success)
            {
                string message=request.error;
                try{var detail=JObject.Parse(request.downloadHandler.text)["detail"];if(detail?.Type==JTokenType.String)message=detail.ToString();}catch(JsonException){}
                AppStatus.Set(message);failure?.Invoke(message);yield break;
            }
            JToken data=null;try{data=JToken.Parse(request.downloadHandler.text);}catch(JsonException e){AppStatus.Set("Invalid server response: "+e.Message);failure?.Invoke(e.Message);yield break;}
            success?.Invoke(data);
        }

        void PasteLink()
        {
            string clip="";try{clip=GUIUtility.systemCopyBuffer??"";}catch(Exception){}
            var match=Url.Match(clip);
            SpatialKeyboard.Open("Shop page link",match.Success?match.Value:"https://",text=>{text=(text??"").Trim();if(text.Length>8)StartCoroutine(Fetch(text));});
        }
        void AskSpecSheet()
        {
            string initial=_draft?["spec_links"] is JArray links&&links.Count>0?(string)links[0]["url"]:"https://";
            SpatialKeyboard.Open("Spec sheet or drawing link (PDF)",initial,text=>{text=(text??"").Trim();if(text.Length>8)StartCoroutine(Spec(text,false));});
        }

        /// <summary>Reads a product page (or a page's markup handed in, for checks) and shows what was found.</summary>
        public IEnumerator Fetch(string url,string html=null)
        {
            if(_busy)yield break;_busy=true;_mode="draft";_info.text="Reading "+Short(url,60)+" …";
            JToken result=null;yield return CallJson("POST","/shop/fetch",new{url,html},r=>result=r,null,60);
            _busy=false;if(result is JObject d){_draft=d;AppStatus.Set("Found "+Short((string)d["name"],50)+(PriceText(d)!=""?" · "+PriceText(d):""));}
            Render();
            if(result is JObject found&&!((bool?)found["needs_review"]??true))yield return Import(found);
        }
        /// <summary>Models the part from a spec sheet. With ai the backend asks the AI model to read the drawing (an API call).</summary>
        public IEnumerator Spec(string url,bool ai,string pdfBase64=null)
        {
            if(_busy)yield break;_busy=true;_mode="draft";_info.text=ai?"Reading the drawing with AI…":"Reading the spec sheet…";
            var body=new Dictionary<string,object>{{"url",url??""},{"ai",ai},{"name",(string)_draft?["name"]??""},{"product_url",(string)_draft?["url"]??""}};
            if(_draft?["kind"]?.Type==JTokenType.String)body["kind"]=(string)_draft["kind"];
            if(pdfBase64!=null)body["pdf_b64"]=pdfBase64;
            JToken result=null;yield return CallJson("POST","/shop/spec",body,r=>result=r,null,ai?180:60);
            _busy=false;
            if(result is JObject d)
            {
                // Keep the shop's price and links with the dimensions the sheet gave.
                if(_draft!=null){foreach(var key in new[]{"price","currency","price_source","vendor","sku","cad_links","spec_links"})if(_draft[key]!=null&&(d[key]==null||d[key].Type==JTokenType.Null||d[key].ToString()==""||d[key] is JArray a&&a.Count==0))d[key]=_draft[key];
                    if(string.IsNullOrEmpty((string)d["url"]))d["url"]=_draft["url"];}
                _draft=d;AppStatus.Set("Spec sheet read · "+Plan(d));
            }
            Render();
            // A sheet that gives the key dimensions builds the part straight away; Save to library stays the owner's choice.
            if(result is JObject read&&(read["kind"]?.Type==JTokenType.String||read["template"]?.Type==JTokenType.String)&&(ai||!((bool?)read["needs_review"]??true)))yield return Import(read);
        }

        IEnumerator Inbox()
        {
            if(_busy)yield break;_busy=true;JToken result=null;yield return CallJson("GET","/shop/inbox",null,r=>result=r);_busy=false;
            _mode="inbox";Clear();
            var links=result?["links"] as JArray??new JArray();
            string page=BackendClient.Instance!=null?BackendClient.Instance.baseUrl.TrimEnd('/')+"/shop":"/shop";
            _title.text="LINKS FROM THE PC";
            if(links.Count==0)UI3D.Label(_view.transform,new Vector3(-.26f,.11f,-.004f),"No links yet. On the PC or phone open\n"+page+"\nand paste a shop or spec sheet link.",6.5f);
            for(int i=0;i<Mathf.Min(links.Count,4);i++)
            {
                var link=links[links.Count-1-i];string url=(string)link["url"];bool spec=(string)link["kind"]=="spec";
                UI3D.Button(_view.transform,new Vector3(0,.115f-i*.055f,-.006f),new Vector2(.54f,.046f),(spec?"Spec · ":"Shop · ")+Short(url,56),()=>{StartCoroutine(Take(url,spec));});
            }
            if(links.Count>0)Bottom(("Clear list",()=>StartCoroutine(ClearInbox())));
            _info.text=links.Count+" link"+(links.Count==1?"":"s")+" waiting · "+page;
        }
        IEnumerator Take(string url,bool spec)
        {
            yield return CallJson("DELETE","/shop/inbox?url="+UnityWebRequest.EscapeURL(url),null,null);
            if(spec)yield return Spec(url,false);else yield return Fetch(url);
        }
        IEnumerator ClearInbox(){yield return CallJson("DELETE","/shop/inbox",null,null);yield return Inbox();}

        public IEnumerator LoadSaved()
        {
            if(_busy)yield break;_busy=true;
            if(_mode!="saved"){_mode="saved";Clear();_title.text="MY STORE PARTS  /  CHEAPEST FIRST";_info.text="Loading saved parts…";}
            JToken result=null;yield return CallJson("GET","/shop/parts",null,r=>result=r);_busy=false;
            _saved=result?["parts"] as JArray??new JArray();_mode="saved";if(_pick!=null)_pick=_saved.OfType<JObject>().FirstOrDefault(p=>(string)p["id"]==(string)_pick["id"]);
            Render();
        }
        IEnumerator RefreshPrices()
        {
            if(_busy)yield break;_busy=true;_info.text="Re-reading saved prices…";JToken result=null;
            yield return CallJson("POST","/shop/refresh?force=true",null,r=>result=r,null,300);_busy=false;
            AppStatus.Set("Prices re-read for "+(int?)result?["checked"]+" link(s)");yield return LoadPrices();yield return LoadSaved();
        }
        public static IEnumerator LoadPrices()
        {
            JToken result=null;yield return CallJson("GET","/shop/prices",null,r=>result=r,_=>{} ,30);
            if(result==null)yield break;
            Prices.Clear();HardwarePrices.Clear();
            foreach(var p in (result["by_url"] as JObject)?.Properties()??Enumerable.Empty<JProperty>())
                if(p.Value["price"]!=null&&p.Value["price"].Type!=JTokenType.Null)Prices[p.Name]=((float)p.Value["price"],(string)p.Value["currency"]??"");
            foreach(var p in (result["by_hardware"] as JObject)?.Properties()??Enumerable.Empty<JProperty>())
                if(p.Value["price"]!=null&&p.Value["price"].Type!=JTokenType.Null)HardwarePrices[p.Name]=((float)p.Value["price"],(string)p.Value["currency"]??"");
        }
        /// <summary>The known price of a part in the scene, from its store link or hardware id.</summary>
        public static bool PriceOf(ParametricModel model,out float price,out string currency)
        {
            price=0;currency="";if(model==null)return false;
            var match=Url.Match(model.Provenance??"");
            if(match.Success&&Prices.TryGetValue(match.Value,out var known)){price=known.price;currency=known.currency;return true;}
            if(!string.IsNullOrEmpty(model.HardwareId)&&HardwarePrices.TryGetValue(model.HardwareId,out known)){price=known.price;currency=known.currency;return true;}
            return false;
        }

        // ------------------------------------------------------------------ import and save
        /// <summary>Places the draft (or a saved part) as an editable model carrying its store link.</summary>
        public IEnumerator Import(JObject part,Action<ParametricModel> placed=null)
        {
            if(part==null||_busy)yield break;_busy=true;ParametricModel model=null;
            string kind=part["kind"]?.Type==JTokenType.String?(string)part["kind"]:null,template=part["template"]?.Type==JTokenType.String?(string)part["template"]:null;
            var values=new Dictionary<string,float>();foreach(var v in (part["values"] as JObject)?.Properties()??Enumerable.Empty<JProperty>())if(v.Value.Type==JTokenType.Float||v.Value.Type==JTokenType.Integer)values[v.Name]=(float)v.Value;
            if(kind!=null)
            {
                AppStatus.Set("Building "+Short((string)part["name"],40)+" from its dimensions…");ModelResponse result=null;
                yield return ServiceClient.Call<ModelResponse>("POST","/components",new{kind,values},r=>result=r,null,180);
                if(result!=null){WorkspaceHistory.Record();yield return BackendClient.Instance.SpawnRemoteModel(result,created=>model=created);}
            }
            else if(template!=null)
            {
                WorkspaceHistory.Record();model=ParametricModel.CreateLocal(template,WorkspaceState.SpawnPoint());
                if(model!=null)foreach(var v in values)model.SetParameter(v.Key,v.Value);
            }
            else AppStatus.Set("No dimensions to model this part from yet: add its spec sheet");
            if(model!=null)
            {
                model.DisplayName=Short((string)part["name"],48);
                model.Provenance="Store part · "+(string)part["url"]+(PriceText(part)!=""?" · "+PriceText(part)+" when imported":"")+" · "+Plan(part);
                model.Select();
                AppStatus.Set("Imported "+model.DisplayName+(_mode=="draft"?" · Save to library keeps it with its weekly price":""));
            }
            _busy=false;placed?.Invoke(model);Render();
        }
        public IEnumerator SaveDraft()
        {
            if(_draft==null||_busy)yield break;_busy=true;
            var body=new Dictionary<string,object>{{"url",(string)_draft["url"]??""},{"name",(string)_draft["name"]??"Store part"},{"vendor",(string)_draft["vendor"]??""},
                {"sku",(string)_draft["sku"]??""},{"category",(string)_draft["category"]??"Other"},{"values",_draft["values"]??new JObject()},{"currency",(string)_draft["currency"]??""},
                {"spec_url",(string)_draft["spec_url"]??""},{"notes",_draft["notes"]??new JArray()}};
            if(_draft["kind"]?.Type==JTokenType.String)body["kind"]=(string)_draft["kind"];
            if(_draft["template"]?.Type==JTokenType.String)body["template"]=(string)_draft["template"];
            if(_draft["price"]!=null&&_draft["price"].Type!=JTokenType.Null)body["price"]=(float)_draft["price"];
            JToken result=null;yield return CallJson("POST","/shop/parts",body,r=>result=r);_busy=false;
            if(result!=null){AppStatus.Set("Saved "+Short((string)_draft["name"],40)+" to the library · its price is re-read weekly");yield return LoadPrices();}
            Render();
        }
        IEnumerator SetPrice(string id,float price,string currency)
        {
            yield return CallJson("POST","/shop/parts/"+id+"/price",new{price,currency=string.IsNullOrEmpty(currency)?"USD":currency},null);
            yield return LoadPrices();yield return LoadSaved();
        }
        IEnumerator Remove(string id){yield return CallJson("DELETE","/shop/parts/"+id,null,null);_pick=null;yield return LoadSaved();}

        // ------------------------------------------------------------------ views
        void Clear()
        {
            if(_view!=null){_view.SetActive(false);Destroy(_view);}
            _view=new GameObject("Store view");_view.transform.SetParent(_content.transform,false);
        }
        void Bottom(params (string label,Action action)[] buttons)
        {
            float w=.56f/Mathf.Max(1,buttons.Length);
            for(int i=0;i<buttons.Length;i++){var b=buttons[i];UI3D.Button(_view.transform,new Vector3(-.28f+w*(i+.5f),-.205f,-.006f),new Vector2(w-.01f,.042f),b.label,b.action);}
        }
        void Render()
        {
            if(_content==null)return;Clear();
            if(_mode=="saved"){RenderSaved();return;}
            _title.text="STORE PARTS  /  PRICES";
            if(_draft==null){UI3D.Label(_view.transform,new Vector3(-.26f,.11f,-.004f),"Paste a shop link (gear, motor, bearing…),\nor send one from the PC.\nThe part is modelled from the dimensions the page\nor its spec sheet gives, with its price and link.",6.5f);_info.text="";return;}
            var d=_draft;var text=new StringBuilder();
            text.Append(Short((string)d["name"],54)).Append('\n');
            text.Append(PriceText(d)==""?"No price found":PriceText(d)).Append("  ·  ").Append((string)d["vendor"]).Append('\n');
            text.Append(Plan(d)).Append('\n');
            text.Append(Values(d));
            UI3D.Label(_view.transform,new Vector3(-.26f,.145f,-.004f),text.ToString(),6.2f,TextAnchor.UpperLeft);
            var notes=(d["notes"] as JArray)?.Select(n=>(string)n).Where(n=>!string.IsNullOrEmpty(n)).ToArray()??new string[0];
            _info.text=notes.Length>0?string.Join("\n",notes.Take(2)):"Check the values, then Import or Save";
            var buttons=new List<(string,Action)>{("Import model",()=>StartCoroutine(Import(_draft))),("Save to library",()=>StartCoroutine(SaveDraft()))};
            if(!string.IsNullOrEmpty((string)d["url"]))buttons.Add(("Open page",()=>Application.OpenURL((string)_draft["url"])));
            bool review=(bool?)d["needs_review"]??false,ai=(bool?)d["ai_available"]??false;
            if(review&&ai)buttons.Add(("Read with AI",()=>{string doc=(string)_draft["spec_url"];if(string.IsNullOrEmpty(doc)&&_draft["spec_links"] is JArray l&&l.Count>0)doc=(string)l[0]["url"];if(string.IsNullOrEmpty(doc))doc=(string)_draft["url"];StartCoroutine(Spec(doc,true));}));
            else if(d["price"]==null||d["price"].Type==JTokenType.Null)buttons.Add(("Enter price",()=>DimensionNumpad.Prompt("Price",0,"",v=>{_draft["price"]=v;_draft["currency"]="USD";_draft["price_source"]="entered by hand";Render();})));
            Bottom(buttons.ToArray());
        }
        void RenderSaved()
        {
            _title.text="MY STORE PARTS  /  CHEAPEST FIRST";
            var parts=_saved.OfType<JObject>().ToList();int pages=Mathf.Max(1,(parts.Count+3)/4);_page=Mathf.Clamp(_page,0,pages-1);
            if(parts.Count==0){UI3D.Label(_view.transform,new Vector3(-.26f,.11f,-.004f),"No saved store parts yet.\nRead a shop page and press Save to library.",6.5f);_info.text="";return;}
            if(_pick==null)_pick=parts[_page*4<parts.Count?_page*4:0];
            for(int i=0;i<4;i++)
            {
                int n=_page*4+i;if(n>=parts.Count)break;var part=parts[n];
                string label=((bool?)part["cheapest"]==true?"★ ":"")+(PriceText(part)==""?"no price":PriceText(part))+"  "+Short((string)part["name"],30)+"  · "+(string)part["category"];
                var button=UI3D.Button(_view.transform,new Vector3(0,.115f-i*.05f,-.006f),new Vector2(.54f,.044f),label,()=>{_pick=part;Render();});
                button.SetSelected(_pick!=null&&(string)_pick["id"]==(string)part["id"]);
            }
            UI3D.Button(_view.transform,new Vector3(-.20f,-.09f,-.006f),new Vector2(.13f,.035f),"Previous",()=>{_page=(_page-1+pages)%pages;_pick=null;Render();});
            UI3D.Button(_view.transform,new Vector3(.20f,-.09f,-.006f),new Vector2(.13f,.035f),"Next",()=>{_page=(_page+1)%pages;_pick=null;Render();});
            UI3D.Label(_view.transform,new Vector3(0,-.09f,-.004f),(_page+1)+" / "+pages,6,TextAnchor.MiddleCenter);
            var pick=_pick;
            string status=(string)pick["price_status"];string checkedOn=((string)pick["price_checked"]??"");if(checkedOn.Length>=10)checkedOn=checkedOn.Substring(0,10);
            var history=(pick["price_history"] as JArray)?.Select(h=>(float)h["price"]).ToArray()??new float[0];
            _info.text=Short((string)pick["name"],60)+"\n"+(string)pick["vendor"]+" · "+(status=="blocked"?"shop refuses automated reading: enter the price by hand":"checked "+checkedOn)
                +(history.Length>1?" · was "+history[history.Length-2].ToString("0.00"):"")+" · re-read weekly";
            string id=(string)pick["id"],currency=(string)pick["currency"];
            Bottom(("Insert",()=>StartCoroutine(Import(pick))),("Open page",()=>{if(!string.IsNullOrEmpty((string)pick["url"]))Application.OpenURL((string)pick["url"]);}),
                ("Enter price",()=>DimensionNumpad.Prompt("Price",pick["price"]?.Type==JTokenType.Float?(float)pick["price"]:0,currency,v=>StartCoroutine(SetPrice(id,v,currency)))),
                ("Remove",()=>StartCoroutine(Remove(id))));
        }

        // ------------------------------------------------------------------ text
        public static string Money(float price,string currency)
        {
            string sign=currency=="USD"?"$":currency=="GBP"?"£":currency=="EUR"?"€":currency=="CAD"?"C$":currency=="AUD"?"A$":"";
            return sign!=""?sign+price.ToString("0.00"):price.ToString("0.00")+(string.IsNullOrEmpty(currency)?"":" "+currency);
        }
        public static string PriceText(JToken d)
        {
            if(d?["price"]==null||d["price"].Type==JTokenType.Null)return "";
            return Money((float)d["price"],(string)d["currency"]??"");
        }
        static string Plan(JToken d)
        {
            if(d?["kind"]?.Type==JTokenType.String)
            {
                string size=(string)d["from_size"];int page=(d["from_page"] as JArray)?.Count??0,assumed=(d["defaults"] as JArray)?.Count??0;
                return "Model: "+(string)d["kind_title"]+(string.IsNullOrEmpty(size)?"":" "+size)+" · "+page+" dimension"+(page==1?"":"s")+" stated"+(assumed>0?", "+assumed+" assumed":"");
            }
            if(d?["template"]?.Type==JTokenType.String)return "Model: envelope "+(string)d["template"]+" (no matching library family)";
            return "No dimensions found yet";
        }
        static string Values(JToken d)
        {
            var values=d?["values"] as JObject;if(values==null)return "";
            var stated=new HashSet<string>((d["from_page"] as JArray)?.Select(v=>(string)v)??Enumerable.Empty<string>());
            var sized=new HashSet<string>((d["size_values"] as JArray)?.Select(v=>(string)v)??Enumerable.Empty<string>());
            var parts=values.Properties().Take(8).Select(p=>p.Name.Replace('_',' ')+" "+((float)p.Value).ToString("0.##")+(stated.Contains(p.Name)?"":sized.Contains(p.Name)?" (size)":" (assumed)"));
            return string.Join("\n",parts.Select((t,i)=>new{t,i}).GroupBy(x=>x.i/2).Select(g=>string.Join("    ",g.Select(x=>x.t))));
        }
        static string Short(string s,int n){s=s??"";return s.Length>n?s.Substring(0,n-1)+"…":s;}
    }
}
