using System;
using System.Collections;
using System.IO;
using ParametricVR.Core;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;
using Meta.XR;

namespace ParametricVR.UI
{
    [Serializable] public class AcquisitionCandidate {public string uid,name,author,license,source_url;}
    [Serializable] public class AcquisitionState
    {
        public string session_id,search_status,status,query,coverage_basis;
        public int[] captured_angles,missing_angles;
        public AcquisitionCandidate[] candidates;
    }
    [Serializable] class CaptureFrame {public string image_b64;public int angle_deg;}
    [Serializable] class CatalogQuery {public string query="";}
    [Serializable] class ReconstructionRequest {public bool reject_candidates=true;}
    [Serializable] class AcquisitionResult {public string name,glb_b64,provenance,status,error;public int progress;}
    [Serializable] class AcquisitionBookmark {public string session_id,server;}

    public class AcquisitionPanel : MonoBehaviour
    {
        public static AcquisitionPanel Instance;
        GameObject _content,_results;TextMesh _info;Renderer _preview;
        PassthroughCameraAccess _questCamera;WebCamTexture _desktopCamera;
        AcquisitionState _session;
        bool _busy;int _page;
        public bool Busy=>_busy;public AcquisitionState State=>_session;
        public bool FabricationSubmitted{get;private set;}
        string _query="";
        public void Command(string action,string text="")
        {
            if(action=="new")StartCoroutine(NewSession());
            if(action=="capture")StartCoroutine(Capture());
            if(action=="search"){if(!string.IsNullOrWhiteSpace(text))_query=text;StartCoroutine(Search());}
            if(action=="resume")ResumeLastJob();
            if(action=="reconstruct")StartCoroutine(Reconstruct());
            if(action=="stop"){if(_questCamera!=null)_questCamera.enabled=false;if(_desktopCamera!=null)_desktopCamera.Stop();}
        }
        void Awake(){Instance=this;}
        void Start()
        {
            _content=new GameObject("Object acquisition controls");_content.transform.SetParent(transform,false);
            PanelDock.Register(_content);PanelDragHandle.Create(_content.transform,.39f);
            UI3D.Quad(_content.transform,Vector3.zero,new Vector2(.48f,.78f),UI3D.PanelColor);
            UI3D.Label(_content.transform,new Vector3(-.22f,.35f,-.003f),"Object → model",9);
            Button(.115f,.35f,"Resume last job",ResumeLastJob);
            Button(-.115f,.30f,"New / camera",()=>StartCoroutine(NewSession()));
            Button(.115f,.30f,"Capture view",()=>StartCoroutine(Capture()));
            Button(-.115f,.25f,"Find model first",()=>StartCoroutine(Search()));
            Button(.115f,.25f,"Next candidates",()=>{_page++;ShowCandidates();});
            Button(0,.20f,"Reject matches & generate",()=>StartCoroutine(Reconstruct()),.43f);
            _info=UI3D.Label(_content.transform,new Vector3(-.22f,.145f,-.003f),"Center a held object in the camera preview.\nCapture front; search existing models first.\nThen rotate the object 45° per view.\nEight views complete the guided horizontal orbit.\nTop/bottom and hidden surfaces need review.",4.5f);
            Button(-.115f,-.13f,"Object name/query",()=>SpatialKeyboard.Open("Object search phrase",_query,text=>{_query=text;AppStatus.Set("Search phrase set; choose Find model first");}));
            Button(.115f,-.13f,"Stop camera",()=>{if(_questCamera!=null)_questCamera.enabled=false;if(_desktopCamera!=null)_desktopCamera.Stop();AppStatus.Set("Camera paused");});
            Button(0,-.365f,"Calibrate selected height",()=>{var selected=ParametricModel.Selected;if(selected==null){AppStatus.Set("Select a reference model first");return;}string unit=DisplayUnits.LengthUnit;DimensionNumpad.Prompt("Known physical height",(float)DisplayUnits.Convert(100,"mm",unit),unit,value=>{if(selected!=null)selected.CalibrateHeight((float)DisplayUnits.Convert(value,unit,"mm"));});},.43f);
            var preview=UI3D.Quad(_content.transform,new Vector3(0,-.245f,-.006f),new Vector2(.35f,.18f),Color.white,"Camera preview");
            _preview=preview.GetComponent<Renderer>();_preview.material=new Material(Shader.Find("Unlit/Texture"));
            _content.SetActive(false);
        }
        void Button(float x,float y,string text,Action action,float width=.218f)=>UI3D.Button(_content.transform,new Vector3(x,y,-.004f),new Vector2(width,.038f),text,action);
        public void Toggle(){PanelDock.Toggle(_content);}
        string BookmarkPath=>Path.Combine(Application.persistentDataPath,"acquisition-last.json");
        public void ResumeLastJob(){if(!_busy)StartCoroutine(ResumeSession());}
        public void ResumeJob(string id)
        {
            if(!Guid.TryParseExact(id,"N",out _)){AppStatus.Set("Invalid capture ID");return;}
            id=id.ToLowerInvariant(); // backend capture folders are lowercase hex
            File.WriteAllText(BookmarkPath,JsonUtility.ToJson(new AcquisitionBookmark{session_id=id,server=BackendClient.Instance.baseUrl.TrimEnd('/')}));ResumeLastJob();
        }
        IEnumerator ResumeSession()
        {
            AcquisitionBookmark saved=null;
            try{if(File.Exists(BookmarkPath))saved=JsonUtility.FromJson<AcquisitionBookmark>(File.ReadAllText(BookmarkPath));}
            catch(Exception){AppStatus.Set("Saved capture reference could not be read; start a new capture");yield break;}
            if(saved==null||string.IsNullOrEmpty(saved.session_id)){AppStatus.Set("No saved capture yet. Choose New / camera.");yield break;}
            if(saved.server!=BackendClient.Instance.baseUrl.TrimEnd('/')){AppStatus.Set("This capture belongs to a different backend. Restore its Backend URL first.");yield break;}
            _busy=true;bool found=false;
            yield return ServiceClient.Call<AcquisitionState>("GET","/acquisition/"+saved.session_id,null,r=>{_session=r;Refresh();ShowCandidates();found=true;});
            _busy=false;
            if(found)AppStatus.Set("Capture restored. Generate resumes its existing Meshy job; capture/search controls remain available.");
        }
        Texture CurrentTexture => RigRefs.IsXR ? (_questCamera==null?null:_questCamera.GetTexture()) : _desktopCamera;
        void Update(){if(_preview!=null&&CurrentTexture!=null)_preview.material.mainTexture=CurrentTexture;}
        IEnumerator NewSession()
        {
            if(_busy)yield break;_busy=true;
            _session=null;if(_results!=null)Destroy(_results);
            bool created=false;
            yield return ServiceClient.Call<AcquisitionState>("POST","/acquisition",null,r=>{_session=r;Refresh();created=true;});
            if(!created){_busy=false;yield break;}
            if(_results!=null)Destroy(_results);
            if(RigRefs.IsXR)
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                const string permission="horizonos.permission.HEADSET_CAMERA";
                if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
                {
                    UnityEngine.Android.Permission.RequestUserPermission(permission);
                    for(int i=0;i<120&&!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission);i++)yield return new WaitForSeconds(.1f);
                    if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission)){AppStatus.Set("Camera permission was not granted");_busy=false;yield break;}
                }
