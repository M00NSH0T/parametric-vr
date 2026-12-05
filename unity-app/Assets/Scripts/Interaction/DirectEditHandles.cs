using System;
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
        public static Vector3 ParameterAxis(string name)
        {
            if(name.EndsWith("_x") || name.Contains("width") || name.Contains("diameter") || name.Contains("across_flats")) return Vector3.right;
            if(name.EndsWith("_y") || name.Contains("depth") || name.Contains("length")) return Vector3.forward;
            return Vector3.up;
        }
        void LateUpdate()
        {
            var model=Enabled && !AssemblySystem.IsSimulating ? ParametricModel.Selected : null;
            if(model!=_model || (model!=null && _revision!=model.Revision && !DirectDimensionHandle.Dragging))
            { if(_root!=null) Destroy(_root); _model=model; _revision=model==null?-1:model.Revision; Build(); }
            if(_root!=null && model!=null)
            { _root.transform.SetPositionAndRotation(model.transform.position,model.transform.rotation); _root.transform.localScale=model.transform.lossyScale; }
        }
        void Build()
        {
            if(_model==null) return;
            _root=new GameObject("Direct dimension controls");
            var mesh=_model.GeometryMesh(); if(mesh==null) return;
            var bounds=mesh.bounds; int index=0;
            foreach(var parameter in _model.Params.parameters)
            {
                if(parameter.unit=="deg" || parameter.unit=="count" || index>=16) continue;
                var axis=ParameterAxis(parameter.name);
                var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.layer=5;
                go.name="Push/pull "+parameter.name; go.transform.SetParent(_root.transform,false);
                var offset=axis==Vector3.right ? Vector3.forward : Vector3.right;
                go.transform.localPosition=bounds.center+Vector3.Scale(bounds.extents+Vector3.one*.025f,axis)+offset*((index%4-1.5f)*.025f);
                go.transform.localScale=Vector3.one*.018f;
                go.GetComponent<Renderer>().material=new Material(Shader.Find("Standard")){color=new Color(1,.65f,.1f)};
                var handle=go.AddComponent<DirectDimensionHandle>(); handle.Init(_model,parameter,axis);
                var label=UI3D.Label(_root.transform,go.transform.localPosition+Vector3.up*.016f,
                    parameter.label+" "+UnitsUtil.Format(parameter.value,parameter.unit),4f);
                label.gameObject.name="Dimension label";
                index++;
            }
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
