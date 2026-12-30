using System;
using System.Collections;
using System.Collections.Generic;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;
using UnityEngine.Networking;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Sketch on a plane, then push/pull it into an exact CAD extrusion or cut; or sweep a profile along a path drawn by
    /// hand (owner request 2026-12-06; survey patterns V10 and V07).
    /// <para>Sketch: the support (left) controller holds a sketch plane at its tip. Holding the left trigger snaps the plane
    /// flush to the face under the left ray (onto the face's centre lines when close, a 0.5 mm grid otherwise); releasing
    /// it, or pulling the right trigger, locks the plane. The right trigger draws a circle, rectangle, polygon or freehand
    /// loop on it; amber grips resize it (0.5 mm snaps, 1 mm while the left trigger is held, right stick 0.1 mm). The arrow,
    /// or the shape itself, is pulled out of the face to add material or pushed in to cut. Done (or a click on the preview)
    /// sends the exact CAD operation; a plane in free space makes a new part.</para>
    /// <para>Sweep: hold the right trigger and move the controller; a circle or rectangle is swept along the path, joined to
    /// the selected part when the path starts on it, otherwise as a new part.</para>
    /// <para>Revolve (bar toggle): the shape is turned about a violet axis line along the plane's up (sketch y), through the
    /// plane centre at first; its grip drags the axis sideways (snapping to the shape's edges and centre). The side of the
    /// axis holding more of the shape is the half-profile; the angle chip sets the turn. Done makes a new lathe part.</para>
    /// <para>Loft (bar button): stores the shape as a section and goes back to plane aiming (a free plane near parallel to the
    /// last section snaps parallel, in line and onto the grid); draw the next section there, Loft again for more, Done builds
    /// a new part through all of them (POST /cad/lofts, sections in the first plane's frame).</para>
    /// <para>A freehand loop that is nearly a circle, rectangle (any rotation) or regular 3/5/6-gon becomes that primitive;
    /// B within 2 s keeps the stroke. Midplane: with the left trigger held, sweeping the left ray from a face onto a second
    /// parallel face puts the plane halfway between them.</para>
    /// Frames follow CadToolsPanel.PlaceAt: glTF import maps CAD (x,y,z) to Unity part-local (-x,z,-y), so CAD mm =
    /// (-x,-z,y) * 1000 of the part-local point (InverseTransformPoint divides out the workspace magnification).
    /// </summary>
    [DefaultExecutionOrder(-40)] // before PointerManager, so CapturesPointer is current when it reads the trigger
    public class SketchTool : MonoBehaviour
    {
        // ---------- public API ----------
        public static bool Active=>_i!=null&&_i._mode!=Mode.Off;
        /// <summary>True while the tool wants the right trigger. False while the ray is on a button or panel grip, so menus,
        /// the numpad and the tool's own buttons are still clicked by PointerManager.</summary>
        public static bool CapturesPointer=>Active&&_i._captures;
        /// <summary>Start a sketch: aim the plane with the left controller. The face it snaps to decides the part it edits;
        /// a plane in free space makes a new part.</summary>
        public static void Begin()=>Ensure().Open(false);
        /// <summary>Start directly in hand-path sweep mode.</summary>
        public static void BeginSweep()=>Ensure().Open(true);
        /// <summary>Start a sketch with Revolve armed: lock a plane, draw the profile, drag the axis, Done makes a turned part.</summary>
        public static void BeginRevolve(){var tool=Ensure();tool.Open(false);if(Active){tool._feat=Feat.Revolve;tool._axisU=0;}}
        /// <summary>Start a sketch with Loft armed: draw the first profile, Loft aims the next plane, Done builds the loft.</summary>
        public static void BeginLoft(){var tool=Ensure();tool.Open(false);if(Active)tool._feat=Feat.Loft;}
        /// <summary>Extrude or Cut from a face picked on the selected part (owner, Quest test 2026-12-06: "select a [plane] and be
        /// able to either extrude or cut from that place"). The plane locks flush on that face at the picked point (snapped to the
        /// face's centre lines when close, else to 0.5 mm) with a starter shape there: the last kind used, 40 % of the part's
        /// smaller side across the face (2 to 50 mm), pulled out half its size (Extrude) or cut through the part (Cut; 5 mm deep
        /// when no face lies behind it). Grips, the arrow, Up To snapping and Done then work as usual.</summary>
        public static void BeginOnFace(ParametricModel model,Vector3 worldPoint,Vector3 worldNormal,bool cut)
        {
            if(model==null)return;var tool=Ensure();tool.Open(false);if(!Active)return;
            tool._restore=model;tool._fromFace=true;
            FacePose(model,worldPoint,worldNormal,out var pos,out var rot);tool._root.SetPositionAndRotation(pos,rot);tool.Lock(model);
            float span=tool._hasFace?Mathf.Min(tool._faceLines[2]-tool._faceLines[0],tool._faceLines[5]-tool._faceLines[3]):40f;
            float size=Mathf.Clamp(Mathf.Round(span*.4f),2f,50f);
            tool._kind=_lastKind==Kind.Freehand?Kind.Rectangle:_lastKind;tool._hasShape=true;tool._shapeKind=tool._kind;
            tool._c=tool._anchor2=Vector2.zero;tool._d=size;tool._w=tool._l=size;tool._r=0;tool._theta=0;tool._rot=0;tool._handleAngle=0;
            tool._mode=Mode.Edit;tool._trisDirty=true;tool._upToLabel=null;tool._through=false;tool._depth=cut?-5f:Mathf.Max(1f,Mathf.Round(size*.5f));
            tool._intent=cut?-1:1;tool._flip=0;
            tool._captionDirty=true;tool.Refresh();tool.MarkButtons();
            if(cut)ThroughAll();
            AppStatus.Set((cut?"Cut ":"Extrude ")+UnitsUtil.Format(Mathf.Abs(tool._depth),"mm")+(cut&&tool._upToLabel=="through"?" through":"")
                +" · drag the amber grips to size the shape, the arrow for depth · Done builds it");
        }
        /// <summary>Test hooks for the bar and grip spacing.</summary>
        public static bool BarFolded=>_barFolded;
        public static void ToggleBarForTest(){if(_i!=null)_i.ToggleBar();}
        /// <summary>How far the bar's centre sits to the right of the plane's edge, as the user sees it (m).</summary>
        public static float BarClearanceM{get{if(_i==null||_i._bar==null)return 0;BarAxes(_i._root.position,out var right,out _,out _);return Vector3.Dot(_i._bar.position-_i._root.position,right)-_i._planeHalf*Scale;}}
        public static void SetRectForTest(float w,float l){if(!HasShape||_i._shapeKind!=Kind.Rectangle)return;_i._w=w;_i._l=l;_i._trisDirty=true;_i.Refresh();}
        /// <summary>Closest two size or move grips (m, world).</summary>
        public static float MinGripGapM{get{if(_i==null)return 0;_i.UpdateGripWorld();float best=float.MaxValue;
            for(int a=0;a<_i._grips.Count;a++)for(int b=a+1;b<_i._grips.Count;b++){if(_i._grips[a].type==G.Depth||_i._grips[b].type==G.Depth)continue;best=Mathf.Min(best,Vector3.Distance(_i._gripWorld[a],_i._gripWorld[b]));}
            return best;}}
        /// <summary>Test hooks for the Dimension tool (references: 0-3 the sketch's sides, 4-7 the face's edges, 8 the shape)
        /// and Through all.</summary>
        public static bool DimensionOn=>_i!=null&&_i._dimMode;
        public static void DimensionForTest(){if(_i!=null)_i.ToggleDim();}
        public static void DimPickForTest(int r){if(_i==null||!_i._dimMode)return;if(_i._dimPicks.Contains(r))_i._dimPicks.Remove(r);else _i._dimPicks.Add(r);_i.RefreshDim();}
        public static string[] DimOptionsForTest{get{var l=new List<string>();if(_i!=null)for(int k=0;k<_i._dimOpt.Length;k++)if(_i._dimOpt[k]!=null&&_i._dimAct[k]!=null)l.Add(_i._dimOpt[k].Caption);return l.ToArray();}}
        public static bool DimChooseForTest(string caption){if(_i==null)return false;for(int k=0;k<_i._dimOpt.Length;k++)if(_i._dimAct[k]!=null&&_i._dimOpt[k].Caption==caption){_i._dimAct[k]();return true;}return false;}
        public static void SetOffsetRefForTest(int side,int faceEdge,float mm){if(_i!=null)_i.SetOffsetRef(side,faceEdge,mm);}
        public static bool CentredForTest(int axis)=>_i!=null&&_i._centred[axis];
        public static bool ThroughOn=>_i!=null&&_i._through;
        public static void ToggleThroughForTest(){if(_i!=null)_i.ToggleThrough();}
        public static bool ThroughButtonShown=>_i!=null&&_i._thruBtn!=null&&_i._thruBtn.gameObject.activeSelf;
        /// <summary>Test hooks for snapping and held offsets (sides: 0 u min, 1 u max, 2 v min, 3 v max).</summary>
        public static bool StickyForTest{set=>_stickyTest=value;}
        public static bool SnapGlowShown=>_i!=null&&_i._glow!=null&&_i._glow.gameObject.activeSelf;
        public static Vector4 ShapeBoundsMm{get{if(_i==null)return default;_i.BuildOutline();return new Vector4(_i._uLo,_i._uHi,_i._vLo,_i._vHi);}}
        public static float FaceEdgeMm(int side)=>_i!=null?_i._edgeRef[side]:0;
        public static float HeldOffsetMm(int side)=>_i!=null?_i._off[side]:float.NaN;
        public static bool OffsetChipsShown=>_i!=null&&_i._offChip[0].gameObject.activeSelf;
        public static void SetOffsetForTest(int side,float mm){if(_i!=null)_i.SetOffset(side,mm);}
        public static void FreeOffsetForTest(int side){if(_i!=null)_i.FreeOffset(side);}
        /// <summary>Grab the shape (Move) or a rectangle edge grip (0 +u, 1 +v, 2 -u, 3 -v) as a drag would, and hold it.</summary>
        public static void GrabForTest(bool edge,int index){if(_i==null)return;_i._drag=Drag.Grip;_i._dragType=edge?G.Edge:G.Move;_i._dragIndex=index;_i._grabOffset=Vector2.zero;_i.HeldNotice();}
        /// <summary>Drag what is grabbed to t (mm on the plane: the shape's centre for Move, the edge's position for an edge).</summary>
        public static void DragToForTest(Vector2 t){if(_i==null||_i._drag!=Drag.Grip)return;_i._guideOn[0]=_i._guideOn[1]=false;
            if(_i._dragType==G.Edge){bool u=_i._dragIndex%2==0;t=u?new Vector2(t.x,_i._c.y):new Vector2(_i._c.x,t.y);}_i.DragGripTo(t);}
        public static Vector2 ShapeCentreMm=>_i!=null?_i._centre:default;
        public static void ReleaseForTest(){if(_i!=null&&_i._drag==Drag.Grip)_i.EndDrag(false);}
        /// <summary>Test hooks: the shape on the plane (kind, size in mm, depth in mm; + adds, - cuts) and the part it edits.</summary>
        public static float ShapeDepthMm=>_i!=null?_i._depth:0;
        /// <summary>Cut pulled out of the face: 0 not asked, 1 asking, 2 Extrude chosen, 3 Keep cut chosen.</summary>
        public static int CutFlipState=>_i!=null?_i._flip:0;
        /// <summary>Answer the question (the panel's buttons, voice "extrude" / "keep cut").</summary>
        public static bool AnswerCutFlip(bool extrude){if(!Active||_i._flip!=1)return false;_i.ChooseFlip(extrude);return true;}
        /// <summary>Test hook: set the depth as a drag of the arrow would (mm, + out of the face, - into it).</summary>
        public static void SetDepthForTest(float mm){if(!Active)return;_i._depth=mm;_i._upToLabel=null;_i._through=false;_i.Refresh();}
        /// <summary>Test hook: press Done.</summary>
        public static void DoneForTest(){if(Active)_i.Commit();}
        public static float ShapeSizeMm=>_i==null?0:_i._shapeKind==Kind.Rectangle?_i._w:_i._d;
        public static ParametricModel EditTarget=>_i!=null?_i._target:null;
        public static bool HasShape=>Active&&_i._hasShape&&_i._mode==Mode.Edit;
        /// <summary>True while Done is building the exact CAD feature.</summary>
        public static bool Building=>_i!=null&&_i._busy;
        /// <summary>Cancel and clean up (anything already built stays).</summary>
        public static void End(){if(Active){_i.Close(true);AppStatus.Set("Sketch tool closed");}}
        /// <summary>Voice "through all": the cut goes exactly to the part's farthest face behind the sketch plane.</summary>
        public static bool ThroughAll()
        {
            if(!Active)return false;var t=_i;
            if(t._busy||t._mode!=Mode.Edit||!t._hasShape||t._feat!=Feat.Extrude||t._target==null){AppStatus.Set("Through all · sketch a shape on a part first");return true;}
            foreach(var u in UpToDepths(t._root,t._target,t._outline,t._centre))
                if(u.label=="through"){t._depth=u.mm;t._upToLabel=u.label;t._through=true;t._captionDirty=true;t.Refresh();AppStatus.Set("Cut through "+t._target.DisplayName+" · "+Mm(-u.mm)+" · Done cuts it");return true;}
            AppStatus.Set("No face of "+t._target.DisplayName+" behind the sketch to cut through to");return true;
        }
        /// <summary>"Up to" depths (survey S7, desktop CAD's Up To / Through All end conditions): faces of any part parallel to
        /// the sketch plane (within 2°) and lying across the shape, as signed distances along the plane normal in mm, sorted and
        /// merged within 0.05 mm. <paramref name="frame"/> is the sketch frame (local metres, unmagnified; y = normal); the
        /// target's farthest face behind the plane is "through", its other faces "up to face", other parts "up to" + name.</summary>
        public static List<(float mm,string label)> UpToDepths(Transform frame,ParametricModel target,List<Vector2> outline,Vector2 centre)
        {
            var found=new List<(float mm,int rank,string label)>();float through=0;
            if(frame==null||outline==null||outline.Count<3)return new List<(float mm,string label)>();
            Vector2 lo=outline[0],hi=outline[0];foreach(var o in outline){lo=Vector2.Min(lo,o);hi=Vector2.Max(hi,o);}
            bool InShape(Vector2 q)=>q.x>=lo.x&&q.x<=hi.x&&q.y>=lo.y&&q.y<=hi.y&&Inside(outline,q);
            float cosTol=Mathf.Cos(2*Mathf.Deg2Rad);
            foreach(var part in FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
            {
                if(part==null||!part.isActiveAndEnabled)continue;
                var mesh=part.GeometryMesh();if(mesh==null||!mesh.isReadable)continue;
                var v=mesh.vertices;var tris=mesh.triangles;if(tris.Length>300000)continue; // very large imports: skip
                bool own=part==target;var toFrame=frame.worldToLocalMatrix*part.transform.localToWorldMatrix;
                for(int k=0;k+2<tris.Length;k+=3)
                {
                    Vector3 a=toFrame.MultiplyPoint3x4(v[tris[k]]),b=toFrame.MultiplyPoint3x4(v[tris[k+1]]),c=toFrame.MultiplyPoint3x4(v[tris[k+2]]);
                    var n=Vector3.Cross(b-a,c-a);float len=n.magnitude;if(len<1e-12f||Mathf.Abs(n.y)<len*cosTol)continue;
                    float mm=(a.y+b.y+c.y)/3*1000f;if(Mathf.Abs(mm)<.05f||Mathf.Abs(mm)>1000)continue;
                    Vector2 pa=new Vector2(a.x,a.z)*1000f,pb=new Vector2(b.x,b.z)*1000f,pc=new Vector2(c.x,c.z)*1000f;
                    float d1=Cross2(pb-pa,centre-pa),d2=Cross2(pc-pb,centre-pb),d3=Cross2(pa-pc,centre-pc);
                    bool centreIn=!((d1<0||d2<0||d3<0)&&(d1>0||d2>0||d3>0));
                    if(!centreIn&&!InShape(pa)&&!InShape(pb)&&!InShape(pc)&&!InShape((pa+pb+pc)/3))continue;
                    mm=Round2(mm);if(own&&mm<through)through=mm;
                    found.Add((mm,own?1:2,own?"up to face":"up to "+part.DisplayName));
                }
            }
            found.Sort((p,q)=>p.mm!=q.mm?p.mm.CompareTo(q.mm):p.rank.CompareTo(q.rank));
            var result=new List<(float mm,string label)>();
            foreach(var f in found)
            {
                string label=f.rank==1&&through<0&&Mathf.Abs(f.mm-through)<.01f?"through":f.label;
                if(result.Count>0&&f.mm-result[result.Count-1].mm<.05f)continue; // same face (or a flush one): the target's wins
                result.Add((f.mm,label));
            }
            return result;
        }
        public static SketchTool Ensure(){if(_i==null)_i=new GameObject("Sketch tool").AddComponent<SketchTool>();return _i;}

        enum Mode{Off,Plane,Shape,Edit,SweepDraw,SweepEdit}
        enum Kind{Circle,Rectangle,Polygon,Freehand}
        enum Drag{None,Create,Freehand,Grip,Depth,Path}
        enum G{Move,Radius,Corner,Edge,Vertex,Depth,SweepD,SweepW,SweepH,Axis}
        enum Feat{Extrude,Revolve,Loft}
        struct Grip{public G type;public int index;public Vector3 local;public bool sweep;}
        /// <summary>A stored loft section: plane pose at the outline centre in design-space local metres, outline in mm about it.</summary>
        struct LoftSection{public Vector3 pos;public Quaternion rot;public Vector2[] outline;public bool circle;public float diameter;}

        static SketchTool _i;
        static Kind _lastKind=Kind.Rectangle;
        static Mesh _sphere;
        Mode _mode;Kind _kind;Drag _drag;int _session;
        bool _captures,_uiPress,_overUi,_busy,_near,_needNeutral,_handMode,_moved,_clickCommit,_trisDirty=true,_captionDirty,_pathFull;
        // A cut pulled back out of the face (owner 2026-12-06): ask, never switch on our own. _intent: the shape's first
        // direction on a part (-1 cut, +1 add, 0 not yet); _flip: 0 not asked, 1 asking, 2 chose Extrude, 3 chose Keep cut.
        int _intent,_flip;Transform _choice;
        // The sketch frame is a child of the design space: local x = sketch x (u), y = plane normal, z = sketch y (v, which
        // is CAD normal × x), in real (unmagnified) metres, so magnifying the workspace never changes a dimension.
        Transform _root,_sweepRoot,_ui,_bar,_barFrame,_cursor;Vector3 _barOffset;bool _barSweep;
        // Owner, Quest 2026-12-14: "the popup menu blocked the part ... how do I make the right hand menu minimize so I can grab
        // handles? or at least snap it over someplace to the right side like I can do with the left menu?" The bar now sits to
        // the right of the plane, a cyan strip under it drags it anywhere (remembered for the session), and - folds it to that
        // strip with Done.
        readonly List<GameObject> _barBody=new List<GameObject>();UIButton _barDone,_barFold;static bool _barFolded;
        static bool _userBarSet;static Vector3 _userBar; // where the user dragged the bar: right, up, toward the head of the plane centre (m)
        ParametricModel _target,_aimTarget,_restore,_sweepSel;string _targetId;float _nextFind;
        // Started from a face picked on the part (BeginOnFace). Owner, Quest 2026-12-14: after extruding a flange from a picked
        // face, none of the flange's faces could be picked for the next feature: the tool stayed open waiting for the plane to
        // be aimed, and face picking is off while it is open. Such a sketch now closes after Done, the part stays selected,
        // and the next face is clicked exactly like the first.
        bool _fromFace;
        // Owner, Quest 2026-12-14: "I liked how the parts snapped to the edges, but it was very finicky to get them to stick
        // there. if I hold one of the controller buttons, it should make snapping stickier and it should give me a subtle prompt
        // or reminder about what button to push ... I'd like the ability to add 'offsets' to edges just like in a normal CAD
        // program. and offsets can be zero for alignment. Those become constraints where I can drag and adjust other parts, but
        // they hold steady."
        // Snap lines across the plane (mm): the part's box and the picked face's own edges and centre lines.
        readonly List<float>[] _lines={new List<float>(),new List<float>()};
        // The face edges offsets count from (u min, u max, v min, v max, mm) and the held offsets (in from that edge; NaN = free).
        readonly float[] _edgeRef=new float[4],_off={float.NaN,float.NaN,float.NaN,float.NaN};
        readonly float[] _stuck={float.NaN,float.NaN},_guideAt=new float[2];readonly bool[] _guideOn=new bool[2];
        readonly UIButton[] _offChip=new UIButton[4],_offFree=new UIButton[4];readonly LineRenderer[] _offLine=new LineRenderer[4],_guide=new LineRenderer[2];
        Transform _glow;Material _mGlow;TextMesh _glowLabel;static bool _stickyTest;
        Vector3 _planeLocalPos;Quaternion _planeLocalRot=Quaternion.identity;
        bool _hasFace;readonly float[] _faceLines=new float[6]; // u min/centre/max, v min/centre/max of the part (mm)
        // Shape, in mm on the plane's u/v
        bool _hasShape;Kind _shapeKind;Vector2 _c,_anchor2;float _d=20,_w=20,_l=20,_r,_theta,_handleAngle,_depth;int _sides=6;
        readonly List<Vector2> _pts=new List<Vector2>(),_outline=new List<Vector2>(),_undoPts=new List<Vector2>();
        Vector2 _centre;float _shapeRadius,_extent,_planeHalf,_lastScale=1;int _capN;
        // Drags
        G _dragType;int _dragIndex,_hover=-1;Vector2 _grabOffset;Vector3 _depthAnchor,_hand0;float _depth0,_fine,_s0,_lastS,_pressTime,_sizeOffset;
        // Sweep (path in design-space local metres)
        readonly List<Vector3> _path=new List<Vector3>();bool _sweepRect;float _sd=6,_sw=8,_sh=4,_pathDepth=.6f;Vector3 _sweepT,_sweepX,_sweepY;
        // Visuals
        Mesh _plane,_grid,_prism;MeshRenderer _planeR,_prismR;LineRenderer _outlineLine,_stalk,_tube,_ring,_leftRay;
        readonly List<Transform> _pool=new List<Transform>();readonly List<MeshRenderer> _poolR=new List<MeshRenderer>();
        readonly List<Grip> _grips=new List<Grip>();readonly List<Vector3> _gripWorld=new List<Vector3>();
        readonly List<Vector3> _pv=new List<Vector3>();readonly List<Color> _pc=new List<Color>();readonly List<int> _pt=new List<int>(),_capTris=new List<int>();
        Vector3[] _lineBuf=new Vector3[128];
        UIButton _sizeChip,_depthChip;TextMesh _hint;readonly Dictionary<string,UIButton> _buttons=new Dictionary<string,UIButton>();
        Ray _lastRay;int _units=-1;bool _hapticOn;float _hapticEnd,_nextStick;
        Material _mPlane,_mPlaneSnap,_mWhite,_mFill,_mAdd,_mCut,_mGrip,_mGripHot,_mMove,_mDepthAdd,_mDepthCut,_mCursor,_mAxis;
        // "Up to" (survey S7): depths (mm along the plane normal) of part faces parallel to the plane across the shape
        List<(float mm,string label)> _upTo=new List<(float mm,string label)>();string _upToLabel;float _fine0;readonly List<Transform> _marks=new List<Transform>();
        static readonly Color Amber=new Color(1f,.72f,.25f),AddColor=new Color(.3f,1f,.5f),CutColor=new Color(1f,.35f,.3f),PathColor=new Color(1f,.6f,.2f),AxisColor=new Color(.72f,.55f,1f);
        // Feature: extrude (push/pull), revolve about an axis on the plane, or loft through sections on several planes
        Feat _feat;float _axisU,_angle=360,_rot,_uLo,_uHi,_vLo,_vHi; // _rot: rectangle rotation on the plane (deg)
        readonly List<Vector2> _profile=new List<Vector2>(),_clipA=new List<Vector2>(),_clipB=new List<Vector2>(),_ringTmp=new List<Vector2>(),_latheCap=new List<Vector2>();
        readonly List<int> _latheTris=new List<int>();
        readonly List<LoftSection> _sections=new List<LoftSection>();readonly List<LineRenderer> _ghosts=new List<LineRenderer>();
        Transform _loftRoot;Mesh _loftMesh;MeshRenderer _loftR;LineRenderer _axisLine;float _loftGapMm=float.NaN;
        // Freehand cleanup: the stroke kept for B within 2 s
        readonly List<Vector2> _freeBackup=new List<Vector2>();float _cleanupUntil;
        // Midplane: the first face snapped during one left-trigger hold, in its part's frame
        ParametricModel _midModel;Vector3 _midLocalP,_midLocalN;Quaternion _midLocalR;bool _midOn;float _midMm,_midSince=-1;

        static float Scale=>Mathf.Max(1e-4f,WorkspaceState.ViewScale);

        // ---------- setup ----------
        void Awake()
        {
            _i=this;
            _mPlane=Mat(new Color(.35f,.75f,1f,.10f));_mPlaneSnap=Mat(new Color(1f,.74f,.3f,.16f));_mWhite=Mat(Color.white);
            _mFill=Mat(new Color(.3f,.85f,1f,.28f));_mAdd=Mat(new Color(.25f,.95f,.45f,.38f));_mCut=Xray(new Color(1f,.25f,.2f,.34f));
            _mGrip=Xray(Amber);_mGripHot=Xray(new Color(1f,.93f,.7f));_mMove=Xray(new Color(.45f,.9f,1f));
            _mDepthAdd=Xray(AddColor);_mDepthCut=Xray(CutColor);_mCursor=Mat(new Color(1f,1f,1f,.9f));_mAxis=Xray(AxisColor);
            _ui=new GameObject("Sketch tool UI").transform;_ui.SetParent(transform,false);
            _root=new GameObject("Sketch plane").transform;_sweepRoot=new GameObject("Sweep path").transform;
            _plane=NewMesh("Sketch plane surface",_root,_mPlane,out _planeR);
            _grid=NewMesh("Sketch grid",_root,_mWhite,out _);
            _prism=NewMesh("Sketch preview",_root,_mFill,out _prismR);
            _outlineLine=Line("Sketch outline",_root,false,.0009f);_stalk=Line("Depth arrow",_root,false,.0014f);
            _tube=Line("Sweep path",_sweepRoot,false,.004f);_ring=Line("Sweep profile",_sweepRoot,false,.0009f);_ring.loop=true;
            _leftRay=Line("Plane aim",_ui,true,.0015f);_leftRay.startColor=new Color(1f,.74f,.3f,.8f);_leftRay.endColor=new Color(1f,.74f,.3f,.15f);
            _axisLine=Line("Revolve axis",_root,false,.0012f);_axisLine.startColor=_axisLine.endColor=AxisColor;
            _loftRoot=new GameObject("Loft sections").transform;_loftMesh=NewMesh("Loft preview",_loftRoot,_mAdd,out _loftR);_loftRoot.gameObject.SetActive(false);
            _cursor=Ball("Sketch cursor",_mCursor);
            _sizeChip=UI3D.Button(_ui,Vector3.zero,new Vector2(.12f,.026f),"",SizeChipClicked);_sizeChip.gameObject.name="Sketch size (click to type)";
            _depthChip=UI3D.Button(_ui,Vector3.zero,new Vector2(.12f,.026f),"",DepthChipClicked);_depthChip.gameObject.name="Sketch depth (click to type)";
            for(int k=0;k<4;k++)
            {
                int side=k;
                _offChip[k]=UI3D.Button(_ui,Vector3.zero,new Vector2(.072f,.022f),"",()=>OffsetClicked(side));_offChip[k].gameObject.name="Sketch offset "+k+" (click to hold)";
                _offFree[k]=UI3D.Button(_ui,Vector3.zero,new Vector2(.022f,.022f),"x",()=>FreeOffset(side));_offFree[k].gameObject.name="Sketch offset "+k+" free";
                _offChip[k].gameObject.SetActive(false);_offFree[k].gameObject.SetActive(false);
                _offLine[k]=Line("Offset dimension "+k,_root,false,.0006f);_offLine[k].enabled=false;
            }
            _thruBtn=UI3D.Button(_ui,Vector3.zero,new Vector2(.1f,.026f),"Through all",ToggleThrough);_thruBtn.gameObject.name="Sketch through all";_thruBtn.gameObject.SetActive(false);
            for(int k=0;k<_dimLine.Length;k++){_dimLine[k]=Line("Dimension pick "+k,_root,false,.0016f);_dimLine[k].enabled=false;}
            for(int k=0;k<4;k++){_offEdge[k]=Line("Offset face edge "+k,_root,false,.0013f);_offEdge[k].enabled=false;}
            for(int a=0;a<2;a++){_guide[a]=Line("Snap guide "+a,_root,false,.0009f);_guide[a].startColor=_guide[a].endColor=new Color(1f,.74f,.3f,.85f);_guide[a].enabled=false;}
            _root.gameObject.SetActive(false);_sweepRoot.gameObject.SetActive(false);_ui.gameObject.SetActive(false);
        }
        void OnDisable(){StopHaptic();}
        void OnDestroy()
        {
            StopHaptic();if(_i==this)_i=null;
            foreach(var mesh in new[]{_plane,_grid,_prism,_loftMesh})if(mesh!=null)Destroy(mesh);
            foreach(var m in new[]{_mPlane,_mPlaneSnap,_mWhite,_mFill,_mAdd,_mCut,_mGrip,_mGripHot,_mMove,_mDepthAdd,_mDepthCut,_mCursor,_mAxis})if(m!=null)Destroy(m);
            if(_root!=null)Destroy(_root.gameObject);if(_sweepRoot!=null)Destroy(_sweepRoot.gameObject);if(_loftRoot!=null)Destroy(_loftRoot.gameObject);
        }
        static Material Mat(Color color)=>new Material(Shader.Find("Sprites/Default")){color=color};
        /// <summary>Drawn through the part (grips, the cut preview inside it). UI/Default is always included; its depth test is
        /// a material property. Falls back to an ordinary transparent material.</summary>
        static Material Xray(Color color)
        {
            var shader=Shader.Find("UI/Default");if(shader==null)return Mat(color);
            var material=new Material(shader){color=color,renderQueue=3100};
            material.SetFloat("unity_GUIZTestMode",(float)UnityEngine.Rendering.CompareFunction.Always);return material;
        }
        static Mesh NewMesh(string name,Transform parent,Material material,out MeshRenderer renderer)
        {
            var go=new GameObject(name);go.transform.SetParent(parent,false);var mesh=new Mesh{name=name};mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh=mesh;renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;return mesh;
        }
        LineRenderer Line(string name,Transform parent,bool world,float width)
        {
            var go=new GameObject(name);go.transform.SetParent(parent,false);var line=go.AddComponent<LineRenderer>();
            line.useWorldSpace=world;line.sharedMaterial=_mWhite;line.widthMultiplier=width;line.positionCount=0;line.numCapVertices=2;
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;line.enabled=false;return line;
        }
        Transform Ball(string name,Material material)
        {
            var go=new GameObject(name);go.transform.SetParent(_ui,false);go.AddComponent<MeshFilter>().sharedMesh=SphereMesh();
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            go.SetActive(false);return go.transform;
        }
        /// <summary>Unit-diameter low-poly sphere with white vertex colours (both grip shaders multiply by them).</summary>
        static Mesh SphereMesh()
        {
            if(_sphere!=null)return _sphere;
            const int lat=7,lon=12;var v=new List<Vector3>();var t=new List<int>();
            for(int a=0;a<=lat;a++){float phi=Mathf.PI*a/lat;for(int b=0;b<=lon;b++){float th=2*Mathf.PI*b/lon;v.Add(new Vector3(Mathf.Sin(phi)*Mathf.Cos(th),Mathf.Cos(phi),Mathf.Sin(phi)*Mathf.Sin(th))*.5f);}}
            for(int a=0;a<lat;a++)for(int b=0;b<lon;b++){int p=a*(lon+1)+b,q=p+lon+1;t.Add(p);t.Add(p+1);t.Add(q);t.Add(p+1);t.Add(q+1);t.Add(q);}
            var colors=new Color[v.Count];for(int k=0;k<colors.Length;k++)colors[k]=Color.white;
            _sphere=new Mesh{name="Sketch grip"};_sphere.SetVertices(v);_sphere.colors=colors;_sphere.SetTriangles(t,0);_sphere.RecalculateNormals();_sphere.RecalculateBounds();return _sphere;
        }

        // ---------- open / close ----------
        void Open(bool sweep)
        {
            if(AssemblySystem.IsSimulating){AppStatus.Set("Pause physics before sketching");return;}
            var restore=_mode!=Mode.Off?_restore:ParametricModel.Selected;
            if(_mode!=Mode.Off)Close(false);
            _session++;_busy=false;_drag=Drag.None;_restore=restore;_needNeutral=true;_uiPress=false;_hover=-1;
            CadToolsPanel.Instance?.CancelPlace();
            var space=WorkspaceState.Models;
            _root.SetParent(space,false);_root.localScale=Vector3.one;
            _sweepRoot.SetParent(space,false);_sweepRoot.localPosition=Vector3.zero;_sweepRoot.localRotation=Quaternion.identity;_sweepRoot.localScale=Vector3.one;
            _loftRoot.SetParent(space,false);_loftRoot.localPosition=Vector3.zero;_loftRoot.localRotation=Quaternion.identity;_loftRoot.localScale=Vector3.one;
            _feat=Feat.Extrude;ClearLoft();_axisU=0;_rot=0;_cleanupUntil=0;_fromFace=false;
            _ui.gameObject.SetActive(true);_kind=_lastKind;_hasShape=false;_depth=0;_upToLabel=null;_through=false;_pts.Clear();_path.Clear();_target=null;_targetId=null;_lastScale=Scale;
            _intent=0;_flip=0;
            if(sweep)EnterSweep(true);else EnterPlane();
        }
        void Close(bool restoreSelection)
        {
            if(_mode==Mode.Off)return;
            _mode=Mode.Off;_session++;_busy=false;_drag=Drag.None;_captures=false;_hover=-1;StopHaptic();
            _dimMode=false;_dimPicks.Clear();_dimHover=-1;if(_dimMenu!=null)_dimMenu.gameObject.SetActive(false);
            _root.gameObject.SetActive(false);_sweepRoot.gameObject.SetActive(false);_ui.gameObject.SetActive(false);ClearLoft();_cleanupUntil=0;_midModel=null;_midOn=false;
            if(_glow!=null)_glow.gameObject.SetActive(false);
            if(restoreSelection&&_restore!=null&&ParametricModel.Selected==null)_restore.Select();
            _target=null;_targetId=null;_restore=null;_aimTarget=null;
        }
        void EnterPlane()
        {
            if(_busy)return;
            _mode=Mode.Plane;_drag=Drag.None;_target=null;_targetId=null;_aimTarget=null;_hasFace=false;_hover=-1;
            _midModel=null;_midOn=false;_loftGapMm=float.NaN;
            _root.gameObject.SetActive(true);_sweepRoot.gameObject.SetActive(false);
            if(_bar!=null)_bar.gameObject.SetActive(false);
            _planeHalf=0;Refresh();
            if(_feat==Feat.Loft&&_sections.Count>0)
                Hint(RigRefs.IsXR?"Loft section "+(_sections.Count+1)+" · aim the next plane with your left controller (near parallel snaps parallel and in line)\nleft trigger snaps to a face · release (or pull the right trigger) to lock · B cancels":
                    "Loft section "+(_sections.Count+1)+" · click where the next plane goes · Esc cancels");
            else Hint(RigRefs.IsXR?"Aim the plane with your left controller · hold the left trigger to snap it to a face (sweep on to a parallel face: midplane)\nrelease (or pull the right trigger) to lock it · B cancels":"Click a face to sketch on it (empty space makes a new part) · Esc cancels");
        }
        /// <summary>Fix the plane where it is: on <paramref name="target"/>'s face, or in free space.</summary>
        void Lock(ParametricModel target)
        {
            _leftRay.enabled=false;bool mid=_midOn;_midOn=false;_midModel=null;
            if(target==null&&!mid&&ProbeFace(out var touched))target=touched; // a free plane held against a face snaps onto it (not a midplane)
            SetTarget(target);
            if(ParametricModel.Selected!=null)ParametricModel.ClearSelection(); // hide the part's dimension grips while sketching
            _mode=_hasShape?Mode.Edit:Mode.Shape;_planeR.sharedMaterial=target!=null||mid?_mPlaneSnap:_mPlane;
            _planeHalf=0;Refresh();EnsureBar(false);LayoutBar(_root,_root.position,_planeHalf*Scale);MarkButtons();Tick();
            if(_feat==Feat.Extrude&&target!=null&&target.IsLocked)AppStatus.Set(target.DisplayName+" is locked · unlock it before Done");
            else if(_mode==Mode.Edit)EditHint();else ShapeHint();
        }
        void SetTarget(ParametricModel model)
        {
            _target=model;_targetId=model!=null?model.InstanceId:null;_hasFace=false;
            _lines[0].Clear();_lines[1].Clear();ResetRelations();_stuck[0]=_stuck[1]=float.NaN;
            if(model==null)return;
            var t=model.transform;_planeLocalPos=t.InverseTransformPoint(_root.position);_planeLocalRot=Quaternion.Inverse(t.rotation)*_root.rotation;
            // Face lines (edges and centre of the part's box) as snap targets, only when the plane is square to the part.
            var ln=t.InverseTransformDirection(_root.up);if(Mathf.Max(Mathf.Abs(ln.x),Mathf.Abs(ln.y),Mathf.Abs(ln.z))<.999f)return;
            var mesh=model.GeometryMesh();if(mesh==null)return;var b=mesh.bounds;
            float u0=float.MaxValue,u1=float.MinValue,v0=float.MaxValue,v1=float.MinValue;
            for(int k=0;k<8;k++)
            {
                var corner=new Vector3((k&1)==0?b.min.x:b.max.x,(k&2)==0?b.min.y:b.max.y,(k&4)==0?b.min.z:b.max.z);
                var q=_root.InverseTransformPoint(t.TransformPoint(corner))*1000f;u0=Mathf.Min(u0,q.x);u1=Mathf.Max(u1,q.x);v0=Mathf.Min(v0,q.z);v1=Mathf.Max(v1,q.z);
            }
            var c=_root.InverseTransformPoint(t.TransformPoint(b.center))*1000f;
            _faceLines[0]=u0;_faceLines[1]=c.x;_faceLines[2]=u1;_faceLines[3]=v0;_faceLines[4]=c.z;_faceLines[5]=v1;_hasFace=true;
            _lines[0].AddRange(new[]{u0,c.x,u1});_lines[1].AddRange(new[]{v0,c.z,v1});
            _edgeRef[0]=u0;_edgeRef[1]=u1;_edgeRef[2]=v0;_edgeRef[3]=v1;
            // The face itself (a flange on a plate is smaller than the part): the triangles lying in the sketch plane.
            if(mesh.isReadable&&mesh.vertexCount<300000)
            {
                var verts=mesh.vertices;var tris=mesh.triangles;var m=_root.worldToLocalMatrix*t.localToWorldMatrix;
                var q=new Vector3[verts.Length];for(int k=0;k<verts.Length;k++)q[k]=m.MultiplyPoint3x4(verts[k])*1000f;
                float fu0=float.MaxValue,fu1=float.MinValue,fv0=float.MaxValue,fv1=float.MinValue;bool any=false;
                for(int k=0;k+2<tris.Length;k+=3)
                {
                    Vector3 a=q[tris[k]],e=q[tris[k+1]],d=q[tris[k+2]];
                    if(Mathf.Abs(a.y)>.05f||Mathf.Abs(e.y)>.05f||Mathf.Abs(d.y)>.05f)continue;
                    any=true;fu0=Mathf.Min(fu0,Mathf.Min(a.x,Mathf.Min(e.x,d.x)));fu1=Mathf.Max(fu1,Mathf.Max(a.x,Mathf.Max(e.x,d.x)));
                    fv0=Mathf.Min(fv0,Mathf.Min(a.z,Mathf.Min(e.z,d.z)));fv1=Mathf.Max(fv1,Mathf.Max(a.z,Mathf.Max(e.z,d.z)));
                }
                if(any&&fu1-fu0>.1f&&fv1-fv0>.1f)
                {
                    _lines[0].AddRange(new[]{fu0,(fu0+fu1)*.5f,fu1});_lines[1].AddRange(new[]{fv0,(fv0+fv1)*.5f,fv1});
                    _edgeRef[0]=fu0;_edgeRef[1]=fu1;_edgeRef[2]=fv0;_edgeRef[3]=fv1;
                }
            }
        }
        void ResolveTarget()
        {
            if(_target!=null||_targetId==null||Time.unscaledTime<_nextFind)return;
            _nextFind=Time.unscaledTime+.5f; // undo/redo rebuilds parts with the same id
            foreach(var m in FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))if(m.InstanceId==_targetId){_target=m;return;}
            _targetId=null;_hasFace=false;_planeR.sharedMaterial=_mPlane;_captionDirty=true;_trisDirty=true;Refresh();
            AppStatus.Set("The part under the sketch is gone · Done now makes a new part");
        }

        // ---------- per frame input ----------
        void Update()
        {
            if(_mode==Mode.Off){_captures=false;return;}
            if(_hapticOn&&Time.unscaledTime>=_hapticEnd)StopHaptic();
            bool xr=RigRefs.IsXR&&RigRefs.RightHand!=null;
            if(!Pointer(out var ray,out bool held,out bool down,out bool up)){_captures=false;return;}
            _lastRay=ray;ReadStick(out int sx,out int sy);_guideOn[0]=_guideOn[1]=false;
            if(ControllerToolbelt.QuickOpen||DimensionNumpad.IsOpen||SpatialKeyboard.IsOpen)
            {_captures=false;_overUi=true;if(_drag!=Drag.None)EndDrag(true);_needNeutral=true;return;}
            // Cancel: B with nothing gripped (B while holding a part is GrabManager's undo); Esc on desktop.
            bool cancel=xr?OVRInput.GetDown(OVRInput.Button.Two,OVRInput.Controller.RTouch)&&!OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.RTouch)&&!OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.LTouch):Input.GetKeyDown(KeyCode.Escape);
            if(cancel&&_mode==Mode.Edit&&_drag==Drag.None&&Time.unscaledTime<_cleanupUntil){KeepFreehand();return;} // B just after a cleanup: keep the stroke
            if(cancel){End();return;}
            if(_mode==Mode.Plane&&!_busy&&RigRefs.IsXR&&OVRInput.GetUp(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.LTouch)){Lock(_aimTarget);return;}
            _overUi=_drag==Drag.None&&OverUi(ray);
            if(down)_uiPress=_overUi;if(!held&&!down)_uiPress=false;
            _captures=!(_overUi||_uiPress);
            if(_busy||!_captures){if(_drag!=Drag.None&&!held)EndDrag(true);return;}
            if(PointerManager.HoverDimension!=null)sx=sy=0; // the ray is on a part's dimension grip: the stick is that editor's
            if(!xr&&(Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter))){Commit();return;}
            switch(_mode)
            {
                case Mode.Plane:PlaneInput(ray,down);break;
                case Mode.Shape:case Mode.Edit:SketchInput(ray,held,down,sx,sy);break;
                case Mode.SweepDraw:case Mode.SweepEdit:SweepInput(ray,held,down,sx,sy);break;
            }
        }
        static bool Pointer(out Ray ray,out bool held,out bool down,out bool up)
        {
            if(RigRefs.IsXR&&RigRefs.RightHand!=null)
            {
                ray=new Ray(RigRefs.RightHand.position,RigRefs.RightHand.forward);
                held=OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.RTouch);
                down=OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.RTouch);
                up=OVRInput.GetUp(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.RTouch);return true;
            }
            var cam=Camera.main;if(cam==null){ray=default;held=down=up=false;return false;}
            ray=cam.ScreenPointToRay(Input.mousePosition);held=Input.GetMouseButton(0);down=Input.GetMouseButtonDown(0);up=Input.GetMouseButtonUp(0);return true;
        }
        /// <summary>Same targets PointerManager would hit (including its short direct ray): buttons and panel grips stay theirs.</summary>
        static bool OverUi(Ray ray)
        {
            bool any=Physics.Raycast(ray,out var hit,6f);
            if(RigRefs.IsXR&&RigRefs.RightHand!=null)
            {var hand=RigRefs.RightHand;if(Physics.Raycast(new Ray(hand.position-hand.forward*.06f,hand.forward),out var close,.14f)){hit=close;any=true;}}
            if(!any)return false;
            if(hit.collider.GetComponentInParent<IPointerClickable>()!=null)return true;
            var drag=hit.collider.GetComponentInParent<IPointerDraggable>();
            return drag!=null&&!(drag is FacePushPull)&&!(drag is DirectDimensionHandle);
        }
        /// <summary>Right stick (desktop: mouse wheel, Ctrl for the second axis): one step now, repeating while held.</summary>
        void ReadStick(out int x,out int y)
        {
            x=y=0;
            if(!RigRefs.IsXR)
            {
                float s=Input.mouseScrollDelta.y;if(Mathf.Abs(s)<.01f)return;int d=s>0?1:-1;
                if(Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl))y=d;else x=d;return;
            }
            var a=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,OVRInput.Controller.RTouch);
            if(OVRInput.Get(OVRInput.Button.PrimaryThumbstick,OVRInput.Controller.RTouch)){_needNeutral=true;return;}
            if(_needNeutral){if(a.magnitude<.25f)_needNeutral=false;return;}
            float m=Mathf.Max(Mathf.Abs(a.x),Mathf.Abs(a.y));
            if(m<.55f){_nextStick=0;return;}
            if(Time.unscaledTime<_nextStick)return;
            _nextStick=Time.unscaledTime+(_nextStick==0?.35f:m>.9f?.08f:.18f);
            if(Mathf.Abs(a.x)>Mathf.Abs(a.y))x=a.x>0?1:-1;else y=a.y>0?1:-1;
        }

        // ---------- plane ----------
        void PlaneInput(Ray ray,bool down)
        {
            if(RigRefs.IsXR)
            {
                if(!down)return; // the left trigger release is handled in Update, even with the ray on a panel
                bool hadShape=_hasShape;Lock(_aimTarget);
                // One pull both locks the plane and starts the shape where the ray meets it.
                if(!hadShape&&PlanePoint(ray,NearPlane(),out var uv)&&OnPlaneSquare(uv))StartShape(uv,NearPlane());
            }
            else if(down){AimPlane();Lock(_aimTarget);}
        }
        /// <summary>Plane pose while aiming: flush on the face under the left ray while the left trigger is held, else at the tip.</summary>
        void AimPlane()
        {
            bool xr=RigRefs.IsXR&&RigRefs.LeftHand!=null;
            var aim=xr?new Ray(RigRefs.LeftHand.position,RigRefs.LeftHand.forward):_lastRay;
            bool snap=!xr||OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.LTouch);
            if(!snap||!xr){_midModel=null;_midSince=-1;SetMid(false,0);} // midplane: one left-trigger hold (XR)
            _aimTarget=null;bool hitAny=false,placed=false;RaycastHit hit=default;
            if(snap&&Physics.Raycast(aim,out hit,xr?2f:8f))
            {
                hitAny=true;var model=hit.collider.GetComponentInParent<ParametricModel>();
                if(model!=null)
                {
                    FacePose(model,hit.point,hit.normal,out var p,out var r);
                    _aimTarget=xr&&MidPlane(model,hit.normal,ref p,ref r,out var owner)?owner:model;
                    _root.SetPositionAndRotation(p,r);placed=true;
                }
            }
            if(!placed)
            {
                Vector3 pos,n,x;
                if(xr){var hand=RigRefs.LeftHand;pos=hand.position+hand.forward*.07f;n=hand.forward;x=hand.right;}
                else{pos=aim.GetPoint(hitAny?hit.distance:.6f);n=-aim.direction;x=RigRefs.Head!=null?RigRefs.Head.right:Vector3.right;}
                var rot=FreeFrame(pos,n,x);
                if(_feat==Feat.Loft&&_sections.Count>0)LoftAlign(ref pos,ref rot);
                _root.SetPositionAndRotation(pos,rot);
            }
            _planeR.sharedMaterial=placed?_mPlaneSnap:_mPlane;
            _leftRay.enabled=xr&&snap;
            if(_leftRay.enabled){_leftRay.positionCount=2;_leftRay.SetPosition(0,aim.origin);_leftRay.SetPosition(1,hitAny?hit.point:aim.GetPoint(.6f));}
        }
        /// <summary>Midplane (Plasticity): during one left-trigger hold the first face snapped is remembered; a face parallel to it
        /// (within 2°) at least 0.5 mm away puts the plane halfway between them, in the first face's frame. The plane belongs
        /// to the part when both faces are on it, else it is free (a new part). A face that is not parallel becomes the new first
        /// only after the ray rests on it for half a second, so sweeping across a slot floor or an edge keeps the first face.</summary>
        bool MidPlane(ParametricModel model,Vector3 normal,ref Vector3 pos,ref Quaternion rot,out ParametricModel owner)
        {
            owner=model;normal.Normalize();
            if(_midModel!=null)
            {
                var t=_midModel.transform;var p0=t.TransformPoint(_midLocalP);var n0=t.TransformDirection(_midLocalN).normalized;
                if(Mathf.Abs(Vector3.Dot(normal,n0))>.9994f)
                {
                    _midSince=-1;float gap=Vector3.Dot(pos-p0,n0);
                    if(Mathf.Abs(gap)<.0005f*Scale){SetMid(false,0);return false;} // the first face (or one flush with it)
                    owner=model==_midModel?model:null;pos=p0+n0*(gap*.5f);rot=t.rotation*_midLocalR;
                    SetMid(true,Mathf.Abs(gap)/Scale*1000f);return true;
                }
                if(_midSince<0)_midSince=Time.unscaledTime;
                if(Time.unscaledTime-_midSince<.5f){SetMid(false,0);return false;}
            }
            var mt=model.transform;_midModel=model;_midSince=-1;_midLocalP=mt.InverseTransformPoint(pos);_midLocalN=mt.InverseTransformDirection(normal);_midLocalR=Quaternion.Inverse(mt.rotation)*rot;
            SetMid(false,0);return false;
        }
        void SetMid(bool on,float mm)
        {
            if(on==_midOn&&(!on||Mathf.Abs(mm-_midMm)<.05f))return;
            _midOn=on;_midMm=mm;
            if(on)AppStatus.Set("Midplane · halfway between the two faces ("+Mm(mm)+" apart) · release the left trigger to lock it");
        }
        /// <summary>Loft: a free plane within 10° of the last section turns parallel to it (same sketch axes), its distance snaps
        /// to the grid, and it comes in line with the section's centre within 2 cm.</summary>
        void LoftAlign(ref Vector3 pos,ref Quaternion rot)
        {
            var last=_sections[_sections.Count-1];var space=WorkspaceState.Models;
            var lrot=space!=null?space.rotation*last.rot:last.rot;var lpos=space!=null?space.TransformPoint(last.pos):last.pos;var ln=lrot*Vector3.up;
            if(Mathf.Abs(Vector3.Dot(rot*Vector3.up,ln))<Mathf.Cos(10f*Mathf.Deg2Rad)){_loftGapMm=float.NaN;return;}
            var offset=pos-lpos;var lateral=Vector3.ProjectOnPlane(offset,ln);if(lateral.magnitude<.02f)lateral=Vector3.zero;
            float mm=Snap(Vector3.Dot(offset,ln)/Scale*1000f);
            pos=lpos+ln*(mm*.001f*Scale)+lateral;rot=lrot;
            if(mm!=_loftGapMm){_loftGapMm=mm;AppStatus.Set("Parallel to section "+_sections.Count+" · "+Mm(Mathf.Abs(mm))+" away"+(lateral==Vector3.zero?", in line":"")+" · pull the right trigger to lock");}
        }
        /// <summary>Plane on a part face: normal out of the face, origin on the face's centre lines when close (else a 0.5 mm
        /// CAD grid), x along a CAD axis of the part so rectangles line up with its edges (y up on side faces).</summary>
        static void FacePose(ParametricModel model,Vector3 point,Vector3 normal,out Vector3 pos,out Quaternion rot)
        {
            var t=model.transform;var lp=t.InverseTransformPoint(point);var ln=t.InverseTransformDirection(normal).normalized;
            for(int a=0;a<3;a++)if(Mathf.Abs(ln[a])>.999f){float sign=Mathf.Sign(ln[a]);ln=Vector3.zero;ln[a]=sign;break;}
            var mesh=model.GeometryMesh();
            // The picked face's own centre lines (a flange on a plate is not centred on the plate; gap review cause 1c).
            bool hasBox=mesh!=null;var box=hasBox?mesh.bounds:default;if(FeaturePick.FaceBounds(model,lp,ln,out var face)){box=face;hasBox=true;}
            for(int a=0;a<3;a++)
            {
                if(Mathf.Abs(ln[a])>.5f)continue; // keep the point on the face along the normal
                if(hasBox&&Mathf.Abs(lp[a]-box.center[a])<Mathf.Max(.0015f,box.size[a]*.08f))lp[a]=box.center[a];
                else lp[a]=Mathf.Round(lp[a]*2000f)/2000f;
            }
            var nc=ToCad(ln);float ax=Mathf.Abs(nc.x),ay=Mathf.Abs(nc.y),az=Mathf.Abs(nc.z);
            var xc=ax<=ay&&ax<=az?new Vector3(1,0,0):ay<=az?new Vector3(0,1,0):new Vector3(0,0,1);
            xc=(xc-nc*Vector3.Dot(xc,nc)).normalized;
            if(Vector3.Cross(nc,xc).z<-.5f)xc=-xc; // CAD y = n × x points up on side faces
            pos=t.TransformPoint(lp);rot=Frame(t.TransformDirection(FromCad(xc)),t.TransformDirection(ln));
        }
        /// <summary>Free plane: the normal faces the user (+ pulls toward you), snapped to the design-space axes within 8°.</summary>
        static Quaternion FreeFrame(Vector3 pos,Vector3 n,Vector3 x)
        {
            var head=RigRefs.Head;if(head!=null&&Vector3.Dot(n,head.position-pos)<0)n=-n;
            var space=WorkspaceState.Models;n=SnapAxis(n.normalized,space,null);
            x=Vector3.ProjectOnPlane(x,n);if(x.sqrMagnitude<1e-6f)x=Vector3.ProjectOnPlane(Vector3.right,n);if(x.sqrMagnitude<1e-6f)x=Vector3.ProjectOnPlane(Vector3.forward,n);
            x=SnapAxis(x.normalized,space,n);
            if(Vector3.Dot(Vector3.Cross(x,n),Vector3.up)<-.5f)x=-x;
            return Frame(x,n);
        }
        static Vector3 SnapAxis(Vector3 v,Transform space,Vector3? inPlaneOf)
        {
            float best=Mathf.Cos(8f*Mathf.Deg2Rad);var result=v;
            for(int k=0;k<3;k++)
            {
                var a=space==null?(k==0?Vector3.right:k==1?Vector3.up:Vector3.forward):(k==0?space.right:k==1?space.up:space.forward);
                if(inPlaneOf.HasValue&&Mathf.Abs(Vector3.Dot(a,inPlaneOf.Value))>.01f)continue;
                float d=Vector3.Dot(v,a);if(Mathf.Abs(d)>best){best=Mathf.Abs(d);result=d>0?a:-a;}
            }
            return result;
        }
        /// <summary>Sketch frame rotation: right = sketch x, up = normal, forward = normal × x in CAD terms (Unity Cross(x, n)).</summary>
        static Quaternion Frame(Vector3 x,Vector3 n)
        {
            n=n.normalized;x=Vector3.ProjectOnPlane(x,n);
            if(x.sqrMagnitude<1e-8f)x=Vector3.ProjectOnPlane(Mathf.Abs(n.y)<.9f?Vector3.up:Vector3.right,n);
            x.Normalize();return Quaternion.LookRotation(Vector3.Cross(x,n),n);
        }
        bool ProbeFace(out ParametricModel model)
        {
            model=null;var n=_root.up;
            if(!Physics.Raycast(_root.position+n*.012f,-n,out var hit,.03f))return false;
            var m=hit.collider.GetComponentInParent<ParametricModel>();if(m==null||Vector3.Angle(hit.normal,n)>25f)return false;
            FacePose(m,hit.point,hit.normal,out var p,out var r);_root.SetPositionAndRotation(p,r);model=m;return true;
        }

        // ---------- sketch input ----------
        void SketchInput(Ray ray,bool held,bool down,int sx,int sy)
        {
            if(_drag!=Drag.None){if(held)DragUpdate(ray,sy);else EndDrag(false);return;}
            if(_dimMode){DimInput(ray,down);return;}
            _hover=_mode==Mode.Edit?Pick(ray):-1;
            if(down)
            {
                if(_hover>=0){BeginGrip(_hover,ray);return;}
                bool near=NearPlane();
                if(_mode==Mode.Edit&&_feat==Feat.Extrude) // push / pull only when extruding
                {
                    if(near){if(PlanePoint(ray,true,out var tip)&&Inside(_outline,tip)){_near=true;BeginDepth(ray,_root.TransformPoint(Local(tip,0)),true);return;}}
                    else if(OnShape(ray,out var anchor)){_near=false;BeginDepth(ray,anchor,true);return;}
                }
                if(PlanePoint(ray,near,out var uv)&&OnPlaneSquare(uv)&&(_mode==Mode.Shape||FarFromShape(uv)))StartShape(uv,near);
                return;
            }
            if(_mode!=Mode.Edit||sx==0&&sy==0)return;
            if(_hover>=0){var g=_grips[_hover];Nudge(g.type,g.index,sx,sy);return;}
            if(sy==0||!OnShape(ray,out _))return;
            if(_shapeKind==Kind.Polygon){int n=Mathf.Clamp(_sides+sy,3,24);if(n!=_sides){_sides=n;_trisDirty=true;Tick();Refresh();}}
            else if(_shapeKind==Kind.Rectangle){float r=Mathf.Clamp(Round3(_r+sy*StepMm(false)),0,Mathf.Min(100,Mathf.Min(_w,_l)*.5f));if(r!=_r){_r=r;_trisDirty=true;Tick();Refresh();}}
        }
        void StartShape(Vector2 uv,bool near)
        {
            _near=near;_hasShape=true;_shapeKind=_kind;_mode=Mode.Shape;_trisDirty=true;_hover=-1;_rot=0;_cleanupUntil=0;
            if(_kind==Kind.Freehand){_pts.Clear();_pts.Add(uv);_drag=Drag.Freehand;Refresh();return;}
            var p=SnapPos(uv);_anchor2=p;_c=p;_d=0;_w=_l=0;_r=0;_theta=0;_drag=Drag.Create;Refresh();
        }
        void DragUpdate(Ray ray,int sy)
        {
            switch(_drag)
            {
                case Drag.Create:{if(!PlanePoint(ray,_near,out var uv))return;int change=CreateTo(uv);if(change==2)Tick();if(change>0)Refresh();return;}
                case Drag.Freehand:
                {
                    if(!PlanePoint(ray,_near,out var uv)||_pts.Count>=2000)return;
                    if((uv-_pts[_pts.Count-1]).sqrMagnitude>=1f){_pts.Add(uv);Refresh();} // 1 mm spacing
                    return;
                }
                case Drag.Grip:{if(!PlanePoint(ray,_near,out var uv))return;DragGripTo(uv+_grabOffset);return;}
                case Drag.Depth:
                {
                    if(sy!=0)_fine=Round3(_fine+sy*FineMm());
                    float raw=_depth0+DepthDelta(ray)/Scale*1000f,value=Mathf.Clamp(Round3(Snap(raw)+_fine),-1000,1000);
                    // Up to a face: within 6 mm of hand travel (as seen) the depth lands exactly on it, unless the stick has fine-tuned
                    string label=null;
                    if(_fine==_fine0){float best=.006f/Scale*1000f;foreach(var u in _upTo){float gap=Mathf.Abs(raw-u.mm);if(gap<best){best=gap;value=u.mm;label=u.label;}}}
                    if(label!=_upToLabel){if(label!=null)Haptics.Pulse(.6f,.03f);_upToLabel=label;_captionDirty=true;}
                    if(value!=_depth){_depth=value;_moved=true;_through=false;Tick();Refresh();}
                    return;
                }
            }
        }
        void EndDrag(bool cancelled)
        {
            var drag=_drag;_drag=Drag.None;_stuck[0]=_stuck[1]=float.NaN;
            if(!cancelled&&(drag==Drag.Grip||drag==Drag.Create))HoldAligned();
            switch(drag)
            {
                case Drag.Create:FinishCreate();break;
                case Drag.Freehand:FinishFreehand();break;
                case Drag.Grip:
                    if(_shapeKind==Kind.Freehand&&_dragType==G.Vertex&&Crosses(_pts)){_pts.Clear();_pts.AddRange(_undoPts);AppStatus.Set("That move made the outline cross itself · vertex put back");}
                    _trisDirty=true;Refresh();break;
                case Drag.Depth:
                    if(!cancelled&&_clickCommit&&!_moved&&Time.unscaledTime-_pressTime<.35f)Commit(); // a click on the preview builds it
                    else Refresh();break;
                case Drag.Path:FinishPath();break;
            }
        }
        int CreateTo(Vector2 uv)
        {
            if(_kind==Kind.Rectangle)
            {
                var p=SnapPos(uv);float w=Mathf.Abs(p.x-_anchor2.x),l=Mathf.Abs(p.y-_anchor2.y);var c=(p+_anchor2)*.5f;
                if(w==_w&&l==_l&&c==_c)return 0;_w=w;_l=l;_c=c;return 2;
            }
            float d=Snap((uv-_c).magnitude*2),a=Mathf.Atan2(uv.y-_c.y,uv.x-_c.x)*Mathf.Rad2Deg;
            int change=0;
            if(_kind==Kind.Polygon){a=SnapAngle(a);if(a!=_theta){_theta=a;change=1;}}
            else if(Mathf.Abs(Mathf.DeltaAngle(a,_handleAngle))>.5f){_handleAngle=a;change=1;}
            if(d!=_d){_d=d;change=2;}
            return change;
        }
        void FinishCreate()
        {
            const float fallback=20f; // a click without a drag places a 20 mm shape
            if(_kind==Kind.Rectangle)
            {
                if(_w<.5f&&_l<.5f){_w=_l=fallback;_c=_anchor2;}
                else if(_w<.5f){_w=_l;_c.x=_anchor2.x;}
                else if(_l<.5f){_l=_w;_c.y=_anchor2.y;}
            }
            else if(_d<.5f)_d=fallback;
            _mode=Mode.Edit;_lastKind=_kind;_trisDirty=true;Refresh();EditHint();
        }
        void FinishFreehand()
        {
            while(_pts.Count>3&&(_pts[_pts.Count-1]-_pts[0]).sqrMagnitude<1f)_pts.RemoveAt(_pts.Count-1); // closes itself
            float tolerance=.2f;Simplify(_pts,tolerance);while(_pts.Count>200){tolerance*=1.5f;Simplify(_pts,tolerance);}
            string problem=_pts.Count<3||Mathf.Abs(Area(_pts))<4f?"Draw a bigger closed loop (a few millimetres across at least)":Crosses(_pts)?"That outline crosses itself · draw it again as one loop":null;
            if(problem!=null){_pts.Clear();_hasShape=false;_mode=Mode.Shape;Refresh();AppStatus.Set(problem);return;}
            _mode=Mode.Edit;_lastKind=_kind;_trisDirty=true;
            string found=Recognise();Refresh();EditHint();
            if(found!=null)AppStatus.Set("Looks like "+found+" — B to keep freehand");
        }
        /// <summary>Freehand cleanup (Fusion / Shapr3D style): a closed stroke close to a rectangle (four near-right corners, any
        /// rotation), a regular triangle / pentagon / hexagon, or a circle (radius within 8 %) becomes that primitive with its
        /// usual grips; the stroke is kept for <see cref="KeepFreehand"/> (B within 2 s). Returns "a circle" etc., or null.</summary>
        string Recognise()
        {
            if(_pts.Count<3)return null;
            float size=Mathf.Sqrt(Mathf.Abs(Area(_pts)));if(size<3f)return null;
            var ring=Resample(_pts,64);var mean=Vector2.zero;foreach(var p in ring)mean+=p;mean/=ring.Count;
            var corners=Corners(_pts,mean,size);int k=corners.Count;
            float turnError=0;for(int j=0;j<k;j++){var a=corners[(j+k-1)%k];var b=corners[j];var c=corners[(j+1)%k];turnError=Mathf.Max(turnError,Mathf.Abs(Vector2.Angle(b-a,c-b)-360f/k));}
            string found=null;
            if(k==4&&turnError<15f)
            {
                // Rotation: mean edge direction modulo 90° (angles times four), then sizes from the corners in that frame.
                float sx=0,sy=0;for(int j=0;j<4;j++){var e=corners[(j+1)%4]-corners[j];float a=Mathf.Atan2(e.y,e.x)*4f;sx+=Mathf.Cos(a)*e.magnitude;sy+=Mathf.Sin(a)*e.magnitude;}
                float rot=Mathf.Atan2(sy,sx)*Mathf.Rad2Deg*.25f;var centre=(corners[0]+corners[1]+corners[2]+corners[3])*.25f;
                var q=new float[4];var r=new float[4];
                for(int j=0;j<4;j++){var l=Turn(corners[j]-centre,-rot);q[j]=l.x;r[j]=l.y;}
                Array.Sort(q);Array.Sort(r);float lo=(q[0]+q[1])*.5f,hi=(q[2]+q[3])*.5f,lo2=(r[0]+r[1])*.5f,hi2=(r[2]+r[3])*.5f; // mean of the two corners on each side
                rot=Mathf.Abs(rot)<4f?0:Mathf.Round(rot);
                _shapeKind=Kind.Rectangle;_rot=rot;_w=SnapSize(hi-lo);_l=SnapSize(hi2-lo2);_r=0;
                var c2=centre+Turn(new Vector2((lo+hi)*.5f,(lo2+hi2)*.5f),rot);_c=rot==0?SnapPos(c2):new Vector2(Snap(c2.x),Snap(c2.y));
                found=Mathf.Abs(_w-_l)<Mathf.Max(_w,_l)*.06f?"a square":"a rectangle";
            }
            else if((k==3||k==5||k==6)&&turnError<15f)
            {
                var centre=Vector2.zero;foreach(var p in corners)centre+=p;centre/=k;
                float radius=0,spread=0;foreach(var p in corners)radius+=(p-centre).magnitude;radius/=k;
                foreach(var p in corners)spread=Mathf.Max(spread,Mathf.Abs((p-centre).magnitude-radius)/radius);
                if(spread<.15f)
                {
                    _shapeKind=Kind.Polygon;_sides=k;_d=SnapSize(radius*2);_c=SnapPos(centre);
                    _theta=Mathf.Round(Mathf.Atan2(corners[0].y-centre.y,corners[0].x-centre.x)*Mathf.Rad2Deg);
                    float square=Mathf.Round(_theta/15f)*15f;if(Mathf.Abs(_theta-square)<4f)_theta=square; // point-up / flat-top within 4°
                    found=k==3?"a triangle":k==5?"a pentagon":"a hexagon";
                }
            }
            if(found==null)
            {
                float radius=0,spread=0;foreach(var p in ring)radius+=(p-mean).magnitude;radius/=ring.Count;
                foreach(var p in ring)spread=Mathf.Max(spread,Mathf.Abs((p-mean).magnitude-radius)/radius);
                if(spread<.08f){_shapeKind=Kind.Circle;_d=SnapSize(radius*2);_c=SnapPos(mean);_handleAngle=0;found="a circle";}
            }
            if(found==null)return null;
            _freeBackup.Clear();_freeBackup.AddRange(_pts);_cleanupUntil=Time.unscaledTime+2f;_trisDirty=true;return found;
        }
        void KeepFreehand()
        {
            _cleanupUntil=0;if(_freeBackup.Count<3)return;
            _pts.Clear();_pts.AddRange(_freeBackup);_shapeKind=Kind.Freehand;_rot=0;_hover=-1;_trisDirty=true;Refresh();EditHint();AppStatus.Set("Kept as freehand");
        }
        /// <summary>Corners of a closed stroke: Douglas-Peucker at 5 % of its size from the point farthest from the middle, close
        /// pairs (12 %) merged, nearly straight ones (under 25° of turn) dropped.</summary>
        static List<Vector2> Corners(List<Vector2> loop,Vector2 mean,float size)
        {
            int n=loop.Count,start=0;float far=-1;
            for(int k=0;k<n;k++){float d=(loop[k]-mean).sqrMagnitude;if(d>far){far=d;start=k;}}
            var c=new List<Vector2>(n+1);for(int k=0;k<=n;k++)c.Add(loop[(start+k)%n]);
            Simplify(c,size*.05f);c.RemoveAt(c.Count-1);
            for(bool changed=true;changed&&c.Count>3;)
            {
                changed=false;
                for(int k=0;k<c.Count&&!changed;k++){int j=(k+1)%c.Count;if((c[j]-c[k]).magnitude<size*.12f){c[k]=(c[k]+c[j])*.5f;c.RemoveAt(j);changed=true;}}
                for(int k=0;k<c.Count&&!changed&&c.Count>3;k++){var a=c[(k+c.Count-1)%c.Count];var b=c[k];var d=c[(k+1)%c.Count];if(Vector2.Angle(b-a,d-b)<25f){c.RemoveAt(k);changed=true;}}
            }
            return c;
        }
        /// <summary>Evenly spaced points along a closed loop (exactly <paramref name="count"/> unless it has no length).</summary>
        static List<Vector2> Resample(IList<Vector2> loop,int count)
        {
            int n=loop.Count;float total=0;for(int k=0;k<n;k++)total+=(loop[(k+1)%n]-loop[k]).magnitude;
            var result=new List<Vector2>(count);if(n==0)return result;if(total<1e-5f){result.Add(loop[0]);return result;}
            float step=total/count,next=0,walked=0;
            for(int k=0;k<n&&result.Count<count;k++)
            {
                var a=loop[k];var b=loop[(k+1)%n];float len=(b-a).magnitude;
                while(next<=walked+len&&result.Count<count){result.Add(len>1e-6f?Vector2.Lerp(a,b,(next-walked)/len):a);next+=step;}
                walked+=len;
            }
            while(result.Count<count)result.Add(loop[0]);
            return result;
        }

        // ---------- grips ----------
        void RebuildGrips()
        {
            _grips.Clear();if(!_hasShape||_mode!=Mode.Edit)return;
            float s=Scale,lift=.0007f/s;var c=_centre;
            AddGrip(G.Move,0,Local(c,lift));
            switch(_shapeKind)
            {
                case Kind.Circle:{float a=_handleAngle*Mathf.Deg2Rad;AddGrip(G.Radius,0,Local(c+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*_d*.5f,lift));break;}
                case Kind.Polygon:{float a=_theta*Mathf.Deg2Rad;AddGrip(G.Vertex,0,Local(c+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*_d*.5f,lift));break;}
                case Kind.Rectangle:
                    for(int k=0;k<4;k++){var q=Quadrant(k);AddGrip(G.Corner,k,Local(RectPoint(new Vector2(q.x*_w,q.y*_l)*.5f),lift));}
                    AddGrip(G.Edge,0,Local(RectPoint(new Vector2(_w*.5f,0)),lift));AddGrip(G.Edge,1,Local(RectPoint(new Vector2(0,_l*.5f)),lift));
                    AddGrip(G.Edge,2,Local(RectPoint(new Vector2(-_w*.5f,0)),lift));AddGrip(G.Edge,3,Local(RectPoint(new Vector2(0,-_l*.5f)),lift));break;
                default:for(int k=0;k<_pts.Count;k++)AddGrip(G.Vertex,k,Local(_pts[k],lift));break;
            }
            if(_feat==Feat.Extrude)AddGrip(G.Depth,0,KnobLocal());
            else if(_feat==Feat.Revolve)AddGrip(G.Axis,0,AxisLocal());
        }
        /// <summary>A point given in the rectangle's own (possibly rotated) frame about its centre, on the plane (mm).</summary>
        Vector2 RectPoint(Vector2 local)=>_c+Turn(local,_rot);
        static Vector2 Turn(Vector2 v,float degrees){if(degrees==0)return v;float a=degrees*Mathf.Deg2Rad,c=Mathf.Cos(a),s=Mathf.Sin(a);return new Vector2(v.x*c-v.y*s,v.x*s+v.y*c);}
        /// <summary>The revolve axis grip: on the axis line, 10 mm (as seen) beyond the top of the shape.</summary>
        Vector3 AxisLocal()=>Local(new Vector2(_axisU,(_hasShape?_vHi:_planeHalf*800f)+10f/Scale),.0007f/Scale);
        /// <summary>Axis position (mm): the shape's left or right edge or its centre within 3 mm (as seen), else the usual snaps.</summary>
        float AxisSnap(float u)
        {
            if(_hasShape){float tolerance=3f*Mathf.Max(1f,1f/Scale);if(Mathf.Abs(u-_uLo)<tolerance)return Round3(_uLo);if(Mathf.Abs(u-_uHi)<tolerance)return Round3(_uHi);if(Mathf.Abs(u-_centre.x)<tolerance)return Round3(_centre.x);}
            return SnapPos(u,0);
        }
        void AddGrip(G type,int index,Vector3 local,bool sweep=false)=>_grips.Add(new Grip{type=type,index=index,local=local,sweep=sweep});
        Vector3 KnobLocal()=>Local(_centre,_depth*.001f+.012f/Scale); // 12 mm (as seen) beyond the top face
        static Vector2 Quadrant(int k)=>new Vector2(k==0||k==3?1:-1,k<2?1:-1);
        static int QuadrantIndex(Vector2 sign)=>sign.y>0?(sign.x>0?0:1):(sign.x>0?3:2);
        void UpdateGripWorld()
        {
            _gripWorld.Clear();float m=GripSpread/Scale;var c=Local(_centre,0);
            foreach(var g in _grips)_gripWorld.Add((g.sweep?_sweepRoot:_root).TransformPoint(g.sweep||_mode!=Mode.Edit?g.local:Spread(g,c,m)));
        }
        /// <summary>Owner, Quest 2026-12-14: on a small rectangle "the handles all just blurred together. impossible to grab the one I
        /// wanted". Size grips sit at least 16 mm (as seen) out from the centre along each side (rectangles) or radially (circle,
        /// polygon), so they stay apart however small the shape; a drag still moves the true edge (no jump).</summary>
        const float GripSpread=.016f;
        Vector3 Spread(Grip g,Vector3 c,float m)
        {
            var local=g.local;var d=new Vector2(local.x-c.x,local.z-c.z);
            if(g.type==G.Corner||g.type==G.Edge)
            {
                var r=Turn(d,-_rot);
                if(Mathf.Abs(r.x)>1e-7f)r.x=Mathf.Sign(r.x)*Mathf.Max(Mathf.Abs(r.x),m);
                if(Mathf.Abs(r.y)>1e-7f)r.y=Mathf.Sign(r.y)*Mathf.Max(Mathf.Abs(r.y),m);
                d=Turn(r,_rot);
            }
            else if(g.type==G.Radius||g.type==G.Vertex&&_shapeKind==Kind.Polygon){float len=d.magnitude;if(len>1e-7f&&len<m)d*=m/len;}
            else return local;
            return new Vector3(c.x+d.x,local.y,c.z+d.y);
        }
        /// <summary>The grip under the ray (or within 3 cm of the controller), or -1.</summary>
        int Pick(Ray ray)
        {
            UpdateGripWorld();int best=-1;float bestScore=1;bool xr=RigRefs.IsXR&&RigRefs.RightHand!=null;var tip=xr?RigRefs.RightHand.position:Vector3.zero;
            for(int k=0;k<_gripWorld.Count;k++)
            {
                var w=_gripWorld[k];float score=2;
                if(xr){float near=Vector3.Distance(tip,w);if(near<.03f)score=near/.03f*.5f;}
                var v=w-ray.origin;float t=Vector3.Dot(v,ray.direction);
                if(t>0){float tolerance=Mathf.Max(.009f,t*.014f),d=(v-ray.direction*t).magnitude;if(d<tolerance)score=Mathf.Min(score,.5f+d/tolerance*.5f);}
                if(score<bestScore){bestScore=score;best=k;}
            }
            return best;
        }
        bool NearGrip(int index)=>RigRefs.IsXR&&RigRefs.RightHand!=null&&index>=0&&index<_gripWorld.Count&&Vector3.Distance(RigRefs.RightHand.position,_gripWorld[index])<.03f;
        void BeginGrip(int index,Ray ray)
        {
            var g=_grips[index];_near=NearGrip(index);_hover=-1;
            if(g.type==G.Depth){BeginDepth(ray,_root.TransformPoint(Local(_centre,0)),false);return;}
            var gripUv=new Vector2(g.local.x,g.local.z)*1000f;
            _grabOffset=PlanePoint(ray,_near,out var uv)?gripUv-uv:Vector2.zero; // no jump when the grip is taken off-centre
            _dragType=g.type;_dragIndex=g.index;_drag=Drag.Grip;HeldNotice();
            if(_shapeKind==Kind.Freehand){_undoPts.Clear();_undoPts.AddRange(_pts);}
        }
        /// <summary>Move the dragged grip to t (mm on the plane). 0 = no change, 1 = visual only, 2 = a snapped value changed.</summary>
        int MoveGrip(Vector2 t)
        {
            switch(_dragType)
            {
                case G.Move:
                {
                    var p=SnapMove(t);var delta=p-_centre;if(delta.sqrMagnitude<1e-6f)return 0;
                    if(_shapeKind==Kind.Freehand)for(int k=0;k<_pts.Count;k++)_pts[k]+=delta;else _c+=delta;
                    return 2;
                }
                case G.Radius:
                {
                    float a=Mathf.Atan2(t.y-_c.y,t.x-_c.x)*Mathf.Rad2Deg,d=SnapSize((t-_c).magnitude*2);
                    int change=Mathf.Abs(Mathf.DeltaAngle(a,_handleAngle))>.5f?1:0;_handleAngle=a;if(d!=_d){_d=d;change=2;}return change;
                }
                case G.Vertex when _shapeKind==Kind.Polygon:
                {
                    float d=SnapSize((t-_c).magnitude*2),a=SnapAngle(Mathf.Atan2(t.y-_c.y,t.x-_c.x)*Mathf.Rad2Deg);
                    if(d==_d&&a==_theta)return 0;_d=d;_theta=a;return 2;
                }
                case G.Vertex:
                {
                    var p=SnapPos(t);if(_dragIndex>=_pts.Count||_pts[_dragIndex]==p)return 0;_pts[_dragIndex]=p;return 2;
                }
                case G.Axis:{float u=AxisSnap(t.x);if(u==_axisU)return 0;_axisU=u;return 2;}
                case G.Corner when _rot!=0: // rotated rectangle (freehand cleanup): sizes snap, the opposite corner stays
                {
                    var q=Quadrant(_dragIndex);var local=Turn(t-_c,-_rot);var opposite=-new Vector2(q.x*_w,q.y*_l)*.5f;
                    float w=SnapSize(Mathf.Abs(local.x-opposite.x)),l=SnapSize(Mathf.Abs(local.y-opposite.y));
                    var sign=new Vector2(local.x>=opposite.x?1:-1,local.y>=opposite.y?1:-1);var c=_c+Turn(opposite+new Vector2(sign.x*w,sign.y*l)*.5f,_rot);
                    _dragIndex=QuadrantIndex(sign);
                    if(w==_w&&l==_l&&(c-_c).sqrMagnitude<1e-8f)return 0;_w=w;_l=l;_c=c;return 2;
                }
                case G.Edge when _rot!=0:
                {
                    var local=Turn(t-_c,-_rot);bool alongX=_dragIndex%2==0;float side=_dragIndex<2?1:-1,size0=alongX?_w:_l;
                    float fixedEdge=-side*size0*.5f,value=alongX?local.x:local.y,size=SnapSize(Mathf.Abs(value-fixedEdge)),dir=value>=fixedEdge?1:-1,mid=fixedEdge+dir*size*.5f;
                    _dragIndex=alongX?(dir>0?0:2):(dir>0?1:3);
                    if(size==size0&&Mathf.Abs(mid)<1e-5f)return 0;
                    if(alongX)_w=size;else _l=size;_c+=Turn(alongX?new Vector2(mid,0):new Vector2(0,mid),_rot);return 2;
                }
                case G.Corner:
                {
                    var q=Quadrant(_dragIndex);var opposite=_c-new Vector2(q.x*_w,q.y*_l)*.5f;var p=SnapPos(t);
                    float w=Mathf.Max(.5f,Mathf.Abs(p.x-opposite.x)),l=Mathf.Max(.5f,Mathf.Abs(p.y-opposite.y));
                    var sign=new Vector2(p.x>=opposite.x?1:-1,p.y>=opposite.y?1:-1);var c=opposite+new Vector2(sign.x*w,sign.y*l)*.5f;
                    _dragIndex=QuadrantIndex(sign); // dragged past the opposite corner: it becomes that quadrant's grip
                    if(w==_w&&l==_l&&c==_c)return 0;_w=w;_l=l;_c=c;return 2;
                }
                case G.Edge:
                {
                    float side=_dragIndex<2?1:-1;
                    if(_dragIndex%2==0)
                    {
                        float fixedEdge=_c.x-side*_w*.5f,x=SnapPos(t.x,0),w=Mathf.Max(.5f,Mathf.Abs(x-fixedEdge)),dir=x>=fixedEdge?1:-1,c=fixedEdge+dir*w*.5f;
                        _dragIndex=dir>0?0:2;if(w==_w&&c==_c.x)return 0;_w=w;_c.x=c;
                    }
                    else
                    {
                        float fixedEdge=_c.y-side*_l*.5f,y=SnapPos(t.y,1),l=Mathf.Max(.5f,Mathf.Abs(y-fixedEdge)),dir=y>=fixedEdge?1:-1,c=fixedEdge+dir*l*.5f;
                        _dragIndex=dir>0?1:3;if(l==_l&&c==_c.y)return 0;_l=l;_c.y=c;
                    }
                    return 2;
                }
            }
            return 0;
        }
        /// <summary>Right stick on a grip: 0.1 mm (1/64 in) per step; the opposite side of a rectangle stays put.</summary>
        void Nudge(G type,int index,int dx,int dy)
        {
            float f=FineMm(),a=(dx!=0?dx:dy)*f;
            switch(type)
            {
                case G.Move:{var delta=new Vector2(dx*f,dy*f);if(_shapeKind==Kind.Freehand)for(int k=0;k<_pts.Count;k++)_pts[k]+=delta;else _c+=delta;break;}
                case G.Radius:_d=Mathf.Max(.5f,Round3(_d+a));break;
                case G.Vertex when _shapeKind==Kind.Polygon:_d=Mathf.Max(.5f,Round3(_d+a));break;
                case G.Vertex:
                {
                    if(index>=_pts.Count)return;var before=_pts[index];_pts[index]=before+new Vector2(dx*f,dy*f);
                    if(Crosses(_pts)){_pts[index]=before;AppStatus.Set("That would make the outline cross itself");return;}
                    _trisDirty=true;break;
                }
                case G.Corner:
                {
                    var q=Quadrant(index);var shift=Vector2.zero;
                    if(dx!=0){float w=Mathf.Max(.5f,Round3(_w+dx*f));shift.x=q.x*(w-_w)*.5f;_w=w;}
                    if(dy!=0){float l=Mathf.Max(.5f,Round3(_l+dy*f));shift.y=q.y*(l-_l)*.5f;_l=l;}
                    ShiftRect(shift);break;
                }
                case G.Edge:
                {
                    float side=index<2?1:-1;var shift=Vector2.zero;
                    if(index%2==0){float w=Mathf.Max(.5f,Round3(_w+a));shift.x=side*(w-_w)*.5f;_w=w;}
                    else{float l=Mathf.Max(.5f,Round3(_l+a));shift.y=side*(l-_l)*.5f;_l=l;}
                    ShiftRect(shift);break;
                }
                case G.Depth:_depth=Mathf.Clamp(Round3(_depth+a),-1000,1000);_upToLabel=null;_through=false;break;
                case G.Axis:_axisU=Round3(_axisU+a);break;
                default:return;
            }
            Enforce(type==G.Move||type==G.Radius);Tick();Refresh();
        }
        /// <summary>Move the rectangle's centre by a shift given in its own frame (kept on the 0.001 mm grid when not rotated).</summary>
        void ShiftRect(Vector2 shift)
        {
            if(_rot!=0){_c+=Turn(shift,_rot);return;}
            if(shift.x!=0)_c.x=Round3(_c.x+shift.x);if(shift.y!=0)_c.y=Round3(_c.y+shift.y);
        }

        // ---------- push / pull ----------
        void BeginDepth(Ray ray,Vector3 anchor,bool fromShape)
        {
            _drag=Drag.Depth;_dragType=G.Depth;_dragIndex=0;_hover=-1;_depthAnchor=anchor;_depth0=_depth;_fine=Round3(_depth-Snap(_depth));
            _moved=false;_pressTime=Time.unscaledTime;_clickCommit=fromShape&&Mathf.Abs(_depth)>=.05f;_fine0=_fine;
            _upTo=_hasShape&&_feat==Feat.Extrude?UpToDepths(_root,_target,_outline,_centre):new List<(float mm,string label)>();
            bool xr=RigRefs.IsXR&&RigRefs.RightHand!=null;
            // Along the normal with the ray; by moving the controller itself when touching or looking straight down the normal.
            _handMode=xr&&(_near||Mathf.Abs(Vector3.Dot(ray.direction,_root.up))>.96f);
            _hand0=xr?RigRefs.RightHand.position:Vector3.zero;_lastS=0;_s0=_handMode?0:LineParam(ray);
            if(!_clickCommit&&fromShape&&Mathf.Abs(_depth)<.05f)AppStatus.Set(_target!=null?"Pull out to add material · push in to cut":"Pull to give the new part its height");
        }
        float DepthDelta(Ray ray)=>_handMode?Vector3.Dot(RigRefs.RightHand.position-_hand0,_root.up):LineParam(ray)-_s0;
        /// <summary>Position (world metres) on the normal through the anchor closest to the ray.</summary>
        float LineParam(Ray ray)
        {
            var n=_root.up;var w0=ray.origin-_depthAnchor;float b=Vector3.Dot(ray.direction,n),d=Vector3.Dot(ray.direction,w0),e=Vector3.Dot(n,w0),den=1-b*b;
            if(den<1e-4f)return _lastS;return _lastS=(e-b*d)/den;
        }

        // ---------- shape geometry ----------
        void BuildOutline()
        {
            _outline.Clear();
            if(_hasShape)switch(_shapeKind)
            {
                case Kind.Circle:{float r=_d*.5f;for(int k=0;k<64;k++){float a=k*Mathf.PI*2/64;_outline.Add(_c+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r);}break;}
                case Kind.Polygon:{float r=_d*.5f;for(int k=0;k<_sides;k++){float a=(_theta+k*360f/_sides)*Mathf.Deg2Rad;_outline.Add(_c+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r);}break;}
                case Kind.Rectangle:
                {
                    float hw=_w*.5f,hl=_l*.5f,r=Mathf.Min(_r,hw-.01f,hl-.01f);
                    if(r<=.05f){_outline.Add(RectPoint(new Vector2(hw,hl)));_outline.Add(RectPoint(new Vector2(-hw,hl)));_outline.Add(RectPoint(new Vector2(-hw,-hl)));_outline.Add(RectPoint(new Vector2(hw,-hl)));break;}
                    for(int corner=0;corner<4;corner++)
                    {
                        var q=corner==0?new Vector2(1,1):corner==1?new Vector2(-1,1):corner==2?new Vector2(-1,-1):new Vector2(1,-1);var o=new Vector2(q.x*(hw-r),q.y*(hl-r));
                        for(int s=0;s<=6;s++){float a=(corner*90+s*15)*Mathf.Deg2Rad;_outline.Add(RectPoint(o+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r));}
                    }
                    break;
                }
                default:_outline.AddRange(_pts);break;
            }
            _centre=_c;
            if(_shapeKind==Kind.Freehand&&_pts.Count>0)
            {
                Vector2 lo=_pts[0],hi=_pts[0];foreach(var p in _pts){lo=Vector2.Min(lo,p);hi=Vector2.Max(hi,p);}
                _centre=(lo+hi)*.5f;
            }
            _shapeRadius=0;_extent=0;_uLo=_vLo=float.MaxValue;_uHi=_vHi=float.MinValue;
            foreach(var p in _outline)
            {
                _shapeRadius=Mathf.Max(_shapeRadius,(p-_centre).magnitude);_extent=Mathf.Max(_extent,Mathf.Abs(p.x),Mathf.Abs(p.y));
                _uLo=Mathf.Min(_uLo,p.x);_uHi=Mathf.Max(_uHi,p.x);_vLo=Mathf.Min(_vLo,p.y);_vHi=Mathf.Max(_vHi,p.y);
            }
            if(_outline.Count==0)_uLo=_uHi=_vLo=_vHi=0;
            if(_feat==Feat.Revolve)_extent=Mathf.Max(_extent,Mathf.Abs(_axisU)); // the plane grows to show the axis
        }
        void Refresh()
        {
            if(_mode==Mode.SweepDraw||_mode==Mode.SweepEdit){RefreshSweep();return;}
            CheckCutFlip();
            BuildOutline();FitPlane();
            float s=Scale;int n=_outline.Count;bool stroke=_drag==Drag.Freehand;
            _outlineLine.enabled=n>=2;
            if(_outlineLine.enabled)
            {
                float lift=.0006f/s;Buffer(n);for(int k=0;k<n;k++)_lineBuf[k]=Local(_outline[k],lift);
                _outlineLine.loop=!stroke;_outlineLine.positionCount=n;_outlineLine.SetPositions(_lineBuf);
                _outlineLine.startColor=_outlineLine.endColor=stroke?new Color(1f,1f,1f,.9f):new Color(1f,.85f,.55f,.95f);
            }
            RebuildPrism();RebuildGrips();RefreshAxis();RefreshLoft();
            _stalk.enabled=_mode==Mode.Edit&&_hasShape&&_feat==Feat.Extrude;
            if(_stalk.enabled)
            {
                _stalk.positionCount=2;_stalk.SetPosition(0,Local(_centre,0));_stalk.SetPosition(1,KnobLocal());
                var color=CutLook?CutColor:Mathf.Abs(_depth)<.05f?new Color(.45f,.9f,1f):AddColor;_stalk.startColor=_stalk.endColor=color;
            }
            _captionDirty=true;
        }
        void Buffer(int n){if(_lineBuf.Length<n)_lineBuf=new Vector3[Mathf.NextPowerOfTwo(n)];}
        static Vector3 Local(Vector2 uv,float height)=>new Vector3(uv.x*.001f,height,uv.y*.001f);
        /// <summary>Plane square about 12 cm as seen, grown to fit the shape; grid lines on round millimetre steps.</summary>
        void FitPlane()
        {
            float s=Scale,half=Mathf.Max(.06f/s,_hasShape?_extent*.001f+.015f/s:0);
            if(_planeHalf>0&&Mathf.Abs(half-_planeHalf)<_planeHalf*.03f)return;
            _planeHalf=half;float lift=.0002f/s;
            _plane.Clear();
            _plane.vertices=new[]{new Vector3(-half,lift,-half),new Vector3(-half,lift,half),new Vector3(half,lift,half),new Vector3(half,lift,-half)};
            _plane.colors=new[]{Color.white,Color.white,Color.white,Color.white};_plane.triangles=new[]{0,1,2,0,2,3};_plane.RecalculateBounds();
            float span=half*2000f,step=span>=240?20:span>=100?10:span>=40?5:span>=16?2:1;int count=Mathf.Min(40,Mathf.FloorToInt(half*1000f/step));
            var verts=new List<Vector3>();var colors=new List<Color>();var lines=new List<int>();
            for(int k=-count;k<=count;k++)
            {
                float x=k*step*.001f;var color=k==0?new Color(.6f,.9f,1f,.55f):new Color(.5f,.85f,1f,.16f);
                verts.Add(new Vector3(x,lift,-half));verts.Add(new Vector3(x,lift,half));verts.Add(new Vector3(-half,lift,x));verts.Add(new Vector3(half,lift,x));
                for(int j=0;j<4;j++){colors.Add(color);lines.Add(verts.Count-4+j);}
            }
            _grid.Clear();_grid.SetVertices(verts);_grid.SetColors(colors);_grid.SetIndices(lines,MeshTopology.Lines,0);_grid.RecalculateBounds();
        }
        /// <summary>Translucent prism of the outline: flat cyan fill at 0, green when adding, red (seen through the part) when cutting.</summary>
        void RebuildPrism()
        {
            if(_feat==Feat.Revolve){RebuildLathe();return;}
            int n=_outline.Count;_prism.Clear();
            if(!_hasShape||n<3||_drag==Drag.Freehand){_prismR.enabled=false;return;}
            // Freehand vertices keep their triangles while one is dragged (same count); re-cut on release.
            bool freehandDrag=_drag==Drag.Grip&&_shapeKind==Kind.Freehand&&_capN==n;
            if((_trisDirty||_capN!=n)&&!freehandDrag)
            {
                _capTris.Clear();_capN=n;_trisDirty=false;
                if(_shapeKind==Kind.Freehand)Triangulate(_outline,_capTris);else for(int k=1;k<n-1;k++){_capTris.Add(0);_capTris.Add(k);_capTris.Add(k+1);}
            }
            _prismR.enabled=_capTris.Count>0;if(!_prismR.enabled)return;
            float s=Scale,h0=.0004f/s;bool flat=Mathf.Abs(_depth)<.05f;float h1=flat?h0:_depth*.001f;
            _pv.Clear();_pc.Clear();_pt.Clear();
            for(int k=0;k<n;k++){_pv.Add(Local(_outline[k],h0));_pc.Add(Color.white);}
            for(int k=0;k<_capTris.Count;k++)_pt.Add(_capTris[k]);
            if(!flat)
            {
                for(int k=0;k<n;k++){_pv.Add(Local(_outline[k],h1));_pc.Add(Color.white);}
                for(int k=0;k<_capTris.Count;k++)_pt.Add(_capTris[k]+n);
                for(int k=0;k<n;k++){int a=k,b=(k+1)%n;_pt.Add(a);_pt.Add(b);_pt.Add(b+n);_pt.Add(a);_pt.Add(b+n);_pt.Add(a+n);}
            }
            _prism.SetVertices(_pv);_prism.SetColors(_pc);_prism.SetTriangles(_pt,0);_prism.RecalculateBounds();
            _prismR.sharedMaterial=flat?_mFill:CutLook?_mCut:_mAdd;
        }

        // ---------- revolve ----------
        void ToggleRevolve()
        {
            if(_busy||_mode!=Mode.Shape&&_mode!=Mode.Edit)return;
            if(_sections.Count>0){AppStatus.Set("Finish the loft first (Done), or Cancel it");return;}
            _feat=_feat==Feat.Revolve?Feat.Extrude:Feat.Revolve;
            if(_feat==Feat.Revolve){_axisU=0;_depth=0;_upToLabel=null;_through=false;}
            _planeHalf=0;_trisDirty=true;Refresh();MarkButtons();
            if(_mode==Mode.Edit)EditHint();else ShapeHint();
        }
        /// <summary>Half-profile for the revolve: the outline clipped to the side of the axis holding more of it, as (radius,
        /// sketch y) in mm. Returns a problem for the user, or null.</summary>
        string RevolveProfile(List<Vector2> result,out int side)
        {
            result.Clear();side=1;int n=_outline.Count;
            if(!_hasShape||n<3)return "Draw the profile first";
            if(_shapeKind==Kind.Freehand&&Crosses(_pts))return "The freehand outline must be one loop that does not cross itself";
            int crossings=0;
            for(int k=0;k<n;k++){bool a=_outline[k].x>=_axisU,b=_outline[(k+1)%n].x>=_axisU;if(a!=b)crossings++;}
            if(crossings>2)return "The axis cuts the outline more than twice · drag the axis grip to the shape's edge or centre";
            ClipHalf(_outline,_axisU,1,_clipA);ClipHalf(_outline,_axisU,-1,_clipB);
            float right=_clipA.Count>=3?Mathf.Abs(Area(_clipA)):0,left=_clipB.Count>=3?Mathf.Abs(Area(_clipB)):0;
            side=right>=left?1:-1;var half=side>0?_clipA:_clipB;
            if(Mathf.Max(right,left)<1f)return "The profile has no area beside the axis · drag the axis grip";
            foreach(var p in half)
            {
                var q=new Vector2(Mathf.Max(0,side*(p.x-_axisU)),p.y);
                if(result.Count==0||(q-result[result.Count-1]).sqrMagnitude>1e-4f)result.Add(q);
            }
            while(result.Count>3&&(result[result.Count-1]-result[0]).sqrMagnitude<=1e-4f)result.RemoveAt(result.Count-1);
            if(result.Count<3)return "The profile is too thin to revolve";
            if(result.Count>400)return "The outline has too many points to revolve · simplify it";
            float reach=0;foreach(var p in result)reach=Mathf.Max(reach,p.x,Mathf.Abs(p.y));
            if(reach>1000)return "The revolved part would be larger than the CAD limit of 2000 mm";
            return null;
        }
        /// <summary>Sutherland-Hodgman clip of a closed outline to sign·(x - axis) ≥ 0; crossings land exactly on the axis.</summary>
        static void ClipHalf(List<Vector2> src,float axis,int sign,List<Vector2> dst)
        {
            dst.Clear();int n=src.Count;
            for(int k=0;k<n;k++)
            {
                var a=src[k];var b=src[(k+1)%n];float da=sign*(a.x-axis),db=sign*(b.x-axis);
                if(da>=0)dst.Add(a);
                if(da>0&&db<0||da<0&&db>0)dst.Add(new Vector2(axis,Mathf.Lerp(a.y,b.y,da/(da-db))));
            }
        }
        /// <summary>Revolve preview: the half-profile turned about the axis toward the plane normal, the way the new part is built.</summary>
        void RebuildLathe()
        {
            _prism.Clear();
            if(!_hasShape||_outline.Count<3||_drag==Drag.Freehand||RevolveProfile(_profile,out int side)!=null){_prismR.enabled=false;return;}
            int m=_profile.Count,steps=Mathf.Clamp(Mathf.CeilToInt(_angle/7.5f),2,48);float sweep=_angle*Mathf.Deg2Rad;
            _pv.Clear();_pc.Clear();_pt.Clear();
            for(int s=0;s<=steps;s++)
            {
                float a=sweep*s/steps,cos=Mathf.Cos(a),sin=Mathf.Sin(a);
                foreach(var p in _profile){_pv.Add(new Vector3((_axisU+side*p.x*cos)*.001f,p.x*sin*.001f,p.y*.001f));_pc.Add(Color.white);}
            }
            for(int s=0;s<steps;s++)for(int k=0;k<m;k++){int a=s*m+k,b=s*m+(k+1)%m;_pt.Add(a);_pt.Add(b);_pt.Add(b+m);_pt.Add(a);_pt.Add(b+m);_pt.Add(a+m);}
            if(_angle<359.9f) // end caps of a part turn
            {
                _latheCap.Clear();_latheCap.AddRange(_profile);_latheTris.Clear();Triangulate(_latheCap,_latheTris);
                foreach(int t in _latheTris)_pt.Add(t);foreach(int t in _latheTris)_pt.Add(t+steps*m);
            }
            _prism.SetVertices(_pv);_prism.SetColors(_pc);_prism.SetTriangles(_pt,0);_prism.RecalculateBounds();
            _prismR.sharedMaterial=_mAdd;_prismR.enabled=true;
        }
        void RefreshAxis()
        {
            bool on=_feat==Feat.Revolve&&(_mode==Mode.Plane||_mode==Mode.Shape||_mode==Mode.Edit);
            _axisLine.enabled=on;if(!on)return;
            float pad=10f/Scale,lo=_hasShape?_vLo-pad:-_planeHalf*800f,hi=_hasShape?_vHi+pad:_planeHalf*800f,lift=.0007f/Scale;
            _axisLine.positionCount=2;_axisLine.SetPosition(0,Local(new Vector2(_axisU,lo),lift));_axisLine.SetPosition(1,Local(new Vector2(_axisU,hi),lift));
        }

        // ---------- loft ----------
        /// <summary>Loft button: with a shape, store it as a section and aim the next plane; without one, arm (or disarm) the loft.</summary>
        void LoftButton()
        {
            if(_busy||_mode!=Mode.Shape&&_mode!=Mode.Edit||_drag!=Drag.None)return;
            if(_mode==Mode.Edit&&_hasShape)
            {
                if(_sections.Count>=7){AppStatus.Set("8 sections at most · press Done to build the loft");return;}
                if(_shapeKind==Kind.Freehand&&Crosses(_pts)){AppStatus.Set("The freehand outline must be one loop that does not cross itself");return;}
                _sections.Add(CaptureSection());
                _feat=Feat.Loft;_hasShape=false;_depth=0;_upToLabel=null;_through=false;_pts.Clear();_grips.Clear();_hover=-1;_cleanupUntil=0;
                EnterPlane();return;
            }
            if(_feat==Feat.Loft&&_sections.Count==0)_feat=Feat.Extrude;
            else if(_feat!=Feat.Loft)_feat=Feat.Loft;
            else{AppStatus.Set("Draw section "+(_sections.Count+1)+" on this plane, then Loft for another or Done to build");return;}
            _trisDirty=true;Refresh();MarkButtons();ShapeHint();
        }
        LoftSection CaptureSection()
        {
            var space=WorkspaceState.Models;var pos=_root.TransformPoint(Local(_centre,0));var rot=_root.rotation;
            var outline=new Vector2[_outline.Count];for(int k=0;k<outline.Length;k++)outline[k]=_outline[k]-_centre;
            return new LoftSection{pos=space!=null?space.InverseTransformPoint(pos):pos,rot=space!=null?Quaternion.Inverse(space.rotation)*rot:rot,
                outline=outline,circle=_shapeKind==Kind.Circle,diameter=_d};
        }
        void ClearLoft()
        {
            _sections.Clear();_loftGapMm=float.NaN;foreach(var g in _ghosts)g.enabled=false;
            if(_loftMesh!=null)_loftMesh.Clear();if(_loftRoot!=null)_loftRoot.gameObject.SetActive(false);
        }
        /// <summary>Stored sections as amber outlines, and a ruled preview skin through them and the shape being drawn.</summary>
        void RefreshLoft()
        {
            bool on=_sections.Count>0&&(_mode==Mode.Plane||_mode==Mode.Shape||_mode==Mode.Edit);
            if(_loftRoot.gameObject.activeSelf!=on)_loftRoot.gameObject.SetActive(on);if(!on)return;
            while(_ghosts.Count<_sections.Count){var g=Line("Loft section",_loftRoot,false,.0009f);g.loop=true;_ghosts.Add(g);}
            for(int i=0;i<_ghosts.Count;i++)
            {
                bool use=i<_sections.Count;_ghosts[i].enabled=use;if(!use)continue;
                var s=_sections[i];int n=s.outline.Length;Buffer(n);for(int k=0;k<n;k++)_lineBuf[k]=s.pos+s.rot*Local(s.outline[k],0);
                _ghosts[i].positionCount=n;_ghosts[i].SetPositions(_lineBuf);_ghosts[i].startColor=_ghosts[i].endColor=Amber;
            }
            _loftMesh.Clear();
            bool current=_mode==Mode.Edit&&_hasShape&&_drag!=Drag.Freehand&&_outline.Count>=3;int count=_sections.Count+(current?1:0);
            if(count<2){_loftR.enabled=false;return;}
            const int N=48;var last=current?CaptureSection():_sections[count-1];var first=_sections[0];
            var travel=last.pos-first.pos;if(travel.sqrMagnitude<1e-10f)travel=first.rot*Vector3.up;var reference=first.rot*Vector3.right;
            _pv.Clear();_pc.Clear();_pt.Clear();
            for(int i=0;i<count;i++)
            {
                var s=i<_sections.Count?_sections[i]:last;var u=s.rot*Vector3.right;var v=s.rot*Vector3.forward;
                var r2=new Vector2(Vector3.Dot(reference,u),Vector3.Dot(reference,v));r2=r2.sqrMagnitude>1e-6f?r2.normalized:Vector2.right;
                // Same rule as the kernel's make_loft: anticlockwise about the travel direction, starting nearest the first x.
                bool anticlockwise=Area(s.outline)>0==Vector3.Dot(s.rot*Vector3.up,travel)>=0;
                LoftRing(s.outline,!anticlockwise,r2,_ringTmp);var ring=Resample(_ringTmp,N);
                foreach(var p in ring){_pv.Add(s.pos+s.rot*Local(p,0));_pc.Add(Color.white);}
            }
            for(int i=0;i+1<count;i++)for(int k=0;k<N;k++){int a=i*N+k,b=i*N+(k+1)%N;_pt.Add(a);_pt.Add(b);_pt.Add(b+N);_pt.Add(a);_pt.Add(b+N);_pt.Add(a+N);}
            _loftMesh.SetVertices(_pv);_loftMesh.SetColors(_pc);_loftMesh.SetTriangles(_pt,0);_loftMesh.RecalculateBounds();_loftR.enabled=true;
        }
        /// <summary>The outline from the vertex nearest the reference direction, reversed when asked.</summary>
        static void LoftRing(Vector2[] outline,bool reverse,Vector2 reference,List<Vector2> into)
        {
            into.Clear();int n=outline.Length;if(n==0)return;var mean=Vector2.zero;foreach(var p in outline)mean+=p;mean/=n;
            int start=0;float best=-2;
            for(int k=0;k<n;k++){var d=outline[k]-mean;float c=d.sqrMagnitude>1e-8f?Vector2.Dot(d.normalized,reference):-2;if(c>best){best=c;start=k;}}
            for(int k=0;k<n;k++)into.Add(outline[reverse?(start-k+n)%n:(start+k)%n]);
        }
        /// <summary>The shape on the plane counts as the last section once it is finished (Edit mode).</summary>
        bool LoftCurrent=>_hasShape&&_mode==Mode.Edit;
        string LoftProblem()
        {
            int count=_sections.Count+(LoftCurrent?1:0);
            if(count<2)return _sections.Count>0?"Draw section "+(_sections.Count+1)+" on this plane, then Done":_hasShape?"Press Loft to store this profile and aim the next plane":"Draw the first profile, then press Loft to aim the next plane";
            if(count>8)return "8 sections at most";
            if(LoftCurrent&&_shapeKind==Kind.Freehand&&(_pts.Count<3||Crosses(_pts)))return "The freehand outline must be one loop that does not cross itself";
            if(LoftCurrent&&_shapeRadius*2>2000)return "The shape is larger than the CAD limit of 2000 mm";
            var all=new List<LoftSection>(_sections);if(LoftCurrent)all.Add(CaptureSection());
            for(int i=1;i<all.Count;i++)if((all[i].pos-all[i-1].pos).magnitude<.0005f&&Mathf.Abs(Vector3.Dot(all[i].rot*Vector3.up,all[i-1].rot*Vector3.up))>.999f)
                return "Sections "+i+" and "+(i+1)+" are on the same spot · aim the next plane away from the last one";
            foreach(var s in all)if((s.pos-all[0].pos).magnitude>5f)return "A section is more than 5 m from the first one";
            return null;
        }
        bool PlanePoint(Ray ray,bool near,out Vector2 uv)
        {
            Vector3 l;
            if(near&&RigRefs.RightHand!=null)l=_root.InverseTransformPoint(RigRefs.RightHand.position); // pen on paper
            else
            {
                var plane=new UnityEngine.Plane(_root.up,_root.position);
                if(!plane.Raycast(ray,out float t)||t>8f){uv=default;return false;}
                l=_root.InverseTransformPoint(ray.GetPoint(t));
            }
            uv=new Vector2(l.x,l.z)*1000f;return true;
        }
        /// <summary>The controller tip within 3 cm of the locked plane: draw with the tip instead of the ray.</summary>
        bool NearPlane()
        {
            if(!RigRefs.IsXR||RigRefs.RightHand==null||_mode==Mode.Plane)return false;
            var l=_root.InverseTransformPoint(RigRefs.RightHand.position);
            return Mathf.Abs(l.y)*Scale<.03f&&Mathf.Abs(l.x)<_planeHalf*1.3f&&Mathf.Abs(l.z)<_planeHalf*1.3f;
        }
        /// <summary>The ray meets the shape or its preview prism (base, middle or top).</summary>
        bool OnShape(Ray ray,out Vector3 anchor)
        {
            anchor=default;if(!_hasShape||_outline.Count<3)return false;
            float top=Mathf.Abs(_depth)<.05f?0:_depth*.001f;
            for(int k=0;k<3;k++)
            {
                if(k>0&&top==0)break;float h=k==0?0:k==1?top*.5f:top;
                var plane=new UnityEngine.Plane(_root.up,_root.TransformPoint(new Vector3(0,h,0)));
                if(!plane.Raycast(ray,out float t))continue;var l=_root.InverseTransformPoint(ray.GetPoint(t))*1000f;var uv=new Vector2(l.x,l.z);
                if(Inside(_outline,uv)){anchor=_root.TransformPoint(Local(uv,0));return true;}
            }
            return false;
        }
        /// <summary>On the visible plane square (with a margin): a ray meeting the endless plane far away starts nothing.</summary>
        bool OnPlaneSquare(Vector2 uv)=>Mathf.Abs(uv.x)<=_planeHalf*1200f&&Mathf.Abs(uv.y)<=_planeHalf*1200f;
        /// <summary>A click on the plane starts a new shape only clear of the current one (15 mm as seen), so a near miss on a grip keeps it.</summary>
        bool FarFromShape(Vector2 uv)
        {
            if(!_hasShape||_outline.Count<2)return true;if(Inside(_outline,uv))return false;
            float limit=15f/Scale,best=float.MaxValue;
            for(int k=0;k<_outline.Count;k++)best=Mathf.Min(best,SegmentDistance(uv,_outline[k],_outline[(k+1)%_outline.Count]));
            return best>limit;
        }
        /// <summary>Edge and centre lines pull a point within 2 mm as seen; holding the left trigger (Shift) makes it 6 mm, and a
        /// point that has snapped stays until pulled 1.8 times that far away.</summary>
        float SnapPos(float mm,int axis)
        {
            if(_hasFace&&_lines[axis].Count>0)
            {
                float tol=SnapTolerance,best=tol,pick=float.NaN;
                foreach(var f in _lines[axis]){float gap=Mathf.Abs(mm-f);if(gap<best){best=gap;pick=f;}}
                if(!float.IsNaN(_stuck[axis])&&Mathf.Abs(mm-_stuck[axis])<tol*1.8f)pick=_stuck[axis];
                if(_drag!=Drag.None){_stuck[axis]=pick;if(!float.IsNaN(pick)){_guideOn[axis]=true;_guideAt[axis]=pick;}}
                if(!float.IsNaN(pick))return Round3(pick);
            }
            return Snap(mm);
        }
        static float SnapTolerance=>(Sticky?6f:2f)*Mathf.Max(1f,1f/Scale);
        /// <summary>Held left trigger (Shift): the snap button. Coarser grid, stickier edges, and an edge left on a face edge is held there.</summary>
        static bool Sticky=>Precise||_stickyTest;
        /// <summary>The whole shape moved to centre t: its edges (either side) or centre snap onto the face's lines.</summary>
        Vector2 SnapMove(Vector2 t)
        {
            var r=new Vector2(Snap(t.x),Snap(t.y));if(!_hasFace)return r;
            for(int a=0;a<2;a++)
            {
                if(_lines[a].Count==0)continue;
                float tol=SnapTolerance,best=tol,pick=float.NaN,line=0;
                float lo=(a==0?_uLo:_vLo)-_centre[a],hi=(a==0?_uHi:_vHi)-_centre[a];
                foreach(var rel in new[]{lo,0f,hi})foreach(var f in _lines[a])
                {
                    float gap=Mathf.Abs(t[a]+rel-f);
                    if(!float.IsNaN(_stuck[a])&&Mathf.Abs(f-_stuck[a])<1e-4f&&gap<tol*1.8f)gap*=.01f; // the line it already sits on wins
                    if(gap<best){best=gap;pick=f-rel;line=f;}
                }
                _stuck[a]=float.IsNaN(pick)?float.NaN:line;
                if(!float.IsNaN(pick)){r[a]=Round3(pick);_guideOn[a]=true;_guideAt[a]=line;}
            }
            return r;
        }

        // ---------- Dimension: pick edges, then a hold that fits them ----------
        // Owner, Quest 2026-12-14: "click a constraint or relationship button while in sketch mode, then click 2 or more features
        // (edges, planes, etc) and be able to apply context specific constraints. like maybe it's a fixed distance between two
        // edges, or maybe I'm saying two edges need to be the same length. I really had a hard time getting a hole I was trying to
        // add to be centered." References: 0-3 the shape's sides (left, right, bottom, top on the plane), 4-7 the face's edges,
        // 8 the whole shape. Holds last while the sketch is open; Done turns them into the feature's values.
        bool _dimMode,_through,_thruShown;int _dimHover=-1;readonly List<int> _dimPicks=new List<int>();
        readonly int[] _offRef={0,1,2,3};readonly bool[] _centred=new bool[2];readonly float[] _sizeHeld={float.NaN,float.NaN};bool _equal;float _eqW,_eqL;
        Transform _dimMenu;TextMesh _dimTitle;UIButton _dimBtn,_thruBtn;readonly UIButton[] _dimOpt=new UIButton[6];readonly System.Action[] _dimAct=new System.Action[6];
        readonly LineRenderer[] _dimLine=new LineRenderer[6],_offEdge=new LineRenderer[4];
        static readonly string[] SideNames={"left","right","bottom","top"};
        static string RefName(int r)=>r<4?"sketch "+SideNames[r]+" edge":r<8?"face "+SideNames[r-4]+" edge":"shape";
        void BuildDimMenu()
        {
            _dimMenu=new GameObject("Sketch dimension menu").transform;_dimMenu.SetParent(_bar,false);
            UI3D.Quad(_dimMenu,new Vector3(0,.153f,.002f),new Vector2(.345f,.095f),UI3D.PanelColor);
            _dimTitle=UI3D.Label(_dimMenu,new Vector3(0,.184f,-.002f),"",4.5f,TextAnchor.MiddleCenter);
            for(int i=0;i<_dimOpt.Length;i++)
            {
                int slot=i;
                _dimOpt[i]=UI3D.Button(_dimMenu,new Vector3(-.112f+.112f*(i%3),i<3?.155f:.122f,-.003f),new Vector2(.106f,.028f),"",()=>{var act=_dimAct[slot];if(act!=null)act();});
                _dimOpt[i].gameObject.name="Sketch dimension option "+i;
            }
            _dimMenu.gameObject.SetActive(false);RefreshDim();
        }
        void ToggleDim()
        {
            if(!_dimMode&&!OffsetsApply)
            {AppStatus.Set(_hasShape?"Dimension works on a shape drawn on a part's face and lined up with it (not turned)":"Draw a shape on a part's face first, then Dimension");return;}
            if(_drag!=Drag.None)EndDrag(true);
            _dimMode=!_dimMode;_dimPicks.Clear();_dimHover=-1;_hover=-1;RefreshDim();
            Hint(_dimMode?"Dimension · point at an edge of the shape or the face, or inside the shape, and pull the trigger · pick up to three, then choose what to hold"
                :"Dimension off · holds stay · drag the grips again");
        }
        void DimInput(Ray ray,bool down)
        {
            _hover=-1;
            if(!OffsetsApply){_dimMode=false;_dimPicks.Clear();RefreshDim();return;}
            _dimHover=DimPick(ray);if(!down)return;
            if(_dimHover<0){AppStatus.Set("Point at an edge of the shape or of the face, or inside the shape");return;}
            if(_dimPicks.Contains(_dimHover))_dimPicks.Remove(_dimHover);else{_dimPicks.Add(_dimHover);if(_dimPicks.Count>3)_dimPicks.RemoveAt(0);}
            Haptics.Pulse(.4f,.02f);RefreshDim();
        }
        /// <summary>The reference under the ray: the nearest edge within 7 mm as seen (the shape's sides win ties with a face edge
        /// they lie on), else the shape when the ray is inside it.</summary>
        int DimPick(Ray ray)
        {
            if(!PlanePoint(ray,NearPlane(),out var p))return -1;
            float tol=Mathf.Max(.3f,.007f/Mathf.Max(Scale,1e-4f)*1000f),best=tol;int pick=-1;
            for(int r=4;r<8;r++){Seg(r,out var a,out var b);float d=SegDist(p,a,b);if(d<best){best=d;pick=r;}}
            var c=new Vector2((_uLo+_uHi)*.5f,(_vLo+_vHi)*.5f);
            if(_shapeKind==Kind.Rectangle||_shapeKind==Kind.Freehand)
            {for(int r=0;r<4;r++){Seg(r,out var a,out var b);float d=SegDist(p,a,b);if(d<=best){best=d;pick=r;}}}
            else
            {
                // A circle or polygon: near its outline counts as the side facing that way.
                var off=p-c;float d=Mathf.Abs(off.magnitude-(_uHi-_uLo)*.5f);
                if(d<=best){best=d;pick=Mathf.Abs(off.x)>=Mathf.Abs(off.y)?(off.x<0?0:1):(off.y<0?2:3);}
            }
            if(Inside(_outline,p)&&(pick<0||(p-c).magnitude<best))pick=8;
            return pick;
        }
        void Seg(int r,out Vector2 a,out Vector2 b)
        {
            float u0,u1,v0,v1;
            if(r<4){u0=_uLo;u1=_uHi;v0=_vLo;v1=_vHi;}else{u0=_edgeRef[0];u1=_edgeRef[1];v0=_edgeRef[2];v1=_edgeRef[3];}
            switch(r%4)
            {
                case 0:a=new Vector2(u0,v0);b=new Vector2(u0,v1);break;
                case 1:a=new Vector2(u1,v0);b=new Vector2(u1,v1);break;
                case 2:a=new Vector2(u0,v0);b=new Vector2(u1,v0);break;
                default:a=new Vector2(u0,v1);b=new Vector2(u1,v1);break;
            }
        }
        static float SegDist(Vector2 p,Vector2 a,Vector2 b){var ab=b-a;float t=ab.sqrMagnitude<1e-9f?0:Mathf.Clamp01(Vector2.Dot(p-a,ab)/ab.sqrMagnitude);return (p-(a+ab*t)).magnitude;}
        void RefreshDim()
        {
            for(int i=0;i<_dimAct.Length;i++)_dimAct[i]=null;
            if(_dimBtn!=null)_dimBtn.SetSelected(_dimMode);
            if(_dimMenu==null)return;
            _dimMenu.gameObject.SetActive(_dimMode&&!_barFolded);if(!_dimMode)return;
            var options=new List<(string caption,System.Action act)>();string title=DimOptions(options);
            if(_dimPicks.Count>0&&options.Count<_dimOpt.Length)options.Add(("Clear picks",()=>{_dimPicks.Clear();RefreshDim();}));
            _dimTitle.text=title;
            for(int i=0;i<_dimOpt.Length;i++)
            {
                bool on=i<options.Count;if(_dimOpt[i].gameObject.activeSelf!=on)_dimOpt[i].gameObject.SetActive(on);
                if(on){_dimOpt[i].Caption=options[i].caption;_dimAct[i]=options[i].act;}
            }
        }
        /// <summary>The holds that fit what is picked; returns the panel's title.</summary>
        string DimOptions(List<(string caption,System.Action act)> o)
        {
            var sides=new List<int>();var edges=new List<int>();bool shape=false;
            foreach(var r in _dimPicks){if(r<4)sides.Add(r);else if(r<8)edges.Add(r-4);else shape=true;}
            string picked=string.Join(" + ",_dimPicks.ConvertAll(RefName));
            bool rect=_shapeKind==Kind.Rectangle,round=_shapeKind==Kind.Circle;
            if(_dimPicks.Count==0)
            {
                if(_centred[0]||_centred[1])o.Add(("Free centring",()=>{_centred[0]=_centred[1]=false;DimDone("Centring freed");}));
                if(_equal)o.Add(("Free equal sides",ToggleEqual));
                if(!float.IsNaN(_sizeHeld[0])||!float.IsNaN(_sizeHeld[1]))o.Add(("Free sizes",()=>{_sizeHeld[0]=_sizeHeld[1]=float.NaN;DimDone("Size holds freed");}));
                if(AnyHeld)o.Add(("Free all",()=>{ResetRelations();DimDone("Every hold freed · the shape moves freely");}));
                return "Dimension · pick an edge of the shape or face, or inside the shape";
            }
            if(shape&&sides.Count==0)
            {
                if(edges.Count==2&&edges[0]/2==edges[1]/2&&edges[0]!=edges[1]){int a=edges[0]/2;o.Add(("Centre between",()=>Centre(a)));}
                else if(edges.Count==1){int a=edges[0]/2;o.Add((a==0?"Centre left–right":"Centre top–bottom",()=>Centre(a)));}
                else if(edges.Count==0)
                {
                    o.Add(("Centre on face",CentreBoth));o.Add(("Centre left–right",()=>Centre(0)));o.Add(("Centre top–bottom",()=>Centre(1)));
                    if(_centred[0]||_centred[1])o.Add(("Free centring",()=>{_centred[0]=_centred[1]=false;DimDone("Centring freed");}));
                }
                else return picked+"\nPick two opposite face edges to centre between";
                return picked;
            }
            if(sides.Count==1&&edges.Count<=1&&!shape)
            {
                int k=sides[0],j=edges.Count==1?edges[0]:k;
                if(k/2!=j/2)return picked+"\nThose two cross · pick a face edge parallel to it";
                o.Add((edges.Count==1?"Distance…":"Distance to face edge…",()=>PromptOffset(k,j)));o.Add(("Flush (0)",()=>SetOffsetRef(k,j,0)));
                if(!float.IsNaN(_off[k]))o.Add(("Free distance",()=>{FreeOffset(k);DimDone("That edge distance is free");}));
                return picked;
            }
            if(sides.Count==1&&edges.Count==2)
            {
                int a=sides[0]/2;
                if(edges[0]/2==a&&edges[1]/2==a&&edges[0]!=edges[1]){o.Add(("Centre between",()=>Centre(a)));return picked;}
                return picked+"\nPick the two face edges on either side of it";
            }
            if(sides.Count==2&&edges.Count==0&&!shape)
            {
                int a=sides[0]/2,b=sides[1]/2;
                if(a==b)
                {
                    if(!rect&&!round)return picked+"\nSize holds work on rectangles and circles";
                    string what=round?"Diameter":a==0?"Width":"Length";
                    o.Add((what+"…",()=>PromptSize(a)));
                    if(!float.IsNaN(_sizeHeld[a]))o.Add(("Free "+what.ToLowerInvariant(),()=>{_sizeHeld[a]=float.NaN;if(round)_sizeHeld[1-a]=float.NaN;DimDone(what+" free again");}));
                    return picked;
                }
                if(!rect)return picked+"\nA circle is the same size every way already";
                o.Add((_equal?"Free equal sides":"Equal length",ToggleEqual));
                return picked;
            }
            if(edges.Count>0&&sides.Count==0)return picked+"\nPick an edge of the shape too, or inside the shape";
            return picked+"\nNothing to hold for that set · Clear picks and pick again";
        }
        void DimDone(string message){_dimPicks.Clear();_captionDirty=true;Refresh();RefreshDim();Haptics.Pulse(.5f,.03f);AppStatus.Set(message);}
        void PromptOffset(int k,int j)
        {
            string unit=DisplayUnits.For("mm");float now=_offRef[k]==j&&!float.IsNaN(_off[k])?_off[k]:Round3(OffsetFrom(k,j));
            DimensionNumpad.Prompt("Distance from the "+RefName(4+j)+" to the "+RefName(k)+" (0 = flush)",(float)DisplayUnits.Convert(now,"mm",unit),unit,
                v=>SetOffsetRef(k,j,Mathf.Clamp((float)DisplayUnits.Convert(v,unit,"mm"),-1000,1000)));
        }
        void SetOffsetRef(int side,int edge,float mm)
        {
            if(!OffsetsApply)return;
            if(edge/2!=side/2){AppStatus.Set("That face edge crosses this edge · pick a parallel one");return;}
            string freed=MakeRoom(side/2,side%2==0?"lo":"hi");
            _offRef[side]=edge;_off[side]=Round3(mm);Enforce(true);
            DimDone("The "+RefName(side)+" is held "+Mm(_off[side])+" from the "+RefName(4+edge)+freed+" · x on its number frees it");
        }
        void PromptSize(int a)
        {
            string unit=DisplayUnits.For("mm");bool round=_shapeKind==Kind.Circle;float now=a==0?_uHi-_uLo:_vHi-_vLo;
            DimensionNumpad.Prompt(round?"Diameter (held)":a==0?"Width, left edge to right edge (held)":"Length, bottom edge to top edge (held)",(float)DisplayUnits.Convert(now,"mm",unit),unit,
                v=>SetSize(a,Mathf.Clamp((float)DisplayUnits.Convert(v,unit,"mm"),.5f,2000f)));
        }
        void SetSize(int a,float mm)
        {
            if(!OffsetsApply||!Resizable)return;bool round=_shapeKind==Kind.Circle;
            string freed=MakeRoom(a,"size");if(round)freed+=MakeRoom(1-a,"size");
            mm=Round3(mm);_sizeHeld[a]=mm;if(round)_sizeHeld[1-a]=mm;else if(_equal)_sizeHeld[1-a]=float.NaN; // equal sides follow this one
            Enforce(true);DimDone((round?"Diameter":a==0?"Width":"Length")+" held at "+Mm(mm)+freed);
        }
        void Centre(int a)
        {
            if(!OffsetsApply)return;string freed=MakeRoom(a,"centre");_centred[a]=true;Enforce(true);
            DimDone((a==0?"Centred left–right":"Centred top–bottom")+" on the face and held"+freed);
        }
        void CentreBoth()
        {
            if(!OffsetsApply)return;string freed=MakeRoom(0,"centre")+MakeRoom(1,"centre");_centred[0]=_centred[1]=true;Enforce(true);
            DimDone("Centred on the face both ways and held"+freed+" · drag an edge and it grows evenly");
        }
        void ToggleEqual()
        {
            if(!OffsetsApply||_shapeKind!=Kind.Rectangle)return;
            _equal=!_equal;_eqW=_w;_eqL=_l;
            if(_equal){if(!Fixed(0)&&!Fixed(1))_l=_w;Enforce(true);BuildOutline();}
            DimDone(_equal?"Sides held equal · a square "+Mm(_w)+" each way":"Sides free to differ again");
        }
        string HoldSuffix()
        {
            if(!OffsetsApply)return "";string s="";
            if(_equal&&_shapeKind==Kind.Rectangle)s+=" · equal";
            if(!float.IsNaN(_sizeHeld[0])||!float.IsNaN(_sizeHeld[1]))s+=" · held";
            return s;
        }
        void ToggleThrough()
        {
            if(_busy||!Active||_target==null)return;
            if(_through){_through=false;_captionDirty=true;Refresh();AppStatus.Set("Through all off · the cut is "+Mm(Mathf.Abs(_depth))+" deep · drag the arrow or tap the number to change it");return;}
            if(_flip==3&&_depth>0){_through=true;_captionDirty=true;Refresh();AppStatus.Set("Cut through all beyond the face · Done cuts it");return;}
            ThroughAll();
        }
        /// <summary>Picked and hovered references lit on the plane (amber picked, cyan pointed at), and the face's centre line
        /// for each centred direction.</summary>
        void LateDim()
        {
            if(_dimMode&&(_mode!=Mode.Edit||!OffsetsApply)&&_drag==Drag.None){_dimMode=false;_dimPicks.Clear();RefreshDim();}
            float lift=.0011f/Scale;int n=0;
            if(_dimMode)
            {
                foreach(var r in _dimPicks)DimDraw(n++,r,new Color(1f,.74f,.3f,.95f),lift);
                if(_dimHover>=0&&!_dimPicks.Contains(_dimHover))DimDraw(n++,_dimHover,new Color(.45f,.95f,1f,.95f),lift);
            }
            if(OffsetsApply&&_mode==Mode.Edit)for(int a=0;a<2;a++)if(_centred[a]&&n<_dimLine.Length)
            {
                float m=(_edgeRef[2*a]+_edgeRef[2*a+1])*.5f;var ln=_dimLine[n++];ln.enabled=true;ln.positionCount=2;ln.startColor=ln.endColor=new Color(1f,.74f,.3f,.55f);
                ln.SetPosition(0,Local(a==0?new Vector2(m,_edgeRef[2]):new Vector2(_edgeRef[0],m),lift));ln.SetPosition(1,Local(a==0?new Vector2(m,_edgeRef[3]):new Vector2(_edgeRef[1],m),lift));
            }
            for(;n<_dimLine.Length;n++)if(_dimLine[n].enabled)_dimLine[n].enabled=false;
        }
        void DimDraw(int n,int r,Color colour,float lift)
        {
            if(n>=_dimLine.Length)return;var ln=_dimLine[n];ln.enabled=true;ln.startColor=ln.endColor=colour;
            if(r==8){int count=_outline.Count;ln.positionCount=count+1;for(int k=0;k<=count;k++)ln.SetPosition(k,Local(_outline[k%Mathf.Max(1,count)],lift));return;}
            Seg(r,out var a,out var b);
            if(r<4&&_shapeKind!=Kind.Rectangle&&_shapeKind!=Kind.Freehand){var mid=(a+b)*.5f;a=Vector2.Lerp(mid,a,.35f);b=Vector2.Lerp(mid,b,.35f);}
            ln.positionCount=2;ln.SetPosition(0,Local(a,lift));ln.SetPosition(1,Local(b,lift));
        }

        // ---------- offsets: held distances from the face's edges ----------
        bool OffsetsApply=>_hasFace&&_hasShape&&_rot==0&&_mode==Mode.Edit&&_feat==Feat.Extrude;
        bool AnyHeld{get{for(int k=0;k<4;k++)if(!float.IsNaN(_off[k]))return true;return _centred[0]||_centred[1]||!float.IsNaN(_sizeHeld[0])||!float.IsNaN(_sizeHeld[1])||_equal;}}
        float SidePos(int k)=>k==0?_uLo:k==1?_uHi:k==2?_vLo:_vHi;
        /// <summary>Distance of the shape's side <paramref name="k"/> in from face edge <paramref name="j"/> (same direction; 0 u min,
        /// 1 u max, 2 v min, 3 v max), positive toward the inside of the face.</summary>
        float OffsetFrom(int k,int j)=>j%2==0?SidePos(k)-_edgeRef[j]:_edgeRef[j]-SidePos(k);
        float OffsetNow(int side)=>OffsetFrom(side,_offRef[side]);
        float HeldAt(int k){int j=_offRef[k];return Round3(j%2==0?_edgeRef[j]+_off[k]:_edgeRef[j]-_off[k]);}
        static string SideName(int side)=>side<2?"side":"end";
        bool Resizable=>_shapeKind==Kind.Rectangle||_shapeKind==Kind.Circle;
        /// <summary>Holds on one direction: each edge distance, centring and a held size count one. Two fix a rectangle or circle
        /// in that direction (place and size); one fixes a polygon or freehand outline, whose size is its own.</summary>
        int Holds(int a)=>(float.IsNaN(_off[2*a])?0:1)+(float.IsNaN(_off[2*a+1])?0:1)+(_centred[a]?1:0)+(float.IsNaN(_sizeHeld[a])?0:1);
        int Cap=>Resizable?2:1;
        bool Fixed(int a)=>Resizable&&Holds(a)>=2;
        /// <summary>Puts the shape back where its holds say. <paramref name="moving"/>: the whole shape moved or was resized about
        /// its centre (it shifts); otherwise an edge or corner was dragged (held edges stay and the size gives).</summary>
        void Enforce(bool moving)
        {
            if(!OffsetsApply||!AnyHeld)return;
            BuildOutline();bool changed=false;
            if(_equal&&_shapeKind==Kind.Rectangle)
            {
                // Equal sides: the direction that is fixed (or that the drag changed most) drives the other.
                int driver=Fixed(0)?0:Fixed(1)?1:Mathf.Abs(_w-_eqW)>=Mathf.Abs(_l-_eqL)?0:1;
                changed|=Resolve(driver,_sizeHeld[driver],moving);if(changed)BuildOutline();
                changed|=Resolve(1-driver,driver==0?_w:_l,moving);
                _eqW=_w;_eqL=_l;
            }
            else
            {
                changed|=Resolve(0,_sizeHeld[0],moving);if(changed)BuildOutline();
                changed|=Resolve(1,_sizeHeld[1],moving);
            }
            if(changed){_trisDirty=true;BuildOutline();}
        }
        /// <summary>One direction (0 u, 1 v): held edges L / H, centre M on the face, size S; any two settle it.</summary>
        bool Resolve(int a,float size,bool moving)
        {
            float min=a==0?_uLo:_vLo,max=a==0?_uHi:_vHi;
            float L=float.IsNaN(_off[2*a])?float.NaN:HeldAt(2*a),H=float.IsNaN(_off[2*a+1])?float.NaN:HeldAt(2*a+1);
            float M=_centred[a]?Round3((_edgeRef[2*a]+_edgeRef[2*a+1])*.5f):float.NaN,S=Resizable?size:float.NaN;
            bool l=!float.IsNaN(L),h=!float.IsNaN(H),m=!float.IsNaN(M),s=!float.IsNaN(S);
            if(!l&&!h&&!m&&!s)return false;
            int dragged=moving?-1:DraggedSide(a);
            if(l&&h){}
            else if(l&&s)H=L+S;
            else if(h&&s)L=H-S;
            else if(m&&l)H=2*M-L;
            else if(m&&h)L=2*M-H;
            else if(m&&s){L=M-S*.5f;H=M+S*.5f;}
            else if(m)
            {
                // Centred: a pulled edge grows the shape both ways; otherwise the shape slides back to the middle.
                if(_shapeKind==Kind.Rectangle&&dragged>=0){if(dragged%2==1){H=max;L=2*M-H;}else{L=min;H=2*M-L;}}
                else{Shift(a,M-(min+max)*.5f);return true;}
            }
            else if(s)
            {
                // Held size: a pulled edge slides the shape (the far edge follows); otherwise it keeps its middle.
                if(dragged>=0){if(dragged%2==1){H=max;L=H-S;}else{L=min;H=L+S;}}
                else{float mid=(min+max)*.5f;L=mid-S*.5f;H=mid+S*.5f;}
            }
            else if(l)
            {
                if(_shapeKind==Kind.Rectangle&&!moving){float far=Mathf.Max(max,L+.5f),span0=far-L;if(a==0)_w=span0;else _l=span0;_c[a]=Round3(L+span0*.5f);}
                else Shift(a,L-min);
                return true;
            }
            else
            {
                if(_shapeKind==Kind.Rectangle&&!moving){float far=Mathf.Min(min,H-.5f),span0=H-far;if(a==0)_w=span0;else _l=span0;_c[a]=Round3(H-span0*.5f);}
                else Shift(a,H-max);
                return true;
            }
            float span=Mathf.Max(.5f,H-L),mid2=Round3((L+H)*.5f);
            if(_shapeKind==Kind.Rectangle){if(a==0)_w=Round3(span);else _l=Round3(span);_c[a]=mid2;}
            else if(_shapeKind==Kind.Circle){_d=Round3(span);_c[a]=mid2;}
            else Shift(a,mid2-(min+max)*.5f);
            return true;
        }
        /// <summary>The side (0-3) of direction a that the grip being dragged moves, or -1.</summary>
        int DraggedSide(int a)
        {
            if(_drag!=Drag.Grip||_shapeKind!=Kind.Rectangle)return -1;
            if(_dragType==G.Edge){int side=_dragIndex==0?1:_dragIndex==2?0:_dragIndex==1?3:2;return side/2==a?side:-1;}
            if(_dragType==G.Corner){var q=Quadrant(_dragIndex);return a==0?(q.x>0?1:0):(q.y>0?3:2);}
            return -1;
        }
        /// <summary>Frees the oldest-kind hold on direction a when adding one would over-define it; says what was freed.</summary>
        string MakeRoom(int a,string adding)
        {
            string freed="";
            for(int guard=0;guard<4;guard++)
            {
                bool already=adding=="size"&&!float.IsNaN(_sizeHeld[a])||adding=="centre"&&_centred[a]||adding=="lo"&&!float.IsNaN(_off[2*a])||adding=="hi"&&!float.IsNaN(_off[2*a+1]);
                if(Holds(a)-(already?1:0)<Cap)break;
                if(!float.IsNaN(_sizeHeld[a])&&adding!="size"){_sizeHeld[a]=float.NaN;if(_shapeKind==Kind.Circle)_sizeHeld[1-a]=float.NaN;freed=" · its size hold was freed";}
                else if(_centred[a]&&adding!="centre"){_centred[a]=false;freed=" · its centring was freed";}
                else if(!float.IsNaN(_off[2*a])&&adding!="lo"){_off[2*a]=float.NaN;_offRef[2*a]=2*a;freed=" · the other edge distance was freed";}
                else if(!float.IsNaN(_off[2*a+1])&&adding!="hi"){_off[2*a+1]=float.NaN;_offRef[2*a+1]=2*a+1;freed=" · the other edge distance was freed";}
                else break;
            }
            return freed;
        }
        void ResetRelations()
        {
            for(int k=0;k<4;k++){_off[k]=float.NaN;_offRef[k]=k;}
            _centred[0]=_centred[1]=false;_sizeHeld[0]=_sizeHeld[1]=float.NaN;_equal=false;_dimPicks.Clear();_dimHover=-1;
        }
        void Shift(int a,float d)
        {
            if(Mathf.Abs(d)<1e-5f)return;
            if(_shapeKind==Kind.Freehand)for(int k=0;k<_pts.Count;k++){var q=_pts[k];q[a]=Round3(q[a]+d);_pts[k]=q;}else _c[a]=Round3(_c[a]+d);
        }
        void OffsetClicked(int side)
        {
            if(_busy||!OffsetsApply)return;string unit=DisplayUnits.For("mm");
            float now=float.IsNaN(_off[side])?OffsetNow(side):_off[side];
            DimensionNumpad.Prompt("Distance from the "+RefName(4+_offRef[side])+" (0 = flush)",(float)DisplayUnits.Convert(now,"mm",unit),unit,
                v=>SetOffset(side,Mathf.Clamp((float)DisplayUnits.Convert(v,unit,"mm"),-1000,1000)));
        }
        void SetOffset(int side,float mm)
        {
            SetOffsetRef(side,_offRef[side],mm);
        }
        void FreeOffset(int side)
        {
            if(float.IsNaN(_off[side]))return;_off[side]=float.NaN;_offRef[side]=side;_captionDirty=true;Refresh();RefreshDim();
            AppStatus.Set("That edge is free again");
        }
        /// <summary>Snap button held when a drag ends: every edge left exactly on a face edge is held there (offset 0).</summary>
        void HoldAligned()
        {
            if(!Sticky||!OffsetsApply)return;BuildOutline();int held=0;
            for(int k=0;k<4;k++)if(float.IsNaN(_off[k])&&Mathf.Abs(OffsetNow(k))<1e-3f&&Holds(k/2)<Cap){_off[k]=0;held++;}
            if(held>0){_captionDirty=true;AppStatus.Set((held==1?"Edge":held+" edges")+" flush with the face edge and held (offset 0) · tap a number to change it, x frees it");}
        }
        void HeldNotice()
        {
            if(!OffsetsApply||!AnyHeld)return;
            int side=-1;
            if(_dragType==G.Edge&&_shapeKind==Kind.Rectangle)side=_dragIndex==0?1:_dragIndex==2?0:_dragIndex==1?3:2;
            if(side>=0&&!float.IsNaN(_off[side])){AppStatus.Set("This edge is held "+Mm(_off[side])+" from the face edge · tap its number to change it, x frees it");return;}
            if(_dragType==G.Move)AppStatus.Set("Held offsets keep the shape from moving that way · x on an offset frees it");
        }
        void DragGripTo(Vector2 t)
        {
            int change=MoveGrip(t);
            if(change>0)Enforce(_dragType==G.Move||_dragType==G.Radius);
            if(change==2)Tick();if(change>0)Refresh();
        }
        Vector2 SnapPos(Vector2 p)=>new Vector2(SnapPos(p.x,0),SnapPos(p.y,1));
        static bool Precise=>RigRefs.IsXR?OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.LTouch):Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
        /// <summary>Hand snap: 0.5 mm (1/32 in); 1 mm (1/16 in) while the left trigger (Shift) is held.</summary>
        static float StepMm(bool coarse)=>DisplayUnits.Imperial?25.4f/(coarse?16:32):coarse?1f:.5f;
        static float FineMm()=>DisplayUnits.Imperial?25.4f/64:.1f;
        static float Snap(float mm){float step=StepMm(Precise);return Round3(Mathf.Round(mm/step)*step);}
        static float SnapSize(float mm)=>Mathf.Clamp(Snap(mm),.5f,2000f);
        static float SnapAngle(float degrees){float step=Precise?15:1;return Mathf.Round(degrees/step)*step;}
        static float Round2(float v)=>Mathf.Round(v*100f)/100f;
        static float Round3(float v)=>Mathf.Round(v*1000f)/1000f;
        static float Round4(float v)=>Mathf.Abs(v)<1e-4f?0:Mathf.Round(v*1e4f)/1e4f;

        // ---------- shape choice / bar ----------
        void ChooseKind(Kind kind)
        {
            if(_busy||_mode!=Mode.Shape&&_mode!=Mode.Edit)return;
            _lastKind=kind;
            if(_mode==Mode.Edit&&_hasShape&&kind!=Kind.Freehand&&kind!=_shapeKind)
            {
                // Convert, keeping the centre and the overall size.
                float size=_shapeKind==Kind.Rectangle?Mathf.Max(_w,_l):_shapeKind==Kind.Freehand?_shapeRadius*2:_d;size=Mathf.Max(.5f,Snap(size));
                var c=_centre;
                if(_shapeKind==Kind.Rectangle&&kind!=Kind.Rectangle)_d=size;
                else if(kind==Kind.Rectangle){_w=_shapeKind==Kind.Freehand?size:_d;_l=_w;_r=0;_rot=0;}
                else if(_shapeKind==Kind.Freehand)_d=size;
                _c=SnapPos(c);_kind=_shapeKind=kind;_trisDirty=true;Refresh();EditHint();
            }
            else if(kind!=_shapeKind||!_hasShape){_kind=kind;_hasShape=false;_mode=Mode.Shape;_trisDirty=true;Refresh();ShapeHint();}
            else _kind=kind; // the current (e.g. cleaned-up) shape's own kind: the next shape uses it too
            MarkButtons();
        }
        void EnsureBar(bool sweep)
        {
            if(_bar!=null&&_barSweep==sweep)return;
            if(_bar!=null){_bar.gameObject.SetActive(false);Destroy(_bar.gameObject);}
            _buttons.Clear();_barSweep=sweep;_bar=new GameObject(sweep?"Sweep tool bar":"Sketch tool bar").transform;_bar.SetParent(_ui,false);
            UI3D.Quad(_bar,new Vector3(0,-.008f,.003f),new Vector2(.34f,.16f),UI3D.PanelColor);
            const float y0=.035f,y1=-.03f;
            if(!sweep)
            {
                Tile("circle","Circle",-.13f,y0,UI3D.CreateTint,()=>ChooseKind(Kind.Circle));Tile("rectangle","Rect",-.065f,y0,UI3D.CreateTint,()=>ChooseKind(Kind.Rectangle));
                Tile("polygon","Polygon",0,y0,UI3D.CreateTint,()=>ChooseKind(Kind.Polygon));Tile("freehand","Free",.065f,y0,UI3D.CreateTint,()=>ChooseKind(Kind.Freehand));
                Tile("sweep","Path",.13f,y0,UI3D.CreateTint,()=>EnterSweep(false));
                Tile("sketch","Plane",-.13f,y1,UI3D.EditTint,RepickPlane);Tile("revolve","Revolve",-.065f,y1,UI3D.CreateTint,ToggleRevolve);Tile("loft","Loft",0,y1,UI3D.CreateTint,LoftButton);
                Tile("check","Done",.065f,y1,UI3D.RunTint,Commit);Tile("cancel","Cancel",.13f,y1,UI3D.DangerTint,End);
            }
            else
            {
                Tile("circle","Round",-.1f,y0,UI3D.CreateTint,()=>SetSweepProfile(false));Tile("rectangle","Flat",0,y0,UI3D.CreateTint,()=>SetSweepProfile(true));
                Tile("sketch","Sketch",.1f,y0,UI3D.EditTint,SweepToSketch);
                Tile("check","Done",-.05f,y1,UI3D.RunTint,Commit);Tile("cancel","Cancel",.05f,y1,UI3D.DangerTint,End);
            }
            _hint=UI3D.Label(_bar,new Vector3(0,-.075f,-.004f),"",5f,TextAnchor.MiddleCenter);
            _choice=null;
            if(!sweep)
            {
                _choice=new GameObject("Sketch cut choice").transform;_choice.SetParent(_bar,false);
                UI3D.Quad(_choice,new Vector3(0,.118f,.002f),new Vector2(.30f,.072f),UI3D.PanelColor);
                UI3D.Label(_choice,new Vector3(0,.138f,-.002f),"This cut now goes out of the face",5.5f,TextAnchor.MiddleCenter);
                var extrude=UI3D.Button(_choice,new Vector3(-.072f,.104f,-.003f),new Vector2(.13f,.03f),"Extrude",()=>ChooseFlip(true));extrude.gameObject.name="Sketch choice Extrude";
                var keep=UI3D.Button(_choice,new Vector3(.072f,.104f,-.003f),new Vector2(.13f,.03f),"Keep cut",()=>ChooseFlip(false));keep.gameObject.name="Sketch choice Keep cut";
                _choice.gameObject.SetActive(_flip==1);
            }
            BuildBarFooter();
        }
        /// <summary>The cut started into the face; once it is pulled back out, ask whether it becomes an extrusion or stays a
        /// cut that removes what it reaches beyond the face (owner: "I may want to cut away from a plane, just need to get all
        /// the way over to a neighboring feature"). Never switched automatically; Done waits for the answer.</summary>
        void CheckCutFlip()
        {
            bool applies=_target!=null&&_feat==Feat.Extrude&&_mode==Mode.Edit&&_hasShape;
            if(applies)
            {
                if(_intent==0&&Mathf.Abs(_depth)>=.05f)_intent=_depth<0?-1:1;
                if(_depth<-.04f&&_flip==1)_flip=0; // pushed back in before answering: an ordinary cut again
                if(_flip==0&&_intent<0&&_depth>.04f)
                {
                    _flip=1;Haptics.Pulse(.7f,.06f);
                    AppStatus.Set("The cut is now pulled out of the face · Extrude (add material) or Keep cut (remove what it reaches past the face)?");
                }
            }
            else if(_flip==1)_flip=0;
            if(_choice!=null)_choice.gameObject.SetActive(applies&&_flip==1);
        }
        void ChooseFlip(bool extrude)
        {
            if(_flip!=1)return;_flip=extrude?2:3;if(_choice!=null)_choice.gameObject.SetActive(false);Tick();_captionDirty=true;Refresh();
            AppStatus.Set(extrude?"Extrude · Done adds "+Mm(Mathf.Abs(_depth))+" out of the face"
                :"Keep cut · Done removes what the shape reaches up to "+Mm(Mathf.Abs(_depth))+" past the face (push it back in for an ordinary cut)");
        }
        bool CutLook=>_target!=null&&(_depth<0||_depth>0&&(_flip==1||_flip==3));
        void Tile(string glyph,string caption,float x,float y,Color tint,Action action)
        {_buttons[glyph]=UI3D.IconButton(_bar,new Vector3(x,y,-.004f),new Vector2(.058f,.058f),glyph,caption,action,tint);}
        void MarkButtons()
        {
            string selected=_barSweep?(_sweepRect?"rectangle":"circle"):_kind==Kind.Circle?"circle":_kind==Kind.Rectangle?"rectangle":_kind==Kind.Polygon?"polygon":"freehand";
            foreach(var entry in _buttons)entry.Value.SetSelected(entry.Key==selected||entry.Key=="revolve"&&_feat==Feat.Revolve||entry.Key=="loft"&&_feat==Feat.Loft);
        }
        /// <summary>Bar below the sketch (toward the viewer), carried with the plane or design space at a constant size.</summary>
        void LayoutBar(Transform frame,Vector3 anchor,float halfWorld)
        {
            BarAxes(anchor,out var right,out var up,out var toHead);
            // Beside the plane on the right, never in front of it (it blocked the part); where the user last put it if they moved it.
            var pos=_userBarSet?anchor+right*_userBar.x+up*_userBar.y+toHead*_userBar.z:anchor+right*(halfWorld+.2f)+toHead*.03f;
            _barFrame=frame;_barOffset=Quaternion.Inverse(frame.rotation)*(pos-frame.position);_bar.gameObject.SetActive(true);
        }
        static void BarAxes(Vector3 anchor,out Vector3 right,out Vector3 up,out Vector3 toHead)
        {
            var head=RigRefs.Head;toHead=head!=null?(head.position-anchor).normalized:Vector3.back;
            right=head!=null?Vector3.ProjectOnPlane(head.right,toHead):Vector3.zero;if(right.sqrMagnitude<1e-4f)right=Vector3.Cross(toHead,Vector3.up);
            if(right.sqrMagnitude<1e-4f)right=Vector3.right;right.Normalize();up=Vector3.Cross(toHead,right).normalized;if(Vector3.Dot(up,Vector3.up)<0)up=-up;
        }
        /// <summary>Cyan strip under the bar (drag to move it), Done, and - / + to fold the bar down to that strip.</summary>
        void BuildBarFooter()
        {
            _barBody.Clear();foreach(Transform child in _bar)if(_choice==null||child!=_choice)_barBody.Add(child.gameObject);
            var grip=new GameObject("Move sketch bar");grip.transform.SetParent(_bar,false);grip.transform.localPosition=new Vector3(-.055f,-.11f,-.004f);grip.layer=5;
            var box=grip.AddComponent<BoxCollider>();box.size=new Vector3(.2f,.045f,.02f);
            UI3D.Quad(grip.transform,Vector3.zero,new Vector2(.2f,.02f),new Color(.1f,.7f,.85f));
            grip.AddComponent<SketchBarHandle>().Tool=this;
            _barDone=UI3D.Button(_bar,new Vector3(.08f,-.11f,-.004f),new Vector2(.07f,.034f),"Done",Commit);_barDone.gameObject.name="Sketch bar Done";
            _barFold=UI3D.Button(_bar,new Vector3(.15f,-.11f,-.004f),new Vector2(.042f,.034f),"-",ToggleBar);_barFold.gameObject.name="Sketch bar minimise";
            _dimBtn=UI3D.Button(_bar,new Vector3(.086f,-.11f,-.004f),new Vector2(.08f,.034f),"Dimension",ToggleDim);_dimBtn.gameObject.name="Sketch Dimension";
            BuildDimMenu();
            ApplyBarFold();
        }
        void ToggleBar(){_barFolded=!_barFolded;ApplyBarFold();AppStatus.Set(_barFolded?"Sketch bar folded · + opens it · drag the cyan strip to move it":"Sketch bar open · - folds it · drag the cyan strip to move it");}
        void ApplyBarFold()
        {
            foreach(var go in _barBody)if(go!=null)go.SetActive(!_barFolded);
            if(_barDone!=null)_barDone.gameObject.SetActive(_barFolded);if(_barFold!=null)_barFold.Caption=_barFolded?"+":"-";
            if(_dimBtn!=null)_dimBtn.gameObject.SetActive(!_barFolded&&!_barSweep);if(_dimMenu!=null)_dimMenu.gameObject.SetActive(_dimMode&&!_barFolded);
        }
        /// <summary>The cyan strip dragged: the bar follows the ray, keeping its place beside the plane.</summary>
        internal void BarDragged(Vector3 stripAt,Transform strip)
        {
            if(_bar==null||_barFrame==null)return;_bar.position+=stripAt-strip.position;
            _barOffset=Quaternion.Inverse(_barFrame.rotation)*(_bar.position-_barFrame.position);
        }
        internal void BarDropped()
        {
            if(_bar==null)return;BarAxes(_root.position,out var right,out var up,out var toHead);var d=_bar.position-_root.position;
            _userBar=new Vector3(Vector3.Dot(d,right),Vector3.Dot(d,up),Vector3.Dot(d,toHead));_userBarSet=true;
            AppStatus.Set("Sketch bar moved · it opens there next time · - folds it");
        }
        void RepickPlane(){if(_busy)return;EnterPlane();if(_hasShape)AppStatus.Set("Aim the plane again · the shape moves with it");}
        void Hint(string text){if(_hint!=null)_hint.text=text;AppStatus.Set(text.Replace('\n',' '));}
        void ShapeHint()
        {
            string how=_kind==Kind.Circle?"Circle · trigger on the plane at the centre, drag out the size":_kind==Kind.Rectangle?"Rectangle · trigger at one corner, drag to the opposite corner":
                _kind==Kind.Polygon?"Polygon · trigger at the centre, drag to a corner":"Freehand · hold the trigger and draw one closed loop on the plane";
            if(_feat==Feat.Revolve)how+="\nRevolve · the violet line is the axis (drag its grip once the profile is drawn)";
            else if(_feat==Feat.Loft)how+=_sections.Count>0?"\nLoft section "+(_sections.Count+1)+" · Done builds from the sections so far":"\nLoft · draw the first profile, then press Loft to aim the next plane";
            Hint(how);
        }
        void EditHint()
        {
            if(_feat==Feat.Revolve)
            {
                Hint("Revolve · drag the violet axis grip sideways (snaps to the shape's edges and centre)\nthe angle chip sets the turn · amber grips resize · Done makes a new turned part");return;
            }
            if(_feat==Feat.Loft)
            {
                Hint("Loft section "+(_sections.Count+1)+" · amber grips resize · Loft stores it and aims the next plane"+(_sections.Count>0?"\nDone builds a new part through all "+(_sections.Count+1)+" sections":""));return;
            }
            Hint((_target!=null?"Pull the arrow or the shape out = add · push in = cut (snaps up to faces, through)":"Pull the arrow or the shape = new part height (snaps up to faces)")+
                 "\nAmber grips resize · hold L-trigger: sticky edge snap · tap an edge distance to hold it · stick 0.1 mm"+(_shapeKind==Kind.Polygon?" · stick up/down on it: sides":_shapeKind==Kind.Rectangle?" · stick up/down on it: corners":"")+" · Done");
        }

        // ---------- value chips (click = numpad) ----------
        void SizeChipClicked()
        {
            if(_busy)return;string unit=DisplayUnits.For("mm");
            void Ask(string title,float mm,Action<float> set)=>DimensionNumpad.Prompt(title,(float)DisplayUnits.Convert(mm,"mm",unit),unit,v=>{set((float)DisplayUnits.Convert(v,unit,"mm"));Enforce(true);_trisDirty=true;Refresh();});
            if(_mode==Mode.SweepEdit)
            {
                if(_sweepRect)Ask("Profile width",_sw,v=>{_sw=Mathf.Clamp(v,.5f,200);Ask("Profile height",_sh,h=>_sh=Mathf.Clamp(h,.5f,200));});
                else Ask("Profile diameter",_sd,v=>_sd=Mathf.Clamp(v,.5f,200));
                return;
            }
            if(_mode!=Mode.Edit)return;
            switch(_shapeKind)
            {
                case Kind.Circle:Ask("Circle diameter",_d,v=>_d=Mathf.Clamp(v,.5f,2000));break;
                case Kind.Rectangle:Ask("Rectangle width (sketch x)",_w,v=>{_w=Mathf.Clamp(v,.5f,2000);Ask("Rectangle length (sketch y)",_l,l=>_l=Mathf.Clamp(l,.5f,2000));});break;
                case Kind.Polygon:Ask("Polygon across corners",_d,v=>{_d=Mathf.Clamp(v,.5f,2000);DimensionNumpad.Prompt("Polygon sides",_sides,"count",n=>{_sides=Mathf.Clamp(Mathf.RoundToInt(n),3,24);_trisDirty=true;Refresh();});});break;
                default:AppStatus.Set("Freehand: drag the amber vertices · the stick nudges the one under the ray");break;
            }
        }
        void DepthChipClicked()
        {
            if(_busy||_mode!=Mode.Edit||_feat==Feat.Loft)return;
            if(_feat==Feat.Revolve)
            {
                DimensionNumpad.Prompt("Revolve angle (degrees, 360 = full turn)",_angle,"deg",v=>{_angle=Mathf.Clamp(Mathf.Round(v*10f)/10f,1,360);_captionDirty=true;Refresh();});
                return;
            }
            string unit=DisplayUnits.For("mm");
            DimensionNumpad.Prompt(_target!=null?"Depth (+ adds, - cuts)":"New part height",(float)DisplayUnits.Convert(_depth,"mm",unit),unit,
                v=>{_depth=Mathf.Clamp((float)DisplayUnits.Convert(v,unit,"mm"),-1000,1000);_upToLabel=null;_through=false;Refresh();});
        }
        string SizeText()
        {
            if(_mode==Mode.SweepDraw||_mode==Mode.SweepEdit)return _sweepRect?Mm(_sw)+" × "+Mm(_sh):"Ø "+Mm(_sd);
            switch(_shapeKind)
            {
                case Kind.Circle:return "Ø "+Mm(_d);
                case Kind.Rectangle:return Mm(_w)+" × "+Mm(_l)+(_r>.05f?" · r "+Mm(_r):"");
                case Kind.Polygon:return _sides+" sides · Ø "+Mm(_d);
                default:return _pts.Count+" points";
            }
        }
        string DepthText()
        {
            if(_feat==Feat.Revolve)return "Revolve "+_angle.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+"°";
            string upTo=_upToLabel!=null?" · "+_upToLabel:"";
            if(_target==null)return "Height "+Mm(Mathf.Abs(_depth))+upTo;
            if(_through&&(_depth<0||_flip==3))return _depth>0?"Cut through all beyond the face":"Cut through all";
            if(Mathf.Abs(_depth)<.05f)return "Pull out / push in";
            if(_depth>0&&_flip==1)return "+"+Mm(_depth)+" · Extrude or Keep cut?";
            if(_depth>0&&_flip==3)return "+"+Mm(_depth)+" cut beyond the face"+upTo;
            return (_depth>0?"+"+Mm(_depth)+" add":"-"+Mm(-_depth)+" cut")+upTo;
        }
        static string Mm(float v)=>UnitsUtil.Format(v,"mm");

        // ---------- visuals ----------
        void LateUpdate()
        {
            if(_mode==Mode.Off)return;
            bool sweep=_mode==Mode.SweepDraw||_mode==Mode.SweepEdit;
            float s=Scale;if(Mathf.Abs(s-_lastScale)>1e-5f){_lastScale=s;_planeHalf=0;_trisDirty=true;Refresh();}
            if(!sweep)
            {
                ResolveTarget();
                if(_mode==Mode.Plane&&!_busy)AimPlane();
                else if(_target!=null){var t=_target.transform;_root.SetPositionAndRotation(t.TransformPoint(_planeLocalPos),t.rotation*_planeLocalRot);}
            }
            else if(_mode==Mode.SweepEdit&&ParametricModel.Selected!=_sweepSel&&_drag==Drag.None)RefreshSweep();
            var head=RigRefs.Head;
            // Grips
            int count=_mode==Mode.Edit||_mode==Mode.SweepEdit?_grips.Count:0;
            while(_pool.Count<count){var g=Ball("Sketch grip",_mGrip);_pool.Add(g);_poolR.Add(g.GetComponent<MeshRenderer>());}
            if(count>0)UpdateGripWorld();
            for(int k=0;k<_pool.Count;k++)
            {
                bool on=k<count;if(_pool[k].gameObject.activeSelf!=on)_pool[k].gameObject.SetActive(on);if(!on)continue;
                var g=_grips[k];bool hot=k==_hover||(_drag==Drag.Grip||_drag==Drag.Depth)&&g.type==_dragType&&g.index==_dragIndex;
                float size=(g.type==G.Move?.75f:g.type==G.Vertex&&_shapeKind==Kind.Freehand&&!g.sweep?.6f:1f)*(hot?1.6f:1f)*.011f;
                _pool[k].position=_gripWorld[k];_pool[k].localScale=new Vector3(size,size,size);
                _poolR[k].sharedMaterial=hot?_mGripHot:g.type==G.Move?_mMove:g.type==G.Axis?_mAxis:g.type==G.Depth?(CutLook?_mDepthCut:_mDepthAdd):_mGrip;
            }
            // Up-to marks on the depth line while the depth is dragged (the one it sits on is larger)
            int marks=_drag==Drag.Depth?Mathf.Min(_upTo.Count,12):0;
            while(_marks.Count<marks)_marks.Add(Ball("Up to mark",_mMove));
            for(int k=0;k<_marks.Count;k++)
            {
                bool on=k<marks;if(_marks[k].gameObject.activeSelf!=on)_marks[k].gameObject.SetActive(on);if(!on)continue;
                bool at=_upToLabel!=null&&Mathf.Abs(_upTo[k].mm-_depth)<.01f;
                _marks[k].position=_root.TransformPoint(Local(_centre,_upTo[k].mm*.001f));_marks[k].localScale=Vector3.one*(at?.01f:.006f);
            }
            // Cursor: the snapped point on the plane, or the sweep pen tip
            bool cursor=false;
            if(!_overUi&&!_busy&&(_mode==Mode.Shape||_mode==Mode.Edit)&&_hover<0&&(_drag==Drag.None||_drag==Drag.Create||_drag==Drag.Freehand))
            {
                bool near=_drag==Drag.None?NearPlane():_near;
                if(PlanePoint(_lastRay,near,out var uv)&&Mathf.Abs(uv.x)<_planeHalf*1500f&&Mathf.Abs(uv.y)<_planeHalf*1500f)
                {_cursor.position=_root.TransformPoint(Local(_drag==Drag.Freehand?uv:SnapPos(uv),.0008f/s));cursor=true;}
            }
            else if(sweep&&RigRefs.IsXR&&RigRefs.RightHand!=null&&_hover<0&&_drag!=Drag.Grip){_cursor.position=SweepTip(_lastRay);cursor=true;}
            if(_cursor.gameObject.activeSelf!=cursor)_cursor.gameObject.SetActive(cursor);if(cursor)_cursor.localScale=Vector3.one*.006f;
            // Bar and value chips face the user
            if(_bar!=null&&_bar.gameObject.activeSelf&&_barFrame!=null){_bar.position=_barFrame.position+_barFrame.rotation*_barOffset;Face(_bar,head);}
            bool sizeOn=(_mode==Mode.Edit&&_hasShape||_mode==Mode.SweepEdit)&&_drag!=Drag.Depth,depthOn=_mode==Mode.Edit&&_hasShape&&_feat!=Feat.Loft&&_drag!=Drag.Grip; // revolve: the angle chip
            if(_sizeChip.gameObject.activeSelf!=sizeOn)_sizeChip.gameObject.SetActive(sizeOn);
            if(_depthChip.gameObject.activeSelf!=depthOn)_depthChip.gameObject.SetActive(depthOn);
            var up=head!=null?head.up:Vector3.up;var right=head!=null?head.right:Vector3.right;
            if(sizeOn)
            {
                Vector3 at;float radius;
                if(sweep){at=_path.Count>0?_sweepRoot.TransformPoint(_path[0]):_sweepRoot.position;radius=(_sweepRect?Mathf.Max(_sw,_sh):_sd)*.0005f*s;}
                else{at=_root.TransformPoint(Local(_centre,0));radius=_shapeRadius*.001f*s;}
                var toHead=head!=null?(head.position-at).normalized:Vector3.back;
                _sizeChip.transform.position=at-up*(radius+.03f)+toHead*.02f;Face(_sizeChip.transform,head);
            }
            if(depthOn){var knob=_root.TransformPoint(_feat==Feat.Revolve?AxisLocal():KnobLocal());_depthChip.transform.position=knob+right*.075f;Face(_depthChip.transform,head);}
            // Through all, under the depth number whenever the sketch cuts (owner: "for cuts, I should be able to set through all").
            bool thruOn=depthOn&&_feat==Feat.Extrude&&_target!=null&&(_depth<-.05f||_flip==3)&&_drag!=Drag.Depth;
            if(_thruBtn.gameObject.activeSelf!=thruOn)_thruBtn.gameObject.SetActive(thruOn);
            if(thruOn){_thruBtn.transform.position=_depthChip.transform.position-up*.032f;Face(_thruBtn.transform,head);if(_thruShown!=_through){_thruShown=_through;_thruBtn.SetSelected(_through);_thruBtn.Caption=_through?"Through all ✓":"Through all";}}
            bool captions=_captionDirty||_units!=DisplayUnits.Revision;
            if(captions) // strings only when a value or the unit system changed
            {_captionDirty=false;_units=DisplayUnits.Revision;_sizeChip.Caption=SizeText()+HoldSuffix();_depthChip.Caption=DepthText();}
            LateOffsets(head,up,right,captions);LateGuides();LateGlow(head);LateDim();
        }
        /// <summary>Distances from the face edges: a dimension line and a number per side (amber and "held" when held).</summary>
        void LateOffsets(Transform head,Vector3 up,Vector3 right,bool captions)
        {
            bool apply=OffsetsApply&&_drag!=Drag.Depth;float s=Scale,lift=.0007f/s;
            // Context, not clutter (owner: "labels for all of it were too dense"): a distance shows while its edge is pointed at or
            // dragged, all four while the shape moves, and a held one always.
            bool moving=_drag==Drag.Grip&&_dragType==G.Move||_drag==Drag.Create;
            int focus=_drag==Drag.Grip?-2:_hover;
            for(int k=0;k<4;k++)
            {
                bool on=apply&&(!float.IsNaN(_off[k])||moving||_centred[k/2]||SideFocused(k,focus));
                if(_offChip[k].gameObject.activeSelf!=on)_offChip[k].gameObject.SetActive(on);
                bool free=on&&!float.IsNaN(_off[k]);if(_offFree[k].gameObject.activeSelf!=free)_offFree[k].gameObject.SetActive(free);
                _offLine[k].enabled=on;_offEdge[k].enabled=on;if(!on)continue;
                bool alongU=k<2;float edge=_edgeRef[_offRef[k]],shape=k==0?_uLo:k==1?_uHi:k==2?_vLo:_vHi,across=alongU?(_vLo+_vHi)*.5f:(_uLo+_uHi)*.5f;
                Vector2 a=alongU?new Vector2(edge,across):new Vector2(across,edge),b=alongU?new Vector2(shape,across):new Vector2(across,shape);
                _offLine[k].positionCount=2;_offLine[k].SetPosition(0,Local(a,lift));_offLine[k].SetPosition(1,Local(b,lift));
                bool held=!float.IsNaN(_off[k]);_offLine[k].startColor=_offLine[k].endColor=held?new Color(1f,.74f,.3f,.95f):new Color(.6f,.88f,1f,.55f);
                // Which face edge the distance is from (owner: "it's not clear which edge i'm offsetting"): that edge lit in the same colour.
                {Seg(4+_offRef[k],out var f0,out var f1);_offEdge[k].positionCount=2;_offEdge[k].SetPosition(0,Local(f0,lift));_offEdge[k].SetPosition(1,Local(f1,lift));_offEdge[k].startColor=_offEdge[k].endColor=_offLine[k].startColor;}
                var at=_root.TransformPoint(Local((a+b)*.5f,lift));var toHead=head!=null?(head.position-at).normalized:Vector3.back;
                _offChip[k].transform.position=at+toHead*.015f+up*.014f;Face(_offChip[k].transform,head);
                if(free){_offFree[k].transform.position=_offChip[k].transform.position+right*.049f;Face(_offFree[k].transform,head);}
                if(captions||_drag!=Drag.None){string text=(held?"held ":_centred[k/2]?"= ":"")+Mm(held?_off[k]:Round3(OffsetNow(k)));if(_offChip[k].Caption!=text)_offChip[k].Caption=text;}
            }
        }
        /// <summary>The grip pointed at (index) or dragged (-2) works on side k: an edge grip of that side or a corner touching it.</summary>
        bool SideFocused(int side,int index)
        {
            G type;int at;
            if(index==-2){type=_dragType;at=_dragIndex;}else if(index>=0&&index<_grips.Count){type=_grips[index].type;at=_grips[index].index;}else return false;
            if(_shapeKind!=Kind.Rectangle)return type==G.Radius||type==G.Vertex;
            if(type==G.Edge)return side==(at==0?1:at==2?0:at==1?3:2);
            if(type==G.Corner){var q=Quadrant(at);return side==(q.x>0?1:0)||side==(q.y>0?3:2);}
            return false;
        }
        /// <summary>The face line a drag has snapped onto, drawn across the plane.</summary>
        void LateGuides()
        {
            float half=_planeHalf*1000f,lift=.0009f/Scale;
            for(int a=0;a<2;a++)
            {
                bool on=_drag!=Drag.None&&_guideOn[a]&&(_mode==Mode.Edit||_mode==Mode.Shape);_guide[a].enabled=on;if(!on)continue;
                float v=_guideAt[a];_guide[a].positionCount=2;
                _guide[a].SetPosition(0,Local(a==0?new Vector2(v,-half):new Vector2(-half,v),lift));_guide[a].SetPosition(1,Local(a==0?new Vector2(v,half):new Vector2(half,v),lift));
            }
        }
        /// <summary>While a sketch grip is dragged, the left trigger (the snap button) glows faintly with "Hold · snap";
        /// held, it glows bright and reads "Snap held".</summary>
        void LateGlow(Transform head)
        {
            var hand=RigRefs.LeftHand;
            bool on=hand!=null&&(_mode==Mode.Edit||_mode==Mode.Shape)&&_hasFace&&(_drag==Drag.Grip||_drag==Drag.Create);
            if(on&&_glow==null)
            {
                _mGlow=Mat(new Color(1f,.74f,.3f,.25f));
                _glow=new GameObject("Snap button glow").transform;
                var ball=Ball("Snap button glow ball",_mGlow);ball.SetParent(_glow,false);ball.localPosition=Vector3.zero;ball.localScale=Vector3.one*.024f;ball.gameObject.SetActive(true);
                _glowLabel=UI3D.Label(_glow,new Vector3(-.022f,.004f,0),"Hold · snap",4.5f,TextAnchor.MiddleRight,new Color(1f,.85f,.6f));
            }
            if(_glow==null)return;
            if(on&&_glow.parent!=hand){_glow.SetParent(hand,false);_glow.localPosition=new Vector3(0,-.015f,.035f);_glow.localRotation=Quaternion.identity;}
            if(_glow.gameObject.activeSelf!=on)_glow.gameObject.SetActive(on);if(!on)return;
            bool held=Sticky;
            _mGlow.color=new Color(1f,.74f,.3f,held?.55f:.16f+.08f*Mathf.Sin(Time.unscaledTime*4f));
            string text=held?"Snap held":"Hold · snap";if(_glowLabel.text!=text)_glowLabel.text=text;
            Face(_glowLabel.transform,head);
        }
        static void Face(Transform t,Transform head){if(head!=null)t.rotation=Quaternion.LookRotation(t.position-head.position,Vector3.up);}

        // ---------- sweep ----------
        void EnterSweep(bool fromOpen)
        {
            if(_busy)return;
            if(!fromOpen&&_hasShape&&(_shapeKind==Kind.Circle||_shapeKind==Kind.Rectangle))
            {
                // The sketched circle or rectangle becomes the swept profile.
                _sweepRect=_shapeKind==Kind.Rectangle;
                if(_sweepRect){_sw=Mathf.Clamp(_w,.5f,200);_sh=Mathf.Clamp(_l,.5f,200);}else _sd=Mathf.Clamp(_d,.5f,200);
            }
            ClearLoft();if(_feat==Feat.Loft)_feat=Feat.Extrude;_cleanupUntil=0;
            // The sweep joins the selected part (when the path starts on it): give back the selection the sketch hid.
            if(!fromOpen&&ParametricModel.Selected==null){if(_target!=null)_target.Select();else if(_restore!=null)_restore.Select();}
            _mode=Mode.SweepDraw;_drag=Drag.None;_hover=-1;_path.Clear();_target=null;_targetId=null;
            _root.gameObject.SetActive(false);_sweepRoot.gameObject.SetActive(true);_leftRay.enabled=false;
            EnsureBar(true);MarkButtons();
            var head=RigRefs.Head;var anchor=head!=null?head.position+head.forward*.42f-head.right*.16f-Vector3.up*.12f:_sweepRoot.position;
            LayoutBar(_sweepRoot,anchor,0);RefreshSweep();
            Hint("Hold the right trigger and draw the path with the controller · release to finish\nRound / Flat picks the profile · B cancels");
        }
        void SweepToSketch(){if(_busy)return;_path.Clear();_tube.enabled=_ring.enabled=false;_grips.Clear();EnterPlane();}
        void SetSweepProfile(bool rectangle){if(_busy)return;_sweepRect=rectangle;MarkButtons();RefreshSweep();}
        void SweepInput(Ray ray,bool held,bool down,int sx,int sy)
        {
            if(_drag==Drag.Path){if(held)RecordPath(ray,false);else{RecordPath(ray,true);_drag=Drag.None;FinishPath();}return;}
            if(_drag==Drag.Grip){if(!held){_drag=Drag.None;return;}int change=SweepGripTo(ray);if(change>0){if(change==2)Tick();RefreshSweep();}return;}
            _hover=_mode==Mode.SweepEdit?Pick(ray):-1;
            if(down)
            {
                if(_hover>=0)
                {
                    _dragType=_grips[_hover].type;_dragIndex=0;_near=NearGrip(_hover);_hover=-1;_sizeOffset=0;
                    float raw=SweepRaw(ray);if(!float.IsNaN(raw))_sizeOffset=SweepSize(_dragType)-raw;_drag=Drag.Grip;return;
                }
                StartPath(ray);return;
            }
            if(_mode!=Mode.SweepEdit||sx==0&&sy==0)return;
            if(_hover>=0){NudgeSweep(_grips[_hover].type,(sx!=0?sx:sy)*FineMm());return;}
            if(sy!=0)NudgeSweep(_sweepRect?G.SweepW:G.SweepD,sy*StepMm(false));
            else if(_sweepRect)NudgeSweep(G.SweepH,sx*StepMm(false));
        }
        Vector3 SweepTip(Ray ray)=>RigRefs.IsXR&&RigRefs.RightHand!=null?RigRefs.RightHand.position+RigRefs.RightHand.forward*.03f:ray.GetPoint(_pathDepth);
        void StartPath(Ray ray)
        {
            _path.Clear();_pathFull=false;_drag=Drag.Path;_mode=Mode.SweepDraw;_grips.Clear();_ring.enabled=false;
            if(!RigRefs.IsXR)_pathDepth=Physics.Raycast(ray,out var hit,6f)?hit.distance:.6f; // desktop: draw at the depth of what is under the mouse
            RecordPath(ray,true);
        }
        void RecordPath(Ray ray,bool force)
        {
            var world=SweepTip(ray);
            if(_path.Count>0){float gap=Vector3.Distance(world,_sweepRoot.TransformPoint(_path[_path.Count-1]));if(gap<(force?.0005f*Scale:.003f))return;} // >= 3 mm samples
            if(_path.Count>=400){if(!_pathFull){_pathFull=true;AppStatus.Set("Path limit reached (400 points) · release to finish");}return;}
            _path.Add(_sweepRoot.InverseTransformPoint(world));RefreshSweep();
        }
        void FinishPath()
        {
            float length=0;for(int k=1;k<_path.Count;k++)length+=Vector3.Distance(_path[k],_path[k-1]);
            if(_path.Count<2||length<.002f){_path.Clear();_mode=Mode.SweepDraw;RefreshSweep();AppStatus.Set("Draw a longer path (a few millimetres at least)");return;}
            _mode=Mode.SweepEdit;RefreshSweep();
            var lo=_sweepRoot.TransformPoint(_path[0]);var hi=lo;foreach(var p in _path){var w=_sweepRoot.TransformPoint(p);lo=Vector3.Min(lo,w);hi=Vector3.Max(hi,w);}
            LayoutBar(_sweepRoot,(lo+hi)*.5f,(hi-lo).magnitude*.5f);
            var join=JoinTarget(_sweepRoot.TransformPoint(_path[0]));
            Hint((join!=null?"Joins "+join.DisplayName:"Starts in free space · makes a new part")+" · "+_path.Count+" points, "+Mm(length*1000f)+
                 "\nDrag the amber grip or stick up/down to size the profile · trigger elsewhere redraws · Done");
        }
        /// <summary>The selected part, when the path starts on (or within 2 cm of) it.</summary>
        ParametricModel JoinTarget(Vector3 startWorld)
        {
            var m=ParametricModel.Selected;if(m==null)return null;var b=m.GetWorldBounds();b.Expand(.02f*Scale);return b.Contains(startWorld)?m:null;
        }
        void RefreshSweep()
        {
            int n=_path.Count;float s=Scale;
            _tube.enabled=n>=2;
            if(_tube.enabled)
            {
                Buffer(n);for(int k=0;k<n;k++)_lineBuf[k]=_path[k];_tube.positionCount=n;_tube.SetPositions(_lineBuf);
                _tube.widthMultiplier=Mathf.Max(.001f,(_sweepRect?_sw:_sd)*.001f*s);_tube.startColor=_tube.endColor=new Color(PathColor.r,PathColor.g,PathColor.b,.45f);
            }
            _grips.Clear();_ring.enabled=false;
            if(_mode==Mode.SweepEdit&&n>=2)
            {
                _sweepSel=ParametricModel.Selected;
                var p0=_sweepRoot.TransformPoint(_path[0]);int next=1;while(next<n-1&&Vector3.Distance(_path[next],_path[0])<.0005f)next++;
                _sweepT=(_sweepRoot.TransformPoint(_path[next])-p0).normalized;
                // Profile axes as the CAD kernel sets them (OCC's default x for the start tangent), in the frame the sweep is built in.
                var join=JoinTarget(p0);var frame=join!=null?join.transform:_sweepRoot;
                var tc=ToCad(frame.InverseTransformDirection(_sweepT).normalized);var xc=OccX(tc);var yc=Vector3.Cross(tc,xc);
                _sweepX=frame.TransformDirection(FromCad(xc)).normalized;_sweepY=frame.TransformDirection(FromCad(yc)).normalized;
                int m=_sweepRect?4:32;Buffer(m);
                for(int k=0;k<m;k++)
                {
                    Vector3 offset;
                    if(_sweepRect){var q=Quadrant(k);offset=(_sweepX*q.x*_sw+_sweepY*q.y*_sh)*.0005f*s;}
                    else{float a=k*Mathf.PI*2/m;offset=(_sweepX*Mathf.Cos(a)+_sweepY*Mathf.Sin(a))*_sd*.0005f*s;}
                    _lineBuf[k]=_sweepRoot.InverseTransformPoint(p0+offset);
                }
                _ring.positionCount=m;_ring.SetPositions(_lineBuf);_ring.startColor=_ring.endColor=Amber;_ring.enabled=true;
                if(_sweepRect)
                {
                    AddGrip(G.SweepW,0,_sweepRoot.InverseTransformPoint(p0+_sweepX*_sw*.0005f*s),true);
                    AddGrip(G.SweepH,0,_sweepRoot.InverseTransformPoint(p0+_sweepY*_sh*.0005f*s),true);
                }
                else AddGrip(G.SweepD,0,_sweepRoot.InverseTransformPoint(p0+_sweepX*_sd*.0005f*s),true);
            }
            _captionDirty=true;
        }
        float SweepSize(G type)=>type==G.SweepW?_sw:type==G.SweepH?_sh:_sd;
        /// <summary>Profile size (mm) the ray (or the touching controller) points at on the profile plane at the path start; NaN if none.</summary>
        float SweepRaw(Ray ray)
        {
            if(_path.Count<1)return float.NaN;
            var p0=_sweepRoot.TransformPoint(_path[0]);var plane=new UnityEngine.Plane(_sweepT,p0);Vector3 hit;
            if(_near&&RigRefs.RightHand!=null)hit=plane.ClosestPointOnPlane(RigRefs.RightHand.position);
            else{if(!plane.Raycast(ray,out float t))return float.NaN;hit=ray.GetPoint(t);}
            var offset=(hit-p0)/Scale*1000f;
            return _dragType==G.SweepW?Mathf.Abs(Vector3.Dot(offset,_sweepX))*2:_dragType==G.SweepH?Mathf.Abs(Vector3.Dot(offset,_sweepY))*2:offset.magnitude*2;
        }
        int SweepGripTo(Ray ray)
        {
            float raw=SweepRaw(ray);if(float.IsNaN(raw))return 0;
            float v=Mathf.Clamp(Snap(raw+_sizeOffset),.5f,200);if(v==SweepSize(_dragType))return 0;
            if(_dragType==G.SweepW)_sw=v;else if(_dragType==G.SweepH)_sh=v;else _sd=v;return 2;
        }
        void NudgeSweep(G type,float amount)
        {
            if(type==G.SweepW)_sw=Mathf.Clamp(Round3(_sw+amount),.5f,200);else if(type==G.SweepH)_sh=Mathf.Clamp(Round3(_sh+amount),.5f,200);else _sd=Mathf.Clamp(Round3(_sd+amount),.5f,200);
            Tick();RefreshSweep();
        }

        // ---------- commit ----------
        void Commit()
        {
            if(_busy)return;
            if(AssemblySystem.IsSimulating){AppStatus.Set("Pause physics before building CAD");return;}
            if(BackendClient.Instance==null){AppStatus.Set("Backend client unavailable");return;}
            // Clay takes sketched extrudes and cuts as exact features; turned, lofted and swept solids need a CAD part.
            bool shaped=_feat==Feat.Loft&&(_mode==Mode.Edit||_mode==Mode.Shape)||_feat==Feat.Revolve&&_mode==Mode.Edit||_mode==Mode.SweepEdit;
            if(shaped&&_target!=null&&Sculpt.SculptBody.IsClay(_target))
            {AppStatus.Set((_feat==Feat.Revolve?"Revolve":_feat==Feat.Loft?"Loft":"Sweep")+" can't merge into sculpted clay · sketch it off the clay to make a separate part, or use Extrude / Cut on the clay");return;}
            if(_feat==Feat.Loft&&(_mode==Mode.Edit||_mode==Mode.Shape))
            {
                string problem=LoftProblem();if(problem!=null){AppStatus.Set(problem);return;}
                _busy=true;_drag=Drag.None;BackendClient.Instance.StartCoroutine(CommitLoft(_session));
            }
            else if(_feat==Feat.Revolve&&_mode==Mode.Edit)
            {
                string problem=RevolveProfile(_profile,out _);if(problem!=null){AppStatus.Set(problem);return;}
                _busy=true;_drag=Drag.None;BackendClient.Instance.StartCoroutine(CommitRevolve(_session));
            }
            else if(_mode==Mode.Edit)
            {
                string problem=SketchProblem();if(problem!=null){AppStatus.Set(problem);return;}
                if(_flip==1){AppStatus.Set("The cut is pulled out of the face · choose Extrude or Keep cut first");Haptics.Pulse(.5f,.04f);return;}
                _busy=true;_drag=Drag.None;BackendClient.Instance.StartCoroutine(CommitSketch(_session)); // survives hidden panels
            }
            else if(_mode==Mode.SweepEdit){_busy=true;_drag=Drag.None;BackendClient.Instance.StartCoroutine(CommitSweep(_session));}
            else AppStatus.Set(_mode==Mode.SweepDraw?"Draw a path first":"Draw a shape first");
        }
        string SketchProblem()
        {
            if(!_hasShape)return "Draw a shape first";
            bool add=_target==null;
            if(Mathf.Abs(_depth)<(add?.2f:.05f))return add?"Pull the arrow (or the shape) to give the new part a height":"Pull the arrow (or the shape) out to add material, or push it in to cut";
            if(_shapeKind==Kind.Freehand&&(_pts.Count<3||Crosses(_pts)))return "The freehand outline must be one loop that does not cross itself";
            float limit=add?2000:500;
            if(_shapeKind==Kind.Rectangle?_w>limit||_l>limit:_shapeKind!=Kind.Freehand&&_d>limit)return "The shape is larger than the CAD limit of "+limit+" mm";
            if(_target!=null&&_target.IsLocked)return _target.DisplayName+" is locked · unlock it first";
            return null;
        }
        string ProfileName=>_shapeKind==Kind.Circle?"circle":_shapeKind==Kind.Rectangle?"rectangle":_shapeKind==Kind.Polygon?"polygon":"freehand";
        /// <summary>The profile's CAD x direction in the world: the sketch x, turned by the polygon's (or a cleaned-up
        /// rectangle's) rotation.</summary>
        Vector3 FrameX()
        {
            float degrees=_shapeKind==Kind.Polygon?_theta:_shapeKind==Kind.Rectangle?_rot:0;if(degrees==0)return _root.right;
            float a=degrees*Mathf.Deg2Rad;return (_root.right*Mathf.Cos(a)+_root.forward*Mathf.Sin(a)).normalized;
        }
        float[][] RelativePoints(){var r=new float[_pts.Count][];for(int k=0;k<_pts.Count;k++)r[k]=new[]{Round2(_pts[k].x-_centre.x),Round2(_pts[k].y-_centre.y)};return r;}
        IEnumerator CommitSketch(int session)
        {
            // Everything is measured now, in the part's own frame: moving the part while the kernel works changes nothing.
            var model=_target;var centre=_root.TransformPoint(Local(_centre,0));var n=_root.up;var x=FrameX();
            string profile=ProfileName;float depth=Round2(_depth);var kind=_shapeKind;string size=SizeText();bool cutOut=_flip==3&&depth>0;
            float? diameter=kind==Kind.Circle||kind==Kind.Polygon?Round2(_d):(float?)null;
            float? width=kind==Kind.Rectangle?Round2(_w):(float?)null,length=kind==Kind.Rectangle?Round2(_l):(float?)null,corner=kind==Kind.Rectangle?Round2(_r):(float?)null;
            int? sides=kind==Kind.Polygon?_sides:(int?)null;float[][] points=kind==Kind.Freehand?RelativePoints():null;
            ModelResponse result=null;string error=null;
            if(model!=null&&Sculpt.SculptBody.IsClay(model))
            {
                // Clay: the shape becomes an exact feature laid over the sculpt (stays crisp, sizes stay editable).
                AddToClay(model,depth,cutOut);
                if(session==_session){_busy=false;AfterCommit();}
                yield break;
            }
            if(model!=null)
            {
                float[] point=CadPoint(model.transform,centre),normal=CadDir(model.transform,n),xDir=CadDir(model.transform,x);
                if(!model.IsCurrent){Fail(session,"Wait for "+model.DisplayName+" to finish rebuilding, then press Done again");yield break;}
                if(!model.IsRemote)
                {
                    ParametricModel converted=null;yield return ToRemote(model,m=>converted=m);
                    if(converted==null){Fail(session,null);yield break;}
                    model=converted;if(session==_session&&_target==null){_target=converted;_targetId=converted.InstanceId;}
                }
                int revision=model.Revision;string name=model.DisplayName;bool add=depth>0&&!cutOut;
                AppStatus.Set((add?"Extruding ":"Cutting ")+Mm(Mathf.Abs(depth))+(add?" out of ":cutOut?" past the face of ":" into ")+name+"…");
                yield return ServiceClient.Call<ModelResponse>("POST","/cad/models/"+model.RemoteId+"/operations",new{operation="profile",profile,point_mm=point,normal,x_dir=xDir,extrude_mm=depth,cut=cutOut,through=_through&&(depth<0||cutOut),
                    diameter_mm=diameter,sides,width_mm=width,length_mm=length,corner_mm=corner,points_mm=points},r=>result=r,e=>error=e,180);
                if(session!=_session){AppStatus.Set("Sketch cancelled · "+name+" unchanged");yield break;}
                if(result==null){Fail(session,(add?"Extrusion":"Cut")+" refused: "+error+(add?" · the extrusion must start on a face of "+name:" · line the plane up on "+name+" so the cut reaches it"));yield break;}
                if(model==null||model.Revision!=revision){Fail(session,name+" changed while the kernel worked; nothing applied");yield break;}
                yield return BackendClient.Instance.ReplaceLocalWithCad(model,result,revision);
                var now=ParametricModel.Selected;if(now==null||now.RemoteId!=result.model_id){Fail(session,null);yield break;}
                AppStatus.Set((add?"Added ":"Cut ")+size+" × "+Mm(Mathf.Abs(depth))+(add?" on ":" into ")+name+" · aim at the next face, or B to finish");
            }
            else
            {
                // New part: CAD z (Unity local +y) along the plane normal and CAD x along the sketch x, base on the plane
                // (or the pulled distance behind it when pulled the other way).
                float height=Mathf.Abs(depth);var fx=x;var fy=Vector3.Cross(fx,n);
                var basePoint=depth>=0?centre:centre+n*(depth*.001f*Scale);var rotation=Quaternion.LookRotation(-fy,n);
                var space=WorkspaceState.Models;var localPos=space!=null?space.InverseTransformPoint(basePoint):basePoint;var localRot=space!=null?Quaternion.Inverse(space.rotation)*rotation:rotation;
                AppStatus.Set("Building a new "+size+" × "+Mm(height)+" part…");
                yield return ServiceClient.Call<ModelResponse>("POST","/cad/profiles",new{profile,diameter_mm=diameter,width_mm=width,length_mm=length,corner_mm=corner,sides,height_mm=Round2(height),points_mm=points},
                    r=>result=r,e=>error=e,180);
                if(session!=_session){AppStatus.Set("Sketch cancelled · no part made");yield break;}
                if(result==null){Fail(session,"New sketched part refused: "+error);yield break;}
                ParametricModel created=null;yield return BackendClient.Instance.SpawnRemoteModel(result,m=>created=m);
                if(created==null){Fail(session,null);yield break;}
                created.transform.localPosition=localPos;created.transform.localRotation=localRot;
                AppStatus.Set("New part "+created.DisplayName+" · "+size+" × "+Mm(height)+" · aim at the next face, or B to finish");
            }
            if(session==_session){_busy=false;AfterCommit();}
        }
        /// <summary>The sketched shape as an exact clay feature, in the part's own frame (metres).</summary>
        void AddToClay(ParametricModel model,float depthMm,bool cutOut)
        {
            var body=Sculpt.SculptBody.Of(model);if(body==null)return;var t=model.transform;
            var p=t.InverseTransformPoint(_root.TransformPoint(Local(_centre,0)));
            var n=t.InverseTransformDirection(_root.up);n/=Mathf.Max(1e-12f,n.magnitude);
            var u=Vector3.ProjectOnPlane(t.InverseTransformDirection(_root.right),n);u/=Mathf.Max(1e-12f,u.magnitude);var v=Vector3.Cross(n,u);
            float perMm=t.InverseTransformVector(_root.TransformVector(new Vector3(0,.001f,0))).magnitude;
            var feature=new Sculpt.ClayFeature{kind="profile",p=p,n=n,u=u,v=v,extrude=depthMm*perMm,cutOut=cutOut};
            Vector2 Uv(Vector2 mm){var q=t.InverseTransformPoint(_root.TransformPoint(Local(mm,0)))-p;return new Vector2(Vector3.Dot(q,u),Vector3.Dot(q,v));}
            if(_shapeKind==Kind.Circle){var c=Uv(_c);feature.circle=new[]{c.x,c.y,_d*.5f*perMm};}
            else foreach(var o in _outline){var q=Uv(o);feature.outline.Add(q.x);feature.outline.Add(q.y);}
            body.AddFeature(feature);
            AppStatus.Set((depthMm>0&&!cutOut?"Added ":"Cut ")+SizeText()+" × "+Mm(Mathf.Abs(depthMm))+(depthMm>0&&!cutOut?" on the clay":" into the clay")+" · exact, and editable from the Sculpt bar");
        }
        IEnumerator CommitSweep(int session)
        {
            int count=_path.Count;var start=_sweepRoot.TransformPoint(_path[0]);var model=JoinTarget(start);
            string profile=_sweepRect?"rectangle":"circle";
            float? diameter=_sweepRect?(float?)null:Round2(_sd),width=_sweepRect?Round2(_sw):(float?)null,height=_sweepRect?Round2(_sh):(float?)null;
            ModelResponse result=null;string error=null;var path=new float[count][];
            if(model!=null)
            {
                if(model.IsLocked){Fail(session,model.DisplayName+" is locked · unlock it, or deselect it to sweep a separate part");yield break;}
                if(!model.IsCurrent){Fail(session,"Wait for "+model.DisplayName+" to finish rebuilding, then press Done again");yield break;}
                for(int k=0;k<count;k++)path[k]=CadPoint(model.transform,_sweepRoot.TransformPoint(_path[k]));
                if(!model.IsRemote){ParametricModel converted=null;yield return ToRemote(model,m=>converted=m);if(converted==null){Fail(session,null);yield break;}model=converted;}
                int revision=model.Revision;string name=model.DisplayName;
                AppStatus.Set("Sweeping the path into "+name+"…");
                yield return ServiceClient.Call<ModelResponse>("POST","/cad/models/"+model.RemoteId+"/operations",new{operation="sweep",profile,diameter_mm=diameter,width_mm=width,height_mm=height,path_mm=path},
                    r=>result=r,e=>error=e,180);
                if(session!=_session){AppStatus.Set("Sweep cancelled · "+name+" unchanged");yield break;}
                if(result==null){Fail(session,"Sweep refused: "+error+" · start the path on "+name+"'s surface so the sweep joins it, or deselect "+name+" to make a separate swept part");yield break;}
                if(model==null||model.Revision!=revision){Fail(session,name+" changed while the kernel worked; nothing applied");yield break;}
                yield return BackendClient.Instance.ReplaceLocalWithCad(model,result,revision);
                var now=ParametricModel.Selected;if(now==null||now.RemoteId!=result.model_id){Fail(session,null);yield break;}
                AppStatus.Set("Swept "+SizeText()+" along the path into "+name+" · draw another, or B to finish");
            }
            else
            {
                // New part: its origin at the path start, axes those of the design space.
                var p0=_path[0];for(int k=0;k<count;k++){var c=ToCad(_path[k]-p0)*1000f;path[k]=new[]{Round2(c.x),Round2(c.y),Round2(c.z)};}
                AppStatus.Set("Building the swept part…");
                yield return ServiceClient.Call<ModelResponse>("POST","/cad/sweeps",new{path_mm=path,profile,diameter_mm=diameter,width_mm=width,height_mm=height},r=>result=r,e=>error=e,180);
                if(session!=_session){AppStatus.Set("Sweep cancelled · no part made");yield break;}
                if(result==null){Fail(session,"Sweep refused: "+error+" · draw a smoother path or use a thinner profile");yield break;}
                ParametricModel created=null;yield return BackendClient.Instance.SpawnRemoteModel(result,m=>created=m);
                if(created==null){Fail(session,null);yield break;}
                created.transform.localPosition=p0;created.transform.localRotation=Quaternion.identity;
                AppStatus.Set("New swept part "+created.DisplayName+" · draw another, or B to finish");
            }
            if(session==_session){_busy=false;AfterCommit();}
        }
        IEnumerator CommitRevolve(int session)
        {
            var profile=new List<Vector2>();string problem=RevolveProfile(profile,out int side);
            if(problem!=null){Fail(session,problem);yield break;}
            // New part frame: origin on the axis at sketch y 0, CAD X toward the profile (side × sketch x), CAD Z = -side × sketch y,
            // so CAD Y (Z × X) is the plane normal: the drawn profile lands where it was drawn and a part turn grows toward the viewer.
            var origin=_root.TransformPoint(Local(new Vector2(_axisU,0),0));var x=_root.right*side;var z=_root.forward*-side;
            var rotation=Quaternion.LookRotation(-Vector3.Cross(x,z),z);
            var space=WorkspaceState.Models;var localPos=space!=null?space.InverseTransformPoint(origin):origin;var localRot=space!=null?Quaternion.Inverse(space.rotation)*rotation:rotation;
            var points=new float[profile.Count][];for(int k=0;k<points.Length;k++)points[k]=new[]{Round2(profile[k].x),Round2(-side*profile[k].y)};
            float angle=Mathf.Clamp(Round2(_angle),1,360);string turn=angle.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+"°";
            AppStatus.Set("Turning the profile "+turn+" into a new part…");
            ModelResponse result=null;string error=null;
            yield return ServiceClient.Call<ModelResponse>("POST","/cad/revolves",new{points_mm=points,angle_deg=angle},r=>result=r,e=>error=e,180);
            if(session!=_session){AppStatus.Set("Sketch cancelled · no part made");yield break;}
            if(result==null){Fail(session,"Revolve refused: "+error+" · keep the profile to one side of the axis");yield break;}
            ParametricModel created=null;yield return BackendClient.Instance.SpawnRemoteModel(result,m=>created=m);
            if(created==null){Fail(session,null);yield break;}
            created.transform.localPosition=localPos;created.transform.localRotation=localRot;
            AppStatus.Set("New turned part "+created.DisplayName+" · "+turn+" · aim at the next face, or B to finish");
            if(session==_session){_busy=false;AfterCommit();}
        }
        /// <summary>Loft through the stored sections and the shape on the plane. Request frame (documented on the backend's
        /// LoftSection): the first section's plane, origin at its outline centre, CAD x = its sketch x, z = its normal, y = z × x
        /// (the sketch y). Each section gives its centre, normal and sketch x in that frame and its outline (mm) about its centre
        /// in its own sketch x / y; circles go as exact circles.</summary>
        IEnumerator CommitLoft(int session)
        {
            var all=new List<LoftSection>(_sections);if(LoftCurrent)all.Add(CaptureSection());
            var first=all[0];Vector3 fx=first.rot*Vector3.right,fy=first.rot*Vector3.forward,fz=first.rot*Vector3.up;
            var sections=new object[all.Count];
            for(int i=0;i<all.Count;i++)
            {
                var s=all[i];var d=(s.pos-first.pos)*1000f;var n=s.rot*Vector3.up;var x=s.rot*Vector3.right;
                var origin=new[]{Round2(Vector3.Dot(d,fx)),Round2(Vector3.Dot(d,fy)),Round2(Vector3.Dot(d,fz))};
                var normal=new[]{Round4(Vector3.Dot(n,fx)),Round4(Vector3.Dot(n,fy)),Round4(Vector3.Dot(n,fz))};
                var xDir=new[]{Round4(Vector3.Dot(x,fx)),Round4(Vector3.Dot(x,fy)),Round4(Vector3.Dot(x,fz))};
                if(s.circle)sections[i]=new{profile="circle",diameter_mm=Round2(s.diameter),origin_mm=origin,normal,x_dir=xDir};
                else
                {
                    var pts=new float[s.outline.Length][];for(int k=0;k<pts.Length;k++)pts[k]=new[]{Round2(s.outline[k].x),Round2(s.outline[k].y)};
                    sections[i]=new{profile="points",points_mm=pts,origin_mm=origin,normal,x_dir=xDir};
                }
            }
            // The part's CAD frame is the first section's plane: Unity part-local (-x, z, -y) is a half turn about the plane normal.
            var localPos=first.pos;var localRot=first.rot*Quaternion.LookRotation(Vector3.back,Vector3.up);
            AppStatus.Set("Lofting "+all.Count+" sections into a new part…");
            ModelResponse result=null;string error=null;
            yield return ServiceClient.Call<ModelResponse>("POST","/cad/lofts",new{sections,ruled=false},r=>result=r,e=>error=e,180);
            if(session!=_session){AppStatus.Set("Loft cancelled · no part made");yield break;}
            if(result==null){Fail(session,"Loft refused: "+error+" · space the planes apart and keep the sections facing the same way");yield break;}
            ParametricModel created=null;yield return BackendClient.Instance.SpawnRemoteModel(result,m=>created=m);
            if(created==null){Fail(session,null);yield break;}
            created.transform.localPosition=localPos;created.transform.localRotation=localRot;
            AppStatus.Set("New lofted part "+created.DisplayName+" through "+all.Count+" sections · aim at the next face, or B to finish");
            if(session==_session){_busy=false;AfterCommit();}
        }
        /// <summary>Local templates become exact solids first, the same way CadToolsPanel.ApplyRoutine converts them.</summary>
        static IEnumerator ToRemote(ParametricModel model,Action<ParametricModel> done)
        {
            if(model.IsRemote){done(model);yield break;}
            string body=LocalCadRequest.For(model);
            if(body==null){AppStatus.Set(model.DisplayName+" is a reference mesh · remodel it as CAD before sketching on it");done(null);yield break;}
            int revision=model.Revision;ModelResponse converted=null;AppStatus.Set("Converting "+model.DisplayName+" to an exact CAD solid…");
            using(var request=new UnityWebRequest(BackendClient.Instance.baseUrl+"/models/local","POST"))
            {
                request.uploadHandler=new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));request.downloadHandler=new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type","application/json");request.timeout=120;yield return request.SendWebRequest();
                if(request.result==UnityWebRequest.Result.Success)converted=JsonUtility.FromJson<ModelResponse>(request.downloadHandler.text);
                else AppStatus.Set("Solid conversion failed: "+BackendClient.ErrorText(request));
            }
            if(converted==null||model==null){done(null);yield break;}
            yield return BackendClient.Instance.ReplaceLocalWithCad(model,converted,revision);
            var result=ParametricModel.Selected;done(result!=null&&result.IsRemote&&result.RemoteId==converted.model_id?result:null);
        }
        void Fail(int session,string message){if(message!=null)AppStatus.Set(message);if(session==_session){_busy=false;Tick();}}
        /// <summary>After a build the tool stays open for the next layer: aim again (sketch) or draw again (sweep).</summary>
        void AfterCommit()
        {
            if(_fromFace)
            {
                var part=ParametricModel.Selected;Close(true);if(part!=null&&ParametricModel.Selected!=part)part.Select();
                if(AppStatus.Current.Contains(" · aim at the next face, or B to finish"))AppStatus.Set(AppStatus.Current.Replace(" · aim at the next face, or B to finish"," · click any face of it (new ones too) for the next feature"));
                return;
            }
            _restore=ParametricModel.Selected;_hasShape=false;_depth=0;_upToLabel=null;_through=false;_pts.Clear();_grips.Clear();_hover=-1;_cleanupUntil=0;_axisU=0;
            _intent=0;_flip=0;if(_choice!=null)_choice.gameObject.SetActive(false);
            if(_feat==Feat.Loft){_feat=Feat.Extrude;ClearLoft();} // a revolve stays armed for the next profile
            if(_mode==Mode.SweepEdit||_mode==Mode.SweepDraw){_path.Clear();_mode=Mode.SweepDraw;RefreshSweep();}
            else EnterPlane();
        }
        static float[] CadPoint(Transform t,Vector3 world){var c=ToCad(t.InverseTransformPoint(world))*1000f;return new[]{Round2(c.x),Round2(c.y),Round2(c.z)};}
        static float[] CadDir(Transform t,Vector3 world){var c=ToCad(t.InverseTransformDirection(world).normalized);return new[]{Round4(c.x),Round4(c.y),Round4(c.z)};}
        // glTF import maps CAD (x,y,z) to Unity local (-x,z,-y).
        static Vector3 ToCad(Vector3 local)=>new Vector3(-local.x,-local.z,local.y);
        static Vector3 FromCad(Vector3 cad)=>new Vector3(-cad.x,cad.z,-cad.y);
        /// <summary>OCCT's automatic x direction for a plane with normal v (gp_Ax2), which build123d uses for the sweep's start plane.</summary>
        static Vector3 OccX(Vector3 v)
        {
            float a=Mathf.Abs(v.x),b=Mathf.Abs(v.y),c=Mathf.Abs(v.z);Vector3 d;
            if(b<=a&&b<=c)d=a>c?new Vector3(-v.z,0,v.x):new Vector3(v.z,0,-v.x);
            else if(a<=b&&a<=c)d=b>c?new Vector3(0,-v.z,v.y):new Vector3(0,v.z,-v.y);
            else d=a>b?new Vector3(-v.y,v.x,0):new Vector3(v.y,-v.x,0);
            return d.normalized;
        }

        // ---------- haptics ----------
        /// <summary>Light tick on the tool hand for each snap increment (~20 ms).</summary>
        void Tick(){if(!RigRefs.IsXR)return;OVRInput.SetControllerVibration(1f,.2f,OVRInput.Controller.RTouch);_hapticOn=true;_hapticEnd=Time.unscaledTime+.02f;}
        void StopHaptic(){if(!_hapticOn)return;_hapticOn=false;if(RigRefs.IsXR)OVRInput.SetControllerVibration(0,0,OVRInput.Controller.RTouch);}

        // ---------- 2-D helpers (mm) ----------
        static float Cross2(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
        static float Area(IList<Vector2> p){float a=0;for(int k=0,j=p.Count-1;k<p.Count;j=k++)a+=Cross2(p[j],p[k]);return a*.5f;}
        static bool Inside(List<Vector2> p,Vector2 q)
        {
            bool inside=false;
            for(int k=0,j=p.Count-1;k<p.Count;j=k++)if((p[k].y>q.y)!=(p[j].y>q.y)&&q.x<(p[j].x-p[k].x)*(q.y-p[k].y)/(p[j].y-p[k].y)+p[k].x)inside=!inside;
            return inside;
        }
        static float SegmentDistance(Vector2 p,Vector2 a,Vector2 b)
        {
            var ab=b-a;float len=ab.sqrMagnitude;if(len<1e-9f)return (p-a).magnitude;
            float t=Mathf.Clamp01(Vector2.Dot(p-a,ab)/len);return (p-(a+ab*t)).magnitude;
        }
        static bool SegmentsCross(Vector2 a,Vector2 b,Vector2 c,Vector2 d)
        {
            float d1=Cross2(b-a,c-a),d2=Cross2(b-a,d-a),d3=Cross2(d-c,a-c),d4=Cross2(d-c,b-c);
            return (d1>0&&d2<0||d1<0&&d2>0)&&(d3>0&&d4<0||d3<0&&d4>0);
        }
        /// <summary>True when any two non-neighbouring edges of the closed loop cross.</summary>
        static bool Crosses(List<Vector2> p)
        {
            int n=p.Count;
            for(int k=0;k<n;k++)for(int j=k+2;j<n;j++){if(k==0&&j==n-1)continue;if(SegmentsCross(p[k],p[(k+1)%n],p[j],p[(j+1)%n]))return true;}
            return false;
        }
        /// <summary>Douglas-Peucker: drop points within <paramref name="tolerance"/> mm of the line through their neighbours.</summary>
        static void Simplify(List<Vector2> p,float tolerance)
        {
            int n=p.Count;if(n<4)return;var keep=new bool[n];keep[0]=keep[n-1]=true;var stack=new Stack<Vector2Int>();stack.Push(new Vector2Int(0,n-1));
            while(stack.Count>0)
            {
                var span=stack.Pop();float worst=0;int index=-1;
                for(int k=span.x+1;k<span.y;k++){float d=SegmentDistance(p[k],p[span.x],p[span.y]);if(d>worst){worst=d;index=k;}}
                if(index>=0&&worst>tolerance){keep[index]=true;stack.Push(new Vector2Int(span.x,index));stack.Push(new Vector2Int(index,span.y));}
            }
            int w=0;for(int k=0;k<n;k++)if(keep[k])p[w++]=p[k];p.RemoveRange(w,n-w);
        }
        /// <summary>Ear clipping for the freehand cap (outline indices, any winding).</summary>
        static void Triangulate(List<Vector2> p,List<int> tris)
        {
            int n=p.Count;if(n<3)return;var v=new int[n];bool ccw=Area(p)>0;for(int k=0;k<n;k++)v[k]=ccw?k:n-1-k;
            int nv=n,guard=2*nv;
            for(int m=nv-1;nv>2;)
            {
                if(guard--<=0)break; // not simple: keep what was cut
                int u=m;if(nv<=u)u=0;m=u+1;if(nv<=m)m=0;int w=m+1;if(nv<=w)w=0;
                if(!Ear(p,u,m,w,nv,v))continue;
                tris.Add(v[u]);tris.Add(v[m]);tris.Add(v[w]);for(int s=m,t=m+1;t<nv;s++,t++)v[s]=v[t];nv--;guard=2*nv;
            }
        }
        static bool Ear(List<Vector2> p,int u,int m,int w,int nv,int[] v)
        {
            var a=p[v[u]];var b=p[v[m]];var c=p[v[w]];if(Cross2(b-a,c-a)<=1e-6f)return false;
            for(int k=0;k<nv;k++)
            {
                if(k==u||k==m||k==w)continue;var q=p[v[k]];
                if(Cross2(b-a,q-a)>=0&&Cross2(c-b,q-b)>=0&&Cross2(a-c,q-c)>=0)return false;
            }
            return true;
        }
    }

    /// <summary>The cyan strip under the sketch bar: drag it to move the bar (like a palette's grip bar).</summary>
    public class SketchBarHandle : MonoBehaviour,IPointerDraggable
    {
        internal SketchTool Tool;Vector3 _normal,_origin;
        public void OnDragStart(Vector3 point){_normal=RigRefs.Head!=null?RigRefs.Head.forward:Vector3.forward;_origin=point;Tool?.BarDragged(point,transform);}
        public void OnDrag(Vector3 point,Ray ray){var plane=new Plane(_normal,_origin);Tool?.BarDragged(plane.Raycast(ray,out float t)?ray.GetPoint(t):point,transform);}
        public void OnDragEnd(){Tool?.BarDropped();}
    }
}
