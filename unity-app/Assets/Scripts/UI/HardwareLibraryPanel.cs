using System;
using System.Collections;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.UI
{
    [Serializable] public class HardwarePart {public string id,name,category,sku,source_url,supplier_url,license,fidelity;public float[] footprint_mm;public float height_mm;}
    [Serializable] public class HardwareCatalog {public HardwarePart[] parts;}
    [Serializable] class HardwareModel {public string name,hardware_id,glb_b64,provenance,supplier_url;public bool scale_verified;public HardwareOutput output;}
    /// <summary>Output shaft of a motor/servo in the supplier mesh's glTF frame (mm, Y up); ratings are assumptions.</summary>
    [Serializable] public class HardwareOutput {public string type,frame,note;public float[] axis,pivot_mm;public float shaft_diameter_mm,no_load_rpm,stall_torque_nm,range_deg,seconds_per_60deg,hfov_deg;public bool double_shaft;}
    [Serializable] class HardwareMountRequest {public float thickness_mm=3,margin_mm=8;}
    public class HardwareLibraryPanel : MonoBehaviour
    {
        public static HardwareLibraryPanel Instance;
        GameObject _content,_cards;TextMesh _info;HardwarePart[] _parts=Array.Empty<HardwarePart>();
        HardwarePart _selected;string _category="All",_query="";int _page;bool _busy;
        public bool Busy=>_busy;
        public void InsertById(string id){if(!_busy)StartCoroutine(InsertId(id));}
        IEnumerator InsertId(string id)
        {if(_parts.Length==0)yield return Load();_selected=Array.Find(_parts,p=>p.id==id);if(_selected==null){AppStatus.Set("Unknown hardware catalog ID");yield break;}yield return Insert();}
        void Awake(){Instance=this;}
        void Start()
        {
            _content=new GameObject("Robotics hardware catalog");_content.transform.SetParent(transform,false);PanelDock.Register(_content);PanelDragHandle.Create(_content.transform,.27f);
            UI3D.Quad(_content.transform,Vector3.zero,new Vector2(.60f,.53f),UI3D.PanelColor);
            UI3D.Label(_content.transform,new Vector3(-.27f,.232f,-.003f),"HARDWARE  /  BUILD YOUR ROBOT",10);
            var groups=new[]{"All","Motors","Controllers","Cameras","Sensors"};
            for(int i=0;i<groups.Length;i++){string category=groups[i];UI3D.Button(_content.transform,new Vector3(-.24f+i*.12f,.174f,-.005f),new Vector2(.11f,.037f),category,()=>{_category=category;_page=0;Refresh();});}
            _info=UI3D.Label(_content.transform,new Vector3(-.27f,-.125f,-.004f),"Supplier reference geometry · verify variant and fit",5.5f);
            Button(-.20f,-.205f,"Insert part",()=>StartCoroutine(Insert()));Button(0,-.205f,"Make strap mount",MountSelected);Button(.20f,-.205f,"Supplier / order",()=>{if(_selected==null){AppStatus.Set("Pick a part in the list first");return;}if(string.IsNullOrEmpty(_selected.supplier_url)){AppStatus.Set("No supplier link for "+_selected.name);return;}Application.OpenURL(_selected.supplier_url);AppStatus.Set("Opened the supplier page for "+_selected.name);});
            _content.SetActive(false);
        }
        void Button(float x,float y,string label,Action action)=>UI3D.Button(_content.transform,new Vector3(x,y,-.006f),new Vector2(.185f,.042f),label,action);
        public void Show(string category="All")
        {
            _category=category;_page=0;if(!_content.activeSelf)PanelDock.Toggle(_content);
            if(_parts.Length==0&&!_busy)StartCoroutine(Load());else Refresh();
        }
        IEnumerator Load()
        {
            _busy=true;_info.text="Loading the robotics catalog…";
            yield return ServiceClient.Call<HardwareCatalog>("GET","/hardware",null,r=>_parts=r.parts??Array.Empty<HardwarePart>());
            _busy=false;Refresh();
        }
        void Refresh()
        {
            if(_cards!=null){_cards.SetActive(false);Destroy(_cards);}
            _cards=new GameObject("Hardware cards");_cards.transform.SetParent(_content.transform,false);
            var parts=_parts.Where(p=>(_category=="All"||p.category==_category)&&p.name.IndexOf(_query,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
            int pages=Mathf.Max(1,(parts.Length+1)/2);_page=Mathf.Clamp(_page,0,pages-1);
            var visible=parts.Skip(_page*2).Take(2).ToArray();
            if(!visible.Contains(_selected))_selected=visible.FirstOrDefault();
            for(int i=0;i<2;i++)
            {
                int n=_page*2+i;if(n>=parts.Length)break;var part=parts[n];
                UI3D.Button(_cards.transform,new Vector3(0,.100f-i*.068f,-.006f),new Vector2(.54f,.057f),part.name.Length>32?part.name.Substring(0,32):part.name,()=>{_selected=part;Details();AppStatus.Set(part.name+" picked · Insert part to place it");});
            }
            UI3D.Button(_cards.transform,new Vector3(-.20f,-.043f,-.006f),new Vector2(.13f,.035f),"Previous",()=>{_page=(_page-1+pages)%pages;Refresh();});
            UI3D.Button(_cards.transform,new Vector3(.20f,-.043f,-.006f),new Vector2(.13f,.035f),"Next",()=>{_page=(_page+1)%pages;Refresh();});
            UI3D.Button(_cards.transform,new Vector3(0,-.043f,-.006f),new Vector2(.20f,.035f),"Search  "+(_page+1)+" / "+pages,()=>SpatialKeyboard.Open("Find hardware",_query,text=>{_query=text;_page=0;Refresh();}));
            if(_selected==null&&parts.Length>0)_selected=parts[0];Details();
        }
        void Details()
        {
            if(_selected==null){_info.text="No matching parts. Change category or search.";return;}
            var p=_selected;_info.text=p.name+"  ·  SKU "+p.sku+"\n"+p.footprint_mm[0].ToString("0.#")+" × "+p.footprint_mm[1].ToString("0.#")+" × "+p.height_mm.ToString("0.#")+" mm reference envelope\n"+(p.id=="arduino-uno-r3-pcb"?"PCB outline only · components absent":p.id=="raspberrypi-cm5"?"Official STEP reference · locally installed":"Supplier model · verify variant, clearances and fit");
        }
        IEnumerator Insert()
        {
            if(_busy||_selected==null)yield break;_busy=true;HardwareModel result=null;var part=_selected;
            AppStatus.Set("Loading supplier model · "+part.name);
            yield return ServiceClient.Call<HardwareModel>("GET","/hardware/"+part.id+"/model",null,r=>result=r);
            if(result!=null)
            {
                var task=BackendClient.LoadGltf(Convert.FromBase64String(result.glb_b64));while(!task.IsCompleted)yield return null;
                if(!task.IsFaulted&&task.Result!=null)
                {
                    WorkspaceHistory.Record();var go=new GameObject("Hardware "+result.name);go.transform.SetParent(WorkspaceState.Models,false);go.transform.position=WorkspaceState.SpawnPoint();
                    var model=go.AddComponent<ParametricModel>();model.DisplayName=result.name;model.HardwareId=result.hardware_id;model.Provenance=result.provenance;model.ComponentRole="hardware";model.ScaleCalibrated=result.scale_verified;
                    if(!model.AdoptGltf(task.Result)){go.SetActive(false);Destroy(go);AppStatus.Set("Supplier file has no mesh geometry");_busy=false;yield break;}
                    model.Select();
                    var output=result.output;
                    if(output!=null&&output.axis!=null&&output.axis.Length==3&&output.pivot_mm!=null&&output.pivot_mm.Length==3)
                    {
                        // glTFast maps glTF (x,y,z) to Unity (-x,y,z).
                        model.JointAxis=new Vector3(-output.axis[0],output.axis[1],output.axis[2]).normalized;
                        model.JointPivot=new Vector3(-output.pivot_mm[0],output.pivot_mm[1],output.pivot_mm[2])*.001f;
                        model.RatedRpm=output.no_load_rpm;model.RatedTorqueNm=output.stall_torque_nm;model.OutputType=output.type;model.ShaftDiameterMm=output.shaft_diameter_mm;model.SecondsPer60Deg=output.seconds_per_60deg;model.CameraFovDeg=output.hfov_deg;
                        AppStatus.Set(output.type=="camera"?result.name+" placed with its lens marked. Fix it to the chassis with Auto mate, then Robotics › Simulate › Camera view shows its picture.":
                            result.name+" placed with its output shaft marked. Mate a wheel, horn or arm with Robotics › Joints › Revolute, then add a "+(output.type=="servo"?"servo":"motor")+" drive (rating assumed).");
                    }
                    else AppStatus.Set("Hardware placed · grip to position, then Make strap mount. Confirm physical variant and fit.");
                }
                else AppStatus.Set("Supplier mesh could not be loaded; retry");
            }
            _busy=false;
        }
        public void MountSelected()
        {
            var hardware=ParametricModel.Selected;
            if(hardware==null||string.IsNullOrEmpty(hardware.HardwareId)){AppStatus.Set("Insert and select a library hardware part first");return;}
            if(!_busy)StartCoroutine(Mount(hardware));
        }
        IEnumerator Mount(ParametricModel hardware)
        {
            _busy=true;ModelResponse result=null;AppStatus.Set("Building rounded strap plate with chassis fasteners…");
            yield return ServiceClient.Call<ModelResponse>("POST","/hardware/"+hardware.HardwareId+"/mount",new HardwareMountRequest(),r=>result=r,null,180);
            if(result!=null&&hardware!=null)
            {
                ParametricModel mount=null;
                yield return BackendClient.Instance.SpawnRemoteModel(result,created=>mount=created);
                // Only move the new plate; if the spawn failed, Selected is still the hardware.
                if(mount!=null&&hardware!=null){mount.transform.rotation=hardware.transform.rotation;var b=hardware.GetWorldBounds();mount.transform.position=new Vector3(b.center.x,b.min.y-.004f,b.center.z);mount.Provenance="Universal strap mount for "+hardware.HardwareId+"; verify fit and cable access";
                    AppStatus.Set("Mount ready · exact CAD / STEP / STL. Universal straps, not an inferred OEM hole pattern.");}
            }
            _busy=false;
        }
    }
}
