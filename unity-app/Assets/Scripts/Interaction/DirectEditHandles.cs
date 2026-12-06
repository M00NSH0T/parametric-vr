using System;
using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    public class DirectEditHandles : MonoBehaviour
    {
        public static bool Enabled;
        ParametricModel _model;
        GameObject _root;
        int _revision=-1;
        sealed class Chip{public UIButton button;public ParameterDef parameter;public double shownValue=double.NaN;public string shownUnits;public bool focused;}
        readonly List<Chip> _chips=new List<Chip>();
        // Handles rebuild on every revision; share materials instead of leaking one per line/grip.
        static readonly Dictionary<Color,Material> LineMaterials=new Dictionary<Color,Material>();
        static readonly Dictionary<Color,Material> GripMaterials=new Dictionary<Color,Material>();
        static Material Cached(Dictionary<Color,Material> cache,Color color,string shader)
        {
            if(!cache.TryGetValue(color,out var material)||material==null){material=new Material(Shader.Find(shader)){color=color};cache[color]=material;}
            return material;
        }
        public static Vector3 ParameterAxis(string name)
        {
            if(name.EndsWith("_x"))return Vector3.left; // CAD x → glTFast local -x
            if(name.EndsWith("_y"))return Vector3.back; // CAD y → local -z
            if(name.Contains("width") || name.Contains("diameter") || name.Contains("radius") || name.Contains("across_flats")) return Vector3.right;
            if(name.Contains("depth") || name.Contains("length")) return Vector3.forward;
            return Vector3.up;
        }
        void LateUpdate()
        {
            var model=!AssemblySystem.IsSimulating ? ParametricModel.Selected : null;
            if(model!=_model || (model!=null && _revision!=model.Revision && !DirectDimensionHandle.Dragging&&!ThumbstickDimensionEditor.Adjusting))
            { if(_root!=null) Destroy(_root); _model=model; _revision=model==null?-1:model.Revision; Build(); }
            if(_root!=null && model!=null)
            { _root.SetActive(!DimensionNumpad.IsOpen);_root.transform.SetPositionAndRotation(model.transform.position,model.transform.rotation); _root.transform.localScale=model.transform.lossyScale; }
            foreach(var entry in _chips)if(entry.button!=null)
            {
                // Rebuild caption strings only when the value or unit system changes,
                // not every frame for every chip (GC spikes are visible in VR).
                if(entry.parameter.value!=entry.shownValue||entry.shownUnits!=DisplayUnits.LengthUnit)
                {
                    entry.button.Caption=entry.parameter.label+"\n"+UnitsUtil.Format(entry.parameter.value,entry.parameter.unit);
                    entry.shownValue=entry.parameter.value;entry.shownUnits=DisplayUnits.LengthUnit;
                }
                bool focused=DimensionInput.FocusedModel==model&&DimensionInput.FocusedParameter==entry.parameter.name;
                if(focused!=entry.focused){entry.button.SetSelected(focused);entry.focused=focused;}
                if(RigRefs.Head!=null)entry.button.transform.rotation=Quaternion.LookRotation(entry.button.transform.position-RigRefs.Head.position,RigRefs.Head.up);
            }
        }
        void Build()
        {
            _chips.Clear();if(_model==null) return;
            _root=new GameObject("Direct dimension controls");
            var mesh=_model.GeometryMesh(); if(mesh==null) return;
            var bounds=mesh.bounds;int index=0;
            // Annotate the source box, rather than the combined mirror bounds:
            // a linked copy does not change the source width/depth parameters.
            var width=_model.Params.Get("width")??_model.Params.Get("base_width");
            var depth=_model.Params.Get("depth")??_model.Params.Get("base_length");
            var height=_model.Params.Get("height")??_model.Params.Get("base_height");
            if(width!=null&&depth!=null&&height!=null)
            {var size=new Vector3(UnitsUtil.ToMeters(width.value,width.unit),UnitsUtil.ToMeters(height.value,height.unit),UnitsUtil.ToMeters(depth.value,depth.unit));bounds=new Bounds(new Vector3(0,size.y/2,0),size);}
            // Lines that would overlap (same axis, same measuring level) step outward
            // in lanes; a rim and a base diameter at different heights need none.
            var lanes=new Dictionary<(Vector3,int),int>();
            foreach(var parameter in _model.Params.parameters)
            {
                if(parameter.unit=="deg" || parameter.unit=="count" || index>=16 || !IsSpatial(parameter)) continue;
                var axis=parameter.name=="length"&&_model.Params.Get("pitch")!=null?Vector3.up:ParameterAxis(parameter.name);
                if(!Place(parameter,axis,bounds,out var start,out var end,out var offset,out double gain))continue;
                var key=(axis,axis==Vector3.up?0:Mathf.RoundToInt(start.y*200));
                lanes.TryGetValue(key,out int lane);lanes[key]=lane+1;
                bool elevated=axis!=Vector3.up&&start.y>bounds.min.y+.004f;
                offset+=(axis==Vector3.up?Vector3.left:elevated?Vector3.back:Vector3.down)*(lane*.022f);
                var center=(start+end)*.5f;
                Color color=axis==Vector3.right?UI3D.Accent:axis==Vector3.up?new Color(1,.72f,.25f):new Color(.68f,.60f,1);
                Line(start,start+offset,color);Line(end,end+offset,color);Line(start+offset,end+offset,color);
                var tick=axis==Vector3.up?Vector3.right*.004f:Vector3.up*.004f;
                Line(start+offset-tick,start+offset+tick,color);Line(end+offset-tick,end+offset+tick,color);
                // A grip on each end of a span (one for a radius or a feature position), so either
                // end can be grabbed and moved, or both at once with two hands.
                bool moveOnly=IsPosition(parameter.name),radius=parameter.name.Contains("radius");
                bool centred=gain>1.5||axis==Vector3.up&&mesh.bounds.min.y<-1e-4f&&Mathf.Abs(mesh.bounds.center.y)<.05f*Mathf.Max(mesh.bounds.extents.y,1e-4f);
                foreach(bool isEnd in moveOnly||radius?new[]{true}:new[]{false,true})
                {
                    var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    go.layer=5;
                    go.name=(isEnd?"Dimension grip end ":"Dimension grip start ")+parameter.name; go.transform.SetParent(_root.transform,false);
                    go.transform.localPosition=(isEnd?end:start)+offset;go.transform.localScale=Vector3.one*DirectDimensionHandle.Size;
                    go.GetComponent<Renderer>().sharedMaterial=Cached(GripMaterials,color,"Unlit/Color");
                    go.AddComponent<DirectDimensionHandle>().Init(_model,parameter,axis,Vector3.Dot(start,axis),Vector3.Dot(end,axis),isEnd,centred,moveOnly,radius);
                    var focus=go.AddComponent<DimensionFocusTarget>();focus.Model=_model;focus.Parameter=parameter.name;
                }
                var labelOffset=axis==Vector3.up?Vector3.left*.04f:axis==Vector3.forward?Vector3.right*.045f:new Vector3(0,-.025f,-.012f);
                if(IsInner(parameter.name))labelOffset=new Vector3(0,.034f,0); // clear of the opening it measures
                else if(elevated)labelOffset=axis==Vector3.forward?Vector3.right*.045f:new Vector3(-(Vector3.Distance(start,end)*.5f+.045f),0,0);
                var chip=UI3D.Button(_root.transform,center+offset+labelOffset,new Vector2(.067f,.026f),parameter.label,()=>DimensionInput.Open(_model,parameter.name));
                chip.gameObject.name="Dimension value "+parameter.name;_chips.Add(new Chip{button=chip,parameter=parameter});
                var chipFocus=chip.gameObject.AddComponent<DimensionFocusTarget>();chipFocus.Model=_model;chipFocus.Parameter=parameter.name;
                index++;
            }
        }
        static bool IsInner(string name)=>name.Contains("inner")||name.Contains("bore")||name.Contains("hole");
        /// <summary>Feature placements (CAD x / y offsets): the grip moves the feature rather than resizing a span.</summary>
        static bool IsPosition(string name)=>name.EndsWith("_x")||name.EndsWith("_y")||name.EndsWith("_z");
        void Update(){DirectDimensionHandle.Step();}
        /// <summary>
        /// Values with no single span on the part (gear module, thread pitch, wall,
        /// edge-feature sizes, mirror settings) stay on the numpad, voice, thumbstick
        /// and parameter panel instead of drawing a misleading line.
        /// </summary>
        static bool IsSpatial(ParameterDef p)
        {
            var n=p.name;
            return !(n=="module"||n.Contains("pitch")||n.Contains("wall")||n.Contains("fillet")||n.Contains("chamfer")||
                     n.Contains("clearance")||n.Contains("tolerance")||n.Contains("mirror")||n.Contains("angle"));
        }
        float Meters(string name,float fallback)
        {var p=_model.Params.Get(name);return p==null?fallback:(float)UnitsUtil.ToMeters(p.value,p.unit);}
        // Heights at which a diameter is measured, so a stem or rim reads at the stem or rim.
        float Level(string name,Bounds b)
        {
            float total=b.size.y,baseH=Mathf.Max(.003f,total*.02f);
            if(name.StartsWith("rim")||IsInner(name))return b.max.y;
            float stem=Mathf.Min(Meters("stem_height",total*.4f),total);
            if(name.StartsWith("stem"))return b.min.y+baseH+stem*.5f;
            if(name.StartsWith("bowl"))return b.min.y+baseH+stem+(total-baseH-stem)*.35f;
            return b.min.y;
        }
        /// <summary>
        /// Measurement line for one parameter, sized from the parameter's own value rather
        /// than the part's bounding box (an inner diameter showed the outer size before).
        /// </summary>
        bool Place(ParameterDef p,Vector3 axis,Bounds b,out Vector3 start,out Vector3 end,out Vector3 offset,out double gain)
        {
            float length=(float)UnitsUtil.ToMeters(p.value,p.unit);start=end=offset=Vector3.zero;gain=1;
            if(!(length>1e-5f))return false;string n=p.name;
            if(axis==Vector3.up)
            {
                float y0=b.min.y+(n=="stem_height"?Mathf.Max(.003f,b.size.y*.02f):0);
                start=new Vector3(b.min.x,y0,b.min.z);end=start+Vector3.up*length;offset=new Vector3(-.035f,0,-.025f);
                return true;
            }
            bool inner=IsInner(n);float y=Level(n,b);
            Vector3 c=axis==Vector3.forward?new Vector3(b.max.x,y,b.center.z):axis==Vector3.right&&!inner?new Vector3(b.center.x,y,b.min.z):new Vector3(b.center.x,y,b.center.z);
            // Diameters measured above the base (stem, bowl, rim) stand off toward the
            // viewer side rather than dropping below the part.
            bool elevated=y>b.min.y+.004f;
            offset=axis==Vector3.forward?new Vector3(.035f,elevated?0:-.025f,0):inner?new Vector3(0,.012f,0):elevated?new Vector3(0,0,-.03f):new Vector3(0,-.025f,-.025f);
            if(n.Contains("radius")){start=c;end=c+axis*length;return true;}
            start=c-axis*(length*.5f);end=c+axis*(length*.5f);
            // A dimension centered on the part origin grows at both ends, so the
            // grabbed end moves half the change: double the gain to keep it under the hand.
            gain=Mathf.Abs(Vector3.Dot(b.center,axis))<.05f*Mathf.Max(length*.5f,.0005f)?2:1;
            return true;
        }
        void Line(Vector3 a,Vector3 b,Color color)
        {
            var line=new GameObject("Dimension witness line").AddComponent<LineRenderer>();line.transform.SetParent(_root.transform,false);line.useWorldSpace=false;
            line.sharedMaterial=Cached(LineMaterials,Color.white,"Sprites/Default");line.startColor=line.endColor=color;line.startWidth=line.endWidth=.0007f;line.positionCount=2;line.SetPosition(0,a);line.SetPosition(1,b);
        }
        void OnDestroy() { if(_root!=null) Destroy(_root); }
    }

    /// <summary>
    /// Grip on one end of a dimension. Reach it with either controller and squeeze grip (or drag it
    /// with the trigger ray): that end follows the hand while the opposite end stays where it is, and
    /// holding both ends places both. Hand moves snap to whole display steps (1 mm, 1/16 in); the
    /// holding hand's stick adds fine steps (0.1 mm, 1/64 in). Typing a value is the fallback: click
    /// the value label to open the numpad.
    /// </summary>
    public class DirectDimensionHandle : MonoBehaviour, IPointerDraggable
    {
        public const float Size=.016f,Reach=.05f;
        static readonly List<DirectDimensionHandle> All=new List<DirectDimensionHandle>(),Held=new List<DirectDimensionHandle>();
        static readonly Dictionary<ParameterDef,double> Fine=new Dictionary<ParameterDef,double>();
        static Matrix4x4 _toWorld,_toBase;static ParametricModel _held;
        public static bool Dragging=>Held.Count>0;
        public ParametricModel Model{get;private set;}
        public ParameterDef Parameter{get;private set;}
        Vector3 _axis,_home,_pointer;Plane _plane;Transform _hand;OVRInput.Controller _controller;
        float _buildStart,_buildEnd,_s0,_e0,_grabOffset,_nextStep;double _buildValue,_v0;bool _isEnd,_centred,_moveOnly,_radius,_ray;

        /// <param name="start">Model-local coordinate of the span's start along <paramref name="axis"/>.</param>
        /// <param name="centred">The span grows at both ends (centred on the part origin) rather than from its start.</param>
        public void Init(ParametricModel model,ParameterDef parameter,Vector3 axis,float start,float end,bool isEnd,bool centred,bool moveOnly,bool radius)
        {
            Model=model;Parameter=parameter;_axis=axis;_buildStart=start;_buildEnd=end;_isEnd=isEnd;_centred=centred;_moveOnly=moveOnly;_radius=radius;
            _buildValue=parameter.value;_home=transform.localPosition;
        }
        void OnEnable(){All.Add(this);}
        void OnDisable(){All.Remove(this);_hand=null;_ray=false;if(Held.Remove(this))Rebase();}

        (float start,float end) Span(double value)
        {
            float length=(float)UnitsUtil.ToMeters(value,Parameter.unit);
            if(_centred&&!_radius){float mid=(_buildStart+_buildEnd)*.5f;return(mid-length*.5f,mid+length*.5f);}
            return(_buildStart,_buildStart+length);
        }
        float MoveCoordinate(double value)=>_buildEnd+(float)((value-_buildValue)*UnitsUtil.ToMeters(1,Parameter.unit));
        float Along(Vector3 world)=>Vector3.Dot(_toBase.MultiplyPoint3x4(world),_axis);
        float Target=>Along(_pointer)-_grabOffset;
        void Show(float coordinate){transform.localPosition=_home+_axis*(coordinate-(_isEnd?_buildEnd:_buildStart));}

        static DirectDimensionHandle Nearest(Vector3 point)
        {
            DirectDimensionHandle best=null;float distance=Reach;
            foreach(var h in All){if(Held.Contains(h))continue;float d=Vector3.Distance(h.transform.position,point);if(d<distance){best=h;distance=d;}}
            return best;
        }
        /// <summary>Grip pressed: take the nearest dimension grip within reach of this hand, if any.</summary>
        public static bool TryGrab(OVRInput.Controller controller,Transform hand)
        {
            var handle=hand==null?null:Nearest(hand.position);if(handle==null)return false;
            handle._hand=hand;handle._controller=controller;handle._ray=false;handle._pointer=hand.position;handle.Begin();
            return Held.Contains(handle);
        }
        public static void Release(OVRInput.Controller controller)
        {
            for(int i=Held.Count-1;i>=0;i--)if(Held[i]._hand!=null&&Held[i]._controller==controller){Held[i]._hand=null;Held.RemoveAt(i);Rebase();}
        }
        void Begin()
        {
            if(Model==null||Model.IsLocked||AssemblySystem.IsSimulating){_hand=null;_ray=false;AppStatus.Set("Pause physics and unlock the part before resizing it");return;}
            if(Held.Count>0&&_held!=Model){foreach(var h in Held){h._hand=null;h._ray=false;}Held.Clear();}
            if(Held.Count==0)WorkspaceHistory.Record();
            Held.Add(this);Rebase();DimensionInput.Focus(Model,Parameter.name);
            string unit=DisplayUnits.For(Parameter.unit);
            AppStatus.Set(Parameter.label+" · move the grip (snaps to "+StepText(CoarseStep(unit),unit)+") · stick up/down fine-tunes "+StepText(FineStep(unit),unit)+" · click the value to type it");
        }
        /// <summary>Re-reads the part and every held grip whenever a grip is taken or let go, so a second hand joins smoothly.</summary>
        static void Rebase()
        {
            if(Held.Count==0){_held=null;Fine.Clear();return;}
            _held=Held[0].Model;if(_held==null){Held.Clear();return;}
            _toWorld=_held.transform.localToWorldMatrix;_toBase=_held.transform.worldToLocalMatrix;Fine.Clear();
            foreach(var h in Held)
            {
                h._v0=h.Parameter.value;(h._s0,h._e0)=h.Span(h._v0);
                h._grabOffset=h.Along(h._pointer)-(h._moveOnly?h.MoveCoordinate(h._v0):h._isEnd?h._e0:h._s0);
                // Keep a typed or fine-tuned value that is off the snap grid until the hand moves it.
                string unit=DisplayUnits.For(h.Parameter.unit);double shown=DisplayUnits.Convert(h._v0,h.Parameter.unit,unit),step=CoarseStep(unit);
                Fine[h.Parameter]=shown-Math.Round(shown/step)*step;
            }
        }
        public static void Step()
        {
            Highlight();
            if(Held.Count==0)return;
            if(_held==null||_held.IsLocked||AssemblySystem.IsSimulating||DimensionNumpad.IsOpen){foreach(var h in Held){h._hand=null;h._ray=false;}Held.Clear();Rebase();return;}
            foreach(var h in Held)if(h._hand!=null)h._pointer=h._hand.position;
            FineTune();
            var shift=Vector3.zero;
            foreach(var parameter in Held.Select(h=>h.Parameter).Distinct().ToList())
            {
                var group=Held.Where(h=>h.Parameter==parameter).ToList();var first=group[0];
                double unit=UnitsUtil.ToMeters(1,parameter.unit);Fine.TryGetValue(parameter,out double fine);
                if(first._moveOnly)
                {
                    Apply(parameter,first._v0+(first.Target-first.MoveCoordinate(first._v0))/unit,fine);
                    first.Show(first.MoveCoordinate(parameter.value));continue;
                }
                var end=group.FirstOrDefault(h=>h._isEnd);var start=group.FirstOrDefault(h=>!h._isEnd);
                float s0=first._s0,e0=first._e0,sT=start!=null?start.Target:s0,eT=end!=null?end.Target:e0;
                Apply(parameter,(eT-sT)/unit,fine);
                var (sN,eN)=first.Span(parameter.value);
                // Move the part so the end that is not held stays where it was (both held: centre between the hands).
                float delta=first._radius?0:start!=null&&end!=null?(sT+eT-sN-eN)*.5f:end!=null?s0-sN:e0-eN;
                shift+=first._axis*delta;
                foreach(var h in All)if(h.Model==_held&&h.Parameter==parameter)h.Show(h._isEnd?eN:sN);
            }
            _held.transform.position=_toWorld.MultiplyPoint3x4(shift);
        }
        static void Apply(ParameterDef parameter,double value,double fine)
        {
            string unit=DisplayUnits.For(parameter.unit);double step=CoarseStep(unit);
            double shown=Math.Round(DisplayUnits.Convert(value,parameter.unit,unit)/step)*step+fine;
            double next=Math.Round(DisplayUnits.Convert(shown,unit,parameter.unit),9);
            if(Math.Abs(next-parameter.value)>1e-9){_held.SetParameter(parameter.name,next);ParametricVR.UI.Variables.Bind(_held,parameter.name,null);}
        }
        /// <summary>The holding hand's stick nudges that dimension in fine steps; a hand move then keeps the nudge.</summary>
        static void FineTune()
        {
            if(!RigRefs.IsXR)return;
            foreach(var h in Held)
            {
                if(h._hand==null&&!h._ray)continue;
                float y=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,h._controller).y;
                if(Mathf.Abs(y)<.55f){h._nextStep=0;continue;}
                if(Time.unscaledTime<h._nextStep)continue;
                h._nextStep=Time.unscaledTime+(h._nextStep==0?.35f:Mathf.Abs(y)>.9f?.08f:.18f);
                Fine.TryGetValue(h.Parameter,out double fine);Fine[h.Parameter]=Math.Round(fine+Math.Sign(y)*FineStep(DisplayUnits.For(h.Parameter.unit)),9);
            }
        }
        /// <summary>A grip within reach of a hand grows, so the user can see which one grip will take.</summary>
        static void Highlight()
        {
            DirectDimensionHandle left=null,right=null;
            if(RigRefs.IsXR){if(RigRefs.LeftHand!=null)left=Nearest(RigRefs.LeftHand.position);if(RigRefs.RightHand!=null)right=Nearest(RigRefs.RightHand.position);}
            foreach(var h in All)
            {
                float size=h==left||h==right||Held.Contains(h)?Size*1.7f:Size;
                if(Mathf.Abs(h.transform.localScale.x-size)>1e-6f)h.transform.localScale=Vector3.one*size;
            }
        }
        public static double CoarseStep(string unit)=>unit=="in"?1d/16:unit=="cm"?.1:unit=="m"?.001:1;
        public static double FineStep(string unit)=>unit=="in"?1d/64:unit=="cm"?.01:unit=="m"?.0001:.1;
        static string StepText(double step,string unit)=>unit=="in"?(step<.03?"1/64":"1/16")+" in":step.ToString("0.####",System.Globalization.CultureInfo.InvariantCulture)+" "+unit;

        // Trigger ray (or near trigger) drag: the same behaviour with the ray's point on a plane facing the user.
        public void OnDragStart(Vector3 point)
        {
            _hand=null;_ray=true;_controller=OVRInput.Controller.RTouch;
            _pointer=PointerManager.NearDragging&&RigRefs.RightHand!=null?RigRefs.RightHand.position:transform.position;
            _plane=new Plane(RigRefs.Head!=null?RigRefs.Head.forward:Vector3.forward,transform.position);
            Begin();
        }
        public void OnDrag(Vector3 point,Ray ray)
        {
            if(PointerManager.NearDragging&&RigRefs.RightHand!=null)_pointer=RigRefs.RightHand.position;
            else if(_plane.Raycast(ray,out float t))_pointer=ray.GetPoint(t);
        }
        public void OnDragEnd(){_ray=false;if(Held.Remove(this))Rebase();}
        /// <summary>Validation hook: take this grip at a world point, move it there, and step once.</summary>
        public void DragTo(Vector3 from,Vector3 to){OnDragStart(from);_pointer=from;Rebase();_pointer=to;Step();OnDragEnd();}
    }
}
