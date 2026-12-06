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
        readonly List<(UIButton chip,ParameterDef parameter)> _chips=new List<(UIButton,ParameterDef)>();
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
            foreach(var entry in _chips)if(entry.chip!=null)
            {
                entry.chip.Caption=entry.parameter.label+"\n"+UnitsUtil.Format(entry.parameter.value,entry.parameter.unit);
                entry.chip.SetSelected(DimensionInput.FocusedModel==model&&DimensionInput.FocusedParameter==entry.parameter.name);
                if(RigRefs.Head!=null)entry.chip.transform.rotation=Quaternion.LookRotation(entry.chip.transform.position-RigRefs.Head.position,RigRefs.Head.up);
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
            foreach(var parameter in _model.Params.parameters)
            {
                if(parameter.unit=="deg" || parameter.unit=="count" || index>=16) continue;
                var axis=parameter.name=="length"&&_model.Params.Get("pitch")!=null?Vector3.up:ParameterAxis(parameter.name);
                var offset=axis==Vector3.right?new Vector3(0,-.025f,-.025f):axis==Vector3.forward?new Vector3(.035f,-.025f,0):new Vector3(-.035f,0,-.025f);
                // Place each measurement on an edge of the actual part, with
                // extension lines back to its surface and a pull grip at its end.
                Vector3 center=axis==Vector3.right?new Vector3(bounds.center.x,bounds.min.y,bounds.min.z):axis==Vector3.forward?new Vector3(bounds.max.x,bounds.min.y,bounds.center.z):new Vector3(bounds.min.x,bounds.center.y,bounds.min.z);
                float extent=Vector3.Dot(bounds.extents,axis);
                float lane=index/3*.025f;offset+=axis==Vector3.up?Vector3.left*lane:Vector3.down*lane;
                Vector3 start=center-axis*extent,end=center+axis*extent;
                Color color=axis==Vector3.right?UI3D.Accent:axis==Vector3.up?new Color(1,.72f,.25f):new Color(.68f,.60f,1);
                Line(start,start+offset,color);Line(end,end+offset,color);Line(start+offset,end+offset,color);
                var tick=axis==Vector3.up?Vector3.right*.004f:Vector3.up*.004f;
                Line(start+offset-tick,start+offset+tick,color);Line(end+offset-tick,end+offset+tick,color);
                var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.layer=5;
                go.name="Push/pull "+parameter.name; go.transform.SetParent(_root.transform,false);
                go.transform.localPosition=end+offset;go.transform.localScale=Vector3.one*.012f;
                go.GetComponent<Renderer>().material=new Material(Shader.Find("Unlit/Color")){color=color};
                var handle=go.AddComponent<DirectDimensionHandle>(); handle.Init(_model,parameter,axis);
                var focus=go.AddComponent<DimensionFocusTarget>();focus.Model=_model;focus.Parameter=parameter.name;
                var labelOffset=axis==Vector3.up?Vector3.left*.04f:axis==Vector3.forward?Vector3.right*.045f:new Vector3(0,-.025f,-.012f);
                var chip=UI3D.Button(_root.transform,center+offset+labelOffset,new Vector2(.067f,.026f),parameter.label,()=>DimensionInput.Open(_model,parameter.name));
                chip.gameObject.name="Dimension value "+parameter.name;_chips.Add((chip,parameter));
                var chipFocus=chip.gameObject.AddComponent<DimensionFocusTarget>();chipFocus.Model=_model;chipFocus.Parameter=parameter.name;
                index++;
            }
        }
        void Line(Vector3 a,Vector3 b,Color color)
        {
            var line=new GameObject("Dimension witness line").AddComponent<LineRenderer>();line.transform.SetParent(_root.transform,false);line.useWorldSpace=false;
            line.material=new Material(Shader.Find("Sprites/Default"));line.startColor=line.endColor=color;line.startWidth=line.endWidth=.0007f;line.positionCount=2;line.SetPosition(0,a);line.SetPosition(1,b);
        }
        void OnDestroy() { if(_root!=null) Destroy(_root); }
    }

    public class DirectDimensionHandle : MonoBehaviour, IPointerDraggable
    {
        public static bool Dragging;
        ParametricModel _model; ParameterDef _parameter; Vector3 _axis,_start,_normal; double _value;
        public void Init(ParametricModel model,ParameterDef parameter,Vector3 axis) { _model=model;_parameter=parameter;_axis=axis; }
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
            double gain=_parameter.name.Contains("diameter")?2:1;
            _model.SetParameter(_parameter.name,_value+Vector3.Dot(delta,_axis)/unit*gain);
        }
        public void OnDragEnd() { Dragging=false; }
        void OnDisable() { Dragging=false; }
    }
}
