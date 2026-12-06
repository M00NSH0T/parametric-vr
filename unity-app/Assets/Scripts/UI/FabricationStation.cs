using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Interaction;
using UnityEngine;

namespace ParametricVR.UI
{
    /// <summary>
    /// A room-fixed, spatially audible home for asynchronous fabrication. The user can move it:
    /// aim the ray at it and push the right stick to send it farther or pull it nearer (sideways
    /// turns it), or take a side handle with grip and carry it; it only ever turns about the
    /// vertical, so it stays level. The pose is kept between launches.
    /// </summary>
    public class FabricationStation : MonoBehaviour
    {
        public static FabricationStation Instance;
        TextMesh _status;Transform _fill,_output,_nozzle;Renderer _beacon;AudioSource _audio;AudioClip _chime;
        readonly Transform[] _handles=new Transform[2];bool _steering;
        static readonly List<(OVRInput.Controller controller,Transform hand)> Grips=new List<(OVRInput.Controller,Transform)>();
        Vector3 _p0,_m0,_a0;Quaternion _r0;
        const float HandleReach=.08f,HandleHalfLength=.07f;const string PoseKey="fabrication_station_pose";
        public static bool Held=>Grips.Count>0;
        public bool Busy {get;private set;}
        public int Progress {get;private set;}
        public Vector3 OutputPosition=>_output==null?transform.position+Vector3.up*.1f:_output.position;
        void Awake(){Instance=this;}
        void Start()
        {
            BuildBox("Printer base",new Vector3(0,-.035f,0),new Vector3(.38f,.06f,.32f),new Color(.04f,.09f,.12f));
            BuildBox("Build plate",Vector3.zero,new Vector3(.31f,.012f,.26f),new Color(.1f,.6f,.68f));
            foreach(float x in new[]{-.17f,.17f})BuildBox("Printer frame",new Vector3(x,.18f,.12f),new Vector3(.018f,.38f,.018f),UI3D.ButtonColor);
            BuildBox("Gantry",new Vector3(0,.36f,.12f),new Vector3(.36f,.018f,.024f),UI3D.ButtonColor);
            _nozzle=BuildBox("Print head",new Vector3(0,.33f,.10f),new Vector3(.045f,.04f,.05f),new Color(.12f,.75f,.85f));
            var light=GameObject.CreatePrimitive(PrimitiveType.Sphere);light.name="Fabrication signal";light.transform.SetParent(transform,false);light.transform.localPosition=new Vector3(.17f,.4f,.12f);light.transform.localScale=Vector3.one*.035f;Destroy(light.GetComponent<Collider>());_beacon=light.GetComponent<Renderer>();_beacon.material=new Material(Shader.Find("Unlit/Color"));
            UI3D.Quad(transform,new Vector3(0,-.16f,-.162f),new Vector2(.42f,.18f),UI3D.PanelColor,"Fabrication status panel");
            UI3D.Label(transform,new Vector3(-.18f,-.11f,-.165f),"FABRICATION",10);
            _status=UI3D.Label(transform,new Vector3(-.18f,-.16f,-.165f),"Ready · scan → search → fabricate",5.5f);
            UI3D.Quad(transform,new Vector3(0,-.21f,-.165f),new Vector2(.36f,.012f),UI3D.ButtonColor);
            _fill=UI3D.Quad(transform,new Vector3(-.18f,-.21f,-.168f),new Vector2(.001f,.012f),new Color(.15f,.75f,.9f)).transform;
            _output=new GameObject("Fabricated part pickup").transform;_output.SetParent(transform,false);_output.localPosition=new Vector3(0,.025f,0);
            _audio=gameObject.AddComponent<AudioSource>();_audio.spatialBlend=1;_audio.minDistance=.25f;_audio.maxDistance=5;_audio.volume=.25f;
            int rate=24000;var samples=new float[rate/2];for(int i=0;i<samples.Length;i++){float t=(float)i/rate;float f=t<.18f?659.25f:880f;samples[i]=Mathf.Sin(2*Mathf.PI*f*t)*Mathf.Sin(Mathf.PI*i/samples.Length)*.3f;}
            _chime=AudioClip.Create("Fabrication complete",samples.Length,1,rate,false);_chime.SetData(samples,0);SetLight(new Color(.2f,.65f,.8f));
            // One box so the ray can aim at the printer, and a carry handle on each side of the base.
            var body=gameObject.AddComponent<BoxCollider>();body.center=new Vector3(0,.07f,0);body.size=new Vector3(.40f,.66f,.34f);
            for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;
                var bar=GameObject.CreatePrimitive(PrimitiveType.Cylinder);bar.name="Printer carry handle";Destroy(bar.GetComponent<Collider>());
                bar.transform.SetParent(transform,false);bar.transform.localPosition=new Vector3(side*.228f,-.035f,0);bar.transform.localRotation=Quaternion.Euler(90,0,0);
                bar.transform.localScale=new Vector3(.022f,HandleHalfLength,.022f);bar.GetComponent<Renderer>().material=new Material(Shader.Find("Standard")){color=UI3D.Accent};
                _handles[i]=bar.transform;
                foreach(float z in new[]{-.055f,.055f})BuildBox("Handle bracket",new Vector3(side*.205f,-.035f,z),new Vector3(.05f,.014f,.014f),UI3D.ButtonColor);
            }
            LoadPose();
        }
        /// <summary>Index of the carry handle within reach of a hand, or -1.</summary>
        int NearestHandle(Vector3 point)
        {
            int best=-1;float distance=HandleReach;
            for(int i=0;i<_handles.Length;i++)
            {
                var h=_handles[i];if(h==null)continue;var axis=h.up*HandleHalfLength*transform.lossyScale.x;
                var closest=h.position+Vector3.ClampMagnitude(Vector3.Project(point-h.position,axis),axis.magnitude);
                float d=Vector3.Distance(point,closest);if(d<distance){distance=d;best=i;}
            }
            return best;
        }
        public static bool TryGrab(OVRInput.Controller controller,Transform hand)
        {
            var station=Instance;if(station==null||hand==null||station.NearestHandle(hand.position)<0)return false;
            Grips.RemoveAll(g=>g.controller==controller);Grips.Add((controller,hand));station.BeginPose();
            AppStatus.Set(Grips.Count>1?"Printer · turn it with both hands · it stays level":"Printer · carry it; turn your wrist to turn it · it stays level");
            return true;
        }
        public static void Release(OVRInput.Controller controller)
        {
            var station=Instance;if(station==null||Grips.RemoveAll(g=>g.controller==controller)==0)return;
            if(Grips.Count>0)station.BeginPose();else station.SavePose();
        }
        void BeginPose()
        {
            _p0=transform.position;_r0=transform.rotation;Measure(out _m0,out _a0);
        }
        void Measure(out Vector3 middle,out Vector3 heading)
        {
            if(Grips.Count>1){middle=(Grips[0].hand.position+Grips[1].hand.position)*.5f;heading=Grips[1].hand.position-Grips[0].hand.position;}
            else{middle=Grips[0].hand.position;heading=Grips[0].hand.forward;}
        }
        /// <summary>Held: follow the hand(s), turning only about the vertical so the printer stays level.</summary>
        void FollowHands()
        {
            if(Grips.Any(g=>g.hand==null)){Grips.Clear();SavePose();return;}
            Measure(out var middle,out var heading);var turn=Yaw(_a0,heading);
            transform.SetPositionAndRotation(middle+turn*(_p0-_m0),turn*_r0);
        }
        /// <summary>Aimed at: right stick forward/back moves it along the ray, sideways turns it.</summary>
        void Steer()
        {
            if(PointerManager.HoverStation!=this||VehicleControl.Active||ControllerToolbelt.QuickOpen||
               OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.RTouch)||OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.RTouch)||
               OVRInput.Get(OVRInput.Button.PrimaryThumbstick,OVRInput.Controller.RTouch)){EndSteer();return;}
            var stick=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,OVRInput.Controller.RTouch);
            if(stick.magnitude<.2f){EndSteer();return;}
            if(!_steering)AppStatus.Set("Printer · stick forward/back moves it · sideways turns it · grab a side handle to carry it");
            _steering=true;
            if(Mathf.Abs(stick.y)>=Mathf.Abs(stick.x))
            {
                var flat=Vector3.ProjectOnPlane(PointerManager.LastRay.direction,Vector3.up);if(flat.sqrMagnitude<1e-4f)return;flat.Normalize();
                var origin=RigRefs.Head!=null?RigRefs.Head.position:PointerManager.LastRay.origin;
                float distance=Vector3.ProjectOnPlane(transform.position-origin,Vector3.up).magnitude;
                float step=stick.y*Mathf.Clamp(distance*1.5f,.4f,2.5f)*Time.unscaledDeltaTime;
                if(distance+step<.45f||distance+step>6f)return;
                transform.position+=flat*step;
            }
            else transform.rotation=Quaternion.AngleAxis(stick.x*70*Time.unscaledDeltaTime,Vector3.up)*transform.rotation;
        }
        void EndSteer(){if(_steering){_steering=false;SavePose();}}
        static Quaternion Yaw(Vector3 from,Vector3 to)
        {
            from=Vector3.ProjectOnPlane(from,Vector3.up);to=Vector3.ProjectOnPlane(to,Vector3.up);
            if(from.sqrMagnitude<.0025f||to.sqrMagnitude<.0025f)return Quaternion.identity;
            return Quaternion.AngleAxis(Vector3.SignedAngle(from,to,Vector3.up),Vector3.up);
        }
        void SavePose()
        {
            var p=transform.localPosition;
            PlayerPrefs.SetString(PoseKey,string.Join(",",new[]{p.x,p.y,p.z,transform.localEulerAngles.y}.Select(v=>v.ToString("R",CultureInfo.InvariantCulture))));PlayerPrefs.Save();
        }
        void LoadPose()
        {
            var parts=PlayerPrefs.GetString(PoseKey,"").Split(',');if(parts.Length!=4)return;var v=new float[4];
            for(int i=0;i<4;i++)if(!float.TryParse(parts[i],NumberStyles.Float,CultureInfo.InvariantCulture,out v[i])||!float.IsFinite(v[i]))return;
            transform.localPosition=new Vector3(v[0],v[1],v[2]);transform.localRotation=Quaternion.Euler(0,v[3],0);
        }
        void Highlight()
        {
            bool near(Transform hand)=>hand!=null&&NearestHandle(hand.position)>=0;
            bool hot=Held||RigRefs.IsXR&&(near(RigRefs.LeftHand)||near(RigRefs.RightHand));
            foreach(var h in _handles)if(h!=null){float t=hot?.032f:.022f;if(Mathf.Abs(h.localScale.x-t)>1e-5f)h.localScale=new Vector3(t,HandleHalfLength,t);}
        }
        Transform BuildBox(string name,Vector3 pos,Vector3 size,Color color)
        {var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(transform,false);go.transform.localPosition=pos;go.transform.localScale=size;Destroy(go.GetComponent<Collider>());go.GetComponent<Renderer>().material=new Material(Shader.Find("Standard")){color=color};return go.transform;}
        void Update()
        {
            if(_nozzle!=null)_nozzle.localPosition=new Vector3(Busy?Mathf.Sin(Time.unscaledTime*2)*.13f:0,.33f,.10f);
            if(!RigRefs.IsXR)return;
            Highlight();
            if(Held)FollowHands();else Steer();
        }
        void SetLight(Color color){if(_beacon!=null)_beacon.material.color=color;}
        public void Begin(string label){Busy=true;Progress=0;SetLight(Color.cyan);Report(0,label);}
        public void Report(int progress,string label)
        {Progress=Mathf.Clamp(progress,0,100);if(_status!=null)_status.text=label+"\n"+Progress+"% · provider progress";if(_fill!=null){float width=.36f*Progress/100;_fill.localScale=new Vector3(Mathf.Max(.001f,width),.012f,1);_fill.localPosition=new Vector3(-.18f+width/2,-.21f,-.168f);}}
        public void Complete(string name){Busy=false;Report(100,"Ready to collect · "+(name.Length>32?name.Substring(0,32):name));SetLight(new Color(.15f,1,.3f));if(_audio!=null)_audio.PlayOneShot(_chime);}
        public void Fail(string message){Busy=false;SetLight(new Color(1,.25f,.12f));if(_status!=null)_status.text="Fabrication paused\n"+(message.Length>70?message.Substring(0,70):message)+"\nCaptures retained · retry from Camera";}
        void OnDestroy(){if(_chime!=null)Destroy(_chime);}
    }
}
