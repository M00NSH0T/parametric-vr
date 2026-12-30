using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
    /// Pictures of library parts, drawn by the backend from each family's default part
    /// (GET /components/{kind}/icon) and kept for the session. At most three downloads run at once.
    /// </summary>
    public static class LibraryIcons
    {
        static readonly Dictionary<string,Texture2D> Cache=new Dictionary<string,Texture2D>();
        static readonly Dictionary<string,List<Action<Texture2D>>> Waiting=new Dictionary<string,List<Action<Texture2D>>>();
        static readonly Queue<string> Queue=new Queue<string>();
        static int _running;
        public static void Get(string kind,Action<Texture2D> done)
        {
            if(string.IsNullOrEmpty(kind))return;
            if(Cache.TryGetValue(kind,out var texture)){done(texture);return;}
            if(!Waiting.TryGetValue(kind,out var list)){Waiting[kind]=list=new List<Action<Texture2D>>();Queue.Enqueue(kind);}
            list.Add(done);Pump();
        }
        static void Pump()
        {
            while(_running<3&&Queue.Count>0&&BackendClient.Instance!=null){_running++;BackendClient.Instance.StartCoroutine(Fetch(Queue.Dequeue()));}
        }
        static IEnumerator Fetch(string kind)
        {
            Texture2D texture=null;
            using(var request=UnityWebRequest.Get(BackendClient.Instance.baseUrl.TrimEnd('/')+"/components/"+UnityWebRequest.EscapeURL(kind)+"/icon"))
            {
                request.timeout=90;yield return request.SendWebRequest();
                if(request.result==UnityWebRequest.Result.Success)
                {
                    texture=new Texture2D(2,2,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,name=kind};
                    if(!texture.LoadImage(request.downloadHandler.data)){UnityEngine.Object.Destroy(texture);texture=null;}
                }
            }
            if(texture!=null)Cache[kind]=texture;
            if(Waiting.TryGetValue(kind,out var list)){Waiting.Remove(kind);foreach(var done in list)try{done(texture);}catch(Exception e){Debug.LogException(e);}}
            _running--;Pump();
        }
    }

    /// <summary>
    /// Parts library as pictures (owner: "the menus should be more graphical. Gear icon for gears.
    /// Too many words"). Sections, then categories, then families, each a tile showing a real part;
    /// a family page shows its standard sizes as chips and what it mates with, then Add builds it.
    /// Also holds the gear-train ratio readout and the parts list (BOM).
    /// </summary>
    public class PartsLibraryPanel : MonoBehaviour
    {
        public static PartsLibraryPanel Instance;
        GameObject _content,_page;TextMesh _title,_info;UIButton _back;
        JObject _listing;readonly Dictionary<string,JObject> _families=new Dictionary<string,JObject>();
        string _view="sections",_section,_category,_kind;int _pageIndex;JObject _size;bool _loading;
        const float W=.66f,H=.54f;
        void Awake(){Instance=this;}
        void Start()
        {
            _content=new GameObject("Parts library");_content.transform.SetParent(transform,false);PanelDock.Register(_content);PanelDragHandle.Create(_content.transform,H*.5f+.02f);
            UI3D.Quad(_content.transform,Vector3.zero,new Vector2(W,H),UI3D.PanelColor);
            _back=UI3D.IconButton(_content.transform,new Vector3(-W*.5f+.045f,H*.5f-.04f,-.006f),new Vector2(.06f,.05f),"back","",Back,UI3D.ViewTint);
            _title=UI3D.Label(_content.transform,new Vector3(-W*.5f+.09f,H*.5f-.04f,-.003f),"Parts",12);
            _info=UI3D.Label(_content.transform,new Vector3(-W*.5f+.025f,-H*.5f+.035f,-.003f),"",5.5f);
            _content.SetActive(false);
        }
        public bool Visible=>_content!=null&&_content.activeSelf;
        public void Toggle(){if(_content==null)return;PanelDock.Toggle(_content);if(_content.activeSelf)Open();}
        public void Show(string view=null)
        {
            if(_content==null)return;if(!_content.activeSelf)PanelDock.Toggle(_content);
            if(view!=null){_view=view;_pageIndex=0;}Open();
        }
        /// <summary>Open straight at one category's families (the Fasten tool opens Screws & bolts).</summary>
        public void ShowCategory(string section,string category){_section=section;_category=category;Show("families");}
        static readonly HashSet<string> LocalViews=new HashSet<string>{"history","bom","versions","paint","views","vars","projects"};
        void Open(){if(_listing==null&&!LocalViews.Contains(_view)){if(!_loading)BackendClient.Instance?.StartCoroutine(Load());}else Render();}
        IEnumerator Load()
        {
            _loading=true;_info.text="Loading parts…";
            using(var request=UnityWebRequest.Get(BackendClient.Instance.baseUrl.TrimEnd('/')+"/components"))
            {
                request.timeout=30;yield return request.SendWebRequest();
                if(request.result!=UnityWebRequest.Result.Success){_loading=false;_info.text="Parts library unavailable: "+BackendClient.ErrorText(request);yield break;}
                try
                {
                    _listing=JObject.Parse(request.downloadHandler.text);_families.Clear();
                    foreach(JObject family in (JArray)_listing["components"])_families[(string)family["kind"]]=family;
                }
                catch(Exception e){_listing=null;_info.text="Parts list could not be read: "+e.Message;}
            }
            _loading=false;if(_listing!=null)Render();
        }

        // ---------------------------------------------------------------- navigation
        void Back()
        {
            switch(_view)
            {
                case "family":_view="families";break;
                case "families":_view="categories";break;
                default:_view="sections";break;
            }
            _pageIndex=0;Render();
        }
        void Go(string view){_view=view;_pageIndex=0;if(view=="fits")_fits=null;Render();}
        /// <summary>Inch (US) mode: the library shows only families that come in inch sizes, and only their inch sizes
        /// (owner, 2026-12-20: "I live in the U.S. ... I'd like to see a wider assortment of non-metric parts"). Remembered.</summary>
        public static bool InchOnly{get=>PlayerPrefs.GetInt("parts_inch_only",0)==1;set{PlayerPrefs.SetInt("parts_inch_only",value?1:0);PlayerPrefs.Save();}}
        static bool IsInch(JToken size)=>(bool?)size?["inch"]==true;
        static bool HasInch(JObject family)=>family["sizes"] is JArray sizes&&sizes.Any(IsInch);
        IEnumerable<JObject> Families(string category)=>_families.Values.Where(f=>(string)f["category"]==category&&(!InchOnly||HasInch(f)));
        /// <summary>The sizes the family page lists: only the inch ones in Inch (US) mode.</summary>
        static JArray Sizes(JObject family)=>!InchOnly?(JArray)family["sizes"]:new JArray(((JArray)family["sizes"]).Where(IsInch));
        public void SetInchOnly(bool on){InchOnly=on;_pageIndex=0;if(_listing!=null)Render();}

        void Render()
        {
            if(_page!=null){_page.SetActive(false);Destroy(_page);}
            _page=new GameObject("Library page");_page.transform.SetParent(_content.transform,false);
            _back.gameObject.SetActive(_view!="sections");
            // Pages built from the server's parts list wait for it (Back from a local page such as Parts list used to throw here).
            if(_listing==null&&!LocalViews.Contains(_view)){_title.text="Parts";if(_loading)return;if(BackendClient.Instance!=null)BackendClient.Instance.StartCoroutine(Load());else _info.text="Parts library unavailable: no server connection";return;}
            switch(_view)
            {
                case "categories":RenderCategories();break;
                case "families":RenderFamilies();break;
                case "family":RenderFamily();break;
                case "ratio":RenderRatio();break;
                case "fits":RenderFits();break;
                case "bom":RenderBom();break;
                case "history":RenderHistory();break;
                case "versions":RenderVersions();break;
                case "projects":RenderProjects();break;
                case "paint":RenderPaint();break;
                case "views":RenderViews();break;
                case "vars":RenderVariables();break;
                default:RenderSections();break;
            }
        }
        UIButton Tile(int index,int columns,Vector2 size,float top,string caption,Action action,string libraryKind=null,string glyph=null,Color? tint=null)
        {
            float gap=.012f,x0=-(columns*size.x+(columns-1)*gap)*.5f+size.x*.5f;
            var position=new Vector3(x0+(index%columns)*(size.x+gap),top-(index/columns)*(size.y+gap),-.006f);
            var tile=UI3D.IconButton(_page.transform,position,size,glyph,caption,action,tint);
            if(libraryKind!=null)LibraryIcons.Get(libraryKind,texture=>{if(tile!=null&&texture!=null)tile.SetIcon(texture,Color.white);});
            return tile;
        }
        static string Short(string text,int max)=>text.Length<=max?text:text.Substring(0,max-1)+"…";

        void RenderSections()
        {
            int inchSizes=_families.Values.Sum(f=>((JArray)f["sizes"]).Count(IsInch)),inchFamilies=_families.Values.Count(HasInch);
            _title.text=InchOnly?"Parts · inch (US)":"Parts";
            _info.text=InchOnly?$"Inch (US) on: {inchFamilies} families, {inchSizes} inch sizes (fractional, #-size, UNC/UNF, DP gears) · tap Inch (US) again for everything"
                :"Pick a group · Fits project shows parts sized for what you have · Inch (US) shows only inch sizes · every part is exact CAD with real mass";
            var icons=(JObject)_listing["section_icons"];int i=0;var size=new Vector2(.145f,.118f);const float top=.15f;
            Tile(i++,4,size,top,"Fits project",()=>Go("fits"),null,"fits",UI3D.CreateTint);
            var inch=Tile(i++,4,size,top,InchOnly?"Inch (US): on":"Inch (US)",()=>SetInchOnly(!InchOnly),null,"measure",InchOnly?UI3D.CreateTint:UI3D.ViewTint);
            inch.SetSelected(InchOnly);
            foreach(var section in ((JObject)_listing["sections"]).Properties())
            {
                string name=section.Name;
                if(InchOnly&&!((JArray)section.Value).Any(c=>Families((string)c).Any()))continue;
                Tile(i++,4,size,top,name,()=>{_section=name;Go("categories");},(string)icons?[name]);
            }
            Tile(i++,4,size,top,"Catalog",()=>HardwareLibraryPanel.Instance?.Show(),null,"chip",UI3D.ViewTint);
            Tile(i++,4,size,top,"Ratios",()=>Go("ratio"),null,"ratio",UI3D.RunTint);
            Tile(i++,4,size,top,"Parts list",()=>Go("bom"),null,"bom",UI3D.ViewTint);
        }
        // ---------------------------------------------------------------- fits this project
        JObject _fits;bool _fitsLoading;string _fitsError;
        /// <summary>True once the backend's fits answer for this visit has arrived.</summary>
        public bool FitsReady=>_fits!=null;
        /// <summary>The pages of the Fits view: the project's own parts, then each group the backend found (gears that mesh,
        /// parts for each shaft size), at most ten tiles a page.</summary>
        public List<(string title,string note,List<(string caption,string kind,string glyph,Action add)> tiles)> FitPages()
        {
            var pages=new List<(string,string,List<(string,string,string,Action)>)>();
            // The first page of the project's own parts, then the fitting parts, then the rest of the project's parts.
            var existing=PartFits.InProject().OrderByDescending(e=>e.count).ToList();var more=new List<(string,string,List<(string,string,string,Action)>)>();
            for(int start=0;start<existing.Count;start+=10)
                (start==0?pages:more).Add(("In this project","Tap to add another one beside it",existing.Skip(start).Take(10).Select(e=>(Short(e.name+(e.count>1?" ×"+e.count:""),17),e.kind,e.glyph,(Action)(()=>PartFits.AddAnother(e)))).ToList()));
            AppendGroups(pages);pages.AddRange(more);
            return pages;
        }
        void AppendGroups(List<(string,string,List<(string,string,string,Action)>)> pages)
        {
            if(_fits?["groups"] is JArray groups)
                foreach(JObject group in groups)
                {
                    var items=((JArray)group["items"]).Cast<JObject>().ToList();
                    string note=(string)group["role"]=="gear"?"Tap to add it meshed with the gear (centre distance, teeth lined up, coupled)":"Tap to add it on the shaft (first free spot, mated)";
                    for(int start=0;start<items.Count;start+=10)
                        pages.Add(((string)group["title"],note,items.Skip(start).Take(10).Select(item=>(Short((string)item["label"],17),(string)item["kind"],(string)null,
                            (Action)(()=>{_info.text=Wrap((string)item["title"]+" · "+(string)item["label"]+" · "+(string)item["reason"],92);BackendClient.Instance?.StartCoroutine(PartFits.Add(group,item));}))).ToList()));
                }
        }
        void RenderFits()
        {
            _title.text="Fits this project";
            if(_fits==null&&!_fitsLoading&&_fitsError==null)
            {
                _fitsLoading=true;_info.text="Finding parts that fit your shafts and gears…";
                BackendClient.Instance?.StartCoroutine(PartFits.Fetch(r=>{_fits=r;_fitsLoading=false;if(_view=="fits")Render();},e=>{_fitsError=e;_fitsLoading=false;if(_view=="fits")Render();}));
            }
            var pages=FitPages();
            if(pages.Count==0){_info.text=_fitsLoading?"Finding parts that fit…":_fitsError!=null?"Could not check fits: "+_fitsError:"Add a shaft, gear or motor first: this page offers parts sized to match them";_fitsError=null;return;}
            _pageIndex=Mathf.Clamp(_pageIndex,0,pages.Count-1);var page=pages[_pageIndex];
            UI3D.Label(_page.transform,new Vector3(-W*.5f+.025f,.19f,-.004f),Short(page.title,70),7);
            int i=0;var size=new Vector2(.118f,.118f);
            foreach(var (caption,kind,glyph,add) in page.tiles)Tile(i++,5,size,.11f,caption,add,kind,glyph??(kind==null?"duplicate":null),kind==null?UI3D.ViewTint:(Color?)null);
            Pager(pages.Count);
            var shafts=_fits?["shafts"] is JArray s&&s.Count>0?" · shafts: "+string.Join(", ",s.Select(x=>(string)x["label"])):"";
            _info.text=page.note+shafts+(_fitsLoading?" · checking…":"");_fitsError=null;
        }
        void RenderCategories()
        {
            _title.text=_section+(InchOnly?" · inch":"");var categories=((JArray)_listing["sections"][_section]).Select(c=>(string)c).Where(c=>!InchOnly||Families(c).Any()).ToArray();
            var icons=(JObject)_listing["category_icons"];var size=new Vector2(.118f,.118f);
            const int perPage=10;int pages=Mathf.Max(1,(categories.Length+perPage-1)/perPage);_pageIndex=Mathf.Clamp(_pageIndex,0,pages-1);
            int i=0;
            foreach(var category in categories.Skip(_pageIndex*perPage).Take(perPage))
            {
                string name=category;int count=Families(name).Count();
                Tile(i++,5,size,.135f,Short(name,16),()=>{_category=name;Go("families");},(string)icons?[name]);
            }
            Pager(pages);_info.text=categories.Length+" categories · "+categories.Sum(c=>Families(c).Count())+" part families";
        }
        void RenderFamilies()
        {
            _title.text=_category;var families=Families(_category).ToArray();var size=new Vector2(.118f,.118f);
            const int perPage=10;int pages=Mathf.Max(1,(families.Length+perPage-1)/perPage);_pageIndex=Mathf.Clamp(_pageIndex,0,pages-1);
            int i=0;
            foreach(var family in families.Skip(_pageIndex*perPage).Take(perPage))
            {
                string kind=(string)family["kind"];
                Tile(i++,5,size,.135f,Short((string)family["title"],16),()=>{_kind=kind;_size=null;Go("family");},kind);
            }
            Pager(pages);_info.text=families.Length+" families · pick one to see "+(InchOnly?"inch sizes":"sizes");
        }
        void Pager(int pages)
        {
            if(pages<=1)return;
            UI3D.IconButton(_page.transform,new Vector3(-.12f,-.17f,-.006f),new Vector2(.07f,.045f),"back","",()=>{_pageIndex=(_pageIndex-1+pages)%pages;Render();},UI3D.ViewTint);
            UI3D.Label(_page.transform,new Vector3(0,-.17f,-.004f),(_pageIndex+1)+" / "+pages,8,TextAnchor.MiddleCenter);
            UI3D.IconButton(_page.transform,new Vector3(.12f,-.17f,-.006f),new Vector2(.07f,.045f),"next","",()=>{_pageIndex=(_pageIndex+1)%pages;Render();},UI3D.ViewTint);
        }
        void RenderFamily()
        {
            if(!_families.TryGetValue(_kind??"",out var family)){Go("sections");return;}
            _title.text=Short((string)family["title"],34);
            // Big picture on the left, sizes on the right.
            var picture=UI3D.Icon(_page.transform,new Vector3(-.2f,.07f,-.004f),.2f,null,Color.white);
            LibraryIcons.Get(_kind,texture=>{if(picture!=null&&texture!=null){picture.sharedMaterial=UI3D.IconMaterial(texture,Color.white);picture.enabled=true;}});
            var sizes=Sizes(family);const int perPage=12;int pages=Mathf.Max(1,(sizes.Count+perPage-1)/perPage);_pageIndex=Mathf.Clamp(_pageIndex,0,pages-1);
            for(int n=0;n<perPage;n++)
            {
                int index=_pageIndex*perPage+n;if(index>=sizes.Count)break;var size=(JObject)sizes[index];
                var chip=UI3D.Button(_page.transform,new Vector3(.005f+(n%3)*.105f,.15f-(n/3)*.047f,-.006f),new Vector2(.1f,.04f),Short((string)size["label"],15),()=>{_size=size;Render();});
                chip.SetSelected(ReferenceEquals(size,_size));
            }
            if(pages>1)
            {
                UI3D.IconButton(_page.transform,new Vector3(.02f,-.05f,-.006f),new Vector2(.06f,.04f),"back","",()=>{_pageIndex=(_pageIndex-1+pages)%pages;Render();},UI3D.ViewTint);
                UI3D.Label(_page.transform,new Vector3(.11f,-.05f,-.004f),(_pageIndex+1)+" / "+pages,7,TextAnchor.MiddleCenter);
                UI3D.IconButton(_page.transform,new Vector3(.2f,-.05f,-.006f),new Vector2(.06f,.04f),"next","",()=>{_pageIndex=(_pageIndex+1)%pages;Render();},UI3D.ViewTint);
            }
            UI3D.IconButton(_page.transform,new Vector3(-.2f,-.12f,-.006f),new Vector2(.2f,.07f),"create","Add",()=>BackendClient.Instance?.StartCoroutine(Add(_kind,_size)),UI3D.CreateTint);
            string chosen=_size==null?"default size":(string)_size["label"];
            _info.text=Wrap((string)family["summary"]+" · "+chosen,92)+(string.IsNullOrEmpty((string)family["mates"])?"":"\nMates: "+Wrap((string)family["mates"],86));
        }
        static string Wrap(string text,int width)
        {
            var builder=new System.Text.StringBuilder();int line=0;
            foreach(var word in text.Split(' ')){if(line+word.Length>width){builder.Append('\n');line=0;}builder.Append(word).Append(' ');line+=word.Length+1;}
            return builder.ToString().TrimEnd();
        }
        /// <summary>Build a library part (optionally a standard size) and place it in front of the user.</summary>
        public static IEnumerator Add(string kind,JObject size=null)
        {
            var values=new Dictionary<string,float>();
            if(size?["values"] is JObject chosen)foreach(var value in chosen.Properties())values[value.Name]=(float)value.Value;
            yield return AddValues(kind,values);
        }
        /// <summary>Build a library part with explicit values (AI bridge, checks); missing values use the family defaults.</summary>
        public static IEnumerator AddValues(string kind,Dictionary<string,float> values)
        {
            AppStatus.Set("Building "+kind.Replace('_',' ')+"…");ModelResponse result=null;
            yield return ServiceClient.Call<ModelResponse>("POST","/components",new{kind,values},r=>result=r,null,180);
            if(result!=null){WorkspaceHistory.Record();yield return BackendClient.Instance.SpawnRemoteModel(result);}
        }

        // ---------------------------------------------------------------- gear ratios
        void RenderRatio()
        {
            _title.text="Gear ratios";
            var lines=GearMesh.Describe(ParametricModel.Selected);
            UI3D.Label(_page.transform,new Vector3(-W*.5f+.03f,.14f,-.004f),lines,7.5f);
            Tile(0,4,new Vector2(.13f,.1f),-.08f,"Mesh",()=>{GearMesh.Begin();PanelDock.CloseAll();},null,"ratio",UI3D.EditTint);
            Tile(1,4,new Vector2(.13f,.1f),-.08f,"rpm ×2",()=>{GearMesh.InputRpm*=2;Render();},null,"next",UI3D.ViewTint);
            Tile(2,4,new Vector2(.13f,.1f),-.08f,"rpm ÷2",()=>{GearMesh.InputRpm=Mathf.Max(1,GearMesh.InputRpm/2);Render();},null,"back",UI3D.ViewTint);
            Tile(3,4,new Vector2(.13f,.1f),-.08f,"Gears",()=>{_section="Motion";_category="Spur & helical gears";Go("families");},"gear_spur");
            _info.text="Select the input gear, then read the train · Mesh snaps two gears at the right centre distance";
        }

        // ---------------------------------------------------------------- feature history
        /// <summary>One feature of a part: its op number, operation and parameters (op{n}_{operation}_{field}).</summary>
        public struct Feature{public int number;public string operation,prefix;public List<ParameterDef> values;public bool enabled;}
        static readonly System.Text.RegularExpressions.Regex FeatureName=new System.Text.RegularExpressions.Regex(@"^op(\d+)_([a-z]+)_(.+)$");
        public static List<Feature> Features(ParametricModel model)
        {
            var features=new Dictionary<int,Feature>();if(model==null)return new List<Feature>();
            foreach(var parameter in model.Params.parameters)
            {
                var match=FeatureName.Match(parameter.name);if(!match.Success)continue;
                int number=int.Parse(match.Groups[1].Value);
                if(!features.TryGetValue(number,out var feature))feature=new Feature{number=number,operation=match.Groups[2].Value,prefix="op"+number+"_"+match.Groups[2].Value+"_",values=new List<ParameterDef>(),enabled=true};
                if(match.Groups[3].Value=="enabled")feature.enabled=parameter.value>=.5;else feature.values.Add(parameter);
                features[number]=feature;
            }
            return features.Values.OrderBy(f=>f.number).ToList();
        }
        static readonly Dictionary<string,string> FeatureGlyph=new Dictionary<string,string>{{"hole","hole"},{"pocket","hole"},{"boss","create"},{"profile","sketch"},{"sweep","sweep"},
            {"shell","shell"},{"array","array"},{"combine","union"},{"groove","revolve"},{"pull","pushpull"},{"mirror","mirror"},{"fillet","fillet"},{"chamfer","chamfer"},{"taper","pushpull"},{"thread","thread"}};
        static string FeatureTitle(Feature f)
        {
            string name=f.operation=="profile"?"Sketch":char.ToUpper(f.operation[0])+f.operation.Substring(1);
            var main=f.values.FirstOrDefault(v=>v.name.EndsWith("_diameter")||v.name.EndsWith("_extrude")||v.name.EndsWith("_radius")||v.name.EndsWith("_thickness")||v.name.EndsWith("_count"));
            if(main!=null)name+=" "+(main.unit=="count"?main.value.ToString("0"):DisplayUnits.Convert(main.value,main.unit,DisplayUnits.For(main.unit)).ToString(DisplayUnits.Imperial?"0.###":"0.#"));
            return name;
        }
        int _feature=-1;
        /// <summary>Feature timeline of the selected part: tap a feature, then suppress / restore it,
        /// roll the part back to it (every later feature suppressed) or bring everything back.</summary>
        void RenderHistory()
        {
            var model=ParametricModel.Selected;_title.text="History";
            var features=Features(model);
            if(model==null||features.Count==0)
            {
                UI3D.Label(_page.transform,new Vector3(-W*.5f+.03f,.12f,-.004f),model==null?"Select a part to see its features":"No features yet on "+model.DisplayName+"\n\nHoles, sketches, sweeps, shells, arrays, fillets and\nmirrors you add appear here in order.",7.5f);
                _info.text="Every feature keeps its own values and can be switched off";return;
            }
            int perPage=10,pages=(features.Count+perPage-1)/perPage;_pageIndex=Mathf.Clamp(_pageIndex,0,pages-1);
            if(_feature>=features.Count)_feature=-1;
            var size=new Vector2(.112f,.1f);
            for(int i=_pageIndex*perPage,slot=0;i<features.Count&&slot<perPage;i++,slot++)
            {
                var f=features[i];int index=i;
                var tile=Tile(slot,5,size,.16f,(index+1)+" "+FeatureTitle(f),()=>{_feature=index;Render();},null,FeatureGlyph.TryGetValue(f.operation,out var g)?g:"parameters",f.enabled?UI3D.EditTint:new Color(.42f,.44f,.48f,1));
                tile.SetSelected(index==_feature);
            }
            float row=-.115f;var small=new Vector2(.1f,.075f);
            if(pages>1)
            {
                UI3D.IconButton(_page.transform,new Vector3(.27f,.06f,-.006f),new Vector2(.05f,.05f),"next","",()=>{_pageIndex=(_pageIndex+1)%pages;Render();},UI3D.ViewTint);
            }
            if(_feature>=0)
            {
                var f=features[_feature];
                UI3D.IconButton(_page.transform,new Vector3(-.24f,row,-.006f),small,f.enabled?"cancel":"check",f.enabled?"Suppress":"Restore",()=>SetEnabled(model,features,_feature,_feature,!f.enabled),f.enabled?UI3D.DangerTint:UI3D.RunTint);
                UI3D.IconButton(_page.transform,new Vector3(-.13f,row,-.006f),small,"undo","Roll back",()=>RollBack(model,features,_feature),UI3D.EditTint);
                _info.text=(_feature+1)+" "+FeatureTitle(f)+(f.enabled?"":" (suppressed)")+" · "+string.Join(" · ",f.values.Take(5).Select(v=>(v.label??v.name).Replace(char.ToUpper(f.operation[0])+f.operation.Substring(1)+" ","")+" "+(v.unit=="count"?v.value.ToString("0"):DisplayUnits.Convert(v.value,v.unit,DisplayUnits.For(v.unit)).ToString("0.##")+" "+DisplayUnits.For(v.unit))));
            }
            else _info.text=model.DisplayName+" · "+features.Count+" feature"+(features.Count==1?"":"s")+" · "+features.Count(f=>!f.enabled)+" suppressed · tap one to change it";
            UI3D.IconButton(_page.transform,new Vector3(-.02f,row,-.006f),small,"redo","All on",()=>SetEnabled(model,features,0,features.Count-1,true),UI3D.RunTint);
            UI3D.IconButton(_page.transform,new Vector3(.09f,row,-.006f),small,"parameters","Values",ParameterPanel.ToggleAdvanced,UI3D.EditTint);
            UI3D.IconButton(_page.transform,new Vector3(.2f,row,-.006f),small,"undo","Undo",()=>{WorkspaceHistory.Undo();Render();},UI3D.ViewTint);
        }
        void RollBack(ParametricModel model,List<Feature> features,int to)
        {
            if(!Editable(model))return;WorkspaceHistory.Record();
            for(int i=0;i<features.Count;i++)Set(model,features[i],i<=to);
            AppStatus.Set("Rolled back to feature "+(to+1)+" · later features suppressed, not deleted (All on brings them back)");Render();
        }
        void SetEnabled(ParametricModel model,List<Feature> features,int from,int to,bool on)
        {
            if(!Editable(model))return;WorkspaceHistory.Record();
            for(int i=from;i<=to&&i<features.Count;i++)Set(model,features[i],on);
            AppStatus.Set(from==to?(on?"Restored ":"Suppressed ")+FeatureTitle(features[from]):"All features on");Render();
        }
        static bool Editable(ParametricModel model)
        {
            if(model==null)return false;
            if(model.IsLocked||AssemblySystem.IsSimulating){AppStatus.Set("Pause physics and unanchor the part to change its history");return false;}
            return true;
        }
        static void Set(ParametricModel model,Feature f,bool on){if(model.Params.Get(f.prefix+"enabled")!=null)model.SetParameter(f.prefix+"enabled",on?1:0);}

        // ---------------------------------------------------------------- versions and paint
        string _pickedVersion;
        /// <summary>Versions of the open project (owner, 2026-12-14: the version button was unclear). Save now / Save with a
        /// note keep a dated copy; tap a version to pick it, then Restore it (undoable) or make a new project from it.</summary>
        void RenderVersions()
        {
            _title.text="Versions of "+Short(Versions.Owner,26);var entries=Versions.List();var size=new Vector2(.112f,.1f);
            var picked=entries.FirstOrDefault(e=>e.path==_pickedVersion);bool has=picked.path!=null;
            Tile(0,5,size,.16f,"Save now",()=>{Versions.Save();Render();},null,"save",UI3D.RunTint);
            Tile(1,5,size,.16f,"Save with note…",()=>SpatialKeyboard.Open("Note for this version","",note=>{Versions.Save(note);Render();}),null,"save",UI3D.RunTint);
            Tile(2,5,size,.16f,has?"Restore it":"Restore (pick one)",()=>{if(has){Versions.Restore(picked.path);_pickedVersion=null;Render();}else AppStatus.Set("Tap a version below first");},null,"history",has?UI3D.RunTint:new Color(.42f,.44f,.48f,1));
            Tile(3,5,size,.16f,has?"New project from it":"New project (pick one)",()=>{if(has){Versions.NewProjectFrom(picked);_pickedVersion=null;}else AppStatus.Set("Tap a version below first");},null,"create",has?UI3D.CreateTint:new Color(.42f,.44f,.48f,1));
            int slot=5;
            if(System.IO.File.Exists(Versions.AutosavePath))
                Tile(slot++,5,size,.16f,"Autosave "+System.IO.File.GetLastWriteTime(Versions.AutosavePath).ToString("HH:mm"),()=>{_pickedVersion=Versions.AutosavePath;Render();},null,"load",_pickedVersion==Versions.AutosavePath?UI3D.RunTint:UI3D.ViewTint);
            foreach(var entry in entries.Take(15-slot))
            {var e=entry;Tile(slot++,5,size,.16f,e.time.ToString(e.time.Date==DateTime.Today?"HH:mm":"MMM d HH:mm")+(e.label==""?"":"\n"+Short(e.label,14)),()=>{_pickedVersion=e.path;Render();},null,e.path==_pickedVersion?"check":"history",e.path==_pickedVersion?UI3D.RunTint:UI3D.ViewTint);}
            if(_pickedVersion==Versions.AutosavePath)picked=new Versions.Entry{path=Versions.AutosavePath,time=System.IO.File.GetLastWriteTime(Versions.AutosavePath),label="autosave"};
            _info.text=entries.Count==0?"No versions of "+Versions.Owner+" yet · Save now keeps a dated copy of the parts and AI chat · the last "+Versions.KeepCount+" are kept on the headset":
                "Tap a version, then Restore it (X undoes) or make a new project from it · "+Versions.Owner+" keeps its last "+Versions.KeepCount+" versions on the headset";
        }
        bool _importMode,_refreshing;
        /// <summary>The Projects page with Import on: tapping a project adds its parts here (voice "import parts").</summary>
        public void ShowImport(){_importMode=true;Show("projects");}
        /// <summary>Projects (owner, 2026-12-14): Save, Save as, New, Import parts (tap a project to add its parts here),
        /// Where (Headset, This PC, OneDrive, Google Drive, a LAN folder), Add network folder, then the projects kept there.</summary>
        void RenderProjects()
        {
            var current=Projects.Current;bool remote=Projects.Location!=Projects.Headset;
            _title.text=(_importMode?"Import parts from…":"Projects")+(string.IsNullOrEmpty(current)?"":" · "+Short(current,20));
            var size=new Vector2(.112f,.1f);
            Tile(0,5,size,.16f,string.IsNullOrEmpty(current)?"Save…":"Save",()=>{Projects.Save();Render();},null,"save",UI3D.RunTint);
            Tile(1,5,size,.16f,"Save as…",()=>Projects.SaveAsPrompt(),null,"save",UI3D.RunTint);
            Tile(2,5,size,.16f,"New",()=>{Projects.New();Render();},null,"create",UI3D.CreateTint);
            Tile(3,5,size,.16f,_importMode?"Importing · tap to stop":"Import parts…",()=>{_importMode=!_importMode;Render();},null,"load",_importMode?UI3D.RunTint:UI3D.ViewTint);
            Tile(4,5,size,.16f,"Where: "+Short(Projects.LocationLabel,12),()=>{_refreshing=true;Projects.NextLocation(()=>{_refreshing=false;Render();});},null,"backend",UI3D.ViewTint);
            if(Projects.Locations.Count==0&&!_refreshing){_refreshing=true;Projects.Refresh(()=>{_refreshing=false;if(_view=="projects")Render();});}
            List<Projects.Entry> entries;
            if(remote)
            {
                if(Projects.RemoteEntries==null&&!_refreshing){_refreshing=true;Projects.Refresh(()=>{_refreshing=false;if(_view=="projects")Render();});}
                entries=Projects.RemoteEntries??new List<Projects.Entry>();
            }
            else entries=Projects.List();
            var rowSize=new Vector2(.2f,.09f);int slot=0;
            Tile(slot++,3,rowSize,.04f,"Add network folder…",()=>{_refreshing=true;Projects.AddFolderPrompt(()=>{_refreshing=false;Render();});},null,"backend",UI3D.ViewTint);
            const int perPage=7;int pages=Mathf.Max(1,(entries.Count+perPage-1)/perPage);_pageIndex=Mathf.Clamp(_pageIndex,0,pages-1);
            foreach(var entry in entries.Skip(_pageIndex*perPage).Take(perPage))
            {
                var e=entry;string when=e.time.ToString(e.time.Date==DateTime.Today?"HH:mm":"MMM d");
                string detail=e.legacy?when:when+" · "+e.parts+" parts"+(e.exchanges>0?" · AI":"");
                bool open=e.name==current&&!e.legacy;
                var tile=Tile(slot++,3,rowSize,.04f,Short(e.name,20)+"\n"+detail,()=>
                {
                    if(_importMode){_importMode=false;Projects.ImportEntry(e,Render);}
                    else Projects.OpenEntry(e,Render);
                },null,_importMode?"load":open?"check":"load",open&&!_importMode?UI3D.RunTint:UI3D.ViewTint);
                tile.gameObject.name="Project "+e.name;
            }
            if(pages>1)Tile(8,3,rowSize,.04f,"More "+(_pageIndex+1)+"/"+pages,()=>{_pageIndex=(_pageIndex+1)%pages;Render();},null,"next",UI3D.ViewTint);
            string where=remote?Projects.LocationLabel+(Projects.RemoteFolder==""?"":" ("+Short(Projects.RemoteFolder,40)+")")+" and the headset":"the headset";
            _info.text=Projects.RemoteError!=""?Projects.RemoteError:
                remote&&Projects.RemoteEntries==null?"Loading projects from "+Projects.LocationLabel+"…":
                _importMode?"Tap a project to add its parts to this one (placed in front of you · X undoes)":
                entries.Count==0?"No projects on "+Projects.LocationLabel+" yet · Save keeps the project on "+where:
                "Tap a project to open it (X undoes) · saved on "+where+" · Where: switches location";
        }
        void RenderViews()
        {
            _title.text="Views";var size=new Vector2(.112f,.1f);
            for(int i=0;i<SavedViews.Slots;i++)
            {
                int slot=i;bool saved=SavedViews.Has(slot);
                Tile(i,4,size,.16f,saved?"Go "+(slot+1):"Empty "+(slot+1),()=>SavedViews.Go(slot),null,"view",saved?UI3D.ViewTint:new Color(.42f,.44f,.48f,1));
                Tile(i+4,4,size,.16f,"Save "+(slot+1),()=>{SavedViews.Save(slot);Render();},null,"save",UI3D.RunTint);
            }
            Tile(8,4,size,.16f,"1 : 1",WorkspaceState.ResetView,null,"recenter",UI3D.ViewTint);
            _info.text="Save where and how big the design sits, then come back to it · views are kept between sessions";
        }
        void RenderVariables()
        {
            _title.text="Variables";var size=new Vector2(.112f,.075f);
            var list=Variables.All;int rows=Mathf.Min(list.Count,5);
            for(int i=0;i<rows;i++)
            {
                var v=list[i];string name=v.name;
                double step=v.unit=="deg"?5:v.unit=="count"?1:DisplayUnits.LengthUnit=="in"?DisplayUnits.Convert(1/16.0,"in",v.unit):DisplayUnits.Convert(1,"mm",v.unit);
                int links=Variables.LinkedCount(name);
                Tile(i*4,4,size,.17f,name+" = "+UnitsUtil.Format(v.value,v.unit)+(links>0?" · "+links+" linked":""),()=>{Variables.LinkFocused(name);Render();},null,"variable",UI3D.EditTint);
                Tile(i*4+1,4,size,.17f,"− "+UnitsUtil.Format(step,v.unit),()=>{Variables.Step(name,-step);Render();},null,"minus",UI3D.EditTint);
                Tile(i*4+2,4,size,.17f,"+ "+UnitsUtil.Format(step,v.unit),()=>{Variables.Step(name,step);Render();},null,"plus",UI3D.EditTint);
                Tile(i*4+3,4,size,.17f,"Remove",()=>{Variables.Remove(name);Render();},null,"delete",UI3D.DangerTint);
            }
            Tile(rows*4,4,size,.17f,"New from dimension",()=>{Variables.FromFocused();Render();},null,"variable",UI3D.RunTint);
            _info.text=list.Count==0?"Tap a dimension, then New · or say \"variable wall 3 mm\" · type wall*2 or width/2 in any entry"
                :"Tap a dimension, then a variable to link it · changing a variable updates every linked dimension"+(list.Count>rows?" · "+(list.Count-rows)+" more by voice":"");
        }
        void RenderPaint()
        {
            var model=ParametricModel.Selected;_title.text="Paint";
            if(model==null){UI3D.Label(_page.transform,new Vector3(-W*.5f+.03f,.12f,-.004f),"Select a part to colour it or give it a material",7.5f);_info.text="";return;}
            var swatch=new Vector2(.085f,.07f);
            for(int i=0;i<Appearance.Colours.Length;i++){var c=Appearance.Colours[i];Tile(i,6,swatch,.18f,"",()=>Appearance.SetColour(ParametricModel.Selected,c),null,"paint",c);}
            var size=new Vector2(.112f,.075f);
            for(int i=0;i<Appearance.Materials.Length;i++){var m=Appearance.Materials[i];Tile(i,5,size,0f,m.name,()=>{Appearance.SetMaterial(ParametricModel.Selected,m);Render();},null,"paint",m.color);}
            var paint=model.GetComponent<PartPaint>();
            _info.text=model.DisplayName+" · "+(paint!=null&&paint.material!=""?paint.material+" · ":"")+model.DensityKgM3.ToString("0")+" kg/m³ · material sets density (mass, physics)";
        }

        // ---------------------------------------------------------------- parts list
        void RenderBom()
        {
            _title.text="Parts list";
            var parts=FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
            var rows=parts.GroupBy(p=>string.IsNullOrEmpty(p.LibraryKind)?p.DisplayName:p.DisplayName+" · "+p.LibraryKind)
                .Select(g=>{bool known=StorePanel.PriceOf(g.First(),out float price,out string currency);return (name:g.Key,count:g.Count(),grams:g.Sum(Mass)*1000,price:known?price:-1f,currency:currency);})
                .OrderByDescending(r=>r.grams).ToArray();
            var text=new System.Text.StringBuilder();
            foreach(var row in rows.Take(14))text.Append(row.count).Append(" ×  ").Append(Short(row.name,40)).Append("   ").Append(row.grams.ToString("0.#")).Append(" g")
                .Append(row.price>=0?"   "+StorePanel.Money(row.price*row.count,row.currency):"").Append('\n');
            if(rows.Length>14)text.Append("… and ").Append(rows.Length-14).Append(" more\n");
            UI3D.Label(_page.transform,new Vector3(-W*.5f+.03f,.16f,-.004f),text.Length==0?"No parts yet":text.ToString(),6.5f);
            var priced=rows.Where(r=>r.price>=0).ToArray();var currencies=priced.Select(r=>r.currency).Distinct().ToArray();
            string cost=priced.Length==0?"":currencies.Length==1?" · "+StorePanel.Money(priced.Sum(r=>r.price*r.count),currencies[0])+" for "+priced.Length+" priced line"+(priced.Length==1?"":"s"):" · prices in "+currencies.Length+" currencies";
            _info.text=parts.Length+" parts · "+(parts.Sum(Mass)*1000).ToString("0")+" g total (CAD volume × material density)"+cost;
            if(Time.realtimeSinceStartup-_bomPricesAt>60){_bomPricesAt=Time.realtimeSinceStartup;StartCoroutine(BomPrices());}
        }
        float _bomPricesAt=-999;
        System.Collections.IEnumerator BomPrices(){yield return StorePanel.LoadPrices();if(_content!=null&&_content.activeSelf&&_title.text=="Parts list")Render();}
        static float Mass(ParametricModel part)
        {
            var mesh=part.GeometryMesh();if(mesh==null)return 0;
            var scale=part.transform.lossyScale;float volume=Mathf.Abs(SignedVolume(mesh))*scale.x*scale.y*scale.z/Mathf.Pow(Mathf.Max(WorkspaceState.ViewScale,1e-4f),3);
            return volume*part.DensityKgM3;
        }
        static float SignedVolume(Mesh mesh)
        {
            var v=mesh.vertices;var t=mesh.triangles;double sum=0;
            for(int i=0;i<t.Length;i+=3)sum+=Vector3.Dot(v[t[i]],Vector3.Cross(v[t[i+1]],v[t[i+2]]))/6.0;
            return (float)sum;
        }
    }
}
