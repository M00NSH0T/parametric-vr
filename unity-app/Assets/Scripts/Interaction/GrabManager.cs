using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;
using System.Collections.Generic;
using System.Linq;

namespace ParametricVR.Interaction
{
    public class GrabManager : MonoBehaviour
    {
        Transform _left,_right;
        Vector3 _leftOffset,_rightOffset;
        Quaternion _leftRotation,_rightRotation;
        Vector3 _leftLast,_worldMid,_worldAxis;
        Quaternion _worldRotation;
        float _worldDistance;
        bool _navigating;
        Transform _desktop;
        float _depth;
        class Held {public Transform part;public Vector3 offset;public Quaternion rotation;}
        List<Held> _leftGroup=new List<Held>(),_rightGroup=new List<Held>();
        void Update(){if(RigRefs.IsXR) XR();else Desktop();}
        void XR()
        {
            if(RigRefs.LeftHand==null||RigRefs.RightHand==null)return;
            if(OVRInput.GetDown(OVRInput.Button.One,OVRInput.Controller.LTouch)){Clear();WorkspaceHistory.Undo();}
            if(OVRInput.GetDown(OVRInput.Button.Two,OVRInput.Controller.LTouch)){Clear();WorkspaceHistory.Redo();}
            if(OVRInput.GetDown(OVRInput.Button.Two,OVRInput.Controller.RTouch)&&(_left!=null||_right!=null)){Clear();WorkspaceHistory.Undo();}
            Hand(OVRInput.Controller.RTouch,RigRefs.RightHand,ref _right,ref _rightOffset,ref _rightRotation);
            Hand(OVRInput.Controller.LTouch,RigRefs.LeftHand,ref _left,ref _leftOffset,ref _leftRotation);
            bool leftGrip=OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.LTouch);
            bool rightGrip=OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.RTouch);
            if(leftGrip&&_left==null&&_right==null&&!DirectDimensionHandle.Dragging&&!AssemblySystem.IsSimulating)
            {
                var root=WorkspaceState.Models;
                if(!_navigating){_leftLast=RigRefs.LeftHand.position;_worldRotation=RigRefs.LeftHand.rotation;_worldDistance=0;_navigating=true;}
                if(rightGrip)
                {
                    // Two controllers: magnify about the midpoint and turn the view about
                    // the vertical, like ShapesXR's two-controller view rotation.
                    var mid=(RigRefs.LeftHand.position+RigRefs.RightHand.position)*.5f;
                    float distance=Vector3.Distance(RigRefs.LeftHand.position,RigRefs.RightHand.position);
                    var axis=Vector3.ProjectOnPlane(RigRefs.RightHand.position-RigRefs.LeftHand.position,Vector3.up);
                    if(_worldDistance>.02f)
                    {
                        float factor=Mathf.Clamp(distance/_worldDistance,.9f,1.1f);
                        float scale=Mathf.Clamp(root.localScale.x*factor,.05f,20f);factor=scale/root.localScale.x;
                        root.position=mid+(root.position-_worldMid)*factor;root.localScale=Vector3.one*scale;
                        var turn=Yaw(_worldAxis,axis);root.position=mid+turn*(root.position-mid);root.rotation=turn*root.rotation;
                    }
                    _worldDistance=distance;_worldMid=mid;_worldAxis=axis;
                }
                else
                {
                    // One controller: carry and turn the space about the vertical only.
                    // Full 3D hand rotation tilted the design space, which then had to be
                    // reset before gravity physics could run.
                    var rotation=Yaw(_worldRotation*Vector3.forward,RigRefs.LeftHand.rotation*Vector3.forward);
                    root.position=RigRefs.LeftHand.position+rotation*(root.position-_leftLast);
                    root.rotation=rotation*root.rotation;_worldDistance=0;
                }
                _leftLast=RigRefs.LeftHand.position;_worldRotation=RigRefs.LeftHand.rotation;
            }
            else _navigating=false;
        }
        /// <summary>Rotation about world up that turns one horizontal heading into another.</summary>
        static Quaternion Yaw(Vector3 from,Vector3 to)
        {
            from=Vector3.ProjectOnPlane(from,Vector3.up);to=Vector3.ProjectOnPlane(to,Vector3.up);
            if(from.sqrMagnitude<.0025f||to.sqrMagnitude<.0025f)return Quaternion.identity;
            return Quaternion.AngleAxis(Vector3.SignedAngle(from,to,Vector3.up),Vector3.up);
        }
        void Hand(OVRInput.Controller controller,Transform hand,ref Transform grabbed,ref Vector3 offset,ref Quaternion rotation)
        {
            if(OVRInput.GetDown(OVRInput.Button.PrimaryHandTrigger,controller)&&!DirectDimensionHandle.Dragging)
            {
                var model=Find(hand);
                // The offhand begins navigation only in empty nearby space.
                if(controller==OVRInput.Controller.LTouch&&model!=null&&Vector3.Distance(hand.position,model.GetWorldBounds().ClosestPoint(hand.position))>.10f)model=null;
                if(model!=null&&!model.IsLocked)
                {
                    var members=SpatialSelection.Members(model);
                    if(members.Any(m=>m.IsLocked)){AppStatus.Set("Unanchor grouped parts before moving this group");return;}
                    WorkspaceHistory.Record();model.Select();grabbed=model.transform;
                    offset=hand.InverseTransformPoint(grabbed.position);rotation=Quaternion.Inverse(hand.rotation)*grabbed.rotation;
                    var rb=grabbed.GetComponent<Rigidbody>();if(rb!=null&&!AssemblySystem.IsSimulating)rb.isKinematic=true;
                    var group=controller==OVRInput.Controller.LTouch?_leftGroup:_rightGroup;group.Clear();
                    foreach(var member in members)group.Add(new Held{part=member.transform,offset=hand.InverseTransformPoint(member.transform.position),rotation=Quaternion.Inverse(hand.rotation)*member.transform.rotation});
                }
            }
            if(grabbed!=null&&OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,controller))
            {
                if(!AssemblySystem.IsSimulating)
                {
                    var group=controller==OVRInput.Controller.LTouch?_leftGroup:_rightGroup;
                    foreach(var member in group)if(member.part!=null)member.part.SetPositionAndRotation(hand.TransformPoint(member.offset),hand.rotation*member.rotation);
                }
            }
            if(grabbed!=null&&OVRInput.GetUp(OVRInput.Button.PrimaryHandTrigger,controller))
            {var rb=grabbed.GetComponent<Rigidbody>();if(rb!=null&&AssemblySystem.IsSimulating)rb.isKinematic=false;grabbed=null;}
        }
        void FixedUpdate()
        {
            if(!AssemblySystem.IsSimulating)return;
            Drive(_left,RigRefs.LeftHand,_leftOffset,_leftRotation);
            Drive(_right,RigRefs.RightHand,_rightOffset,_rightRotation);
        }
        static void Drive(Transform grabbed,Transform hand,Vector3 offset,Quaternion rotation)
        {
            if(grabbed==null||hand==null)return;var body=grabbed.GetComponent<Rigidbody>();if(body==null||body.isKinematic)return;
            var force=(hand.TransformPoint(offset)-body.position)*180-body.linearVelocity*24;
            body.AddForce(Vector3.ClampMagnitude(force,50),ForceMode.Acceleration);
            var error=hand.rotation*rotation*Quaternion.Inverse(body.rotation);error.ToAngleAxis(out float angle,out var axis);
            if(angle>180)angle-=360;
            if(axis.sqrMagnitude>.001f)body.AddTorque(Vector3.ClampMagnitude(axis*(angle*Mathf.Deg2Rad*120)-body.angularVelocity*20,50),ForceMode.Acceleration);
        }
        static ParametricModel Find(Transform hand)
        {
            ParametricModel best=null;float distance=.10f;
            foreach(var model in FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
            {float d=Mathf.Sqrt(model.GetWorldBounds().SqrDistance(hand.position));if(d<distance){best=model;distance=d;}}
            if(best==null&&Physics.Raycast(hand.position,hand.forward,out var hit,6))best=hit.collider.GetComponentInParent<ParametricModel>();
            return best;
        }
        void Clear(){_left=null;_right=null;_desktop=null;_navigating=false;}
        void Desktop()
        {
            if(Input.GetKey(KeyCode.LeftControl)&&Input.GetKeyDown(KeyCode.Z)){Clear();WorkspaceHistory.Undo();}
            if(Input.GetKey(KeyCode.LeftControl)&&Input.GetKeyDown(KeyCode.Y)){Clear();WorkspaceHistory.Redo();}
            var camera=Camera.main;if(camera==null)return;
            var ray=camera.ScreenPointToRay(Input.mousePosition);
            if(Input.GetKeyDown(KeyCode.G)&&Physics.Raycast(ray,out var hit,10))
            {var model=hit.collider.GetComponentInParent<ParametricModel>();if(model!=null&&!model.IsLocked){WorkspaceHistory.Record();_desktop=model.transform;_depth=hit.distance;}}
            if(_desktop!=null&&Input.GetKey(KeyCode.G))_desktop.position=ray.GetPoint(_depth);else _desktop=null;
            if(Input.GetKeyDown(KeyCode.R))WorkspaceHistory.Record();
            if(Input.GetKey(KeyCode.R)&&ParametricModel.Selected!=null&&!ParametricModel.Selected.IsLocked)
                ParametricModel.Selected.transform.Rotate(Vector3.up,-Input.GetAxis("Mouse X")*4f,Space.World);
        }
    }
}
