using System;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>Geometry-relative surface gestures drive named CAD dimensions.</summary>
    public class FacePushPull : MonoBehaviour,IPointerDraggable
    {
        ParametricModel _model;ParameterDef _parameter;Vector3 _normal,_start,_pose,_planeNormal;
        double _value;float _depthOffset;
        // +1 on an outer cylindrical wall, -1 inside a bore/hole: there the surface
        // normal points toward the axis, so pulling along it must shrink the diameter.
        double _radialSign=1;
        public bool Begin(Vector3 point,Vector3 normal)
        {
            _model=GetComponent<ParametricModel>();if(_model.IsLocked||AssemblySystem.IsSimulating)return false;
            _normal=_model.transform.InverseTransformDirection(normal).normalized;
            _parameter=Choose(_model,_model.transform.InverseTransformPoint(point),_normal);
            if(_parameter==null){AppStatus.Set("This surface has no supported parametric dimension; use a dimension grip or materialize/edit the CAD definition");return false;}
            _radialSign=1;
            if(_parameter.name.Contains("diameter"))
            {
                var local=_model.transform.InverseTransformPoint(point);
                var radial=Vector3.ProjectOnPlane(local-AxisCenter(_model,_parameter,local),Vector3.up);
                if(radial.sqrMagnitude>1e-12f&&Vector3.Dot(radial,_normal)<0)_radialSign=-1;
            }
            _model.Select();WorkspaceHistory.Record();_value=_parameter.value;_pose=_model.transform.position;_depthOffset=0;
            UI.DimensionInput.Focus(_model,_parameter.name);
            _start=PointerManager.NearDragging&&RigRefs.RightHand!=null?RigRefs.RightHand.position:point;
            _planeNormal=RigRefs.Head!=null?RigRefs.Head.forward:Vector3.forward;
            AppStatus.Set("Push/pull "+_parameter.label+". Near: move controller; ray: drag or use thumbstick / mouse wheel for depth.");return true;
        }
        public static ParameterDef Choose(ParametricModel model,Vector3 point,Vector3 normal)
        {
            var p=model.Params;
            bool vertical=Mathf.Abs(normal.y)>.75f;
            if(vertical)return p.Get("height")??p.Get("base_height")??p.Get("thickness")??p.Get("total_height");
            var diameter=p.Get("diameter")??p.Get("outer_diameter");
            if(diameter!=null)
            {
                var inner=p.Get("inner_diameter");var center=model.GeometryMesh().bounds.center;
                float radial=Vector3.ProjectOnPlane(point-center,Vector3.up).magnitude;
                if(inner!=null&&Mathf.Abs(radial-UnitsUtil.ToMeters(inner.value,inner.unit)*.5f)<Mathf.Abs(radial-UnitsUtil.ToMeters(diameter.value,diameter.unit)*.5f))return inner;
                return diameter;
            }
            // Structured holes and bosses can be selected on their cylindrical walls.
            ParameterDef feature=null;float nearest=.008f;
            foreach(var dimension in p.parameters.Where(v=>v.name.StartsWith("feature_")&&v.name.EndsWith("_diameter")))
            {
                var prefix=dimension.name.Substring(0,dimension.name.Length-"diameter".Length);
                var center=new Vector3(-p.Meters(prefix+"x"),point.y,-p.Meters(prefix+"y"));
                float delta=Mathf.Abs(Vector3.Distance(point,center)-UnitsUtil.ToMeters(dimension.value,dimension.unit)*.5f);
                if(delta<nearest){nearest=delta;feature=dimension;}
            }
            if(feature!=null)return feature;
            if(Mathf.Abs(normal.x)>Mathf.Abs(normal.z))return p.Get("width")??p.Get("base_width")??p.Get("across_flats");
            return p.Get("depth")??p.Get("base_length")??p.Get("length");
        }
        /// <summary>Model-local point on the axis of the cylinder a diameter parameter describes.</summary>
        static Vector3 AxisCenter(ParametricModel model,ParameterDef parameter,Vector3 point)
        {
            if(parameter.name.StartsWith("feature_"))
            {
                var prefix=parameter.name.Substring(0,parameter.name.Length-"diameter".Length);
                return new Vector3(-model.Params.Meters(prefix+"x"),point.y,-model.Params.Meters(prefix+"y"));
            }
            var center=model.GeometryMesh().bounds.center;center.y=point.y;return center;
        }
        public void OnDragStart(Vector3 point){}
        public void OnDrag(Vector3 point,Ray ray)
        {
            if(_parameter==null||_model==null)return;
            if(PointerManager.NearDragging&&RigRefs.RightHand!=null)point=RigRefs.RightHand.position;
            else
            {
                var plane=new Plane(_planeNormal,_start);if(plane.Raycast(ray,out float t))point=ray.GetPoint(t);
                _depthOffset+=RigRefs.IsXR?OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,OVRInput.Controller.RTouch).y*Time.deltaTime*.04f:Input.mouseScrollDelta.y*.002f;
            }
            ApplyDisplacement(point-_start+_model.transform.TransformVector(_normal*_depthOffset));
        }
        public void ApplyDisplacement(Vector3 worldDelta)
        {
            var local=_model.transform.InverseTransformVector(worldDelta);
            double gain=_parameter.name.Contains("diameter")?2*_radialSign:1;
            double value=_value+Vector3.Dot(local,_normal)/UnitsUtil.ToMeters(1,_parameter.unit)*gain;
            _model.SetParameter(_parameter.name,value);
            // Centered width/depth edits preserve the opposing planar face.
            double meters=(_parameter.value-_value)*UnitsUtil.ToMeters(1,_parameter.unit);
            if(_parameter.name.Contains("width")||_parameter.name=="depth"||_parameter.name=="base_length")
                _model.transform.position=_pose+_model.transform.TransformVector(_normal*(float)meters*.5f);
            else if((_parameter.name=="height"||_parameter.name=="base_height")&&_normal.y<-.75f)
                _model.transform.position=_pose+_model.transform.TransformVector(_normal*(float)meters);
        }
        public void OnDragEnd(){_parameter=null;}
    }
}
