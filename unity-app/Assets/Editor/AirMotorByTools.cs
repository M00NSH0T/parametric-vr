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
    /// Builds the air motor's parts with the app's own design tools, the way a user would (owner, Quest test 2026-12-06: "When I
    /// asked for you to make an air motor and the other parts, I was sort of hoping it would be that you did so with the design
    /// tools in the software. If you find a tool you need doesn't exist, or you need to do it verbally for everything then
    /// that's not quite the full solution"). Every step is a menu or bar button press, a trigger click on a part
    /// (<see cref="PointerManager.ClickAt"/>, the same path a controller click takes) or digits typed on the numpad. Nothing
    /// calls the CAD backend or sets geometry directly. Steps that needed a tool the app lacks are reported as GAP.
    /// <para>Parts (sizes from the 2026-12-06 dyno air motor: 20 mm bore, 24 mm stroke, 100 mm rod, 120 × 16 mm flywheel
    /// crank, 5 mm shaft): cylinder block (box, blind bore, rounded corners, inlet and exhaust ports), piston (cylinder, wrist-pin
    /// cross hole, rounded crown), connecting rod (box with full-round ends and two 5 mm eyes), crank disc (cylinder, shaft bore,
    /// crank pin boss) and shaft (cylinder, beveled ends).</para>
    /// <para>Run: Unity -batchmode -executeMethod ParametricVR.EditorTools.AirMotorByTools.Run with PARAMETRICVR_TEST_BACKEND;
    /// PARAMETRICVR_BUILD_REPORT names the report (an image of the parts is written beside it).</para>
    /// </summary>
    [InitializeOnLoad]
    public static class AirMotorByTools
    {
        const string Flag="ParametricVR.AirMotorByTools";
        static AirMotorByTools(){if(SessionState.GetBool(Flag,false))EditorApplication.update+=Check;}
        public static void Run(){EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);SessionState.SetBool(Flag,true);EditorApplication.EnterPlaymode();}
        static void Check()
        {
            if(!EditorApplication.isPlaying||Time.frameCount<4)return;
            EditorApplication.update-=Check;SessionState.SetBool(Flag,false);
            var app=new GameObject("App").AddComponent<AppBootstrap>();app.StartCoroutine(Guard(Build()));
        }
        static readonly StringBuilder Report=new StringBuilder();static int _failures,_gaps,_actions;
        static string ReportPath{get{var p=Environment.GetEnvironmentVariable("PARAMETRICVR_BUILD_REPORT");return string.IsNullOrEmpty(p)?Path.GetFullPath(Path.Combine(Application.dataPath,"../../air-motor-by-tools.txt")):p;}}
        static void Note(string line){Report.AppendLine(line);Debug.Log("AIRMOTOR "+line);File.WriteAllText(ReportPath,Report.ToString());}
        static IEnumerator Guard(IEnumerator build)
        {
            var stack=new Stack<IEnumerator>();stack.Push(build);
            while(stack.Count>0)
            {
                var top=stack.Peek();bool next;
                try{next=top.MoveNext();}catch(Exception e){_failures++;Note("FAIL (stopped): "+e.Message);Debug.LogException(e);EditorApplication.Exit(1);yield break;}
                if(!next){stack.Pop();continue;}
                if(top.Current is IEnumerator nested){stack.Push(nested);continue;}
                yield return top.Current;
            }
            EditorApplication.Exit(_failures>0?1:0);
        }
        static void Require(bool ok,string what){if(!ok)throw new InvalidOperationException(what+" · status: "+AppStatus.Current);}
        static IEnumerator Frames(int n){for(int i=0;i<n;i++)yield return null;}
        static IEnumerator Seconds(float s){float until=Time.realtimeSinceStartup+s;while(Time.realtimeSinceStartup<until)yield return null;}

        // ---- the user's actions ----
        static string Key(Transform t){var parts=new List<string>();for(var x=t;x!=null;x=x.parent)parts.Add(x.name);parts.Reverse();return string.Join("/",parts);}
        static UIButton Find(string name,string within=null,bool prefix=false)=>UnityEngine.Object.FindObjectsByType<UIButton>(FindObjectsSortMode.None)
            .Where(b=>b.gameObject.activeInHierarchy&&(within==null||Key(b.transform).Contains(within)))
            .FirstOrDefault(b=>b.name==name||(prefix?(b.Caption??"").StartsWith(name):(b.Caption??"").Replace("\n"," ").Trim()==name));
        /// <summary>Press a visible button by its name or caption (a trigger click on it).</summary>
        static IEnumerator Press(string name,string within=null,bool prefix=false)
        {
            var b=Find(name,within,prefix);Require(b!=null,"No visible button \""+name+"\""+(within!=null?" in "+within:""));
            _actions++;b.OnPointerClick(b.transform.position);yield return Frames(3);
        }
        /// <summary>Type a value on the open numpad and press Enter.</summary>
        static IEnumerator Type(string value)
        {
            yield return Frames(1);var pad=UnityEngine.Object.FindFirstObjectByType<DimensionNumpad>();Require(pad!=null&&DimensionNumpad.IsOpen,"The numpad did not open for "+value);
            foreach(char c in value){pad.Append(c.ToString());_actions++;}
            pad.Submit();_actions++;yield return Frames(3);
        }
        static ParametricModel Part(string id)=>UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).FirstOrDefault(m=>m.InstanceId==id&&m.gameObject.activeInHierarchy);
        /// <summary>Trigger click on a part at a point of its own (part-local metres), the ray coming in against the face normal.</summary>
        static IEnumerator Click(string id,Vector3 local,Vector3 normal,string what)
        {
            var m=Part(id);Require(m!=null,"Part missing for "+what);Physics.SyncTransforms();
            Require(PointerManager.ClickAt(m.transform.TransformPoint(local),m.transform.TransformDirection(normal)),"The click found nothing at "+what);
            _actions++;yield return Frames(3);
        }
        static IEnumerator Select(string id)
        {
            var m=Part(id);if(ParametricModel.Selected==m)yield break;var b=m.GeometryMesh().bounds;
            yield return Click(id,new Vector3(b.center.x,b.max.y,b.center.z),Vector3.up,"the top to select it");
            if(ParametricModel.Selected!=m){yield return Click(id,new Vector3(b.center.x,b.center.y,b.min.z),Vector3.back,"the front to select it");}
            Require(ParametricModel.Selected==Part(id),"Clicking the part did not select it");
        }
        static IEnumerator Size(string id,string parameter,string value)
        {
            yield return Select(id);if(!DirectEditHandles.ShowDimensions)yield return Press("Selection Size");yield return Frames(2);
            yield return Press("Dimension value "+parameter);yield return Type(value);
            Require(Math.Abs(Part(id).Params.Value(parameter)-double.Parse(value,System.Globalization.CultureInfo.InvariantCulture))<1e-6,parameter+" did not become "+value);
        }
        static IEnumerator HideSizes(){if(DirectEditHandles.ShowDimensions)yield return Press("Selection Size");}
        static IEnumerator WaitCad(string what)
        {
            yield return Seconds(.3f);
            for(int i=0;i<1800&&((CadToolsPanel.Instance!=null&&CadToolsPanel.Instance.Busy)||SketchTool.Building);i++)yield return Seconds(.1f);
            yield return Frames(3);
        }
        static IEnumerator WaitCurrent(string id){for(int i=0;i<1200;i++){var m=Part(id);if(m!=null&&m.IsCurrent)yield break;yield return Seconds(.1f);}}
        static IEnumerator Tab(string page){if(WorkbenchPanel.Instance!=null&&!WorkbenchPanel.Instance.gameObject.activeSelf)WorkbenchPanel.Instance.gameObject.SetActive(true);yield return Frames(1);yield return Press("Button_"+page);}
        static IEnumerator New(string kind,Action<string> id)
        {
            yield return Tab("Create");yield return Press("Button_"+kind);var m=ParametricModel.Selected;Require(m!=null,kind+" was not created");id(m.InstanceId);
            PanelDock.CloseAll();WorkbenchPanel.Instance.gameObject.SetActive(false);yield return Frames(2);
        }
        static Bounds B(string id)=>Part(id).GeometryMesh().bounds;
        const float mm=.001f;
        static IEnumerator HoleSettings(string diameter,string depth)
        {
            yield return Tab("Part");yield return Press("Button_Holes");
            yield return Press("Diameter",within:"CAD Holes",prefix:true);yield return Type(diameter);
            yield return Press("Depth",within:"CAD Holes",prefix:true);yield return Type(depth);
            PanelDock.CloseAll();WorkbenchPanel.Instance.gameObject.SetActive(false);yield return Frames(2);
        }
        static IEnumerator FaceHole(string id,Vector3 local,Vector3 normal,string what)
        {
            yield return Select(id);yield return Click(id,local,normal,what);Require(FeaturePick.HasFace,"Clicking "+what+" did not pick the face");
            yield return Press("Selection Hole");yield return WaitCad(what);Require(CadToolsPanel.Instance.LastSucceeded,"Hole at "+what+" failed: "+CadToolsPanel.Instance.LastError);
        }
        static IEnumerator Edges(string id,(Vector3 p,Vector3 n)[] points,string size,string verb)
        {
            yield return Select(id);
            foreach(var e in points)yield return Click(id,e.p,e.n,"an edge");
            Require(FeaturePick.EdgePoints.Count==points.Length,"Picked "+FeaturePick.EdgePoints.Count+" of "+points.Length+" edges");
            yield return Press("Selection Size");yield return Type(size);
            yield return Press("Selection "+verb);yield return WaitCad(verb);
            Require(CadToolsPanel.Instance.LastSucceeded,verb+" failed: "+CadToolsPanel.Instance.LastError);
        }
        /// <summary>Click a round face, type the groove size on the bar's Size, press Groove.</summary>
        static IEnumerator Groove(string id,Vector3 local,Vector3 normal,string size,string what)
        {
            yield return Select(id);yield return Click(id,local,normal,what);
            Require(FeaturePick.HasFace&&FeaturePick.FaceRound,"Clicking "+what+" did not pick a round face ("+FeaturePick.NearestEdge(Part(id),local)+")");
            yield return Press("Selection Size");yield return Type(size);
            yield return Press("Selection Groove");yield return WaitCad("groove");
            Require(CadToolsPanel.Instance.LastSucceeded,"Groove at "+what+" failed: "+CadToolsPanel.Instance.LastError);
        }
        static void Done(string id,string name)
        {
            var m=Part(id);var s=m.GeometryMesh().bounds.size/mm;
            Note("PART "+name+": "+s.x.ToString("0.#")+" × "+s.z.ToString("0.#")+" × "+s.y.ToString("0.#")+" mm (x, z, y), exact CAD "+(m.IsRemote?"yes":"no")+", "
                +m.Params.parameters.Count(p=>System.Text.RegularExpressions.Regex.IsMatch(p.name,@"^op\d+_"))+" feature values, "+m.GeometryMesh().triangles.Length/3+" triangles");
        }

        static IEnumerator Build()
        {
            string backend=Environment.GetEnvironmentVariable("PARAMETRICVR_TEST_BACKEND");
            Require(!string.IsNullOrEmpty(backend),"Set PARAMETRICVR_TEST_BACKEND");BackendClient.Instance.baseUrl=backend;
            Note("Air motor built with the app's tools · "+DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            Note("Each step: a button press, a trigger click on a part, or numpad digits. Parts are moved apart by script where a user would grab them.");
            yield return Frames(10);
            foreach(var m in UnityEngine.Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None)){m.gameObject.SetActive(false);UnityEngine.Object.Destroy(m.gameObject);}
            yield return Frames(2);string id=null;var made=new List<string>();

            // 1. Cylinder block: 36 × 36 × 50 box, 20 mm bore 44 deep from the top (6 mm floor), 4 mm rounded corners,
            //    4 mm inlet and exhaust ports through the side walls just above the floor.
            yield return New("Box",x=>id=x);string block=id;made.Add(block);
            yield return Size(block,"width","36");yield return Size(block,"depth","36");yield return Size(block,"height","50");yield return HideSizes();
            Note("STEP block: Box, sizes typed 36 × 36 × 50");
            var b=B(block);
            yield return Click(block,new Vector3(b.center.x,b.max.y,b.center.z),Vector3.up,"the top face");Require(FeaturePick.HasFace,"Top face not picked");
            yield return Press("Selection Cut");Require(SketchTool.HasShape,"Cut did not start a sketch on the face");
            yield return Press("Button_Circle",within:"Sketch tool bar");yield return Press("Sketch size (click to type)");yield return Type("20");
            yield return Press("Sketch depth (click to type)");yield return Type("-44");
            Require(Math.Abs(SketchTool.ShapeDepthMm+44)<.01f&&Math.Abs(SketchTool.ShapeSizeMm-20)<.01f,"Bore sketch is not Ø20 × 44");
            yield return Press("Button_Done",within:"Sketch tool bar");yield return WaitCad("bore");SketchTool.End();_actions++; // B closes the tool
            Require(Part(block)!=null&&Part(block).IsRemote,"The bore cut did not make an exact part");
            Note("STEP block: top face → Cut → Circle Ø20 typed, depth −44 typed → Done");
            b=B(block);float e=.4f*mm,midY=b.center.y;
            yield return Edges(block,new[]{(new Vector3(b.max.x-e,midY,b.min.z),Vector3.back),(new Vector3(b.min.x+e,midY,b.min.z),Vector3.back),
                (new Vector3(b.max.x-e,midY,b.max.z),Vector3.forward),(new Vector3(b.min.x+e,midY,b.max.z),Vector3.forward)},"4","Round");
            Note("STEP block: four vertical edges clicked → Size 4 typed → Round");
            yield return HoleSettings("4","12");b=B(block);
            yield return FaceHole(block,new Vector3(b.max.x,b.min.y+9*mm,b.center.z),Vector3.right,"the right wall, 9 mm up");
            yield return FaceHole(block,new Vector3(b.min.x,b.min.y+9*mm,b.center.z),Vector3.left,"the left wall, 9 mm up");
            Note("STEP block: Holes page Ø4 × 12 deep typed; right and left walls clicked → Hole (inlet, exhaust)");
            Done(block,"cylinder block");

            // 2. Piston: Ø19.8 × 16 cylinder, Ø4 wrist-pin hole across it, 1 mm round on the crown, two 1.2 mm ring grooves.
            yield return New("Cylinder",x=>id=x);string piston=id;made.Add(piston);
            yield return Size(piston,"diameter","19.8");yield return Size(piston,"height","16");yield return HideSizes();
            Note("STEP piston: Cylinder, sizes typed Ø19.8 × 16");
            yield return HoleSettings("4","0");b=B(piston);
            yield return FaceHole(piston,new Vector3(b.max.x,b.min.y+5.5f*mm,b.center.z),Vector3.right,"the side 5.5 mm above the skirt");
            b=B(piston);
            yield return Edges(piston,new[]{(new Vector3(b.max.x-.4f*mm,b.max.y,b.center.z),Vector3.up)},"1","Round");
            Note("STEP piston: Holes Ø4 through; side clicked 5.5 mm above the skirt → Hole; crown edge clicked → Size 1 → Round");
            // Ring grooves above the pin: the front of the round side clicked 3 and 5.5 mm below the crown.
            b=B(piston);yield return Groove(piston,new Vector3(b.center.x,b.max.y-3f*mm,b.min.z),Vector3.back,"1.2","the side 3 mm below the crown");
            b=B(piston);yield return Groove(piston,new Vector3(b.center.x,b.max.y-5.5f*mm,b.min.z),Vector3.back,"1.2","the side 5.5 mm below the crown");
            Note("STEP piston: round side clicked 3 and 5.5 mm below the crown → Size 1.2 typed → Groove (two ring grooves, 1.2 wide × 1.2 deep)");
            Done(piston,"piston");

            // 3. Connecting rod: 112 × 12 × 6 box, full-round ends (6 mm, half the width), Ø5 eyes 100 mm apart.
            yield return New("Box",x=>id=x);string rod=id;made.Add(rod);
            yield return Size(rod,"width","112");yield return Size(rod,"depth","12");yield return Size(rod,"height","6");yield return HideSizes();
            b=B(rod);midY=b.center.y;
            yield return Edges(rod,new[]{(new Vector3(b.max.x-e,midY,b.min.z),Vector3.back),(new Vector3(b.min.x+e,midY,b.min.z),Vector3.back),
                (new Vector3(b.max.x-e,midY,b.max.z),Vector3.forward),(new Vector3(b.min.x+e,midY,b.max.z),Vector3.forward)},"6","Round");
            yield return HoleSettings("5","0");b=B(rod);
            yield return FaceHole(rod,new Vector3(50*mm,b.max.y,b.center.z),Vector3.up,"the top, 50 mm right of centre");
            b=B(rod);yield return FaceHole(rod,new Vector3(-50*mm,b.max.y,b.center.z),Vector3.up,"the top, 50 mm left of centre");
            Note("STEP rod: Box 112 × 12 × 6 typed; four end edges → Size 6 (half the width: full-round ends) → Round; Holes Ø5 through at ±50 mm");
            Done(rod,"connecting rod");

            // 4. Crank disc: Ø120 × 16 flywheel, Ø5 shaft bore, Ø4.9 × 10 crank pin 12 mm off centre (24 mm stroke).
            yield return New("Cylinder",x=>id=x);string crank=id;made.Add(crank);
            yield return Size(crank,"diameter","120");yield return Size(crank,"height","16");yield return HideSizes();
            yield return HoleSettings("5","0");b=B(crank);
            yield return FaceHole(crank,new Vector3(b.center.x,b.max.y,b.center.z),Vector3.up,"the centre of the face");
            yield return Tab("Part");yield return Press("Button_Holes");
            yield return Press("Diameter",within:"CAD Holes",prefix:true);yield return Type("4.9");yield return Press("Pin height",within:"CAD Holes",prefix:true);yield return Type("10");
            yield return Press("Add pin / boss",within:"CAD Holes");PanelDock.CloseAll();WorkbenchPanel.Instance.gameObject.SetActive(false);yield return Frames(2);
            b=B(crank);yield return Click(crank,new Vector3(12*mm,b.max.y,b.center.z),Vector3.up,"12 mm from the centre");yield return WaitCad("crank pin");
            Require(CadToolsPanel.Instance.LastSucceeded,"Crank pin failed: "+CadToolsPanel.Instance.LastError);
            Note("STEP crank: Cylinder Ø120 × 16 typed; centre → Hole Ø5; Holes page pin Ø4.9 × 10 typed → Add pin → clicked 12 mm out");
            // Click the shaft hole itself to change it (a slip fit), then round every edge of the top face in one pick.
            b=B(crank);float disc=b.min.y+16*mm;
            yield return Click(crank,new Vector3(b.center.x+2.5f*mm,disc-4*mm,b.center.z),Vector3.left,"the wall of the shaft hole");
            Require(FeaturePick.HasFace&&Find("Selection value diameter")!=null,"Clicking the shaft hole did not bring up its values · "+FeaturePick.NearestEdge(Part(crank),new Vector3(b.center.x+2.5f*mm,disc-4*mm,b.center.z)));
            yield return Press("Selection value diameter");yield return Type("5.1");yield return WaitCurrent(crank);
            var bore=Part(crank).Params.parameters.LastOrDefault(q=>q.name.EndsWith("_hole_diameter")&&Math.Abs(q.value-5.1)<1e-6);
            Require(bore!=null,"The shaft hole did not become 5.1 mm");
            b=B(crank);yield return Click(crank,new Vector3(b.center.x-30*mm,disc,b.center.z),Vector3.up,"the top face");
            Require(FeaturePick.HasFace&&!FeaturePick.FaceRound,"The top face was not picked");
            yield return Press("Selection Size");yield return Type("1");yield return Press("Selection Round");yield return WaitCad("top face round");
            Require(CadToolsPanel.Instance.LastSucceeded,"Rounding the top face's edges failed: "+CadToolsPanel.Instance.LastError);
            Note("STEP crank: shaft hole clicked → Ø value on the bar → 5.1 typed (slip fit); top face clicked → Size 1 → Round (rim, hole and pin root in one pick)");
            Done(crank,"crank disc");

            // 5. Shaft: Ø5 × 30, 0.5 mm bevel on both ends.
            yield return New("Cylinder",x=>id=x);string shaft=id;made.Add(shaft);
            yield return Size(shaft,"diameter","5");yield return Size(shaft,"height","30");yield return HideSizes();b=B(shaft);
            yield return Edges(shaft,new[]{(new Vector3(b.max.x-.3f*mm,b.max.y,b.center.z),Vector3.up),(new Vector3(b.max.x-.3f*mm,b.min.y,b.center.z),Vector3.down)},".5","Bevel");
            Note("STEP shaft: Cylinder Ø5 × 30 typed; both end edges → Size 0.5 → Bevel");
            Done(shaft,"shaft");

            // Picture of the parts in a row (moved by script where a user would grab them).
            float x0=-.2f;foreach(var pid in made){var m=Part(pid);var size=m.GetWorldBounds().size;m.transform.position=new Vector3(x0+size.x*.5f,1.0f,.7f);m.transform.rotation=Quaternion.Euler(0,20,0);x0+=size.x+.04f;}
            ParametricModel.ClearSelection();yield return Frames(5);
            if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                // Own camera: the headset camera's near plane (10 cm) cut the block and hid the piston and shaft entirely.
                const int tw=640,th=480;var camGo=new GameObject("Picture camera");var cam=camGo.AddComponent<Camera>();cam.enabled=false;
                cam.stereoTargetEye=StereoTargetEyeMask.None;cam.fieldOfView=30;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.17f,.18f,.21f);
                var rays=UnityEngine.Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None).Where(l=>l.enabled).ToList();foreach(var l in rays)l.enabled=false; // controller rays
                var sheet=new Texture2D(tw*3,th*2,TextureFormat.RGB24,false);var rt=new RenderTexture(tw,th,24);var prev=RenderTexture.active;
                var tiles=made.Select(p=>new[]{p}).ToList();tiles.Add(made.ToArray());
                for(int t=0;t<tiles.Count&&t<6;t++)
                {
                    foreach(var pid in made)foreach(var r in Part(pid).GetComponentsInChildren<Renderer>())r.enabled=tiles[t].Contains(pid);
                    var box=tiles[t].Select(p=>Part(p).GetWorldBounds()).Aggregate((a,c)=>{a.Encapsulate(c);return a;});
                    float fit=box.extents.magnitude/Mathf.Sin(cam.fieldOfView*.5f*Mathf.Deg2Rad)*.85f;
                    cam.nearClipPlane=fit*.02f;cam.farClipPlane=fit*20f;
                    cam.transform.position=box.center+new Vector3(.25f,.55f,-1f).normalized*fit;cam.transform.LookAt(box.center);
                    cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
                    sheet.ReadPixels(new Rect(0,0,tw,th),(t%3)*tw,(1-t/3)*th);
                }
                sheet.Apply();File.WriteAllBytes(Path.ChangeExtension(ReportPath,".png"),sheet.EncodeToPNG());
                cam.targetTexture=null;RenderTexture.active=prev;UnityEngine.Object.DestroyImmediate(camGo);rt.Release();foreach(var l in rays)if(l!=null)l.enabled=true;
                foreach(var pid in made)foreach(var r in Part(pid).GetComponentsInChildren<Renderer>())r.enabled=true;
                Note("PICTURE: tiles left to right, top row then bottom: block, piston, rod, crank disc, shaft, all five");
            }
            Note("SUMMARY: "+made.Count+" parts, "+_actions+" user actions (presses, clicks, digits), "+_gaps+" gaps, "+_failures+" failures");
        }
    }
}
