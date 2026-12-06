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
        static readonly HashSet<string> LocalViews=new HashSet<string>{"history","bom","versions","paint","views","vars"};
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
        void Go(string view){_view=view;_pageIndex=0;Render();}
        IEnumerable<JObject> Families(string category)=>_families.Values.Where(f=>(string)f["category"]==category);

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
                case "bom":RenderBom();break;
                case "history":RenderHistory();break;
                case "versions":RenderVersions();break;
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
            _title.text="Parts";_info.text="Pick a group · every part is exact CAD with real mass";
            var icons=(JObject)_listing["section_icons"];int i=0;var size=new Vector2(.145f,.15f);
            foreach(var section in ((JObject)_listing["sections"]).Properties())
            {
                string name=section.Name;
                Tile(i++,4,size,.13f,name,()=>{_section=name;Go("categories");},(string)icons?[name]);
            }
            Tile(i++,4,size,.13f,"Catalog",()=>HardwareLibraryPanel.Instance?.Show(),null,"chip",UI3D.ViewTint);
            Tile(i++,4,size,.13f,"Ratios",()=>Go("ratio"),null,"ratio",UI3D.RunTint);
            Tile(i++,4,size,.13f,"Parts list",()=>Go("bom"),null,"bom",UI3D.ViewTint);
        }
        void RenderCategories()
        {
            _title.text=_section;var categories=((JArray)_listing["sections"][_section]).Select(c=>(string)c).ToArray();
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
            Pager(pages);_info.text=families.Length+" families · pick one to see sizes";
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
            var sizes=(JArray)family["sizes"];const int perPage=12;int pages=Mathf.Max(1,(sizes.Count+perPage-1)/perPage);_pageIndex=Mathf.Clamp(_pageIndex,0,pages-1);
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
            {"shell","shell"},{"array","array"},{"combine","union"},{"mirror","mirror"},{"fillet","fillet"},{"chamfer","chamfer"},{"taper","pushpull"},{"thread","thread"}};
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
        void RenderVersions()
        {
            _title.text="Versions";var entries=Versions.List();var size=new Vector2(.112f,.1f);
            Tile(0,5,size,.16f,"Save now",()=>{Versions.Save();Render();},null,"save",UI3D.RunTint);
            int slot=1;
            if(System.IO.File.Exists(Versions.AutosavePath))
                Tile(slot++,5,size,.16f,"Autosave "+System.IO.File.GetLastWriteTime(Versions.AutosavePath).ToString("HH:mm"),()=>Versions.Restore(Versions.AutosavePath),null,"load",UI3D.ViewTint);
            foreach(var entry in entries.Take(15-slot))
            {var e=entry;Tile(slot++,5,size,.16f,e.time.ToString(e.time.Date==DateTime.Today?"HH:mm":"MMM d HH:mm")+(e.label==""?"":" "+Short(e.label,10)),()=>Versions.Restore(e.path),null,"history",UI3D.ViewTint);}
            _info.text=entries.Count==0?"No saved versions yet · Save now keeps a dated copy (last "+Versions.Keep+" kept) · autosave every 2 min":"Tap a version to restore it · X undoes a restore · last "+Versions.Keep+" kept";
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
                .Select(g=>(name:g.Key,count:g.Count(),grams:g.Sum(Mass)*1000)).OrderByDescending(r=>r.grams).ToArray();
            var text=new System.Text.StringBuilder();
            foreach(var row in rows.Take(14))text.Append(row.count).Append(" ×  ").Append(Short(row.name,46)).Append("   ").Append(row.grams.ToString("0.#")).Append(" g\n");
            if(rows.Length>14)text.Append("… and ").Append(rows.Length-14).Append(" more\n");
            UI3D.Label(_page.transform,new Vector3(-W*.5f+.03f,.16f,-.004f),text.Length==0?"No parts yet":text.ToString(),6.5f);
            _info.text=parts.Length+" parts · "+(parts.Sum(Mass)*1000).ToString("0")+" g total (CAD volume × material density)";
        }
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
