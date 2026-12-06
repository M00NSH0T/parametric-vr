using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Gizmo on demand (survey V15 ShapesXR/Maquette gizmo, S5 Rhino gumball): three arrows along
    /// the design-space axes and three turning knobs around the selected part. Take an arrow with
    /// grip and move the hand: the part slides along that axis in 1 mm steps (10 mm with the left
    /// trigger held). Take a knob and swing it: the part turns about that axis through its centre
    /// in 15° steps (5° with the left trigger). The readout shows the move; X undoes it.
    /// </summary>
    public class Gizmo : MonoBehaviour
    {
        public static Gizmo Instance { get; private set; }
        public static bool Active=>Instance!=null&&Instance._on;
        public static bool Held=>Instance!=null&&Instance._hand!=null;
        bool _on;ParametricModel _model;
        readonly List<(Transform handle,int axis,bool turn)> _handles=new List<(Transform,int,bool)>();
        TextMesh _readout;
        // drag state
        Transform _hand;OVRInput.Controller _controller;int _axis;bool _turn;Vector3 _hand0,_centre;
        readonly List<(Transform part,Vector3 position,Quaternion rotation)> _start=new List<(Transform,Vector3,Quaternion)>();
        const float Reach=.045f;
        static readonly Color[] AxisColors={new Color(.95f,.3f,.3f),new Color(.35f,.85f,.35f),new Color(.35f,.55f,.98f)};

        public static void Toggle(){if(Active)Hide();else Show();}
        public static void Show()
        {
            if(ParametricModel.Selected==null){AppStatus.Set("Select a part, then Gizmo");return;}
            if(Instance==null)Instance=new GameObject("Gizmo").AddComponent<Gizmo>();
            Instance._on=true;Instance.gameObject.SetActive(true);Instance.Build();
            AppStatus.Set("Gizmo · grip an arrow to slide (1 mm) or a knob to turn (15°) · left trigger: 10 mm / 5°");
        }
        public static void Hide(){if(Instance==null)return;Instance._on=false;Instance._hand=null;Instance.gameObject.SetActive(false);}
        public static Vector3 Axis(int i)
        {
            var root=WorkspaceState.Models;
            // design-space axes: CAD X, Y, Z = Unity -x, -z, +y of the design space
            var local=i==0?Vector3.left:i==1?Vector3.back:Vector3.up;
            return root!=null?root.TransformDirection(local).normalized:local;
        }

        void Build()
        {
            foreach(Transform child in transform)Destroy(child.gameObject);_handles.Clear();
            for(int i=0;i<3;i++)
            {
                var color=UI3D.ColorMaterial(AxisColors[i]);
                var arrow=new GameObject("Gizmo arrow "+"XYZ"[i]).transform;arrow.SetParent(transform,false);
                var shaft=GameObject.CreatePrimitive(PrimitiveType.Cylinder);Destroy(shaft.GetComponent<Collider>());shaft.transform.SetParent(arrow,false);
                shaft.transform.localScale=new Vector3(.004f,.025f,.004f);shaft.transform.localPosition=new Vector3(0,.025f,0);shaft.GetComponent<Renderer>().sharedMaterial=color;
                var tip=GameObject.CreatePrimitive(PrimitiveType.Sphere);Destroy(tip.GetComponent<Collider>());tip.transform.SetParent(arrow,false);
                tip.transform.localScale=Vector3.one*.016f;tip.transform.localPosition=new Vector3(0,.055f,0);tip.GetComponent<Renderer>().sharedMaterial=color;
                _handles.Add((tip.transform,i,false));
                var knob=GameObject.CreatePrimitive(PrimitiveType.Cube);Destroy(knob.GetComponent<Collider>());knob.name="Gizmo turn "+"XYZ"[i];knob.transform.SetParent(transform,false);
                knob.transform.localScale=Vector3.one*.014f;knob.GetComponent<Renderer>().sharedMaterial=color;
                _handles.Add((knob.transform,i,true));
            }
            _readout=UI3D.Label(transform,Vector3.zero,"",7,TextAnchor.LowerCenter,UI3D.TextColor);
        }

        void LateUpdate()
        {
            if(!_on)return;
            var model=ParametricModel.Selected;
            if(model==null||AssemblySystem.IsSimulating){if(_hand==null){Hide();}return;}
            if(model!=_model&&_hand==null)_model=model;
            if(_hand!=null)Drag();
            var bounds=_model.GetWorldBounds();float radius=Mathf.Max(bounds.extents.magnitude,.03f);
            transform.position=bounds.center;
            int arrowIndex=0;
            foreach(var (handle,axis,turn) in _handles)
            {
                var a=Axis(axis);
                if(!turn)
                {
                    var arrow=handle.parent;arrow.position=bounds.center+a*radius;arrow.rotation=Quaternion.FromToRotation(Vector3.up,a);arrowIndex++;
                }
                else
                {
                    // knob on the circle around the axis, between the other two axes
                    var b=Axis((axis+1)%3);var c=Axis((axis+2)%3);
                    handle.position=bounds.center+(b+c).normalized*radius*.85f;handle.rotation=Quaternion.LookRotation(a);
                }
            }
            _readout.transform.position=bounds.center+Vector3.up*(radius+.07f);
            if(RigRefs.Head!=null)_readout.transform.rotation=Quaternion.LookRotation(_readout.transform.position-RigRefs.Head.position,Vector3.up);
            if(_hand==null)_readout.text="";
        }

        public static bool TryGrab(OVRInput.Controller controller,Transform hand)
        {
            if(!Active||hand==null||Instance._model==null)return false;
            var s=Instance;var best=s._handles.Select(h=>(h,d:Vector3.Distance(h.handle.position,hand.position))).OrderBy(x=>x.d).FirstOrDefault();
            if(best.h.handle==null||best.d>Reach)return false;
            if(s._model.IsLocked){AppStatus.Set("Unanchor the part to move it");return true;}
            WorkspaceHistory.Record();
            s._hand=hand;s._controller=controller;s._axis=best.h.axis;s._turn=best.h.turn;s._hand0=hand.position;s._centre=s._model.GetWorldBounds().center;
            s._start.Clear();foreach(var m in SpatialSelection.Members(s._model))s._start.Add((m.transform,m.transform.position,m.transform.rotation));
            Haptics.Pulse(.4f,.03f,controller==OVRInput.Controller.LTouch);return true;
        }
        public static void Release(OVRInput.Controller controller){if(Instance!=null&&Instance._hand!=null&&Instance._controller==controller){Instance._hand=null;Physics.SyncTransforms();}}

        int _lastStep=int.MinValue;
        void Drag()
        {
            bool fine=OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.LTouch);
            var a=Axis(_axis);float scale=WorkspaceState.ViewScale;int step;
            if(!_turn)
            {
                float stepMm=fine?10:1;float mm=Vector3.Dot(_hand.position-_hand0,a)/scale*1000;step=Mathf.RoundToInt(mm/stepMm);
                var move=a*step*stepMm*.001f*scale;
                foreach(var (part,position,rotation) in _start)if(part!=null)part.position=position+move;
                _readout.text=(step*stepMm>=0?"+":"")+UnitsUtil.Format(step*stepMm,"mm")+" along "+"XYZ"[_axis];
            }
            else
            {
                float stepDeg=fine?5:15;
                var from=Vector3.ProjectOnPlane(_hand0-_centre,a);var to=Vector3.ProjectOnPlane(_hand.position-_centre,a);
                if(from.sqrMagnitude<1e-6f||to.sqrMagnitude<1e-6f)return;
                float angle=Vector3.SignedAngle(from,to,a);step=Mathf.RoundToInt(angle/stepDeg);
                var turn=Quaternion.AngleAxis(step*stepDeg,a);
                foreach(var (part,position,rotation) in _start)if(part!=null)part.SetPositionAndRotation(_centre+turn*(position-_centre),turn*rotation);
                _readout.text=(step*stepDeg).ToString("+0;-0;0")+"° about "+"XYZ"[_axis];
            }
            if(step!=_lastStep){_lastStep=step;Haptics.Pulse(.15f,.01f,_controller==OVRInput.Controller.LTouch);}
        }
        void OnDestroy(){if(Instance==this)Instance=null;}
    }
}
