using System.Collections.Generic;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Sculpt
{
    /// <summary>
    /// Sculpt mode (owner request 2026-12-06, "a sculpt feature, like in shapelab"): the brush sits at the right controller's tip
    /// (Shapelab, Medium, Substance 3D Modeler), or where the ray meets the clay when the tip is away from it and on desktop.
    /// Trigger sculpts; the right stick sets size (left / right) and strength (up / down); the left trigger inverts (Clay digs,
    /// Carve builds, Inflate shrinks); grip with the left hand still turns the part while sculpting. Live mirror reflects strokes
    /// across the part's centre planes; Symmetric lays an exact mirror feature. B (Esc) finishes.
    /// </summary>
    [DefaultExecutionOrder(-40)] // before PointerManager, so CapturesPointer is current when it reads the trigger
    public class SculptTool : MonoBehaviour
    {
        static SculptTool _i;
        public static bool Active=>_i!=null&&_i._body!=null;
        public static bool CapturesPointer=>Active&&_i._captures;
        public static SculptBody Body=>_i!=null?_i._body:null;
        public static Brush CurrentBrush=>_i!=null?_i._brush:Brush.Clay;
        public static int MirrorAxes=>_i!=null?_i._mirror:0;
        /// <summary>Brush radius in the part's millimetres.</summary>
        public static float RadiusMm=>_i!=null?_i._radius*1000f:0;

        SculptBody _body;Brush _brush=Brush.Clay;float _radius=.008f,_strength=.6f;int _mirror;
        bool _captures,_uiPress,_stroking,_invert;Vector3 _last;float _rayDepth,_nextNote;bool _sizeNote;
        Transform _ui,_bar,_ball;MeshRenderer _ballR;Material _mBall,_mPlane;TextMesh _hint;Vector3 _barAnchor;
        readonly Dictionary<string,UIButton> _buttons=new Dictionary<string,UIButton>();
        readonly GameObject[] _planes=new GameObject[3];
        ParametricModel _model;

        static SculptTool Ensure(){if(_i==null)_i=new GameObject("Sculpt tool").AddComponent<SculptTool>();return _i;}

        /// <summary>A fresh ball of clay where the spawn point is, ready to sculpt.</summary>
        public static ParametricModel NewClay(Vector3 position)
        {
            var model=ParametricModel.CreateLocal("sphere",position);if(model==null)return null;
            model.DisplayName="Clay";model.Select();Begin(model);return model;
        }
        /// <summary>Sculpt a part: the first time, its current shape becomes the clay's base (its CAD sizes still drive it).</summary>
        public static void Begin(ParametricModel model)
        {
            if(model==null){AppStatus.Set("Select a part to sculpt first");return;}
            if(AssemblySystem.IsSimulating){AppStatus.Set("Pause physics before sculpting");return;}
            if(model.IsLocked){AppStatus.Set(model.DisplayName+" is locked · unlock it first");return;}
            if(SketchTool.Active)SketchTool.End();
            CadToolsPanel.Instance?.CancelPlace();FeaturePick.ClearPicks();
            bool fresh=!SculptBody.IsClay(model);
            WorkspaceHistory.Record(); // one Undo after Done takes the whole sculpt session back
            var body=SculptBody.MakeClay(model);if(body==null)return;
            Ensure().Open(body,fresh);
        }
        public static void End(){if(Active){_i.Close();AppStatus.Set("Sculpt done · Undo takes the session back");}}
        public static void SetBrush(Brush brush){if(Active)_i.Choose(brush);}
        public static void ToggleMirror(int axisBit){if(Active)_i.Mirror(axisBit);}
        public static void Symmetric(){if(Active)_i.ToggleSymmetric();}

        void Awake()
        {
            _i=this;
            _mBall=new Material(Shader.Find("Sprites/Default")){color=new Color(.45f,1f,.6f,.22f)};
            _mPlane=new Material(Shader.Find("Sprites/Default")){color=new Color(.6f,.8f,1f,.08f)};
            _ui=new GameObject("Sculpt tool UI").transform;_ui.SetParent(transform,false);
            var ball=GameObject.CreatePrimitive(PrimitiveType.Sphere);ball.name="Sculpt brush";Destroy(ball.GetComponent<Collider>());
            ball.transform.SetParent(_ui,false);_ball=ball.transform;_ballR=ball.GetComponent<MeshRenderer>();_ballR.sharedMaterial=_mBall;
            _ballR.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;_ballR.receiveShadows=false;ball.SetActive(false);
            _ui.gameObject.SetActive(false);
        }
        void OnDestroy(){if(_i==this)_i=null;if(_mBall!=null)Destroy(_mBall);if(_mPlane!=null)Destroy(_mPlane);}

        void Open(SculptBody body,bool fresh)
        {
            if(_body!=null)Close();
            _body=body;_model=body.Model;_stroking=false;_uiPress=false;
            _body.SetLive(true);
            var size=_body.GridBounds.size;float longest=Mathf.Max(size.x,Mathf.Max(size.y,size.z))/1.5f;
            if(fresh||_radius<_body.Voxel*1.5f||_radius>longest*.4f)_radius=Mathf.Clamp(longest*.08f,_body.Voxel*1.5f,longest*.4f);
            if(ParametricModel.Selected!=null)ParametricModel.ClearSelection(); // the part's size grips would be in the way
            _ui.gameObject.SetActive(true);EnsureBar();LayoutBar();MarkButtons();RefreshPlanes();
            Hint((fresh?"Clay · ":"Sculpt · ")+(RigRefs.IsXR?"trigger sculpts at the controller tip (or where the ray meets the clay) · stick ←→ size, ↑↓ strength · left trigger inverts · B done"
                :"drag on the clay to sculpt · scroll size, [ ] strength · Shift inverts · Esc done"));
        }
        void Close()
        {
            if(_stroking){_body?.EndStroke();_stroking=false;}
            if(_body!=null)_body.SetLive(false);
            foreach(var p in _planes)if(p!=null)Destroy(p);
            _ui.gameObject.SetActive(false);_ball.gameObject.SetActive(false);_captures=false;
            var model=_model;_body=null;_model=null;
            if(model!=null&&ParametricModel.Selected==null)model.Select();
        }

        // ---------- per frame ----------
        void Update()
        {
            if(_body==null)return;
            if(_model==null||_body.Model==null||!_body.isActiveAndEnabled){_body=null;_model=null;_ui.gameObject.SetActive(false);_captures=false;return;}
            bool xr=RigRefs.IsXR&&RigRefs.RightHand!=null;
            Ray ray;bool held,down,up;
            if(xr)
            {
                var hand=RigRefs.RightHand;ray=new Ray(hand.position,hand.forward);
                held=OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.RTouch);
                down=OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.RTouch);
                up=OVRInput.GetUp(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.RTouch);
            }
            else
            {
                var cam=Camera.main;if(cam==null)return;ray=cam.ScreenPointToRay(Input.mousePosition);
                held=Input.GetMouseButton(0);down=Input.GetMouseButtonDown(0);up=Input.GetMouseButtonUp(0);
            }
            bool done=xr?OVRInput.GetDown(OVRInput.Button.Two,OVRInput.Controller.RTouch)&&!OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.LTouch):Input.GetKeyDown(KeyCode.Escape);
            if(done&&!_stroking){End();return;}
            bool overUi=!_stroking&&OverUi(ray);
            if(down)_uiPress=overUi;if(!held&&!down)_uiPress=false;
            _captures=!(overUi||_uiPress);
            Adjust(xr);
            if((_model.transform.position-_barAnchor).sqrMagnitude>.25f)LayoutBar(); // the part was carried away: bring the bar along
            bool has=BrushPoint(ray,xr,out var world);
            ShowBall(has&&_captures,world);
            if(!_captures){if(_stroking)EndStroke();return;}
            if(down&&has)BeginStroke(world,ray,xr);
            else if(held&&_stroking)ContinueStroke(world,ray,has,xr);
            if(_stroking&&(up||!held))EndStroke();
        }
        static bool OverUi(Ray ray)=>Physics.Raycast(ray,out var hit,4f)&&hit.collider.GetComponentInParent<UIButton>()!=null;
        /// <summary>The brush centre: the controller tip when it is at the clay, else where the ray first meets the clay.</summary>
        bool BrushPoint(Ray ray,bool xr,out Vector3 world)
        {
            var t=_body.transform;
            if(xr)
            {
                var hand=RigRefs.RightHand;var tip=hand.position+hand.forward*.05f;var local=t.InverseTransformPoint(tip);
                if(_body.GridBounds.Contains(local)&&_body.Eval(local)<_radius*3f){world=tip;return true;}
            }
            if(_stroking&&_brush==Brush.Move){world=ray.GetPoint(_rayDepth);return true;} // a drag keeps its depth
            if(_body.Raycast(t.InverseTransformPoint(ray.origin),t.InverseTransformVector(ray.direction),1e3f,out var hit)){world=t.TransformPoint(hit);return true;}
            world=default;return false;
        }
        void ShowBall(bool show,Vector3 world)
        {
            _ball.gameObject.SetActive(show);if(!show)return;
            _ball.position=world;_ball.localScale=Vector3.one*(2*_radius*_body.transform.lossyScale.x);
            var c=Colour(EffectiveBrush(_invert||Inverting()));c.a=_stroking?.32f:.2f;_mBall.color=c;
        }
        static Color Colour(Brush brush)=>brush==Brush.Clay?new Color(.45f,1f,.6f):brush==Brush.Carve?new Color(1f,.45f,.4f):brush==Brush.Smooth?new Color(.5f,.75f,1f)
            :brush==Brush.Move?new Color(1f,.8f,.35f):brush==Brush.Flatten?new Color(.85f,.85f,.9f):new Color(.8f,.6f,1f);
        static bool Inverting()=>RigRefs.IsXR?OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.LTouch):Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
        Brush EffectiveBrush(bool invert)=>!invert?_brush:_brush==Brush.Clay?Brush.Carve:_brush==Brush.Carve?Brush.Clay:_brush;
        /// <summary>Stick (or scroll and [ ]) changes brush size and strength.</summary>
        void Adjust(bool xr)
        {
            float grow=0,harder=0;
            if(xr)
            {
                if(ControllerToolbelt.QuickOpen)return;
                var a=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,OVRInput.Controller.RTouch);
                if(Mathf.Abs(a.x)>.25f)grow=a.x*Time.unscaledDeltaTime*1.2f;if(Mathf.Abs(a.y)>.25f)harder=a.y*Time.unscaledDeltaTime*.8f;
            }
            else
            {
                grow=Input.mouseScrollDelta.y*.08f;
                if(Input.GetKey(KeyCode.RightBracket))harder=Time.unscaledDeltaTime*.8f;else if(Input.GetKey(KeyCode.LeftBracket))harder=-Time.unscaledDeltaTime*.8f;
            }
            if(grow==0&&harder==0){if(_sizeNote&&Time.unscaledTime>_nextNote){_sizeNote=false;MarkButtons();}return;}
            var size=_body.GridBounds.size;float longest=Mathf.Max(size.x,Mathf.Max(size.y,size.z))/1.5f;
            _radius=Mathf.Clamp(_radius*Mathf.Exp(grow),_body.Voxel*1.5f,longest*.4f);_strength=Mathf.Clamp(_strength+harder,.05f,1f);
            if(Time.unscaledTime>_nextNote){_nextNote=Time.unscaledTime+.25f;_sizeNote=true;AppStatus.Set(Name(_brush)+" · size "+UnitsUtil.Format(_radius*2000f,"mm")+" · strength "+Mathf.RoundToInt(_strength*100)+"%");}
        }

        // ---------- strokes ----------
        void BeginStroke(Vector3 world,Ray ray,bool xr)
        {
            _invert=Inverting();var brush=EffectiveBrush(_invert);float strength=_brush==Brush.Inflate&&_invert?-_strength:_strength;
            _body.BeginStroke(brush,_radius,strength,_mirror);_stroking=true;
            _rayDepth=Vector3.Dot(world-ray.origin,ray.direction);
            _last=_body.transform.InverseTransformPoint(world);
            if(brush!=Brush.Move)_body.Stamp(_last,Vector3.zero);
            Haptics.Pulse(.25f,.02f);
        }
        void ContinueStroke(Vector3 world,Ray ray,bool has,bool xr)
        {
            if(!has)return;
            var local=_body.transform.InverseTransformPoint(world);var step=local-_last;float length=step.magnitude;
            if((Brush)BrushOfStroke()==Brush.Move)
            {
                if(length<_body.Voxel*.3f)return;
                _body.Stamp(_last,step);_last=local;return;
            }
            float spacing=Mathf.Max(_radius*.25f,_body.Voxel*.5f);
            if(length<spacing)
            {
                // HSET-38: Inflate keeps swelling while the trigger is held still (Shapelab, Nomad), about 20 stamps a second.
                if((Brush)BrushOfStroke()==Brush.Inflate&&Time.unscaledTime>=_nextHold){_nextHold=Time.unscaledTime+.05f;_body.Stamp(local,Vector3.zero);_last=local;}
                return;
            }
            _nextHold=Time.unscaledTime+.05f;
            // At most about 600k samples of brush work a frame: a big brush swept fast spaces its stamps out instead of stalling.
            float across=2*_radius/_body.Voxel+1;int cap=Mathf.Clamp((int)(600000f/(across*across*across)),1,64);
            int n=Mathf.FloorToInt(length/spacing);
            if(n>cap){for(int k=1;k<=cap;k++)_body.Stamp(_last+step*((float)k/cap),Vector3.zero);_last=local;}
            else{for(int k=1;k<=n;k++)_body.Stamp(_last+step*(k*spacing/length),Vector3.zero);_last+=step*(n*spacing/length);}
            if(xr&&Time.unscaledTime>_nextNote){_nextNote=Time.unscaledTime+.08f;OVRInput.SetControllerVibration(.3f,.08f,OVRInput.Controller.RTouch);}
        }
        int BrushOfStroke()=>(int)EffectiveBrush(_invert);
        float _nextHold;
        void EndStroke()
        {
            _stroking=false;_body.EndStroke();
            if(RigRefs.IsXR)OVRInput.SetControllerVibration(0,0,OVRInput.Controller.RTouch);
            MarkButtons();
        }

        // ---------- bar ----------
        void EnsureBar()
        {
            if(_bar!=null)return;
            _bar=new GameObject("Sculpt tool bar").transform;_bar.SetParent(_ui,false);
            UI3D.Quad(_bar,new Vector3(0,-.02f,.003f),new Vector2(.37f,.235f),UI3D.PanelColor);
            const float y0=.06f,y1=-.002f,y2=-.064f;float[] x={-.15f,-.09f,-.03f,.03f,.09f,.15f};
            Tile("clay","Clay",x[0],y0,UI3D.CreateTint,()=>Choose(Brush.Clay));Tile("carve","Carve",x[1],y0,UI3D.EditTint,()=>Choose(Brush.Carve));
            Tile("smooth","Smooth",x[2],y0,UI3D.ViewTint,()=>Choose(Brush.Smooth));Tile("drag","Move",x[3],y0,UI3D.EditTint,()=>Choose(Brush.Move));
            Tile("flatten","Flatten",x[4],y0,UI3D.ViewTint,()=>Choose(Brush.Flatten));Tile("inflate","Inflate",x[5],y0,UI3D.CreateTint,()=>Choose(Brush.Inflate));
            Tile("mirror","Mirror X",x[0],y1,UI3D.ViewTint,()=>Mirror(1),"mirror x");Tile("mirror","Mirror Y",x[1],y1,UI3D.ViewTint,()=>Mirror(2),"mirror y");
            Tile("mirror","Mirror Z",x[2],y1,UI3D.ViewTint,()=>Mirror(4),"mirror z");Tile("symmetric","Symmetric",x[3],y1,UI3D.EditTint,ToggleSymmetric);
            Tile("undo","Undo",x[4],y1,UI3D.ViewTint,UndoStroke);Tile("redo","Redo",x[5],y1,UI3D.ViewTint,RedoStroke);
            Tile("minus","Smaller",x[0],y2,UI3D.ViewTint,()=>Resize(1/1.25f));Tile("plus","Bigger",x[1],y2,UI3D.ViewTint,()=>Resize(1.25f));
            Tile("hole","Hole",x[2],y2,UI3D.EditTint,DrillHole);Tile("shell","Hollow",x[3],y2,UI3D.EditTint,HollowClay);
            Tile("sketch","Sketch",x[4],y2,UI3D.CreateTint,SketchOnClay);Tile("check","Done",x[5],y2,UI3D.RunTint,End);
            _hint=UI3D.Label(_bar,new Vector3(0,-.115f,-.004f),"",4.6f,TextAnchor.MiddleCenter);
        }
        void Tile(string glyph,string caption,float x,float y,Color tint,System.Action action,string key=null)
        {
            var b=UI3D.IconButton(_bar,new Vector3(x,y,-.004f),new Vector2(.055f,.055f),glyph,caption,action,tint);b.gameObject.name="Sculpt "+caption;_buttons[key??caption.ToLowerInvariant()]=b;
        }
        void MarkButtons()
        {
            foreach(var entry in _buttons)
            {
                bool on=entry.Key==Name(_brush).ToLowerInvariant()||entry.Key=="mirror x"&&(_mirror&1)!=0||entry.Key=="mirror y"&&(_mirror&2)!=0||entry.Key=="mirror z"&&(_mirror&4)!=0
                    ||entry.Key=="symmetric"&&_body!=null&&MirrorFeature()>=0;
                entry.Value.SetSelected(on);
            }
            if(_body!=null&&_hint!=null)_hint.text=Name(_brush)+" · size "+UnitsUtil.Format(_radius*2000f,"mm")+" · strength "+Mathf.RoundToInt(_strength*100)+"%"
                +(_mirror!=0?" · mirror "+((_mirror&1)!=0?"X":"")+((_mirror&2)!=0?"Y":"")+((_mirror&4)!=0?"Z":""):"")+" · "+_body.UndoCount+" strokes to undo";
        }
        /// <summary>Bar below the clay toward the viewer, facing them.</summary>
        void LayoutBar()
        {
            if(_model==null)return;var bounds=_model.GetWorldBounds();_barAnchor=_model.transform.position;
            var head=RigRefs.Head!=null?RigRefs.Head.position:bounds.center-Vector3.forward;
            var toHead=head-bounds.center;toHead.y=0;toHead=toHead.sqrMagnitude<1e-6f?Vector3.back:toHead.normalized;
            _bar.position=bounds.center+toHead*(bounds.extents.magnitude+.08f)+Vector3.down*(bounds.extents.y*.6f+.06f);
            _bar.rotation=Quaternion.LookRotation(_bar.position-head,Vector3.up);
        }
        static string Name(Brush brush)=>brush==Brush.Move?"Move":brush.ToString();
        void Hint(string text){AppStatus.Set(text);}
        void Choose(Brush brush){_brush=brush;MarkButtons();AppStatus.Set(Name(brush)+" brush · "+Help(brush));}
        static string Help(Brush brush)=>brush==Brush.Clay?"builds up clay (left trigger digs)":brush==Brush.Carve?"digs clay away (left trigger builds)":brush==Brush.Smooth?"softens bumps and edges"
            :brush==Brush.Move?"grabs and drags the clay":brush==Brush.Flatten?"presses the surface flat where the stroke starts":"swells the surface (left trigger shrinks it)";
        void Resize(float factor)
        {
            var size=_body.GridBounds.size;float longest=Mathf.Max(size.x,Mathf.Max(size.y,size.z))/1.5f;
            _radius=Mathf.Clamp(_radius*factor,_body.Voxel*1.5f,longest*.4f);MarkButtons();
        }
        void Mirror(int bit)
        {
            _mirror^=bit;RefreshPlanes();MarkButtons();
            AppStatus.Set(_mirror==0?"Live mirror off":"Live mirror across the part's centre: "+((_mirror&1)!=0?"X ":"")+((_mirror&2)!=0?"Y ":"")+((_mirror&4)!=0?"Z":""));
        }
        /// <summary>Faint planes where the live mirror reflects, in the part's frame.</summary>
        void RefreshPlanes()
        {
            for(int k=0;k<3;k++)
            {
                bool on=_body!=null&&(_mirror&(1<<k))!=0;
                if(!on){if(_planes[k]!=null){Destroy(_planes[k]);_planes[k]=null;}continue;}
                if(_planes[k]!=null)continue;
                var q=GameObject.CreatePrimitive(PrimitiveType.Quad);q.name="Sculpt mirror plane";Destroy(q.GetComponent<Collider>());
                q.GetComponent<MeshRenderer>().sharedMaterial=_mPlane;q.transform.SetParent(_body.transform,false);
                var size=_body.GridBounds.size;q.transform.localPosition=_body.Data.mirrorCentre;
                q.transform.localRotation=k==0?Quaternion.Euler(0,90,0):k==1?Quaternion.Euler(90,0,0):Quaternion.identity;
                q.transform.localScale=k==0?new Vector3(size.z,size.y,1):k==1?new Vector3(size.x,size.z,1):new Vector3(size.x,size.y,1);
                _planes[k]=q;
            }
        }
        int MirrorFeature(){var f=_body.Data.features;for(int i=f.Count-1;i>=0;i--)if(f[i].enabled&&f[i].kind=="mirror")return i;return -1;}
        /// <summary>Exact symmetry across the part's left-right centre plane (the first live mirror axis when one is on): the side
        /// toward the viewer's right is kept. Pressed again, it is removed.</summary>
        void ToggleSymmetric()
        {
            int existing=MirrorFeature();
            if(existing>=0){_body.RemoveFeature(existing);AppStatus.Set("Symmetry removed · the clay keeps its last shape on each side");MarkButtons();return;}
            int axis=(_mirror&1)!=0||_mirror==0?0:(_mirror&2)!=0?1:2;var n=axis==0?Vector3.right:axis==1?Vector3.up:Vector3.forward;
            // Keep the side nearer the viewer's right hand (or the top, or the front), whichever way the part faces.
            var head=RigRefs.Head!=null?RigRefs.Head:Camera.main!=null?Camera.main.transform:null;
            if(head!=null){var world=_body.transform.TransformDirection(n);var prefer=axis==0?head.right:axis==1?Vector3.up:-head.forward;if(Vector3.Dot(world,prefer)<0)n=-n;}
            _body.AddMirror(_body.Data.mirrorCentre,n);MarkButtons();
        }
        void UndoStroke(){if(_body.Undo())AppStatus.Set("Stroke undone");else AppStatus.Set("No strokes to undo in this session · Done, then Undo, takes back features");MarkButtons();}
        void RedoStroke(){if(_body.Redo())AppStatus.Set("Stroke redone");else AppStatus.Set("Nothing to redo");MarkButtons();}
        /// <summary>A precise hole: leave sculpting and place the hole with a trigger click (diameter and depth from the CAD
        /// tools' Holes page; both stay editable on the hole).</summary>
        void DrillHole()
        {
            var model=_model;End();if(model==null||CadToolsPanel.Instance==null)return;model.Select();CadToolsPanel.Instance.BeginPlace("hole");
        }
        void HollowClay(){var model=_model;End();if(model==null)return;model.Select();SelectionBar.HollowPart();}
        void SketchOnClay(){var model=_model;End();if(model==null)return;model.Select();SketchTool.Begin();AppStatus.Set("Aim the plane at the clay · Extrude or Cut a shape · it lands as an exact feature");}
    }
}
