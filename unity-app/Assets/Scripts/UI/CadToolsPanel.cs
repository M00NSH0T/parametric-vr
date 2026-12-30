using System;
using System.Collections;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.UI
{
    [Serializable] public class CadOperationRequest
    {
        public string operation,plane="YZ",edges="vertical",keep_side="negative";public bool linked,internalThread,left_hand;
        public float offset_mm,radius_mm=1,angle_deg=3,diameter_mm=8,pitch_mm=1.25f,length_mm=12;
        // Face-placed hole / slot (pocket) / pin (boss). point_mm and normal are in
        // the part's CAD frame (mm, Z-up); depth 0 cuts through all.
        public float hole_diameter_mm=3.2f,depth_mm,width_mm=3.2f,slot_length_mm=8,height_mm=6,pattern_radius_mm,clock_deg;
        public int count=1;public bool rounded=true;
        // Hole Wizard style: "simple", "counterbore" or "countersink"; head sizes 0 = sized from the hole.
        public string hole_type="simple";public float head_diameter_mm,head_depth_mm;
        public float[] point_mm=new float[3],normal={0,0,1};
        // Copies of the whole feature around the part's vertical centre axis, and mirroring
        // across its centre planes ("x" = left-right, "y" = front-back, "xy" = four corners).
        public int repeat=1;public string mirror_axes="none";public float[] center_mm=new float[2];
        // Shell (hollow to a wall, one face open) and arrays of the whole part (row or circle).
        public float thickness_mm=2,spacing_mm=20,array_angle_deg=360;public string open_face="top",array_mode="linear",axis="x";public int array_count=3;
    }
    [Serializable] public class CadCurveRequest
    {public string kind="helix";public float radius_mm=10,pitch_mm=5,turns=3,wire_diameter_mm=2,diameter_mm=8,length_mm=12;public bool left_hand;}
    public class CadToolsPanel : MonoBehaviour
    {
        public static CadToolsPanel Instance;public bool Busy{get;private set;}
        public bool LastSucceeded{get;private set;}public string LastError{get;private set;}
        GameObject _content,_page;TextMesh _status;string _tab="Holes";
        /// <summary>Face-placed feature waiting for a surface pick ("hole", "pocket", "boss"), or null.</summary>
        public string Placing{get;private set;}
        public static bool IsPlaced(string operation)=>operation=="hole"||operation=="pocket"||operation=="boss";
        static string Noun(string operation)=>operation=="hole"?"hole":operation=="pocket"?"slot":"pin";
        int _unitRevision=-1;
        readonly System.Collections.Generic.Dictionary<string,UIButton> _tabs=new System.Collections.Generic.Dictionary<string,UIButton>();
        public CadOperationRequest Settings=new CadOperationRequest();public CadCurveRequest Curve=new CadCurveRequest();
        void Awake(){Instance=this;}
        void Start()
        {
            _content=new GameObject("CAD feature tools");_content.transform.SetParent(transform,false);PanelDock.Register(_content);PanelDragHandle.Create(_content.transform,.29f);
            UI3D.Quad(_content.transform,Vector3.zero,new Vector2(.60f,.57f),UI3D.PanelColor);
            UI3D.Label(_content.transform,new Vector3(-.27f,.245f,-.003f),"CAD features",13);
            var pages=new[]{"Holes","Finish","Shape","Symmetry","Curves"};for(int i=0;i<pages.Length;i++){string page=pages[i];_tabs[page]=UI3D.Button(_content.transform,new Vector3(-.236f+i*.118f,.183f,-.006f),new Vector2(.11f,.04f),page=="Holes"?"Holes & pins":page,()=>ShowPage(page));}
            _status=UI3D.Label(_content.transform,new Vector3(-.27f,-.258f,-.003f),"Exact solid operations · source retained on failure",5.5f);
            ShowPage("Holes");_content.SetActive(false);
        }
        public void Toggle(){PanelDock.Toggle(_content);}
        public void Show(string tab){if(!_content.activeSelf)PanelDock.Toggle(_content);ShowPage(tab);}
        public void BeginPlace(string operation)
        {
            var model=ParametricModel.Selected;if(model==null){AppStatus.Set("Select the part to drill first");return;}
            if(AssemblySystem.IsSimulating||model.IsLocked){AppStatus.Set("Pause physics and unlock the part first");return;}
            AssemblySystem.PickingMate=false;DirectEditHandles.Enabled=false;Placing=operation;
            AppStatus.Set("Point at a face of "+model.DisplayName+" and pull the trigger to place the "+Noun(operation)+" · choose another tool to cancel");
        }
        public void CancelPlace(){Placing=null;}
        /// <summary>Pointer hook: consumes the click when a hole / slot / pin is waiting for a face.</summary>
        public static bool TryPlace(ParametricModel model,Vector3 worldPoint,Vector3 worldNormal)
        {
            var panel=Instance;if(panel==null||panel.Placing==null||model==null)return false;
            string operation=panel.Placing;panel.Placing=null;panel.PlaceAt(model,operation,worldPoint,worldNormal);return true;
        }
        /// <summary>Place a hole / slot / pin at a world-space surface point (controller pick or AI bridge).</summary>
        public void PlaceAt(ParametricModel model,string operation,Vector3 worldPoint,Vector3 worldNormal)
        {
            if(Busy||model==null)return;
            if(model!=ParametricModel.Selected)model.Select();
            var lp=model.transform.InverseTransformPoint(worldPoint);var ln=model.transform.InverseTransformDirection(worldNormal).normalized;
            var clay=Sculpt.SculptBody.Of(model);
            if(clay!=null)
            {
                // Exact clay features (part-local metres), on a 0.5 mm grid across the face like the CAD placement.
                for(int axis=0;axis<3;axis++)if(Mathf.Abs(ln[axis])<=.5f)lp[axis]=Mathf.Round(lp[axis]*2000f)/2000f;
                LastError=null;LastSucceeded=true;
                if(operation=="hole")clay.AddHole(lp,ln,Settings.hole_diameter_mm*.001f,Settings.depth_mm*.001f);
                else if(operation=="boss")clay.AddPin(lp,ln,Settings.hole_diameter_mm*.001f,Settings.height_mm*.001f);
                else{LastSucceeded=false;AppStatus.Set("Slots on clay: sketch the slot's shape on the face and Cut it");}
                return;
            }
            // Hand picks are imprecise: snap to the face centre lines when close, and
            // to a 0.5 mm grid otherwise. Every value stays editable afterwards.
            var mesh=model.GeometryMesh();
            bool hasBox=mesh!=null;var box=hasBox?mesh.bounds:default;
            if(FeaturePick.FaceBounds(model,lp,ln,out var face)){box=face;hasBox=true;} // the picked face's own centre lines
            if(hasBox)for(int axis=0;axis<3;axis++)
            {
                if(Mathf.Abs(ln[axis])>.5f)continue;
                if(Mathf.Abs(lp[axis]-box.center[axis])<Mathf.Max(.0015f,box.size[axis]*.08f))lp[axis]=box.center[axis];
            }
            float Snap(float metres)=>Mathf.Round(metres*2000f)/2;
            // glTF import maps CAD (x,y,z) to Unity (-x,z,-y); invert it for the CAD frame.
            Settings.point_mm=new[]{Snap(-lp.x),Snap(-lp.z),Snap(lp.y)};
            Settings.normal=new[]{Round(-ln.x),Round(-ln.z),Round(ln.y)};
            // Copies and mirrors turn about the part's own centre, fixed now so later features
            // that change the bounds do not move earlier copies.
            if(mesh!=null)Settings.center_mm=new[]{Snap(-mesh.bounds.center.x),Snap(-mesh.bounds.center.z)};
            Apply(operation);
        }
        static float Round(float v)=>Mathf.Abs(v)<1e-3f?0:Mathf.Round(v*1e4f)/1e4f;
        // CAD x is Unity's local left-right and CAD y its front-back.
        static string MirrorText(string axes)=>axes=="x"?"left-right":axes=="y"?"front-back":axes=="xy"?"4 corners":"off";
        public void ShowPage(string tab)
        {
            _tab=tab;_unitRevision=DisplayUnits.Revision;foreach(var t in _tabs)t.Value.SetSelected(t.Key==tab);
            if(_page!=null){_page.SetActive(false);Destroy(_page);}_page=new GameObject("CAD "+tab);_page.transform.SetParent(_content.transform,false);
            int n=0;void Item(string caption,Action action){int i=n++;UI3D.Button(_page.transform,new Vector3(-.143f+(i%2)*.286f,.105f-(i/2)*.065f,-.006f),new Vector2(.27f,.053f),caption,action);}
            void Number(string title,float value,string unit,Action<float> set)
            {string display=DisplayUnits.For(unit);DimensionNumpad.Prompt(title,(float)DisplayUnits.Convert(value,unit,display),display,v=>{set((float)DisplayUnits.Convert(v,display,unit));ShowPage(_tab);});}
            string Mm(float v)=>UnitsUtil.Format(v,"mm");
            if(tab=="Holes")
            {
                Item("Drill hole",()=>BeginPlace("hole"));Item("Cut slot",()=>BeginPlace("pocket"));
                Item("Add pin / boss",()=>BeginPlace("boss"));Item("Diameter · "+Mm(Settings.hole_diameter_mm),()=>Number("Hole / pin diameter",Settings.hole_diameter_mm,"mm",v=>Settings.hole_diameter_mm=v));
                Item("Depth · "+(Settings.depth_mm<=0?"through":Mm(Settings.depth_mm)),()=>Number("Hole / slot depth (0 = through)",Settings.depth_mm,"mm",v=>Settings.depth_mm=Mathf.Max(0,v)));
                Item("Slot · "+Mm(Settings.slot_length_mm)+" × "+Mm(Settings.width_mm),()=>Number("Slot length",Settings.slot_length_mm,"mm",v=>{Settings.slot_length_mm=v;Number("Slot width",Settings.width_mm,"mm",w=>Settings.width_mm=w);}));
                Item("Pin height · "+Mm(Settings.height_mm),()=>Number("Pin / boss height",Settings.height_mm,"mm",v=>Settings.height_mm=v));
                Item(Settings.count<=1?"Pattern · single":"Pattern · "+Settings.count+"× on r "+Mm(Settings.pattern_radius_mm),()=>Number("Bolt-circle count (1 = single)",Settings.count,"count",v=>{Settings.count=Mathf.Clamp(Mathf.RoundToInt(v),1,36);if(Settings.count>1)Number("Bolt-circle radius",Settings.pattern_radius_mm,"mm",r=>Settings.pattern_radius_mm=r);}));
                Item(Settings.repeat<=1?"Copies around centre · 1":"Copies around centre · "+Settings.repeat+"×",()=>Number("Copies around the part centre (4 = quad arms)",Settings.repeat,"count",v=>Settings.repeat=Mathf.Clamp(Mathf.RoundToInt(v),1,12)));
                Item("Mirror · "+MirrorText(Settings.mirror_axes),()=>{Settings.mirror_axes=Settings.mirror_axes=="none"?"x":Settings.mirror_axes=="x"?"y":Settings.mirror_axes=="y"?"xy":"none";ShowPage(_tab);});
                Item("Hole · "+(Settings.hole_type=="simple"?"plain":Settings.hole_type),()=>{Settings.hole_type=Settings.hole_type=="simple"?"counterbore":Settings.hole_type=="counterbore"?"countersink":"simple";
                    AppStatus.Set(Settings.hole_type=="simple"?"Plain holes":"Holes get a "+Settings.hole_type+" for the screw head (2 × the hole, editable after)");ShowPage(_tab);});
            }
            else if(tab=="Finish")
            {
                // Picked edges (FeaturePick) take priority; otherwise the edge set below.
                bool picked=FeaturePick.HasEdges;
                Item(picked?"Round picked edges":"Round edges",()=>{if(FeaturePick.HasEdges)SelectionBar.FinishEdges("fillet");else Apply("fillet");});
                Item(picked?"Bevel picked edges":"Bevel edges",()=>{if(FeaturePick.HasEdges)SelectionBar.FinishEdges("chamfer");else Apply("chamfer");});
                Item("Radius / bevel · "+(_radiusSet?UnitsUtil.Format(Settings.radius_mm,"mm"):"to suit the part"),()=>Number("Edge radius / bevel",_radiusSet?Settings.radius_mm:FeaturePick.DefaultSizeMm(ParametricModel.Selected),"mm",v=>{Settings.radius_mm=v;_radiusSet=true;SelectionBar.EdgeSizeMm=v;}));
                Item("Edges · "+Settings.edges,()=>{Settings.edges=Settings.edges=="vertical"?"top":Settings.edges=="top"?"bottom":Settings.edges=="bottom"?"all":"vertical";ShowPage(_tab);});
                Item("Taper walls",()=>Apply("taper"));Item("Angle · "+Settings.angle_deg+"°",()=>Number("Taper angle",Settings.angle_deg,"deg",v=>Settings.angle_deg=v));
                Item("Thread selected",()=>Apply("thread"));Item("Thread settings",()=>ShowPage("Curves"));
            }
            else if(tab=="Shape")
            {
                Item(FeaturePick.FaceCount>0&&ReferenceEquals(FeaturePick.Model,ParametricModel.Selected)?"Hollow · "+FeaturePick.FaceCount+" picked open":"Hollow",HollowFromPanel);Item("Wall · "+Mm(Settings.thickness_mm),()=>Number("Wall thickness",Settings.thickness_mm,"mm",v=>Settings.thickness_mm=Mathf.Max(.2f,v)));
                Item("Open face · "+(Settings.open_face=="none"?"none (sealed)":Settings.open_face),()=>{Settings.open_face=Settings.open_face=="top"?"bottom":Settings.open_face=="bottom"?"none":"top";ShowPage(_tab);});
                Item("Copies · "+Settings.array_count,()=>Number("Copies including the original",Settings.array_count,"count",v=>Settings.array_count=Mathf.Clamp(Mathf.RoundToInt(v),2,36)));
                Item("Array in a row",()=>{Settings.array_mode="linear";Apply("array");});Item("Spacing · "+Mm(Settings.spacing_mm)+" · "+(Settings.axis=="x"?"left-right":Settings.axis=="y"?"front-back":"up"),
                    ()=>Number("Row spacing (centre to centre)",Settings.spacing_mm,"mm",v=>{Settings.spacing_mm=v;Settings.axis=Settings.axis=="x"?"y":Settings.axis=="y"?"z":"x";}));
                Item("Array in a circle",()=>{Settings.array_mode="circular";Apply("array");});Item("Circle · "+Settings.array_angle_deg+"°",()=>Number("Angle the circle covers (360 = full)",Settings.array_angle_deg,"deg",v=>Settings.array_angle_deg=Mathf.Clamp(v,-360,360)));
            }
            else if(tab=="Symmetry")
            {
                Item("Mirror copy",()=>{Settings.linked=false;Apply("mirror");});Item("Linked symmetry",()=>{Settings.linked=true;Apply("mirror");});
                Item("Plane · "+Settings.plane,()=>{Settings.plane=Settings.plane=="YZ"?"XZ":Settings.plane=="XZ"?"XY":"YZ";ShowPage(_tab);});
                Item("Offset · "+UnitsUtil.Format(Settings.offset_mm,"mm"),()=>Number("Mirror plane offset",Settings.offset_mm,"mm",v=>Settings.offset_mm=v));
                Item("Disable symmetry",DisableSymmetry);Item("All feature values",ParameterPanel.ToggleAdvanced);
                Item("Keep side · "+Settings.keep_side,()=>{Settings.keep_side=Settings.keep_side=="negative"?"positive":"negative";ShowPage(_tab);});
            }
            else
            {
                Item("Helix / spring",()=>CreateCurve("helix"));Item("Planar spiral",()=>CreateCurve("spiral"));
                Item("Printable thread",()=>CreateCurve("thread"));Item("Diameter · "+UnitsUtil.Format(Settings.diameter_mm,"mm"),()=>Number("Thread diameter",Settings.diameter_mm,"mm",v=>{Settings.diameter_mm=v;Curve.diameter_mm=v;}));
                Item("Pitch · "+UnitsUtil.Format(Curve.pitch_mm,"mm"),()=>Number("Pitch / turn spacing",Curve.pitch_mm,"mm",v=>{Curve.pitch_mm=v;Settings.pitch_mm=v;}));
                Item("Turns · "+Curve.turns,()=>Number("Spiral / helix turns",Curve.turns,"count",v=>Curve.turns=v));
                Item("Radius · "+UnitsUtil.Format(Curve.radius_mm,"mm"),()=>Number("Helix / spiral radius",Curve.radius_mm,"mm",v=>Curve.radius_mm=v));
                Item("Wire · "+UnitsUtil.Format(Curve.wire_diameter_mm,"mm"),()=>Number("Wire diameter",Curve.wire_diameter_mm,"mm",v=>Curve.wire_diameter_mm=v));
            }
        }
        void Update(){if(_content!=null&&_content.activeSelf&&_unitRevision!=DisplayUnits.Revision)ShowPage(_tab);if(_status!=null&&_content.activeSelf)_status.text=Busy?"Building exact CAD…\nThe current design is retained until success.":_tab=="Holes"?(Placing!=null?"Trigger on a face to place the "+Noun(Placing)+".\nSnaps to face centre lines and 0.5 mm.":"Drill / slot / pin, then trigger on a face. Depth 0 = through.\nAll positions and sizes stay editable as part values."):_tab=="Symmetry"?"Planes use part-local axes. Linked symmetry regenerates\nfrom source dimensions; disabling removes the reflection.":_tab=="Curves"?"Thread uses diameter / pitch / length, no ISO fit class.\nCurve and feature values remain editable on the result.":"Edge scope: vertical, top, bottom or all.\nTaper follows local height; geometry may limit the angle.";}
        public void Apply(string operation)
        {
            if(Busy)return;
            if(ClayApply(ParametricModel.Selected,operation)){_facePoint=_faceNormal=null;_facesP=_facesN=null;_openOverride=null;_pickedEdges=null;_groove=null;return;}
            LastSucceeded=false;LastError=null;StartCoroutine(ApplyRoutine(operation));
        }
        System.Collections.Generic.List<float[]> _pickedEdges;float _pickedSize;
        /// <summary>False until the user types a radius: rounds and bevels then use a size that shows on the part (a tenth of its
        /// smallest side) rather than 1 mm.</summary>
        bool _radiusSet;
        /// <summary>Round ("fillet") or bevel ("chamfer") the edges picked on the selected part (<see cref="FeaturePick"/>), given
        /// as one point on each edge in part-local metres; the backend takes the exact edge nearest each point.</summary>
        public void ApplyToEdges(string operation,System.Collections.Generic.IEnumerable<Vector3> localPoints,float sizeMm)
        {
            if(Busy){AppStatus.Set("Wait for the current CAD rebuild");return;}
            // glTF import maps CAD (x,y,z) to Unity part-local (-x,z,-y); CAD mm to 0.01 mm.
            _pickedEdges=new System.Collections.Generic.List<float[]>();
            foreach(var p in localPoints)_pickedEdges.Add(new[]{Mathf.Round(-p.x*1e5f)/100f,Mathf.Round(-p.z*1e5f)/100f,Mathf.Round(p.y*1e5f)/100f});
            _pickedSize=sizeMm;int n=_pickedEdges.Count;
            AppStatus.Set((operation=="fillet"?"Rounding ":"Beveling ")+n+(n==1?" edge":" edges")+" at "+UnitsUtil.Format(sizeMm,"mm")+"…");
            Apply(operation);
        }
        float[] _groove; // width, depth (mm) of the next groove
        float[] _facePoint,_faceNormal;float _faceValue; // the next whole-face operation
        // Every picked face for the next operation (CAD mm and directions): Round / Bevel / Pull use them all, Hollow leaves them
        // open. _openOverride: Hollow's open_face for the next shell ("picked" or "none"); null uses the panel's setting.
        System.Collections.Generic.List<float[]> _facesP,_facesN;string _openOverride;
        float[] CadMm(Vector3 local)=>new[]{Mathf.Round(-local.x*1e5f)/100f,Mathf.Round(-local.z*1e5f)/100f,Mathf.Round(local.y*1e5f)/100f};
        float[] CadDir(Vector3 local){var n=local.normalized;return new[]{Round(-n.x),Round(-n.z),Round(n.y)};}
        /// <summary>Several picked faces at once (part-local points and normals): "fillet" / "chamfer" round or bevel the edges of
        /// them all, "pull" moves them all by value mm.</summary>
        public void ApplyToFaces(string operation,System.Collections.Generic.IList<Vector3> locals,System.Collections.Generic.IList<Vector3> normals,float value)
        {
            if(Busy){AppStatus.Set("Wait for the current CAD rebuild");return;}
            if(locals==null||normals==null||locals.Count==0||locals.Count!=normals.Count){AppStatus.Set("Click a face of the part first");return;}
            _facesP=new System.Collections.Generic.List<float[]>();_facesN=new System.Collections.Generic.List<float[]>();
            for(int i=0;i<locals.Count;i++){_facesP.Add(CadMm(locals[i]));_facesN.Add(CadDir(normals[i]));}
            ApplyToFace(operation,locals[0],normals[0],value);
            if(locals.Count>1)AppStatus.Set((operation=="pull"?"Moving ":operation=="fillet"?"Rounding the edges of ":"Beveling the edges of ")+locals.Count+" faces…");
        }
        /// <summary>Hollow a part to a wall (SOLIDWORKS / Fusion Shell): the given faces (part-local points and normals) are left
        /// open, none for a sealed hollow. A clay part hollows its clay instead.</summary>
        public void Hollow(ParametricModel model,float thicknessMm,System.Collections.Generic.IList<Vector3> locals,System.Collections.Generic.IList<Vector3> normals)
        {
            if(Busy){AppStatus.Set("Wait for the current CAD rebuild");return;}
            if(model==null)return;if(model!=ParametricModel.Selected)model.Select();
            int n=locals!=null&&normals!=null?Mathf.Min(locals.Count,normals.Count):0;
            var clay=Sculpt.SculptBody.Of(model);
            if(clay!=null){LastError=null;LastSucceeded=clay.AddHollow(thicknessMm*.001f,locals,normals);return;}
            Settings.thickness_mm=thicknessMm;_openOverride=n>0?"picked":"none";
            _facesP=new System.Collections.Generic.List<float[]>();_facesN=new System.Collections.Generic.List<float[]>();
            for(int i=0;i<n;i++){_facesP.Add(CadMm(locals[i]));_facesN.Add(CadDir(normals[i]));}
            AppStatus.Set("Hollowing "+model.DisplayName+" to a "+UnitsUtil.Format(thicknessMm,"mm")+" wall"+(n==0?", sealed…":" with "+n+(n==1?" open face…":" open faces…")));
            Apply("shell");
        }
        /// <summary>The Shape page's Hollow: the faces picked on the selected part stay open, else the panel's open face.</summary>
        void HollowFromPanel()
        {
            var model=ParametricModel.Selected;if(model==null){AppStatus.Set("Select the part to hollow first");return;}
            if(FeaturePick.FaceCount>0&&ReferenceEquals(FeaturePick.Model,model))
            {
                var points=new System.Collections.Generic.List<Vector3>(FeaturePick.FacePoints);var normals=new System.Collections.Generic.List<Vector3>(FeaturePick.FaceNormals);
                FeaturePick.ClearPicks();Hollow(model,Settings.thickness_mm,points,normals);
            }
            else Apply("shell");
        }
        /// <summary>Clay parts take the exact clay features (Hollow, Mirror) here; other CAD operations need a CAD part.</summary>
        bool ClayApply(ParametricModel model,string operation)
        {
            var clay=Sculpt.SculptBody.Of(model);if(clay==null)return false;
            var mesh=model.GeometryMesh();var b=mesh!=null?mesh.bounds:new Bounds();LastError=null;
            if(operation=="shell")
            {
                var points=new System.Collections.Generic.List<Vector3>();var normals=new System.Collections.Generic.List<Vector3>();
                if(Settings.open_face=="top"){points.Add(new Vector3(b.center.x,b.max.y,b.center.z));normals.Add(Vector3.up);}
                else if(Settings.open_face=="bottom"){points.Add(new Vector3(b.center.x,b.min.y,b.center.z));normals.Add(Vector3.down);}
                LastSucceeded=clay.AddHollow(Settings.thickness_mm*.001f,points,normals);return true;
            }
            if(operation=="mirror")
            {
                var n=Settings.plane=="XY"?Vector3.forward:Settings.plane=="XZ"?Vector3.up:Vector3.right;if(Settings.keep_side=="negative")n=-n;
                clay.AddMirror(clay.Data.mirrorCentre,n);LastSucceeded=true;return true;
            }
            LastSucceeded=false;LastError="clay";
            AppStatus.Set(model.DisplayName+" is clay · soften edges with Sculpt's Smooth; exact Hole, Pin, sketched Extrude / Cut, Hollow and Mirror work on clay");
            return true;
        }
        /// <summary>A whole picked face (part-local point and normal): "fillet" / "chamfer" round or bevel every edge of it (value =
        /// size, mm), "pull" moves the face out (+) or in (-) by value mm. All stay editable; the bar's - value + row changes them.</summary>
        public void ApplyToFace(string operation,Vector3 local,Vector3 localNormal,float value)
        {
            if(Busy){AppStatus.Set("Wait for the current CAD rebuild");return;}
            var n=localNormal.normalized;
            // glTF import maps CAD (x,y,z) to Unity part-local (-x,z,-y); CAD mm to 0.01 mm.
            _facePoint=new[]{Mathf.Round(-local.x*1e5f)/100f,Mathf.Round(-local.z*1e5f)/100f,Mathf.Round(local.y*1e5f)/100f};
            _faceNormal=new[]{Round(-n.x),Round(-n.z),Round(n.y)};_faceValue=value;
            AppStatus.Set(operation=="pull"?(value>0?"Pulling the face out ":"Pushing the face in ")+UnitsUtil.Format(Mathf.Abs(value),"mm")+"…"
                :(operation=="fillet"?"Rounding":"Beveling")+" the face's edges at "+UnitsUtil.Format(value,"mm")+"…");
            Apply(operation);
        }
        /// <summary>A ring groove round the round face through a world point (a picked face): width and depth in mm. Both stay
        /// editable, and the selection bar's - value + row changes the depth.</summary>
        public void GrooveAt(ParametricModel model,Vector3 worldPoint,Vector3 worldNormal,float widthMm,float depthMm)
        {
            if(Busy){AppStatus.Set("Wait for the current CAD rebuild");return;}
            if(model==null)return;if(model!=ParametricModel.Selected)model.Select();
            var lp=model.transform.InverseTransformPoint(worldPoint);var ln=model.transform.InverseTransformDirection(worldNormal).normalized;
            float Snap(float metres)=>Mathf.Round(metres*2000f)/2;
            // glTF import maps CAD (x,y,z) to Unity (-x,z,-y); invert it for the CAD frame.
            Settings.point_mm=new[]{Snap(-lp.x),Snap(-lp.z),Snap(lp.y)};Settings.normal=new[]{Round(-ln.x),Round(-ln.z),Round(ln.y)};
            _groove=new[]{widthMm,depthMm};
            AppStatus.Set("Cutting a groove "+UnitsUtil.Format(widthMm,"mm")+" wide, "+UnitsUtil.Format(depthMm,"mm")+" deep…");
            Apply("groove");
        }
        IEnumerator ApplyRoutine(string operation)
        {
            var picked=_pickedEdges;float pickedSize=_pickedSize;_pickedEdges=null;var groove=_groove;_groove=null;
            var facePoint=_facePoint;var faceNormal=_faceNormal;float faceValue=_faceValue;_facePoint=_faceNormal=null;bool faceEdges=facePoint!=null&&operation!="pull";
            var facesP=_facesP;var facesN=_facesN;_facesP=_facesN=null;string openOverride=_openOverride;_openOverride=null;
            var model=ParametricModel.Selected;if(model==null){AppStatus.Set("Select an editable part first");yield break;}
            float edgeRadius=picked!=null?pickedSize:faceEdges?faceValue:_radiusSet?Settings.radius_mm:FeaturePick.DefaultSizeMm(model);
            if(AssemblySystem.IsSimulating||model.IsLocked){AppStatus.Set("Pause physics and unlock the part first");yield break;}
            if(!model.IsCurrent){AppStatus.Set("Wait for the current CAD rebuild");yield break;}
            Busy=true;LastSucceeded=false;LastError=null;int revision=model.Revision;
            if(!model.IsRemote)
            {
                string body=LocalCadRequest.For(model);
                if(body==null){Busy=false;AppStatus.Set("Reference meshes need CAD remodeling before exact edge features");yield break;}
                ModelResponse converted=null;
                using(var request=new UnityEngine.Networking.UnityWebRequest(BackendClient.Instance.baseUrl+"/models/local","POST"))
                {
                    request.uploadHandler=new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));request.downloadHandler=new UnityEngine.Networking.DownloadHandlerBuffer();request.SetRequestHeader("Content-Type","application/json");request.timeout=120;yield return request.SendWebRequest();
                    if(request.result==UnityEngine.Networking.UnityWebRequest.Result.Success)converted=JsonUtility.FromJson<ModelResponse>(request.downloadHandler.text);else{LastError=BackendClient.ErrorText(request);AppStatus.Set("Solid conversion failed: "+LastError);}
                }
                if(converted==null){Busy=false;yield break;}
                yield return BackendClient.Instance.ReplaceLocalWithCad(model,converted,revision);model=ParametricModel.Selected;
                if(model==null||!model.IsRemote){Busy=false;yield break;}
            }
            revision=model.Revision;var settings=JsonUtility.FromJson<CadOperationRequest>(JsonUtility.ToJson(Settings));settings.operation=operation;
            // Unity is Y-up; backend CAD features use Z-up millimeters.
            settings.plane=Settings.plane=="XY"?"XZ":Settings.plane=="XZ"?"XY":"YZ";
            // OCCT glTF export followed by glTFast maps CAD (x,y,z) to
            // Unity (-x,z,-y). Plane offsets must follow the same mapping.
            if(Settings.plane=="XY"||Settings.plane=="YZ"){settings.offset_mm=-settings.offset_mm;settings.keep_side=Settings.keep_side=="negative"?"positive":"negative";}
            ModelResponse result=null;
            bool placed=IsPlaced(operation);
            yield return ServiceClient.Call<ModelResponse>("POST","/cad/models/"+model.RemoteId+"/operations",new {operation=settings.operation,plane=settings.plane,offset_mm=settings.offset_mm,linked=settings.linked,keep_side=settings.keep_side,edges=picked!=null?"picked":faceEdges?"face":settings.edges,edge_points_mm=picked,radius_mm=edgeRadius,angle_deg=settings.angle_deg,
                diameter_mm=placed?settings.hole_diameter_mm:settings.diameter_mm,pitch_mm=settings.pitch_mm,length_mm=placed?settings.slot_length_mm:settings.length_mm,@internal=settings.internalThread,left_hand=settings.left_hand,
                point_mm=facePoint??settings.point_mm,normal=faceNormal??settings.normal,distance_mm=operation=="pull"?faceValue:2f,hole_type=settings.hole_type,head_diameter_mm=settings.head_diameter_mm,head_depth_mm=settings.head_depth_mm,depth_mm=groove!=null?groove[1]:settings.depth_mm,width_mm=groove!=null?groove[0]:settings.width_mm,height_mm=settings.height_mm,rounded=settings.rounded,count=operation=="array"?settings.array_count:settings.count,pattern_radius_mm=settings.pattern_radius_mm,clock_deg=settings.clock_deg,
                repeat=placed?settings.repeat:1,mirror_axes=placed?settings.mirror_axes:"none",center_mm=settings.center_mm,
                thickness_mm=settings.thickness_mm,open_face=openOverride??settings.open_face,face_points_mm=facesP,face_normals=facesN,array_mode=settings.array_mode,axis=settings.axis,spacing_mm=settings.spacing_mm,array_angle_deg=settings.array_angle_deg},r=>result=r,e=>LastError=e,180);
            if(result!=null&&model!=null&&model.Revision==revision)
            {
                if(operation=="mirror"&&!settings.linked){ParametricModel copy=null;yield return BackendClient.Instance.SpawnRemoteModel(result,created=>copy=created);if(copy!=null&&model!=null)copy.transform.SetPositionAndRotation(model.transform.position,model.transform.rotation);}
                else yield return BackendClient.Instance.ReplaceLocalWithCad(model,result,revision);
                LastSucceeded=ParametricModel.Selected!=null&&ParametricModel.Selected.RemoteId==result.model_id;
                // The bar's second row then edits the new round / bevel size (- value +).
                if(LastSucceeded&&(operation=="fillet"||operation=="chamfer"||operation=="groove"||operation=="pull"||operation=="shell"))SelectionBar.NoteNewestEdgeFeature(ParametricModel.Selected);
                if(LastSucceeded&&operation=="shell")AppStatus.Set("Hollowed to "+UnitsUtil.Format(settings.thickness_mm,"mm")+" walls"+(facesP!=null&&facesP.Count>0?", "+facesP.Count+(facesP.Count==1?" face open":" faces open"):openOverride=="none"?", sealed":"")+" · - and + on the bar change the wall");
                if(LastSucceeded&&facePoint!=null)AppStatus.Set(operation=="pull"?"Face moved · - and + on the bar change the distance":(operation=="fillet"?"Rounded":"Beveled")+" the face's edges · - and + on the bar change the size");
                if(LastSucceeded&&groove!=null)AppStatus.Set("Groove cut · - and + on the bar change its depth; History has its width");
                if(LastSucceeded&&picked!=null)AppStatus.Set((operation=="fillet"?"Rounded ":"Beveled ")+picked.Count+(picked.Count==1?" edge":" edges")+" · - and + on the bar change the size");
            }
            Busy=false;
        }
        public void CreateCurve(string kind){if(!Busy)StartCoroutine(CurveRoutine(kind));}
        IEnumerator CurveRoutine(string kind)
        {
            Busy=true;Curve.kind=kind;if(kind=="thread"){Curve.diameter_mm=Settings.diameter_mm;Curve.pitch_mm=Settings.pitch_mm;Curve.length_mm=Settings.length_mm;}
            ModelResponse result=null;yield return ServiceClient.Call<ModelResponse>("POST","/cad/curves",Curve,r=>result=r,null,180);
            if(result!=null)yield return BackendClient.Instance.SpawnRemoteModel(result);Busy=false;
        }
        public void DisableSymmetry()
        {
            var model=ParametricModel.Selected;if(model==null)return;
            var parameter=model.Params.parameters.FindLast(p=>p.label=="Mirror enabled");
            if(parameter==null){AppStatus.Set("This part has no linked mirror feature");return;}
            DimensionInput.TryApply(model,parameter.name,"0",out string message);AppStatus.Set(message);
        }
    }
}
