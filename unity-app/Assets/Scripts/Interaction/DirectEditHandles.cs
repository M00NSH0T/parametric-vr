using System;
using System.Collections.Generic;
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
                var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.layer=5;
                go.name="Push/pull "+parameter.name; go.transform.SetParent(_root.transform,false);
                go.transform.localPosition=end+offset;go.transform.localScale=Vector3.one*.012f;
                go.GetComponent<Renderer>().sharedMaterial=Cached(GripMaterials,color,"Unlit/Color");
                var handle=go.AddComponent<DirectDimensionHandle>(); handle.Init(_model,parameter,axis,gain);
                var focus=go.AddComponent<DimensionFocusTarget>();focus.Model=_model;focus.Parameter=parameter.name;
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

    public class DirectDimensionHandle : MonoBehaviour, IPointerDraggable
    {
        public static bool Dragging;
        ParametricModel _model; ParameterDef _parameter; Vector3 _axis,_start,_normal; double _value,_gain=1;
        /// <param name="gain">2 for a dimension centered on the part origin (both ends move).</param>
        public void Init(ParametricModel model,ParameterDef parameter,Vector3 axis,double gain=1) { _model=model;_parameter=parameter;_axis=axis;_gain=gain; }
        public void OnDragStart(Vector3 point)
        {
            WorkspaceHistory.Record(); Dragging=true; _value=_parameter.value;
            DimensionInput.Focus(_model,_parameter.name);
            _start=PointerManager.NearDragging && RigRefs.RightHand!=null ? RigRefs.RightHand.position : point;
            _normal=RigRefs.Head!=null ? RigRefs.Head.forward : Vector3.forward;
            AppStatus.Set("Push/pull "+_parameter.label+" in the part's own frame");
        }
        public void OnDrag(Vector3 point,Ray ray)
        {
            if(_model==null) return;
            if(PointerManager.NearDragging && RigRefs.RightHand!=null) point=RigRefs.RightHand.position;
            else { var plane=new Plane(_normal,_start); if(plane.Raycast(ray,out float distance)) point=ray.GetPoint(distance); }
            ApplyWorldDisplacement(point-_start);
        }
        public void ApplyWorldDisplacement(Vector3 displacement)
        {
            var delta=_model.transform.InverseTransformVector(displacement);
            double unit=UnitsUtil.ToMeters(1,_parameter.unit);
            _model.SetParameter(_parameter.name,_value+Vector3.Dot(delta,_axis)/unit*_gain);
        }
        public void OnDragEnd() { Dragging=false; }
        void OnDisable() { Dragging=false; }
    }
}