#endif
                if(_questCamera==null)_questCamera=gameObject.AddComponent<PassthroughCameraAccess>();
                _questCamera.enabled=true;
            }
            else
            {
                if(_desktopCamera==null)
                {
                    if(WebCamTexture.devices.Length==0){AppStatus.Set("No camera found; use a Quest 3/3S or desktop webcam");_busy=false;yield break;}
                    _desktopCamera=new WebCamTexture(WebCamTexture.devices[0].name,640,480);
                }
                _desktopCamera.Play();
            }
            _busy=false;AppStatus.Set("Center the object, capture front, then search for an existing model");
        }
        IEnumerator Capture()
        {
            if(_busy)yield break;
            if(_session==null){AppStatus.Set("Start a new camera acquisition first");yield break;}
            var texture=CurrentTexture;
            if(texture==null||texture.width<32){AppStatus.Set("Camera frame not ready; check camera permission and passthrough support");yield break;}
            if(_session.missing_angles==null||_session.missing_angles.Length==0){AppStatus.Set("All indexed views captured. Start a new acquisition to retake the orbit.");yield break;}
            int angle=_session.missing_angles[0];
            _busy=true;
            int width=Mathf.Min(texture.width,960),height=Mathf.Max(32,Mathf.RoundToInt(width*(float)texture.height/texture.width));
            var rt=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);var previous=RenderTexture.active;
            Graphics.Blit(texture,rt);RenderTexture.active=rt;
            var frame=new Texture2D(width,height,TextureFormat.RGB24,false);frame.ReadPixels(new Rect(0,0,width,height),0,0);frame.Apply();
            var jpeg=frame.EncodeToJPG(85);RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);Destroy(frame);
            yield return ServiceClient.Call<AcquisitionState>("POST","/acquisition/"+_session.session_id+"/frames",new CaptureFrame{image_b64=Convert.ToBase64String(jpeg),angle_deg=angle},r=>{_session=r;Refresh();});
            _busy=false;
        }
        IEnumerator Search()
        {
            if(_busy||_session==null)yield break;_busy=true;AppStatus.Set("Identifying the object and searching downloadable models...");
            yield return ServiceClient.Call<AcquisitionState>("POST","/acquisition/"+_session.session_id+"/search",new CatalogQuery{query=_query},r=>{_session=r;_page=0;Refresh();ShowCandidates();},null,100);
            _busy=false;
        }
        void Refresh()
        {
            if(_info==null||_session==null)return;
            try{File.WriteAllText(BookmarkPath,JsonUtility.ToJson(new AcquisitionBookmark{session_id=_session.session_id,server=BackendClient.Instance.baseUrl.TrimEnd('/')}));}
            catch(Exception){AppStatus.Set("Capture remains on the backend; local resume bookmark could not be saved");}
            int count=_session.captured_angles?.Length??0;
            string next=_session.missing_angles!=null&&_session.missing_angles.Length>0?"Next: rotate object to "+_session.missing_angles[0]+"° and capture":"Horizontal orbit captured; review top/bottom/occlusions";
            _info.text=$"Guided views {count}/8 (user-indexed rotation)\n{next}\nSearch: {_session.search_status}\n"+(_session.query??"")+"\nModels are references; verify physical scale.";
            AppStatus.Set(next);
        }
        void ShowCandidates()
        {
            if(_results!=null)Destroy(_results);
            _results=new GameObject("Catalog matches");_results.transform.SetParent(_content.transform,false);
            var candidates=_session?.candidates;if(candidates==null||candidates.Length==0)return;
            int pages=(candidates.Length+1)/2;_page%=pages;
            for(int i=0;i<2;i++)
            {
                int index=_page*2+i;if(index>=candidates.Length)break;var candidate=candidates[index];
                string name=candidate.name.Length>35?candidate.name.Substring(0,35):candidate.name;
                UI3D.Button(_results.transform,new Vector3(0,-.035f-i*.05f,-.008f),new Vector2(.43f,.041f),name,()=>StartCoroutine(Import(candidate)));
            }
        }
        IEnumerator Import(AcquisitionCandidate candidate)
        {
            if(_busy)yield break;_busy=true;
            AppStatus.Set("Importing "+candidate.name+" by "+candidate.author+" — "+candidate.license);
            AcquisitionResult result=null;
            yield return ServiceClient.Call<AcquisitionResult>("POST","/acquisition/"+_session.session_id+"/import/"+candidate.uid,null,r=>result=r,null,120);
            if(result!=null)yield return Spawn(result);
            _busy=false;
        }
        IEnumerator Reconstruct()
        {
            if(_busy)yield break;FabricationSubmitted=false;
            if(_session==null)yield break;_busy=true;bool accepted=false;
            FabricationStation.Instance?.Begin("Submitting Meshy scan…");
            yield return ServiceClient.Call<AcquisitionState>("POST","/acquisition/"+_session.session_id+"/reconstruct",new ReconstructionRequest(),r=>{_session=r;Refresh();accepted=true;FabricationSubmitted=true;});
            int misses=0;
            if(accepted)
            for(int i=0;i<360;i++)
            {
                yield return new WaitForSeconds(5);AcquisitionResult result=null;
                yield return ServiceClient.Call<AcquisitionResult>("GET","/acquisition/"+_session.session_id+"/reconstruction",null,r=>result=r);
                // One dropped poll (Wi-Fi blip, provider 502) must not abandon a paid job.
                if(result==null){if(++misses<4){AppStatus.Set("Reconnecting to the reconstruction job…");continue;}FabricationStation.Instance?.Fail("Connection interrupted; Resume last job continues the saved result");break;}
                misses=0;
                FabricationStation.Instance?.Report(result.progress,"Meshy · "+result.status.ToLowerInvariant());
                if(result.status=="SUCCEEDED"){yield return Spawn(result,true);break;}
                if(result.status=="FAILED"||result.status=="CANCELED"){AppStatus.Set(result.error);FabricationStation.Instance?.Fail(result.error??"Provider could not finish");break;}
                AppStatus.Set("Reconstruction "+result.progress+"% — captured views retained");
            }
            if(!accepted||FabricationStation.Instance!=null&&FabricationStation.Instance.Busy)FabricationStation.Instance?.Fail(accepted?"Still waiting; retry to resume the saved job":"Request rejected; check the status message");
            _busy=false;
        }
        IEnumerator Spawn(AcquisitionResult result,bool fabricated=false)
        {
            if(string.IsNullOrEmpty(result.glb_b64))yield break;
            var task=BackendClient.LoadGltf(Convert.FromBase64String(result.glb_b64));
            while(!task.IsCompleted)yield return null;
            if(task.IsFaulted||task.Result==null){AppStatus.Set("Acquired mesh could not be loaded");if(fabricated)FabricationStation.Instance?.Fail("Model download could not be opened");yield break;}
            WorkspaceHistory.Record();var go=new GameObject("Acquired "+result.name);go.transform.SetParent(WorkspaceState.Models,false);go.transform.position=WorkspaceState.SpawnPoint();
            var model=go.AddComponent<ParametricModel>();model.DisplayName=result.name;model.Provenance=result.provenance;
            if(!model.AdoptGltf(task.Result)){go.SetActive(false);Destroy(go);AppStatus.Set("Acquired file has no mesh geometry");if(fabricated)FabricationStation.Instance?.Fail("Model had no geometry");yield break;}
            // A finished background job must not take the selection away from a part
            // the user is editing; a click on a catalog match is an explicit choice.
            if(!fabricated||ParametricModel.Selected==null)model.Select();
            if(fabricated&&FabricationStation.Instance!=null)
            {
                bool restoring=WorkspaceHistory.Restoring;WorkspaceHistory.Restoring=true;
                // Fit in model units (meters), independent of view zoom and part rotation.
                var size=model.GeometryMesh().bounds.size;float fit=Mathf.Min(.27f/Mathf.Max(size.x,.000001f),.18f/Mathf.Max(size.y,.000001f),.23f/Mathf.Max(size.z,.000001f));
                float previewHeight=size.y*fit*1000;
                try{model.CalibrateHeight(previewHeight,false);model.ScaleCalibrated=false;}
                finally{WorkspaceHistory.Restoring=restoring;}
                model.Provenance+="; fitted pickup preview height "+previewHeight.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+" mm, calibrate before manufacturing";
                var b=model.GetWorldBounds();model.transform.position+=FabricationStation.Instance.OutputPosition-new Vector3(b.center.x,b.min.y,b.center.z);
                FabricationStation.Instance.Complete(result.name);
            }
            AppStatus.Set("Acquired reference mesh: "+result.name+". Physical dimensions are unverified.");
        }
        void OnDestroy(){if(_desktopCamera!=null){_desktopCamera.Stop();Destroy(_desktopCamera);}}
    }
}
