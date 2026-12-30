using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Net;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ParametricVR.EditorTools
{
    /// <summary>
    /// Menu crawl (owner, Quest test 2026-12-06: "I didn't test the other menus, but I hope you can a bit more next go"). It
    /// opens every palette page and selection-bar context and presses each button through the handler a controller trigger
    /// click calls (UIButton.OnPointerClick). It reports exceptions, error logs, and buttons with no visible effect (no status
    /// message and no change to parts, selection, tools, panels, units or view). Each press starts from the same state: one
    /// local box selected, no tool active, panels closed. Buttons that quit, overwrite the owner's saved workspace, write export
    /// files, or call paid AI or camera services are listed but not pressed.
    /// <para>Run: Unity -batchmode -executeMethod ParametricVR.EditorTools.MenuCrawl.Run, with PARAMETRICVR_TEST_BACKEND for
    /// CAD actions and PARAMETRICVR_CRAWL_REPORT for the report path (default: menu-crawl-report.txt beside the project).</para>
    /// </summary>
    [InitializeOnLoad]
    public static class MenuCrawl
    {
        const string Flag="ParametricVR.MenuCrawl";const int PerRoot=40;
        static MenuCrawl(){if(SessionState.GetBool(Flag,false))EditorApplication.update+=Check;}
        public static void Run(){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);SessionState.SetBool(Flag,true);EditorApplication.EnterPlaymode();}
        static void Check()
        {
            if(!EditorApplication.isPlaying||Time.frameCount<4)return;
            EditorApplication.update-=Check;SessionState.SetBool(Flag,false);
            var app=new GameObject("App").AddComponent<AppBootstrap>();app.StartCoroutine(Guard(Crawl()));
        }
        static IEnumerator Guard(IEnumerator crawl)
        {
            while(true)
            {
                bool next;try{next=crawl.MoveNext();}catch(Exception e){Debug.LogException(e);Write("CRAWL ABORTED: "+e);EditorApplication.Exit(1);yield break;}
                if(!next)break;yield return crawl.Current;
            }
            EditorApplication.Exit(0);
        }

        /// <summary>Why a button is not pressed, or null.</summary>
        static string NotPressed(string caption)
        {
            var c=caption.Replace("\n"," ").Trim();
            if(c=="Exit"||c=="Confirm")return "quits the app";
            if(c=="Save"||c=="Load"||c.StartsWith("Version")||c.Contains("Save workspace")||c.Contains("Load workspace"))return "reads or overwrites the owner's saved workspace";
            if(c=="STL"||c=="STEP"||c=="Drawing"||c.StartsWith("Export"))return "writes an export file";
            if(c=="3MF")return "writes an export file and opens it in Bambu Studio on the PC";
            if(c=="Read with AI")return "calls a paid AI service";
            if(c=="Prices now")return "reads every saved shop page and supplier page over the internet";
            if(c=="Describe"||c.StartsWith("Generate")||c.Contains("Meshy")||c.StartsWith("Capture")||c=="Camera")return "calls a paid AI or camera service";
            return null;
        }

        static readonly List<string> Errors=new List<string>(),Statuses=new List<string>();
        static readonly StringBuilder Report=new StringBuilder();
        static void Log(string message,string stack,LogType type)
        {
            if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)Errors.Add(message.Split('\n')[0]+(type==LogType.Exception&&stack!=null?" @ "+stack.Split('\n').FirstOrDefault(l=>l.Contains("ParametricVR"))?.Trim():""));
        }
        static void Status(string message){if(message!="crawl reset")Statuses.Add(message);}
        static void Write(string text)
        {
            var path=Environment.GetEnvironmentVariable("PARAMETRICVR_CRAWL_REPORT");
            if(string.IsNullOrEmpty(path))path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../menu-crawl-report.txt"));
            File.WriteAllText(path,Report+(text??""));
        }

        sealed class Root{public string name;public Func<IEnumerator> open;}
        static IEnumerator Frames(int n){for(int i=0;i<n;i++)yield return null;}
        static IEnumerator Seconds(float s){float until=Time.realtimeSinceStartup+s;while(Time.realtimeSinceStartup<until)yield return null;}
        static ParametricModel _box;

        static List<Root> Roots()
        {
            var roots=new List<Root>();
            void Add(string name,Action open)=>roots.Add(new Root{name=name,open=()=>Once(open)});
            foreach(var page in new[]{"Create","Part","Assemble","Analyze","Library","Files"}){string p=page;Add("Workbench · "+p,()=>WorkbenchPanel.Instance.ShowPage(p));}
            foreach(var tab in new[]{"Holes","Finish","Shape","Symmetry","Curves"}){string t=tab;Add("CAD tools · "+t,()=>CadToolsPanel.Instance.Show(t));}
            foreach(var page in new[]{"Joints","Drives","Simulate","Motor import"}){string p=page;Add("Robotics · "+p,()=>RoboticsPanel.Instance.Show(p));}
            Add("Stress and flow",()=>EngineeringPanel.Instance.Toggle());
            roots.Add(new Root{name="Parts library · sections",open=LibrarySections});
            foreach(var view in new[]{"paint","history","bom","ratio","views","vars"}){string v=view;Add("Parts library · "+v,()=>PartsLibraryPanel.Instance.Show(v));}
            Add("Hardware catalog",()=>HardwareLibraryPanel.Instance.Show());
            Add("Store parts",()=>StorePanel.Instance.Show());
            Add("Ask AI",()=>AssistantPanel.Instance.Show());
            Add("Scan",()=>ScanPanel.Instance.Show());
            Add("Selection bar · part",()=>{});
            Add("Selection bar · edges",()=>{var b=_box.GeometryMesh().bounds;var t=_box.transform;FeaturePick.PickAt(t.TransformPoint(new Vector3(b.center.x,b.max.y,b.min.z+.0005f)),t.up);});
            Add("Selection bar · face",()=>{var b=_box.GeometryMesh().bounds;var t=_box.transform;FeaturePick.PickAt(t.TransformPoint(new Vector3(b.center.x,b.max.y,b.center.z)),t.up);});
            Add("Sketch bar (extrude from a face)",()=>{var b=_box.GeometryMesh().bounds;var t=_box.transform;SketchTool.BeginOnFace(_box,t.TransformPoint(new Vector3(b.center.x,b.max.y,b.center.z)),t.up,false);});
            return roots;
        }
        static IEnumerator Once(Action open){open();yield return Frames(3);}
        static IEnumerator LibrarySections()
        {
            PartsLibraryPanel.Instance.Show("sections");
            yield return Seconds(.5f);
            for(int i=0;i<200&&PartsLibraryPanel.Instance.GetType().GetField("_listing",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)?.GetValue(PartsLibraryPanel.Instance)==null;i++)yield return Seconds(.1f);
            PartsLibraryPanel.Instance.Show("sections");yield return Frames(3);
        }

        static IEnumerator ResetState()
        {
            SketchTool.End();PathCopy.Cancel();FastenTool.Cancel();GearMesh.Cancel();MeasureTool.Cancel();CombineTool.Cancel();
            AssemblySystem.PickingMate=false;AssemblySystem.StopSimulation();if(VehicleControl.Active)VehicleControl.End();
            CadToolsPanel.Instance?.CancelPlace();Gizmo.Hide();if(SectionView.Active)SectionView.Toggle();if(ExplodeView.Exploded)ExplodeView.Toggle();
            DirectEditHandles.Enabled=false;DirectEditHandles.ShowDimensions=false;SpatialSelection.Multi=false;FeaturePick.ClearPicks();
            var numpad=UnityEngine.Object.FindFirstObjectByType<DimensionNumpad>();if(numpad!=null)numpad.gameObject.SetActive(false);
            var keyboard=UnityEngine.Object.FindFirstObjectByType<SpatialKeyboard>();if(keyboard!=null)keyboard.gameObject.SetActive(false);
            PanelDock.CloseAll();if(WorkbenchPanel.Instance!=null)WorkbenchPanel.Instance.gameObject.SetActive(false);
            if(DisplayUnits.LengthUnit!="mm")DisplayUnits.Set("metric");
            for(int i=0;i<300&&CadToolsPanel.Instance!=null&&CadToolsPanel.Instance.Busy;i++)yield return Seconds(.1f);
            foreach(var m in UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None)){m.gameObject.SetActive(false);UnityEngine.Object.Destroy(m.gameObject);}
            yield return null;
            _box=ParametricModel.CreateLocal("box",new Vector3(0,1.1f,.6f));_box.Select();
            AppStatus.Set("crawl reset");yield return Frames(3);
        }

        static string Key(Transform t){var parts=new List<string>();for(var x=t;x!=null;x=x.parent)parts.Add(x.name);parts.Reverse();return string.Join("/",parts);}
        static List<UIButton> Visible()=>UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None).Where(b=>b.isActiveAndEnabled&&b.gameObject.activeInHierarchy).ToList();

        sealed class State
        {
            public int models;public string selected,revision,tools,units,paint;public float viewScale;public HashSet<string> buttons,labels;
            public static State Take()
            {
                var sel=ParametricModel.Selected;
                return new State{models=UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Count(m=>m.gameObject.activeInHierarchy),
                    selected=sel!=null?sel.InstanceId+"#"+sel.GetInstanceID():"none",revision=sel!=null?sel.Revision+"|"+string.Join(",",sel.Params.parameters.Select(p=>p.name+"="+p.value)):"",
                    tools=string.Join(",",new[]{SketchTool.Active?"sketch":null,PathCopy.Active?"path copy":null,FastenTool.Picking?"fasten":null,GearMesh.Picking?"gear mesh":null,
                        MeasureTool.Picking?"measure":null,CombineTool.Picking?"combine":null,AssemblySystem.PickingMate?"mate":null,AssemblySystem.IsSimulating?"physics":null,
                        Gizmo.Active?"gizmo":null,SectionView.Active?"section":null,ExplodeView.Exploded?"exploded":null,DirectEditHandles.Enabled?"push/pull":null,
                        DirectEditHandles.ShowDimensions?"dimensions":null,SpatialSelection.Multi?"multi":null,DimensionNumpad.IsOpen?"numpad":null,SpatialKeyboard.IsOpen?"keyboard":null,
                        CadToolsPanel.Instance!=null&&CadToolsPanel.Instance.Placing!=null?"placing "+CadToolsPanel.Instance.Placing:null,VehicleControl.Active?"drive":null,
                        GrabContact.Enabled?"solid":"ghost",AssemblySystem.SnapOnRelease?"snap":"no snap",EngineeringPanel.PickingBoundary?"boundary pick":null,RoboticsPanel.PickingPivot?"pivot pick":null,
                        FeaturePick.HasEdges?"edges":null,FeaturePick.HasFace?"face":null}.Where(s=>s!=null)),
                    units=DisplayUnits.LengthUnit,viewScale=WorkspaceState.ViewScale,buttons=new HashSet<string>(Visible().Select(b=>Key(b.transform)+"|"+b.Caption)),
                    paint=sel!=null?ParametricVR.Interaction.Appearance.Save(sel):"",labels=Labels()};
            }
        }
        /// <summary>Visible panel text that is not a button caption or the status line: info labels such as the analysis settings.</summary>
        static HashSet<string> Labels()
        {
            var set=new HashSet<string>();
            foreach(var t in UnityEngine.Object.FindObjectsByType<TextMesh>(FindObjectsSortMode.None))
                if(t.gameObject.activeInHierarchy&&t.GetComponentInParent<UIButton>()==null&&!IsStatus(t.text)&&!string.IsNullOrEmpty(t.text))set.Add(Key(t.transform)+"|"+t.text);
            return set;
        }
        static bool IsStatus(string text)=>!string.IsNullOrEmpty(AppStatus.Current)&&text.Contains(AppStatus.Current);
        static List<string> Changes(State a,State b)
        {
            var c=new List<string>();
            if(a.models!=b.models)c.Add("parts "+a.models+"→"+b.models);
            if(a.selected!=b.selected)c.Add("selection changed");else if(a.revision!=b.revision)c.Add("part edited");
            if(a.tools!=b.tools)c.Add("tools ["+a.tools+"]→["+b.tools+"]");
            if(a.units!=b.units)c.Add("units "+a.units+"→"+b.units);
            if(a.paint!=b.paint)c.Add("paint changed");
            if(Mathf.Abs(a.viewScale-b.viewScale)>1e-5f)c.Add("view scale");
            int added=b.buttons.Count(k=>!a.buttons.Contains(k)),removed=a.buttons.Count(k=>!b.buttons.Contains(k));
            if(added+removed>0)c.Add("menu changed (+"+added+" −"+removed+" buttons)");
            var text=b.labels.Where(k=>!a.labels.Contains(k)).ToList();if(text.Count>0)c.Add("text changed: "+text[0].Split('|')[0].Split('/').Last()+(text.Count>1?" +"+(text.Count-1):""));
            return c;
        }

        static IEnumerator Crawl()
        {
            Application.logMessageReceived+=Log;AppStatus.Changed+=Status;
            string backend=Environment.GetEnvironmentVariable("PARAMETRICVR_TEST_BACKEND");
            if(!string.IsNullOrEmpty(backend))BackendClient.Instance.baseUrl=backend;
            Report.AppendLine("Menu crawl "+DateTime.Now.ToString("yyyy-MM-dd HH:mm")+" · backend "+(string.IsNullOrEmpty(backend)?"none":backend));
            Report.AppendLine("Each press: fresh selected local box, no tool, panels closed; OnPointerClick, then up to 25 s while CAD is busy.");
            Report.AppendLine("Columns: result | menu | button | effect or status | errors");
            yield return Frames(10);
            var pressed=new HashSet<string>();int total=0,errors=0,silent=0,skipped=0;
            foreach(var root in Roots())
            {
                yield return ResetState();
                var baseline=new HashSet<string>(Visible().Select(b=>Key(b.transform)));
                yield return root.open();
                var keys=Visible().Select(b=>(key:Key(b.transform),caption:b.Caption)).Where(k=>!baseline.Contains(k.key)).ToList();
                if(root.name.StartsWith("Selection bar"))keys=Visible().Select(b=>(key:Key(b.transform),caption:b.Caption)).Where(k=>k.key.Contains("Selection actions")).ToList();
                if(keys.Count==0){Report.AppendLine("EMPTY | "+root.name+" | (no buttons appeared) | | "+string.Join(" ; ",Errors.Distinct()));Errors.Clear();continue;}
                foreach(var entry in keys.Take(PerRoot))
                {
                    string caption=(entry.caption??"").Replace("\n"," ").Trim();
                    if(!pressed.Add(entry.key+"|"+caption))continue;
                    string reason=NotPressed(caption);
                    if(reason!=null){skipped++;Report.AppendLine("NOT PRESSED | "+root.name+" | "+caption+" | "+reason+" |");continue;}
                    yield return ResetState();yield return root.open();
                    var button=Visible().FirstOrDefault(b=>Key(b.transform)==entry.key);
                    if(button==null){Report.AppendLine("MISSING | "+root.name+" | "+caption+" | not there after reopening |");continue;}
                    var before=State.Take();Errors.Clear();Statuses.Clear();total++;
                    try{button.OnPointerClick(button.transform.position);}
                    catch(Exception e){Errors.Add("thrown: "+e.GetType().Name+": "+e.Message);}
                    yield return Seconds(.4f);
                    for(int i=0;i<250&&CadToolsPanel.Instance!=null&&CadToolsPanel.Instance.Busy;i++)yield return Seconds(.1f);
                    yield return Frames(3);
                    var after=State.Take();var changes=Changes(before,after);
                    string status=Statuses.Count>0?"status: "+Statuses.Last():"";
                    string what=string.Join("; ",changes)+(changes.Count>0&&status!=""?"; ":"")+status;
                    string result=Errors.Count>0?"ERROR":what==""?"NO EFFECT":"OK";
                    if(result=="ERROR")errors++;if(result=="NO EFFECT")silent++;
                    Report.AppendLine(result+" | "+root.name+" | "+caption+" | "+what.Replace("\n"," ")+" | "+string.Join(" ; ",Errors.Distinct().Take(3)).Replace("\n"," "));
                    Write(null);
                }
            }
            yield return ResetState();
            Report.Insert(0,"SUMMARY: "+total+" pressed, "+errors+" with errors, "+silent+" with no visible effect, "+skipped+" not pressed\n");
            Write(null);Debug.Log("MENU_CRAWL_DONE: "+total+" pressed, "+errors+" errors, "+silent+" no effect, "+skipped+" not pressed");
        }
    }
}
