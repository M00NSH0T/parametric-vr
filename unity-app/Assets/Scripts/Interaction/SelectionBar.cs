using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Selection action bar (survey V05 ShapesXR inspector with a leader line; D4 contextual suggestions; V04 buttons that
    /// change with what you hold): a short row of picture buttons floats above the selected part, tied to it by a line, with
    /// the verbs that fit what is picked (owner, Quest test 2026-12-06: edges picked show rounding and beveling "in a context
    /// menu"; a face picked shows extrude or cut "from that place").
    /// <list type="bullet">
    /// <item>Part: Size (shows the dimensions), Fasten and Fill holes for a screw, Mesh and Ratios for a gear, Move, Copy,
    /// Paint, History or Measure, Delete. After a round or bevel, a second row edits its size (− value +).</item>
    /// <item>Edges (picked on the part, see <see cref="FeaturePick"/>): Round, Bevel, the size they will use, Clear.</item>
    /// <item>Face: Extrude, Cut, Hole, Pull (flat) or Groove (round), Round, Bevel (all its edges), Size, Clear.</item>
    /// <item>A face of a hole, slot, pin or sketched shape: its values (tap to type) and Remove.</item>
    /// </list>
    /// A line of text under the buttons says what a click on the part does next. The bar hides while a part is held or another
    /// tool is picking.
    /// </summary>
    public class SelectionBar : MonoBehaviour
    {
        public static bool Enabled=true;
        public static SelectionBar Instance{get;private set;}
        ParametricModel _shown;GameObject _bar;LineRenderer _leader;string _signature;
        UIButton _sizeChip,_dimensionsButton;string _sizeParameter;double _sizeShown=double.NaN;string _sizeUnits;
        /// <summary>The round or bevel size used for the next Round / Bevel on picked edges (mm); NaN = suit the part.</summary>
        public static float EdgeSizeMm=float.NaN;
        /// <summary>The part's newest round / bevel size parameter, edited by the bar's second row.</summary>
        static string _lastFeaturePart,_lastFeatureParameter;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create(){var go=new GameObject("Selection bar");DontDestroyOnLoad(go);go.AddComponent<SelectionBar>();}

        void Awake(){Instance=this;}
        void Start()
        {
            _leader=gameObject.AddComponent<LineRenderer>();_leader.positionCount=2;_leader.widthMultiplier=.001f;_leader.useWorldSpace=true;
            _leader.sharedMaterial=UI3D.ColorMaterial(new Color(.6f,.75f,.9f,1));_leader.enabled=false;
        }
        static bool Busy=>!Enabled||AssemblySystem.IsSimulating||FastenTool.Picking||GearMesh.Picking||MeasureTool.Picking||CombineTool.Picking||AssemblySystem.PickingMate||SketchTool.Active||SectionView.Held||Gizmo.Active||PathCopy.Active
            ||Sculpt.SculptTool.Active||OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.RTouch)||OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.LTouch)||DirectDimensionHandle.Dragging;

        void LateUpdate()
        {
            var model=Busy?null:ParametricModel.Selected;if(model==null)model=null;
            string feature=model!=null?FeatureParameter(model):null;
            string signature=model==null?"":model.InstanceId+"|"+model.GetInstanceID()+"|"+model.LibraryKind+"|"+FastenTool.IsScrew(model)+"|"+GearMesh.IsGear(model)+"|"+FeaturePick.Version+"|"+feature+"|"+(HollowModel!=null);
            if(signature!=_signature){_signature=signature;Build(model,feature);}
            if(_bar==null||model==null){_leader.enabled=false;return;}
            if(_dimensionsButton!=null)_dimensionsButton.SetSelected(DirectEditHandles.ShowDimensions);
            UpdateSizeChip(model);
            // Beside the part, to its right as the user sees it, level with its middle (owner, Quest 2026-12-08: the bar
            // floated over the part toward the head and hid a new box). Its near edge clears the part's silhouette by 4 cm.
            var bounds=model.GetWorldBounds();var head=RigRefs.Head!=null?RigRefs.Head.position:bounds.center-Vector3.forward;
            var toPart=bounds.center-head;toPart.y=0;toPart=toPart.sqrMagnitude<1e-6f?Vector3.forward:toPart.normalized;
            var side=Vector3.Cross(Vector3.up,toPart).normalized;
            float partHalf=Mathf.Abs(Vector3.Dot(bounds.extents,new Vector3(Mathf.Abs(side.x),Mathf.Abs(side.y),Mathf.Abs(side.z))));
            var at=bounds.center+side*(partHalf+.04f+_barHalfWidth);
            _bar.transform.position=at;
            _bar.transform.rotation=Quaternion.LookRotation(at-head,Vector3.up);
            _leader.enabled=true;_leader.SetPosition(0,at-_bar.transform.right*_barHalfWidth);_leader.SetPosition(1,bounds.center+side*partHalf);
        }

        /// <summary>The part's round / bevel size to offer on the bar: the one just made, when this is still that part.</summary>
        static string FeatureParameter(ParametricModel model)
        {
            if(_lastFeatureParameter==null||model.InstanceId!=_lastFeaturePart)return null;
            return model.Params.Get(_lastFeatureParameter)!=null?_lastFeatureParameter:null;
        }
        /// <summary>Remember the newest round / bevel of a part (the highest opN_radius) so the bar can edit its size.</summary>
        public static void NoteNewestEdgeFeature(ParametricModel model)
        {
            if(model==null)return;int best=-1;string name=null;
            foreach(var p in model.Params.parameters){var m=Regex.Match(p.name,@"^op(\d+)_(radius|groove_depth|pull_distance|shell_thickness)$");if(m.Success&&int.Parse(m.Groups[1].Value)>best){best=int.Parse(m.Groups[1].Value);name=p.name;}}
            _lastFeaturePart=name!=null?model.InstanceId:null;_lastFeatureParameter=name;
        }

        struct Verb{public string glyph,caption,name;public System.Action action;public Color tint;}
        static Verb V(string glyph,string caption,System.Action action,Color tint,string name=null)=>new Verb{glyph=glyph,caption=caption,action=action,tint=tint,name=name};

        void Build(ParametricModel model,string feature)
        {
            if(_bar!=null){_bar.SetActive(false);Destroy(_bar);_bar=null;}
            _sizeChip=null;_dimensionsButton=null;_sizeParameter=null;_sizeShown=double.NaN;
            _shown=model;if(model==null)return;
            var verbs=new List<Verb>();string hint;bool picked=ReferenceEquals(FeaturePick.Model,model);
            var clay=Sculpt.SculptBody.Of(model);int clayFeature=clay!=null&&picked&&FeaturePick.HasFace?clay.FeatureAt(FeaturePick.FacePoint):-1;
            if(HollowModel!=null&&!ReferenceEquals(HollowModel,model))EndHollowStep();
            if(ReferenceEquals(HollowModel,model))
            {
                int open=picked?FeaturePick.FaceCount:0;string unit=DisplayUnits.For("mm");
                verbs.Add(V("measure","Wall "+UnitsUtil.Format(HollowMm,"mm"),PromptHollowWall,UI3D.EditTint,"Selection Hollow wall"));
                verbs.Add(V("check",open==0?"Hollow sealed":"Hollow · "+open+" open",ApplyHollowStep,UI3D.RunTint,"Selection Hollow apply"));
                if(open>0)verbs.Add(V("undo","Unpick all",FeaturePick.ClearPicks,UI3D.ViewTint));
                verbs.Add(V("cancel","Cancel",()=>{EndHollowStep();AppStatus.Set("Hollow cancelled");},UI3D.DangerTint));
                hint=open==0?"Hollow · tap each face to leave OPEN (none: a sealed box) · set the Wall, then Hollow"
                    :open+(open==1?" face":" faces")+" open (shaded) · tap more, or a shaded one again to close it · Wall "+UnitsUtil.Format(HollowMm,"mm");
            }
            else if(picked&&FeaturePick.HasEdges&&clay!=null)
            {
                verbs.Add(V("sculpt","Sculpt",()=>Sculpt.SculptTool.Begin(model),UI3D.CreateTint));
                verbs.Add(V("cancel","Clear",FeaturePick.ClearPicks,UI3D.ViewTint));
                hint="Clay edge · soften it with Sculpt → Smooth (exact Round and Bevel are for CAD parts)";
            }
            else if(clayFeature>=0)
            {
                // An exact clay feature (hole, pin, sketched shape, hollow wall): its values, or Remove.
                var cf=clay.Data.features[clayFeature];int index=clayFeature;
                foreach(var (field,caption) in ClayValues(cf))verbs.Add(V("measure",caption,()=>EditClayValue(clay,index,field),UI3D.EditTint,"Selection value "+field));
                verbs.Add(V("delete","Remove",()=>{FeaturePick.ClearPicks();clay.RemoveFeature(index);AppStatus.Set(cf.Title+" removed from the clay · Undo brings it back");},UI3D.DangerTint));
                verbs.Add(V("cancel","Clear",FeaturePick.ClearPicks,UI3D.ViewTint));
                hint=cf.Title+" on clay · exact · tap a value to change it, or Remove it";
            }
            else if(picked&&FeaturePick.HasEdges)
            {
                int n=FeaturePick.EdgePoints.Count;
                verbs.Add(V("fillet","Round",()=>FinishEdges("fillet"),UI3D.EditTint));
                verbs.Add(V("chamfer","Bevel",()=>FinishEdges("chamfer"),UI3D.EditTint));
                verbs.Add(V("measure","Size",PromptEdgeSize,UI3D.ViewTint));
                verbs.Add(V("cancel","Clear",FeaturePick.ClearPicks,UI3D.ViewTint));
                hint=n+(n==1?" edge":" edges")+" · Round or Bevel at "+UnitsUtil.Format(EdgeSize(model),"mm")+" · click more edges to add them";
            }
            else if(picked&&FeaturePick.HasFace&&FeaturePick.FeatureAt(model,FeaturePick.FacePoint) is string made)
            {
                // A face of a hole, slot, pin or sketched shape: its values to change, or Remove (History restores it).
                string op=Regex.Match(made,@"^op\d+_([a-z]+)_$").Groups[1].Value,title=op=="hole"?"Hole":op=="pocket"?"Slot":op=="boss"?"Pin":"Sketch shape";
                // Owner, Quest 2026-12-14: a face of an extruded flange showed only the extrusion's values, so nothing could be built
                // on it. A flat face of any feature offers Extrude, Cut and Hole first, then the feature's values.
                bool build=!FeaturePick.FaceRound&&FeaturePick.FaceCount<=1;
                if(build)
                {
                    verbs.Add(V("pushpull","Extrude",()=>FromFace(false),UI3D.CreateTint));
                    verbs.Add(V("subtract","Cut",()=>FromFace(true),UI3D.EditTint));
                    verbs.Add(V("hole","Hole",DrillFace,UI3D.EditTint));
                }
                foreach(var (field,caption) in FeatureValues(model,made,op))verbs.Add(V("measure",caption,()=>EditValue(made+field),UI3D.EditTint,"Selection value "+field));
                string walls=op=="profile"&&CutWalls.Applies(model,made)?CutWalls.Describe(model,made):null;
                if(walls!=null)
                {
                    verbs.Add(V("shell","Equal walls",()=>PromptEqualWalls(model,made),UI3D.EditTint,"Selection Cut equal walls"));
                    verbs.Add(V("measure","One wall",()=>PromptOneWall(model,made),UI3D.EditTint,"Selection Cut one wall"));
                }
                if(CutWalls.CanCentre(model,made))verbs.Add(V("measure","Centre on face",()=>CentreFeature(model,made),UI3D.EditTint,"Selection Centre on face"));
                if(op=="profile"&&model.Params.Get(made+"through")!=null&&(model.Params.Value(made+"extrude")<0))
                {bool thru=model.Params.Value(made+"through")>=.5;verbs.Add(V("subtract",thru?"Cut to depth":"Through all",()=>SetThrough(model,made,!thru),UI3D.EditTint,"Selection Through all"));}
                verbs.Add(V("delete","Remove",()=>RemoveFeature(made,title),UI3D.DangerTint));
                if(FeaturePick.FaceRound)verbs.Add(V("revolve","Groove",GrooveFace,UI3D.EditTint));
                verbs.Add(V("cancel","Clear",FeaturePick.ClearPicks,UI3D.ViewTint));
                hint=walls!=null?"Cut · "+walls+" (left · right · bottom · top) · Equal walls sets them all to one number"
                    :(build?"Face of a "+title.ToLowerInvariant()+" · Extrude, Cut or drill a Hole from it · or tap a value to change the "+title.ToLowerInvariant():title+" · tap a value to change it")+", or Remove it (History → Restore brings it back)";
            }
            else if(picked&&FeaturePick.HasFace&&clay!=null)
            {
                verbs.Add(V("pushpull","Extrude",()=>FromFace(false),UI3D.CreateTint));
                verbs.Add(V("subtract","Cut",()=>FromFace(true),UI3D.EditTint));
                verbs.Add(V("hole","Hole",DrillFace,UI3D.EditTint));
                verbs.Add(V("shell","Hollow",HollowFaces,UI3D.EditTint));
                verbs.Add(V("sculpt","Sculpt",()=>Sculpt.SculptTool.Begin(model),UI3D.CreateTint));
                verbs.Add(V("cancel","Clear",FeaturePick.ClearPicks,UI3D.ViewTint));
                int n=FeaturePick.FaceCount;
                hint=(n>1?n+" clay faces":"Clay face")+" · Extrude or Cut an exact sketched shape, drill a Hole, Hollow (picked faces stay open), or Sculpt";
            }
            else if(picked&&FeaturePick.HasFace)
            {
                verbs.Add(V("pushpull","Extrude",()=>FromFace(false),UI3D.CreateTint));
                verbs.Add(V("subtract","Cut",()=>FromFace(true),UI3D.EditTint));
                verbs.Add(V("hole","Hole",DrillFace,UI3D.EditTint));
                if(FeaturePick.FaceRound)verbs.Add(V("revolve","Groove",GrooveFace,UI3D.EditTint));
                else verbs.Add(V("select","Pull",PullFace,UI3D.EditTint));
                verbs.Add(V("fillet","Round",()=>FaceEdges("fillet"),UI3D.EditTint));
                verbs.Add(V("chamfer","Bevel",()=>FaceEdges("chamfer"),UI3D.EditTint));
                verbs.Add(V("shell","Hollow",HollowFaces,UI3D.EditTint));
                verbs.Add(V("measure","Size",PromptEdgeSize,UI3D.ViewTint));
                verbs.Add(V("cancel","Clear",FeaturePick.ClearPicks,UI3D.ViewTint));
                hint=FeaturePick.FaceCount>1?FeaturePick.FaceCount+" faces · Round, Bevel or Pull them all, or Hollow with them open":FeaturePick.FaceRound?"Round face · Groove round it, Round or Bevel its rims ("+UnitsUtil.Format(EdgeSize(model),"mm")+"), or Extrude, Cut, Hole"
                    :"Face · Extrude or Cut a shape, drill a Hole, Pull the face, or Round / Bevel its edges ("+UnitsUtil.Format(EdgeSize(model),"mm")+")";
            }
            else
            {
                verbs.Add(V("measure","Size",DirectEditHandles.ToggleDimensions,UI3D.ViewTint));
                if(FastenTool.IsScrew(model))
                {
                    verbs.Add(V("fasten","Fasten",()=>ControllerToolbelt.Instance?.Activate(WorkshopTool.Fasten),UI3D.EditTint));
                    verbs.Add(V("array","Fill holes",()=>FastenTool.Replicate(ParametricModel.Selected),UI3D.EditTint));
                }
                if(GearMesh.IsGear(model))
                {
                    verbs.Add(V("ratio","Mesh",GearMesh.Begin,UI3D.EditTint));
                    verbs.Add(V("gear","Ratios",()=>PartsLibraryPanel.Instance?.Show("ratio"),UI3D.ViewTint));
                }
                verbs.Add(V("sculpt","Sculpt",()=>Sculpt.SculptTool.Begin(ParametricModel.Selected),UI3D.CreateTint));
                verbs.Add(V("shell","Hollow",HollowPart,UI3D.EditTint));
                verbs.Add(V("select","Move",Gizmo.Show,UI3D.EditTint));
                // HSET-39: scale in proportion, and join another part into this one (one solid to print).
                verbs.Add(V("scale","Scale",()=>PartScale.Prompt(model),UI3D.EditTint,"Selection Scale"));
                verbs.Add(V("union","Join",()=>CombineTool.Begin("union"),UI3D.EditTint,"Selection Join"));
                verbs.Add(V("duplicate","Copy",WorkbenchPanel.DuplicateSelected,UI3D.EditTint));
                verbs.Add(V("paint","Paint",()=>PartsLibraryPanel.Instance?.Show("paint"),UI3D.EditTint));
                if(PartsLibraryPanel.Features(model).Count>0)verbs.Add(V("history","History",()=>PartsLibraryPanel.Instance?.Show("history"),UI3D.EditTint));
                else verbs.Add(V("measure","Measure",MeasureTool.Begin,UI3D.ViewTint));
                verbs.Add(V("delete","Delete",MainMenuPanel.DeleteSelected,UI3D.DangerTint));
                hint=model.IsLocked?"Locked part · unlock it to change its shape":clay!=null?"Clay · Sculpt it, or click a face for an exact hole, sketched cut or Hollow"
                    :"Click an edge to round or bevel it · click a face to extrude, cut, drill or hollow from it";
            }
            _bar=new GameObject("Selection actions");_bar.transform.SetParent(transform,false);
            // Four across keeps the block compact beside the part rather than a long strip over it.
            const float w=.05f,gap=.006f;const int perRow=4;
            int columns=Mathf.Min(perRow,verbs.Count),rows=(verbs.Count+perRow-1)/perRow;bool sizeRow=feature!=null&&!picked;
            hint=WrapHint(hint,68);int hintLines=hint.Split('\n').Length;
            float width=columns*(w+gap)+.01f,rowH=.056f,height=rows*rowH+(sizeRow?.036f:0)+.012f+hintLines*.011f;
            // Rows stack downward from the top; the hint sits at the bottom.
            float top=height*.5f;float panelWidth=Mathf.Max(width,.235f);_barHalfWidth=panelWidth*.5f;
            UI3D.Quad(_bar.transform,new Vector3(0,0,.002f),new Vector2(panelWidth,height),UI3D.PanelColor);
            for(int i=0;i<verbs.Count;i++)
            {
                int r=i/perRow,c=i%perRow,inRow=Mathf.Min(perRow,verbs.Count-r*perRow);float x0=-(inRow*w+(inRow-1)*gap)*.5f+w*.5f;
                var v=verbs[i];var button=UI3D.IconButton(_bar.transform,new Vector3(x0+c*(w+gap),top-.008f-rowH*.5f-r*rowH,-.002f),new Vector2(w,.05f),v.glyph,v.caption,v.action,v.tint);
                button.gameObject.name=v.name??"Selection "+v.caption;
                if(v.caption=="Size"&&!picked)_dimensionsButton=button;
            }
            float y=top-.008f-rows*rowH;
            if(sizeRow)
            {
                // − value +: the round / bevel just made; the value opens the numpad.
                var p=model.Params.Get(feature);string word=Word(p);
                UI3D.IconButton(_bar.transform,new Vector3(-.075f,y-.016f,-.002f),new Vector2(.03f,.03f),"minus","",()=>StepFeature(-1),UI3D.EditTint).gameObject.name="Selection edge size down";
                _sizeChip=UI3D.Button(_bar.transform,new Vector3(0,y-.016f,-.002f),new Vector2(.11f,.03f),word,()=>{var m=ParametricModel.Selected;if(m!=null)DimensionInput.Open(m,feature);});
                _sizeChip.gameObject.name="Selection edge size";_sizeParameter=feature;
                UI3D.IconButton(_bar.transform,new Vector3(.075f,y-.016f,-.002f),new Vector2(.03f,.03f),"plus","",()=>StepFeature(1),UI3D.EditTint).gameObject.name="Selection edge size up";
                y-=.036f;
            }
            var label=UI3D.Label(_bar.transform,new Vector3(0,y-.004f-hintLines*.0055f,-.003f),hint,4.5f,TextAnchor.MiddleCenter);label.gameObject.name="Selection hint";
        }
        float _barHalfWidth=.12f;
        /// <summary>Breaks the hint into lines of at most <paramref name="width"/> characters at spaces.</summary>
        static string WrapHint(string text,int width)
        {
            var lines=new List<string>();var line="";
            foreach(var word in (text??"").Split(' '))
            {
                if(line.Length>0&&line.Length+1+word.Length>width){lines.Add(line);line=word;}
                else line=line.Length==0?word:line+" "+word;
            }
            if(line.Length>0)lines.Add(line);
            return string.Join("\n",lines);
        }
        void UpdateSizeChip(ParametricModel model)
        {
            if(_sizeChip==null||_sizeParameter==null)return;var p=model.Params.Get(_sizeParameter);if(p==null)return;
            if(p.value==_sizeShown&&_sizeUnits==DisplayUnits.LengthUnit)return;
            _sizeShown=p.value;_sizeUnits=DisplayUnits.LengthUnit;
            _sizeChip.Caption=Word(p)+" "+UnitsUtil.Format(p.value,p.unit);
        }

        static string Word(ParameterDef p)=>p.label==null?"Round":p.label.StartsWith("Bevel")?"Bevel":p.label.StartsWith("Groove")?"Groove":p.label.StartsWith("Pull")?"Pull":p.label.StartsWith("Hollow")?"Wall":"Round";
        // ---- edge actions ----
        static float EdgeSize(ParametricModel model)=>float.IsNaN(EdgeSizeMm)?FeaturePick.DefaultSizeMm(model):EdgeSizeMm;
        static void PromptEdgeSize()
        {
            var model=FeaturePick.Model;if(model==null)return;
            string unit=DisplayUnits.For("mm");
            DimensionNumpad.Prompt(FeaturePick.HasFace?"Round / bevel / groove size":"Round / bevel size",(float)DisplayUnits.Convert(EdgeSize(model),"mm",unit),unit,v=>{EdgeSizeMm=Mathf.Clamp((float)DisplayUnits.Convert(v,unit,"mm"),.05f,50f);Instance?.Rebuild();});
        }
        /// <summary>Round ("fillet") or bevel ("chamfer") the picked edges as one exact CAD feature; its size stays editable.</summary>
        public static void FinishEdges(string operation)
        {
            var model=FeaturePick.Model;var panel=CadToolsPanel.Instance;
            if(model==null||!FeaturePick.HasEdges){AppStatus.Set("Click one or more edges of the part first");return;}
            if(panel==null){AppStatus.Set("CAD tools unavailable");return;}
            panel.ApplyToEdges(operation,FeaturePick.EdgePoints,EdgeSize(model));
        }
        static void StepFeature(int direction)
        {
            var model=ParametricModel.Selected;var name=Instance!=null?Instance._sizeParameter:null;if(model==null||name==null)return;
            var p=model.Params.Get(name);if(p==null)return;
            string unit=DisplayUnits.For(p.unit);double step=DirectDimensionHandle.CoarseStep(unit)*(unit=="mm"?.5:1);
            double shown=DisplayUnits.Convert(p.value,p.unit,unit),next=System.Math.Round((shown+direction*step)/step)*step;
            // A pull may go either way (out or in) but not to zero; sizes stay above zero.
            if(name.EndsWith("_pull_distance")){if(System.Math.Abs(next)<step*.5)next=direction*step;}else next=System.Math.Max(step,next);
            if(DimensionInput.TryApply(model,name,next.ToString(System.Globalization.CultureInfo.InvariantCulture)+" "+unit,out string message)){if(name.EndsWith("_pull_distance"))PullMm=(float)model.Params.Value(name);else if(name.EndsWith("_shell_thickness"))HollowMm=(float)model.Params.Value(name);else EdgeSizeMm=(float)model.Params.Value(name);}
            else AppStatus.Set(message);
        }
        public void Rebuild(){_signature=null;}

        // ---- face actions ----
        static void FromFace(bool cut)
        {
            var model=FeaturePick.Model;if(model==null||!FeaturePick.FaceWorld(out var point,out var normal))return;
            if(model.IsLocked){AppStatus.Set(model.DisplayName+" is locked · unlock it first");return;}
            FeaturePick.ClearPicks();SketchTool.BeginOnFace(model,point,normal,cut);
        }
        /// <summary>A ring groove round the picked round face at the clicked height (the usual revolve-cut), as wide and deep as
        /// the bar's Size; both stay editable.</summary>
        public static void GrooveFace()
        {
            var model=FeaturePick.Model;
            if(model==null||!FeaturePick.HasFace||!FeaturePick.FaceRound||!FeaturePick.FaceWorld(out var point,out var normal)){AppStatus.Set("Click the round side of a part first, where the groove goes");return;}
            if(model.IsLocked){AppStatus.Set(model.DisplayName+" is locked · unlock it first");return;}
            if(CadToolsPanel.Instance==null){AppStatus.Set("CAD tools unavailable");return;}
            float size=EdgeSize(model);FeaturePick.ClearPicks();CadToolsPanel.Instance.GrooveAt(model,point,normal,size,size);
        }
        // ---- whole-face and feature actions ----
        /// <summary>Distance for the next Pull (mm): out when positive, in when negative.</summary>
        public static float PullMm=2;
        /// <summary>Round or bevel every edge of the picked face at the bar's Size (Fusion / Onshape fillet by face).</summary>
        static void FaceEdges(string operation)
        {
            var model=FeaturePick.Model;var panel=CadToolsPanel.Instance;
            if(model==null||!FeaturePick.HasFace){AppStatus.Set("Click a face of the part first");return;}
            if(model.IsLocked){AppStatus.Set(model.DisplayName+" is locked · unlock it first");return;}
            if(panel==null){AppStatus.Set("CAD tools unavailable");return;}
            var points=new List<Vector3>(FeaturePick.FacePoints);var normals=new List<Vector3>(FeaturePick.FaceNormals);float size=EdgeSize(model);FeaturePick.ClearPicks();
            panel.ApplyToFaces(operation,points,normals,size); // every picked face's edges
        }
        /// <summary>Press-pull the picked flat face (Fusion Press Pull, SketchUp Push/Pull): type how far; negative pushes it in.</summary>
        public static void PullFace()
        {
            var model=FeaturePick.Model;
            if(model==null||!FeaturePick.HasFace||FeaturePick.FaceRound){AppStatus.Set("Click a flat face of the part first, then Pull");return;}
            if(model.IsLocked){AppStatus.Set(model.DisplayName+" is locked · unlock it first");return;}
            var points=new List<Vector3>(FeaturePick.FacePoints);var normals=new List<Vector3>(FeaturePick.FaceNormals);string unit=DisplayUnits.For("mm");
            DimensionNumpad.Prompt(points.Count>1?"Pull the "+points.Count+" faces out (− pushes them in)":"Pull the face out (− pushes it in)",(float)DisplayUnits.Convert(PullMm,"mm",unit),unit,v=>
            {
                float mm=(float)DisplayUnits.Convert(v,unit,"mm");if(Mathf.Abs(mm)<.01f){AppStatus.Set("Pull the face by more than zero");return;}
                PullMm=mm;FeaturePick.ClearPicks();if(ParametricModel.Selected!=model)model.Select();CadToolsPanel.Instance?.ApplyToFaces("pull",points,normals,mm);
            });
        }
        /// <summary>The values of a clicked feature to show on the bar: field name and a short caption with its value.</summary>
        static List<(string field,string caption)> FeatureValues(ParametricModel model,string prefix,string op)
        {
            string F(string field){var p=model.Params.Get(prefix+field);return p==null?"—":UnitsUtil.Format(p.value,p.unit);}
            bool Has(string field)=>model.Params.Get(prefix+field)!=null;
            double Val(string field)=>model.Params.Get(prefix+field)?.value??0;
            var list=new List<(string,string)>();
            if(Has("diameter"))list.Add(("diameter","Ø "+F("diameter")));
            if(op=="pocket"){list.Add(("length","Long "+F("length")));list.Add(("width","Wide "+F("width")));}
            if(op=="profile"&&Has("width")){list.Add(("width","Wide "+F("width")));list.Add(("length","Long "+F("length")));}
            if(Has("depth"))list.Add(("depth",Val("depth")<=0?"Through":"Deep "+F("depth")));
            if(Has("height"))list.Add(("height","Tall "+F("height")));
            if(Has("extrude"))list.Add(("extrude",Val("through")>=.5&&Val("extrude")<0?"Cut through all":(Val("extrude")<0?"Cut ":"Out ")+F("extrude")));
            if(Has("head_diameter"))list.Add(("head_diameter","Head "+F("head_diameter")));
            return list;
        }
        // ---- walls round a rectangular cut (HSET-35) ----
        static void PromptEqualWalls(ParametricModel model,string prefix)
        {
            if(!CutWalls.Measure(model,prefix,out var frame)){AppStatus.Set("This is not a rectangular cut");return;}
            var w=CutWalls.Walls(frame);float start=Mathf.Min(Mathf.Min(w[0],w[1]),Mathf.Min(w[2],w[3]));string unit=DisplayUnits.For("mm");
            DimensionNumpad.Prompt("Every wall (mm)",(float)DisplayUnits.Convert(Mathf.Max(start,.2f),"mm",unit),unit,v=>
            {
                float mm=(float)DisplayUnits.Convert(v,unit,"mm");if(mm<=0){AppStatus.Set("A wall must be thicker than 0");return;}
                CutWalls.SetEqual(model,prefix,mm,out string message);AppStatus.Set(message);
            });
        }
        static int _wallIndex;
        static void PromptOneWall(ParametricModel model,string prefix)
        {
            if(!CutWalls.Measure(model,prefix,out var frame)){AppStatus.Set("This is not a rectangular cut");return;}
            // Each tap steps to the next wall; the numpad names it and starts from its thickness.
            int wall=_wallIndex;_wallIndex=(_wallIndex+1)%4;var w=CutWalls.Walls(frame);string unit=DisplayUnits.For("mm");
            DimensionNumpad.Prompt(char.ToUpper(CutWalls.Names[wall][0])+CutWalls.Names[wall].Substring(1)+" wall (tap One wall again for the next)",(float)DisplayUnits.Convert(w[wall],"mm",unit),unit,v=>
            {
                float mm=(float)DisplayUnits.Convert(v,unit,"mm");if(mm<=0){AppStatus.Set("A wall must be thicker than 0");return;}
                CutWalls.SetOne(model,prefix,wall,mm,out string message);AppStatus.Set(message);
            });
        }
        static void EditValue(string name){var model=ParametricModel.Selected;if(model!=null&&model.Params.Get(name)!=null)DimensionInput.Open(model,name);}
        static void RemoveFeature(string prefix,string title)
        {
            var model=ParametricModel.Selected;if(model==null||model.Params.Get(prefix+"enabled")==null)return;
            if(model.IsLocked||AssemblySystem.IsSimulating){AppStatus.Set("Pause physics and unanchor the part first");return;}
            FeaturePick.ClearPicks();WorkspaceHistory.Record();model.SetParameter(prefix+"enabled",0);
            AppStatus.Set(title+" removed · Undo, or History → Restore, brings it back");
        }
        // ---- hollow ----
        /// <summary>Wall thickness for the next Hollow (mm).</summary>
        public static float HollowMm=2;
        /// <summary>Hollow with the picked faces left open (a 5-sided box from one face, a 4-sided tube from two; owner
        /// 2026-12-06), on any shape the kernel can offset, or on clay.</summary>
        public static void HollowFaces()
        {
            var model=FeaturePick.Model;
            if(model==null||!FeaturePick.HasFace){AppStatus.Set("Click the faces to leave open first (none: Hollow the part for a sealed hollow)");return;}
            PromptWall(model,new List<Vector3>(FeaturePick.FacePoints),new List<Vector3>(FeaturePick.FaceNormals));
        }
        /// <summary>A sealed hollow: walls all round, a closed space inside.</summary>
        public static void HollowPart()
        {
            var model=ParametricModel.Selected;if(model==null){AppStatus.Set("Select the part to hollow first");return;}
            if(model.IsLocked){AppStatus.Set(model.DisplayName+" is locked · unlock it first");return;}
            BeginHollowStep(model);
        }
        // ---- the Hollow step (owner 2026-12-13: "the hollow tool doesn't make it easy to figure out how to have one or more
        // faces be open"): Hollow first asks which faces to leave open; tapping faces shades them, the bar shows the count, the
        // wall thickness and the action; none picked gives a sealed hollow.
        public static ParametricModel HollowModel{get;private set;}
        public static void BeginHollowStep(ParametricModel model)
        {
            FeaturePick.ClearPicks();HollowModel=model;FeaturePick.FacesOnly=true;
            AppStatus.Set("Hollow · tap each face to leave open, then Hollow on the bar (none: sealed)");
        }
        public static void EndHollowStep(){HollowModel=null;FeaturePick.FacesOnly=false;}
        static void PromptHollowWall()
        {
            string unit=DisplayUnits.For("mm");
            DimensionNumpad.Prompt("Wall thickness",(float)DisplayUnits.Convert(HollowMm,"mm",unit),unit,v=>
            {
                float mm=(float)DisplayUnits.Convert(v,unit,"mm");if(mm<.2f||mm>100f){AppStatus.Set("Walls can be 0.2 to 100 mm");return;}
                HollowMm=mm;Instance?.Rebuild();
            });
        }
        public static void ApplyHollowStep()
        {
            var model=HollowModel;if(model==null)return;
            bool picked=ReferenceEquals(FeaturePick.Model,model);
            var points=picked?new List<Vector3>(FeaturePick.FacePoints):new List<Vector3>();var normals=picked?new List<Vector3>(FeaturePick.FaceNormals):new List<Vector3>();
            EndHollowStep();FeaturePick.ClearPicks();
            if(CadToolsPanel.Instance==null){AppStatus.Set("CAD tools unavailable");return;}
            CadToolsPanel.Instance.Hollow(model,HollowMm,points,normals);
        }

        static void PromptWall(ParametricModel model,List<Vector3> points,List<Vector3> normals)
        {
            if(model.IsLocked){AppStatus.Set(model.DisplayName+" is locked · unlock it first");return;}
            if(CadToolsPanel.Instance==null){AppStatus.Set("CAD tools unavailable");return;}
            string unit=DisplayUnits.For("mm");int n=points.Count;
            string title=n==0?"Wall thickness (sealed: closed inside)":"Wall thickness ("+n+(n==1?" picked face stays open)":" picked faces stay open)");
            DimensionNumpad.Prompt(title,(float)DisplayUnits.Convert(HollowMm,"mm",unit),unit,v=>
            {
                float mm=(float)DisplayUnits.Convert(v,unit,"mm");if(mm<.2f||mm>100f){AppStatus.Set("Walls can be 0.2 to 100 mm");return;}
                HollowMm=mm;FeaturePick.ClearPicks();CadToolsPanel.Instance?.Hollow(model,mm,points,normals);
            });
        }
        // ---- clay features ----
        static List<(string field,string caption)> ClayValues(Sculpt.ClayFeature f)
        {
            string M(float metres)=>UnitsUtil.Format(metres*1000f,"mm");var list=new List<(string,string)>();
            switch(f.kind)
            {
                case "hole":list.Add(("diameter","Ø "+M(f.diameter)));list.Add(("depth",f.depth<=0?"Through":"Deep "+M(f.depth)));break;
                case "pin":list.Add(("diameter","Ø "+M(f.diameter)));list.Add(("height","Tall "+M(f.height)));break;
                case "profile":if(f.circle.Length==3)list.Add(("diameter","Ø "+M(f.circle[2]*2)));list.Add(("extrude",(f.extrude<0||f.cutOut?"Cut ":"Out ")+M(Mathf.Abs(f.extrude))));break;
                case "hollow":list.Add(("thickness","Wall "+M(f.thickness)));break;
            }
            return list;
        }
        static void EditClayValue(Sculpt.SculptBody clay,int index,string field)
        {
            if(clay==null||index<0||index>=clay.Data.features.Count)return;var f=clay.Data.features[index];
            float metres=field=="diameter"?(f.kind=="profile"&&f.circle.Length==3?f.circle[2]*2:f.diameter):field=="depth"?f.depth:field=="height"?f.height:field=="extrude"?Mathf.Abs(f.extrude):f.thickness;
            string unit=DisplayUnits.For("mm");
            string title=f.Title+" · "+(field=="depth"?"depth (0 = through)":field=="extrude"?"distance":field=="thickness"?"wall thickness":field);
            DimensionNumpad.Prompt(title,(float)DisplayUnits.Convert(metres*1000f,"mm",unit),unit,v=>
            {
                float mm=(float)DisplayUnits.Convert(v,unit,"mm");
                if(clay.SetValue(index,field,mm*.001f)){FeaturePick.ClearPicks();AppStatus.Set(title+" now "+UnitsUtil.Format(mm,"mm")+" · exact");}
            });
        }
        static void CentreFeature(ParametricModel model,string prefix){bool ok=CutWalls.CentreOnFace(model,prefix,out var message);AppStatus.Set(message);if(ok)FeaturePick.ClearPicks();}
        /// <summary>A sketched cut through all (owner, 2026-12-14), or back to its own depth.</summary>
        static void SetThrough(ParametricModel model,string prefix,bool on)
        {
            if(model==null||model.IsLocked){AppStatus.Set("Unlock the part first");return;}
            WorkspaceHistory.Record();model.SetParameter(prefix+"through",on?1f:0f);FeaturePick.ClearPicks();
            AppStatus.Set(on?"Cut through all · it goes through whatever the part becomes":"Cut to its own depth again · "+UnitsUtil.Format(-model.Params.Value(prefix+"extrude"),"mm"));
        }
        static void DrillFace()
        {
            var model=FeaturePick.Model;if(model==null||!FeaturePick.FaceWorld(out var point,out var normal))return;
            FeaturePick.ClearPicks();CadToolsPanel.Instance?.PlaceAt(model,"hole",point,normal);
        }
    }
}
