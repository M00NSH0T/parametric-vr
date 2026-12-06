using ParametricVR.Core;
using UnityEngine;

namespace ParametricVR.UI
{
    /// <summary>A room-fixed, spatially audible home for asynchronous fabrication.</summary>
    public class FabricationStation : MonoBehaviour
    {
        public static FabricationStation Instance;
        TextMesh _status;Transform _fill,_output,_nozzle;Renderer _beacon;AudioSource _audio;AudioClip _chime;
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
        }
        Transform BuildBox(string name,Vector3 pos,Vector3 size,Color color)
        {var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(transform,false);go.transform.localPosition=pos;go.transform.localScale=size;Destroy(go.GetComponent<Collider>());go.GetComponent<Renderer>().material=new Material(Shader.Find("Standard")){color=color};return go.transform;}
        void Update(){if(_nozzle!=null)_nozzle.localPosition=new Vector3(Busy?Mathf.Sin(Time.unscaledTime*2)*.13f:0,.33f,.10f);}
        void SetLight(Color color){if(_beacon!=null)_beacon.material.color=color;}
        public void Begin(string label){Busy=true;Progress=0;SetLight(Color.cyan);Report(0,label);}
        public void Report(int progress,string label)
        {Progress=Mathf.Clamp(progress,0,100);if(_status!=null)_status.text=label+"\n"+Progress+"% · provider progress";if(_fill!=null){float width=.36f*Progress/100;_fill.localScale=new Vector3(Mathf.Max(.001f,width),.012f,1);_fill.localPosition=new Vector3(-.18f+width/2,-.21f,-.168f);}}
        public void Complete(string name){Busy=false;Report(100,"Ready to collect · "+(name.Length>32?name.Substring(0,32):name));SetLight(new Color(.15f,1,.3f));if(_audio!=null)_audio.PlayOneShot(_chime);}
        public void Fail(string message){Busy=false;SetLight(new Color(1,.25f,.12f));if(_status!=null)_status.text="Fabrication paused\n"+(message.Length>70?message.Substring(0,70):message)+"\nCaptures retained · retry from Camera";}
        void OnDestroy(){if(_chime!=null)Destroy(_chime);}
    }
}
