using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Section view (common to desktop CAD; held cut planes as in Gravity Sketch and VRED): a cut
    /// plane through the selection clips every part and paints the cut faces orange so the inside
    /// reads as solid. Take the round handle above the plane with grip to move and turn the plane;
    /// it snaps to the room axes within 8°. Parts keep their real materials; the section material
    /// is swapped in only while the view is on.
    /// </summary>
    public class SectionView : MonoBehaviour
    {
        public static SectionView Instance { get; private set; }
        public static bool Active=>Instance!=null&&Instance._on;
        public static bool Held=>Instance!=null&&Instance._hand!=null;
        /// <summary>Plane as (normal, offset): parts are kept where dot(normal, p) + offset >= 0.</summary>
        public static Vector4 Plane{get;private set;}
        static Shader _shader;
        bool _on;Transform _hand;OVRInput.Controller _controller;Vector3 _grabPoint;Quaternion _grabTurn;
        readonly Dictionary<Renderer,Material[]> _originals=new Dictionary<Renderer,Material[]>();
        readonly Dictionary<Material,Material> _sectionOf=new Dictionary<Material,Material>();
        readonly HashSet<Material> _sectionMaterials=new HashSet<Material>();
        Transform _quad,_handle;float _refresh;
        const float Reach=.07f,SnapDegrees=8;

        public static void Toggle(){if(Active)Off();else On();}
        public static void On(Vector3? point=null,Vector3? normal=null)
        {
            _shader??=Shader.Find("ParametricVR/SectionCut");
            if(_shader==null||!_shader.isSupported){AppStatus.Set("Section view is unavailable on this device (section shader missing)");return;}
            if(Instance==null)Instance=new GameObject("Section plane").AddComponent<SectionView>();
            Instance.Begin(point,normal);
        }
        public static void Off(){if(Instance!=null)Instance.End();}
        public static void Flip(){if(!Active)return;Instance.transform.rotation=Quaternion.LookRotation(-Instance.transform.forward,Vector3.up);AppStatus.Set("Section flipped");}

        void Begin(Vector3? point,Vector3? normal)
        {
            var parts=ParametricModel.Selected!=null?new[]{ParametricModel.Selected}:FindObjectsByType<ParametricModel>(FindObjectsSortMode.None);
            if(parts.Length==0){AppStatus.Set("Add a part to section");return;}
            var bounds=parts[0].GetWorldBounds();foreach(var p in parts.Skip(1))bounds.Encapsulate(p.GetWorldBounds());
            var centre=point??bounds.center;
            var n=normal??Flat(centre-(RigRefs.Head!=null?RigRefs.Head.position:centre-Vector3.forward));
            transform.SetPositionAndRotation(centre,Quaternion.LookRotation(Snap(n.normalized),Vector3.up));
            float size=Mathf.Clamp(bounds.size.magnitude*1.15f,.08f,1.5f);
            if(_quad==null)Build();
            _quad.localScale=new Vector3(size,size,1);_handle.localPosition=new Vector3(0,size*.5f+.03f,0);
            _on=true;gameObject.SetActive(true);_refresh=0;Update();
            AppStatus.Set("Section view · grip the round handle to move or turn the cut · Section again to close");
        }
        void End()
        {
            _on=false;_hand=null;
            foreach(var pair in _originals)if(pair.Key!=null)pair.Key.sharedMaterials=pair.Value;
            _originals.Clear();
            foreach(var m in _sectionMaterials)if(m!=null)Destroy(m);
            _sectionMaterials.Clear();_sectionOf.Clear();
            Shader.SetGlobalVector("_SectionPlane",new Vector4(0,0,0,1));
            gameObject.SetActive(false);AppStatus.Set("Section view closed");
        }
        void Build()
        {
            var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);Destroy(quad.GetComponent<Collider>());quad.name="Section plane surface";
            quad.transform.SetParent(transform,false);
            var material=new Material(Shader.Find("Sprites/Default")){color=new Color(.95f,.42f,.18f,.14f)};quad.GetComponent<Renderer>().sharedMaterial=material;
            _quad=quad.transform;
            var frame=new GameObject("Section frame").AddComponent<LineRenderer>();frame.transform.SetParent(_quad,false);frame.useWorldSpace=false;frame.loop=true;
            frame.positionCount=4;frame.SetPositions(new[]{new Vector3(-.5f,-.5f,0),new Vector3(-.5f,.5f,0),new Vector3(.5f,.5f,0),new Vector3(.5f,-.5f,0)});
            frame.widthMultiplier=.0015f;frame.sharedMaterial=UI3D.ColorMaterial(new Color(.95f,.42f,.18f,1));
            var handle=GameObject.CreatePrimitive(PrimitiveType.Sphere);Destroy(handle.GetComponent<Collider>());handle.name="Section handle";
            handle.transform.SetParent(transform,false);handle.transform.localScale=Vector3.one*.03f;handle.GetComponent<Renderer>().sharedMaterial=UI3D.ColorMaterial(new Color(.95f,.42f,.18f,1));
            _handle=handle.transform;
        }
        static Vector3 Flat(Vector3 v){v.y=0;return v.sqrMagnitude<1e-6f?Vector3.forward:v.normalized;}
        static Vector3 Snap(Vector3 n)
        {
            foreach(var axis in new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back})
                if(Vector3.Angle(n,axis)<SnapDegrees)return axis;
            return n;
        }

        // ------------------------------------------------------------------ grab the handle
        public static bool TryGrab(OVRInput.Controller controller,Transform hand)
        {
            if(!Active||hand==null||Instance._handle==null||Vector3.Distance(hand.position,Instance._handle.position)>Reach)return false;
            var s=Instance;s._hand=hand;s._controller=controller;
            s._grabPoint=hand.InverseTransformPoint(s.transform.position);s._grabTurn=Quaternion.Inverse(hand.rotation)*s.transform.rotation;
            Haptics.Pulse(.4f,.03f,controller==OVRInput.Controller.LTouch);AppStatus.Set("Section plane · move and turn it · snaps to the room axes");return true;
        }
        public static void Release(OVRInput.Controller controller){if(Instance!=null&&Instance._hand!=null&&Instance._controller==controller)Instance._hand=null;}
        /// <summary>Moves the plane as if held (tests, AI bridge).</summary>
        public static void SetPose(Vector3 point,Vector3 normal){if(Active){Instance.transform.SetPositionAndRotation(point,Quaternion.LookRotation(Snap(normal.normalized),Vector3.up));Instance.Update();}}

        void Update()
        {
            if(!_on)return;
            if(_hand!=null)
            {
                var rotation=_hand.rotation*_grabTurn;var forward=Snap(rotation*Vector3.forward);
                if(forward!=rotation*Vector3.forward)rotation=Quaternion.LookRotation(forward,Mathf.Abs(Vector3.Dot(forward,Vector3.up))>.9f?Vector3.forward:Vector3.up);
                transform.SetPositionAndRotation(_hand.TransformPoint(_grabPoint),rotation);
            }
            var n=transform.forward;Plane=new Vector4(n.x,n.y,n.z,-Vector3.Dot(n,transform.position));
            Shader.SetGlobalVector("_SectionPlane",Plane);
            if((_refresh-=Time.unscaledDeltaTime)<=0){_refresh=.5f;Apply();}
        }
        /// <summary>Puts the section material on every part renderer (again after a part regenerates).</summary>
        void Apply()
        {
            foreach(var model in FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
                foreach(var r in model.GetComponentsInChildren<MeshRenderer>())
                {
                    var current=r.sharedMaterials;
                    if(current.Length==0||current.All(m=>m!=null&&_sectionMaterials.Contains(m)))continue;
                    if(!current.All(m=>m!=null&&(m.shader.name=="Standard"||m.shader.name.StartsWith("glTF")||m.shader.name.StartsWith("Shader Graphs/glTF"))))continue;
                    _originals[r]=current;r.sharedMaterials=current.Select(Section).ToArray();
                }
        }
        Material Section(Material original)
        {
            if(_sectionOf.TryGetValue(original,out var made)&&made!=null)return made;
            var color=original.HasProperty("_Color")?original.color:original.HasProperty("baseColorFactor")?original.GetColor("baseColorFactor"):original.HasProperty("_BaseColor")?original.GetColor("_BaseColor"):new Color(.6f,.65f,.7f);
            made=new Material(_shader){name="Section "+original.name,color=color};
            if(original.HasProperty("_Metallic"))made.SetFloat("_Metallic",original.GetFloat("_Metallic"));else if(original.HasProperty("metallicFactor"))made.SetFloat("_Metallic",original.GetFloat("metallicFactor"));
            if(original.HasProperty("_Glossiness"))made.SetFloat("_Glossiness",original.GetFloat("_Glossiness"));else if(original.HasProperty("roughnessFactor"))made.SetFloat("_Glossiness",1-original.GetFloat("roughnessFactor"));
            _sectionOf[original]=made;_sectionMaterials.Add(made);return made;
        }
        void OnDestroy(){if(Instance==this)Instance=null;}
    }
}
