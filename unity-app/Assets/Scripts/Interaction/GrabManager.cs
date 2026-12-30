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
        // Two-hand explode (survey V14): the second hand gripping the group the first hand holds waits (the first hand still
        // drives it, so a hand-over works); spreading the hands 4 cm starts the explode gesture.
        bool _pendingTwoHand,_secondLeft,_explodeGesture,_explodeEnded;float _explodeD0,_explodeA0;
        Transform _desktop;
        float _depth;
        class Held {public Transform part;public Vector3 offset;public Quaternion rotation;public Vector3 start;public Quaternion startRotation;}
        /// <summary>True while the right hand holds a part (its stick click then locks the move to an axis).</summary>
        public static bool RightHolding{get;private set;}
        // Move inference (survey S2, SketchUp's coloured axes): a held part whose travel since the
        // grab runs within 4° of a design axis snaps onto that axis line, drawn in the axis colour.
        // Clicking the right stick while holding locks the move to that axis with the orientation
        // frozen, until the stick is clicked again or the part is let go.
        int _lockAxis=-1;LineRenderer _inferLine;
        static readonly Color[] AxisColors={new Color(.95f,.3f,.3f),new Color(.35f,.85f,.35f),new Color(.35f,.55f,.98f)};
        List<Held> _leftGroup=new List<Held>(),_rightGroup=new List<Held>();
        void Update(){if(RigRefs.IsXR) XR();else Desktop();}
        void XR()
        {
            if(RigRefs.LeftHand==null||RigRefs.RightHand==null)return;
            if(OVRInput.GetDown(OVRInput.Button.One,OVRInput.Controller.LTouch)){Clear();WorkspaceHistory.Undo();}
            if(OVRInput.GetDown(OVRInput.Button.Two,OVRInput.Controller.LTouch)){Clear();WorkspaceHistory.Redo();}
            if(OVRInput.GetDown(OVRInput.Button.Two,OVRInput.Controller.RTouch)&&(_left!=null||_right!=null)){Clear();WorkspaceHistory.Undo();}
            Hand(OVRInput.Controller.RTouch,RigRefs.RightHand,ref _right,ref _rightOffset,ref _rightRotation);
            RightHolding=_right!=null;
            Hand(OVRInput.Controller.LTouch,RigRefs.LeftHand,ref _left,ref _leftOffset,ref _leftRotation);
            bool leftGrip=OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.LTouch);
            bool rightGrip=OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.RTouch);
            // Two-hand explode: both hands on one part or group, spread more than 4 cm: the assembly comes apart in proportion
            // (30 cm more = the Explode button's spread) and closes again as the hands come together; letting go keeps it.
            if(_pendingTwoHand&&_left!=null&&_right!=null&&!_explodeGesture&&!AssemblySystem.IsSimulating)
            {
                float spread=Vector3.Distance(RigRefs.LeftHand.position,RigRefs.RightHand.position)-_explodeD0;
                if((spread>.04f||ExplodeView.Exploded&&spread<-.04f)&&ExplodeView.BeginGesture())
                {
                    GrabContact.End(0);GrabContact.End(1);
                    _left=_right=null;_leftGroup.Clear();_rightGroup.Clear();RightHolding=false;HideInfer();_lockAxis=-1;Clearance.Track(null);
                    _pendingTwoHand=false;_explodeGesture=true;_explodeEnded=false;_explodeA0=ExplodeView.Amount;_explodeD0+=Mathf.Sign(spread)*.04f;
                    Haptics.Pulse(.5f,.05f,false);Haptics.Pulse(.5f,.05f,true);
                    AppStatus.Set("Pull apart to explode · push together to collapse · let go to keep it");
                }
            }
            if(_explodeGesture)
            {
                if(leftGrip&&rightGrip&&!_explodeEnded)ExplodeView.SetAmount(_explodeA0+(Vector3.Distance(RigRefs.LeftHand.position,RigRefs.RightHand.position)-_explodeD0)/.3f);
                else if(!_explodeEnded){_explodeEnded=true;ExplodeView.EndGesture();}
                if(!leftGrip&&!rightGrip)_explodeGesture=false;
            }
            if(leftGrip&&_left==null&&_right==null&&!_explodeGesture&&!DirectDimensionHandle.Dragging&&!ParametricVR.UI.FabricationStation.Held&&!SectionView.Held&&!FocusArea.Held&&!AssemblySystem.IsSimulating)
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
                        WorkspaceState.NoteLeavingFullSize();
                        float factor=Mathf.Clamp(distance/_worldDistance,.9f,1.1f);
                        float scale=Mathf.Clamp(root.localScale.x*factor,WorkspaceState.MinMagnification,WorkspaceState.MaxMagnification);
                        // Within 3 % of full size the view sits at exactly 1:1, so physics (which runs only at 1:1) is never
                        // blocked by a stray 1.01x.
                        if(Mathf.Abs(scale-1)<.03f)scale=1;
                        factor=scale/root.localScale.x;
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
            // A dimension grip or the printer's handle within reach takes the grip before the part does.
            if(OVRInput.GetUp(OVRInput.Button.PrimaryHandTrigger,controller)){DirectDimensionHandle.Release(controller);ParametricVR.UI.FabricationStation.Release(controller);SectionView.Release(controller);Gizmo.Release(controller);FocusArea.Release(controller);}
            if(OVRInput.GetDown(OVRInput.Button.PrimaryHandTrigger,controller)&&grabbed==null&&
               (!AssemblySystem.IsSimulating&&DirectDimensionHandle.TryGrab(controller,hand)||ParametricVR.UI.FabricationStation.TryGrab(controller,hand)||SectionView.TryGrab(controller,hand)||!AssemblySystem.IsSimulating&&Gizmo.TryGrab(controller,hand)||FocusArea.TryGrab(controller,hand)))return;
            if(OVRInput.GetDown(OVRInput.Button.PrimaryHandTrigger,controller)&&!DirectDimensionHandle.Dragging&&!ParametricVR.UI.FabricationStation.Held&&!SectionView.Held&&!Gizmo.Held&&!FocusArea.Held)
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
                    foreach(var member in members)group.Add(new Held{part=member.transform,offset=hand.InverseTransformPoint(member.transform.position),rotation=Quaternion.Inverse(hand.rotation)*member.transform.rotation,start=member.transform.position,startRotation=member.transform.rotation});
                    GrabContact.Begin(controller==OVRInput.Controller.LTouch?0:1,group.Select(g=>g.part));
                    Clearance.Track(members);if(controller==OVRInput.Controller.RTouch)_lockAxis=-1;
                    var otherHeld=controller==OVRInput.Controller.LTouch?_right:_left;var otherGroup=controller==OVRInput.Controller.LTouch?_rightGroup:_leftGroup;
                    var heldNow=grabbed;if(otherHeld!=null&&otherGroup.Any(g=>g.part==heldNow)){_pendingTwoHand=true;_secondLeft=controller==OVRInput.Controller.LTouch;_explodeD0=Vector3.Distance(RigRefs.LeftHand.position,RigRefs.RightHand.position);}
                }
            }
            if(grabbed!=null&&OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,controller))
            {
                if(!AssemblySystem.IsSimulating&&!(_pendingTwoHand&&_secondLeft==(controller==OVRInput.Controller.LTouch)))
                {
                    var group=controller==OVRInput.Controller.LTouch?_leftGroup:_rightGroup;
                    if(controller==OVRInput.Controller.RTouch&&group.Count>0)
                    {
                        float reel=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,controller).y;
                        if(Mathf.Abs(reel)>.3f)
                        {
                            float step=(Mathf.Abs(reel)-.3f)/.7f*Mathf.Sign(reel)*.6f*Time.deltaTime;
                            float nearest=group.Where(g=>g.part!=null).Min(g=>g.offset.z);
                            if(step<0)step=Mathf.Max(step,.05f-nearest);
                            if(Mathf.Abs(step)>1e-6f){foreach(var member in group)member.offset+=Vector3.forward*step;offset+=Vector3.forward*step;}
                        }
                    }
                    foreach(var member in group)if(member.part!=null)member.part.SetPositionAndRotation(hand.TransformPoint(member.offset),hand.rotation*member.rotation);
                    Infer(controller,group);
                    GrabContact.Resolve(controller==OVRInput.Controller.LTouch?0:1);
                }
            }
            if(grabbed!=null&&OVRInput.GetUp(OVRInput.Button.PrimaryHandTrigger,controller))
            {
                var rb=grabbed.GetComponent<Rigidbody>();if(rb!=null&&AssemblySystem.IsSimulating)rb.isKinematic=false;
                GrabContact.End(controller==OVRInput.Controller.LTouch?0:1);
                bool left=controller==OVRInput.Controller.LTouch;bool shared=_pendingTwoHand;_pendingTwoHand=false;
                // Both hands held the group: the other hand keeps it (no snapping yet). If this was the hand driving it, the
                // other takes over from where the group is now.
                if(shared&&_secondLeft!=left)
                {
                    var otherHand=left?RigRefs.RightHand:RigRefs.LeftHand;var keep=left?_rightGroup:_leftGroup;
                    foreach(var member in keep)if(member.part!=null){member.offset=otherHand.InverseTransformPoint(member.part.position);member.rotation=Quaternion.Inverse(otherHand.rotation)*member.part.rotation;}
                    var kept=left?_right:_left;
                    if(kept!=null){if(left){_rightOffset=otherHand.InverseTransformPoint(kept.position);_rightRotation=Quaternion.Inverse(otherHand.rotation)*kept.rotation;}
                    else{_leftOffset=otherHand.InverseTransformPoint(kept.position);_leftRotation=Quaternion.Inverse(otherHand.rotation)*kept.rotation;}}
                }
                if(!AssemblySystem.IsSimulating&&!shared){var released=grabbed.GetComponent<ParametricModel>();FastenTool.TryAutoFasten(released);if(!AssemblySystem.TrySnap(released,left))Clearance.TryFlush(released,left);ParametricVR.UI.FitCard.AfterRelease(released);}
                grabbed=null;HideInfer();if(!left)_lockAxis=-1;
                var still=left?_right:_left;var stillGroup=left?_rightGroup:_leftGroup;
                Clearance.Track(still!=null?stillGroup.Where(g=>g.part!=null).Select(g=>g.part.GetComponent<ParametricModel>()).Where(m=>m!=null).ToList():null);
            }
        }
        void Infer(OVRInput.Controller controller,List<Held> group)
        {
            var lead=group.FirstOrDefault(g=>g.part!=null);if(lead==null){HideInfer();return;}
            float scale=Mathf.Max(WorkspaceState.ViewScale,1e-4f);var travel=lead.part.position-lead.start;
            bool right=controller==OVRInput.Controller.RTouch;
            int nearest=0;float best=-1;
            for(int i=0;i<3;i++){float d=Mathf.Abs(Vector3.Dot(travel.normalized,Gizmo.Axis(i)));if(d>best){best=d;nearest=i;}}
            if(right&&OVRInput.GetDown(OVRInput.Button.PrimaryThumbstick,OVRInput.Controller.RTouch))
            {
                if(_lockAxis>=0){_lockAxis=-1;AppStatus.Set("Axis lock off");}
                else
                {
                    // With no travel yet, lock to the design axis the controller points along.
                    if(travel.magnitude<.003f*scale){best=-1;for(int i=0;i<3;i++){float d=Mathf.Abs(Vector3.Dot(RigRefs.RightHand.forward,Gizmo.Axis(i)));if(d>best){best=d;nearest=i;}}}
                    _lockAxis=nearest;AppStatus.Set("Move locked to "+"XYZ"[nearest]+" · click the stick again to free it");
                }
                Haptics.Pulse(.3f,.02f);
            }
            bool locked=right&&_lockAxis>=0;
            int axis=locked?_lockAxis:travel.magnitude>.01f*scale&&best>Mathf.Cos(4*Mathf.Deg2Rad)?nearest:-1;
            if(axis<0){HideInfer();return;}
            var a=Gizmo.Axis(axis);var along=a*Vector3.Dot(travel,a);
            foreach(var member in group)if(member.part!=null)
            {
                if(locked)member.part.SetPositionAndRotation(member.start+along,member.startRotation);
                else member.part.position+=along-travel;
            }
            if(_inferLine==null){_inferLine=new GameObject("Move inference").AddComponent<LineRenderer>();_inferLine.positionCount=2;_inferLine.useWorldSpace=true;_inferLine.widthMultiplier=.0015f;}
            _inferLine.sharedMaterial=ParametricVR.UI.UI3D.ColorMaterial(AxisColors[axis]);
            _inferLine.enabled=true;_inferLine.SetPosition(0,lead.start-a*.4f);_inferLine.SetPosition(1,lead.start+a*.4f);
        }
        void HideInfer(){if(_inferLine!=null)_inferLine.enabled=false;}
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
        void Clear(){_left=null;_right=null;_desktop=null;_navigating=false;_pendingTwoHand=false;}
        void Desktop()
        {
            if(Input.GetKey(KeyCode.LeftControl)&&Input.GetKeyDown(KeyCode.Z)){Clear();WorkspaceHistory.Undo();}
            if(Input.GetKey(KeyCode.LeftControl)&&Input.GetKeyDown(KeyCode.Y)){Clear();WorkspaceHistory.Redo();}
            var camera=Camera.main;if(camera==null)return;
            var ray=camera.ScreenPointToRay(Input.mousePosition);
            if(Input.GetKeyDown(KeyCode.G)&&Physics.Raycast(ray,out var hit,10))
            {var model=hit.collider.GetComponentInParent<ParametricModel>();if(model!=null&&!model.IsLocked){WorkspaceHistory.Record();_desktop=model.transform;_depth=hit.distance;GrabContact.Begin(2,new[]{_desktop});}}
            if(_desktop!=null&&Input.GetKey(KeyCode.G)){_desktop.position=ray.GetPoint(_depth);GrabContact.Resolve(2);}
            else if(_desktop!=null){GrabContact.End(2);var released=_desktop.GetComponent<ParametricModel>();FastenTool.TryAutoFasten(released);if(!AssemblySystem.TrySnap(released))Clearance.TryFlush(released);ParametricVR.UI.FitCard.AfterRelease(released);_desktop=null;}
            if(Input.GetKeyDown(KeyCode.R))WorkspaceHistory.Record();
            if(Input.GetKey(KeyCode.R)&&ParametricModel.Selected!=null&&!ParametricModel.Selected.IsLocked)
                ParametricModel.Selected.transform.Rotate(Vector3.up,-Input.GetAxis("Mouse X")*4f,Space.World);
        }
    }
}
