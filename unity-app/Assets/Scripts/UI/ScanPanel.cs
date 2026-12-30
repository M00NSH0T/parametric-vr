using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;
using UnityEngine.Networking;

namespace ParametricVR.UI
{
    /// <summary>
    /// Measured 3D scan from the Quest's passthrough camera (owner, 2026-12-08: "I would prefer models be very accurate so
    /// we can design around them in CAD"; "please build something using Quest photogrammetry as you recommend").
    /// New scan, then walk slowly around the object keeping it in the middle of your view: with Auto on a photo is taken
    /// each time the camera has moved 6 cm or turned 10° and is held steady (no motion blur). Each photo carries where the
    /// camera was and its lens geometry. A ring around the object shows which of 12 directions have photos (grey none,
    /// amber some, green enough; upper ring = views from above). Build sends the job to the PC (COLMAP): it reconstructs
    /// the surface, fits it to the headset's own camera positions for true scale, crops it to the object and drops the
    /// table. Import puts the mesh exactly over the real object, marked as measured; snap exact CAD faces and holes to it.
    /// In hand (HSET-40, owner 2026-12-13: "I want to be able to turn objects in my hand and scan them"): one controller
    /// stays in one hand, the other hand is tracked and holds the part; with the head still, the part is turned in front of
    /// the eyes. Each photo goes up with the camera's pose in the holding wrist's frame (the part does not move in that
    /// frame while one grip lasts), the room pose, the grip number and the hands as capsules; the PC blacks out the hands
    /// and the unmoving room and builds the part in the hand's frame. New grip lets the side under the fingers be shown.
    /// </summary>
    public class ScanPanel : MonoBehaviour
    {
        public static ScanPanel Instance;
        const float W=.78f,H=.46f;
        GameObject _content,_ring;TextMesh _info,_title;UIButton _auto,_heldButton;
        bool _held,_heldSteady;int _grip;Pose _lastRel,_prevRel;float _prevRelAt;
        public bool Held=>_held;
        public int Grip=>_grip;
        readonly List<Renderer> _cells=new List<Renderer>();
        Meta.XR.PassthroughCameraAccess _camera;
        JObject _scan;bool _autoOn,_uploading,_cameraReady;string _lastImported;
        Pose _lastShot,_previous;float _previousAt;bool _haveShot;
        public JObject Scan=>_scan;
        public bool Uploading=>_uploading;

        void Awake(){Instance=this;}
        void Start()
        {
            _content=new GameObject("Scan");_content.transform.SetParent(transform,false);PanelDock.Register(_content);PanelDragHandle.Create(_content.transform,H*.5f);
            UI3D.Quad(_content.transform,Vector3.zero,new Vector2(W,H),UI3D.PanelColor);
            _title=UI3D.Label(_content.transform,new Vector3(-W*.5f+.025f,H*.5f-.03f,-.003f),"SCAN  ·  measured 3D from photos",8);
            var buttons=new (string glyph,string caption,Action action,Color tint)[]{
                ("create","New scan",()=>StartCoroutine(_held?StartHeld():NewScan()),UI3D.CreateTint),("camera","Auto",ToggleAuto,UI3D.RunTint),("camera","Photo",()=>StartCoroutine(TakePhoto(true)),UI3D.RunTint),
                ("hand","In hand",ToggleHeld,UI3D.RunTint),("regrip","New grip",NewGrip,UI3D.EditTint),
                ("analyze","Build",()=>StartCoroutine(Build()),UI3D.RunTint),("cancel","Stop",()=>StartCoroutine(Stop()),UI3D.DangerTint),("import","Import",()=>StartCoroutine(Import()),UI3D.CreateTint)};
            for(int i=0;i<buttons.Length;i++)
            {
                var b=buttons[i];var button=UI3D.IconButton(_content.transform,new Vector3(-W*.5f+.06f+i*.093f,H*.5f-.105f,-.005f),new Vector2(.085f,.08f),b.glyph,b.caption,b.action,b.tint);
                button.gameObject.name="Scan "+b.caption;if(b.caption=="Auto")_auto=button;if(b.caption=="In hand")_heldButton=button;
            }
            _info=UI3D.Label(_content.transform,new Vector3(-W*.5f+.025f,H*.5f-.17f,-.003f),"",6.5f,TextAnchor.UpperLeft);
            BuildRing();Render();
            _content.SetActive(false);
        }

        public void Show(){if(_content!=null&&!_content.activeSelf)PanelDock.Toggle(_content);StartCoroutine(StartCamera());}

        // ------------------------------------------------------------ camera
        IEnumerator StartCamera()
        {
            if(!RigRefs.IsXR||_camera!=null)yield break;
#if UNITY_ANDROID && !UNITY_EDITOR
            const string permission="horizonos.permission.HEADSET_CAMERA";
            if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
            {
                UnityEngine.Android.Permission.RequestUserPermission(permission);
                for(int i=0;i<120&&!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission);i++)yield return new WaitForSeconds(.1f);
                if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission)){AppStatus.Set("Scanning needs camera permission");yield break;}
            }
#endif
            _camera=gameObject.AddComponent<Meta.XR.PassthroughCameraAccess>();_camera.enabled=true;
            for(int i=0;i<100&&!_camera.IsPlaying;i++)yield return new WaitForSeconds(.1f);
            _cameraReady=_camera.IsPlaying;if(!_cameraReady)AppStatus.Set("The headset camera did not start; scanning needs a Quest 3 or 3S");
        }

        /// <summary>Pinhole numbers for an image of <paramref name="width"/> × <paramref name="height"/> pixels (top-left
        /// origin) taken from the camera's own ray model, so the sensor crop and principal point are honoured exactly.</summary>
        public static Vector4 ImageIntrinsics(Func<Vector2,Vector3> localRay,int width,int height)
        {
            var lo=localRay(Vector2.zero);var hi=localRay(Vector2.one);
            float a=lo.x/lo.z,b=hi.x/hi.z-a;     // x/z = a + b·u   (u right)
            float c=lo.y/lo.z,d=hi.y/hi.z-c;     // y/z = c + d·v   (v up)
            return new Vector4(width/b,height/d,-a*width/b,(c+d)*height/d); // fx, fy, cx, cy
        }

        void Update()
        {
            if(!_autoOn||_uploading||_scan==null||!_cameraReady||_camera==null||!_camera.IsPlaying)return;
            if(_held){UpdateHeld();return;}
            var pose=_camera.GetCameraPose();float now=Time.unscaledTime;
            bool steady=false;
            if(_previousAt>0&&now-_previousAt>1e-3f)
            {
                float dt=now-_previousAt;
                steady=Vector3.Distance(pose.position,_previous.position)/dt<.25f&&Quaternion.Angle(pose.rotation,_previous.rotation)/dt<25f;
            }
            _previous=pose;_previousAt=now;
            bool moved=!_haveShot||Vector3.Distance(pose.position,_lastShot.position)>.06f||Quaternion.Angle(pose.rotation,_lastShot.rotation)>10f;
            if(steady&&moved)StartCoroutine(TakePhoto(false));
        }

        /// <summary>In-hand auto photos: one each time the part has turned 10° (or moved 5 cm) relative to the camera and
        /// both the part and the head are held still for a moment, with the part in the middle of the view.</summary>
        void UpdateHeld()
        {
            var hand=HeldHand.Sample(RigRefs.Head);if(!hand.Tracked){_prevRelAt=0;_heldSteady=false;return;}
            var pose=_camera.GetCameraPose();var rel=Relative(pose,hand.Wrist);float now=Time.unscaledTime;
            // Compared over 0.15 s rather than frame to frame, so hand-tracking jitter is not read as movement.
            if(_prevRelAt<=0||now-_prevRelAt>=.15f)
            {
                _heldSteady=_prevRelAt>0&&HeldSteady(rel,_prevRel,pose,_previous,now-_prevRelAt);
                _prevRel=rel;_previous=pose;_prevRelAt=now;
            }
            bool inView=Vector3.Angle(pose.rotation*Vector3.forward,hand.GripCentre-pose.position)<25f&&Vector3.Distance(hand.GripCentre,pose.position)<.8f;
            if(_heldSteady&&inView&&HeldMoved(rel,_lastRel,_haveShot)){_heldSteady=false;StartCoroutine(TakePhoto(false));}
        }
        public static Pose Relative(Pose camera,Pose wrist){var inv=Quaternion.Inverse(wrist.rotation);return new Pose(inv*(camera.position-wrist.position),inv*camera.rotation);}
        public static bool HeldSteady(Pose rel,Pose previousRel,Pose world,Pose previousWorld,float dt)=>
            dt>1e-3f&&Quaternion.Angle(rel.rotation,previousRel.rotation)/dt<15f&&Vector3.Distance(rel.position,previousRel.position)/dt<.08f&&Quaternion.Angle(world.rotation,previousWorld.rotation)/dt<20f;
        public static bool HeldMoved(Pose rel,Pose last,bool haveShot)=>!haveShot||Quaternion.Angle(rel.rotation,last.rotation)>10f||Vector3.Distance(rel.position,last.position)>.05f;

        IEnumerator TakePhoto(bool manual)
        {
            if(_uploading)yield break;
            if(_scan==null){yield return NewScan();if(_scan==null)yield break;}
            if(!_cameraReady||_camera==null){if(manual)AppStatus.Set("The headset camera is not running");yield break;}
            var texture=_camera.GetTexture();var pose=_camera.GetCameraPose();
            if(texture==null||texture.width<32)yield break;
            var cam=_camera;
            var k=ImageIntrinsics(v=>cam.ViewportPointToRay(v,new Pose(Vector3.zero,Quaternion.identity)).direction,texture.width,texture.height);
            if(_held)
            {
                var hand=HeldHand.Sample(RigRefs.Head);
                if(!hand.Tracked){if(manual)AppStatus.Set("Your free hand is not tracked · hold the part in front of you with that hand in view");yield break;}
                yield return SubmitHeldFrame(texture,pose,hand,k);yield break;
            }
            _lastShot=pose;_haveShot=true;
            yield return SubmitFrame(texture,pose.position,pose.rotation,k);
        }

        /// <summary>Uploads one photo with where the camera was (Unity world) and its pinhole numbers (fx, fy, cx, cy in
        /// pixels of the uploaded image). Also used by the integration checks with a rendered camera.</summary>
        public IEnumerator SubmitFrame(Texture texture,Vector3 position,Quaternion rotation,Vector4 k,JObject extra=null)
        {
            if(_scan==null)yield break;_uploading=true;
            int width=texture.width,height=texture.height;
            var rt=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);var previous=RenderTexture.active;
            Graphics.Blit(texture,rt);RenderTexture.active=rt;
            var frame=new Texture2D(width,height,TextureFormat.RGB24,false);frame.ReadPixels(new Rect(0,0,width,height),0,0);frame.Apply();
            var jpeg=frame.EncodeToJPG(90);RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);Destroy(frame);
            var body=new JObject{["image_b64"]=Convert.ToBase64String(jpeg),["position"]=new JArray(position.x,position.y,position.z),
                ["rotation"]=new JArray(rotation.x,rotation.y,rotation.z,rotation.w),
                ["intrinsics"]=new JObject{["fx"]=k.x,["fy"]=k.y,["cx"]=k.z,["cy"]=k.w,["width"]=width,["height"]=height}};
            if(extra!=null)foreach(var property in extra.Properties())body[property.Name]=property.Value;
            yield return StorePanel.CallJson("POST","/scans/"+(string)_scan["scan_id"]+"/frames",body,r=>{if(r is JObject s)_scan=s;},null,30);
            _uploading=false;try{Render();}catch(Exception e){Debug.LogException(e);}Haptics.Pulse(.15f,.02f,true);
        }

        /// <summary>One in-hand photo (HSET-40): the camera pose in the holding wrist's frame, which the part is fixed in while
        /// one grip lasts, with the room pose, the grip number and every tracked hand as capsules in the camera's own frame
        /// (x right, y up, z forward) so the PC can black the fingers out. Also used by the integration checks.</summary>
        public IEnumerator SubmitHeldFrame(Texture texture,Pose camera,HeldHandSample hand,Vector4 k)
        {
            var rel=Relative(camera,hand.Wrist);var toCamera=Quaternion.Inverse(camera.rotation);
            var hands=new JArray();
            foreach(var c in hand.Capsules)
            {
                if(hands.Count>=80)break;
                var a=toCamera*(c.A-camera.position);var b=toCamera*(c.B-camera.position);
                hands.Add(new JArray(a.x,a.y,a.z,b.x,b.y,b.z,c.Radius));
            }
            _lastRel=rel;_haveShot=true;
            var extra=new JObject{["world_position"]=new JArray(camera.position.x,camera.position.y,camera.position.z),
                ["world_rotation"]=new JArray(camera.rotation.x,camera.rotation.y,camera.rotation.z,camera.rotation.w),["grip"]=_grip,["hands"]=hands};
            yield return SubmitFrame(texture,rel.position,rel.rotation,k,extra);
        }

        // ------------------------------------------------------------ steps
        public IEnumerator NewScan(){yield return NewScan("table",null);}
        /// <summary>A table scan, or with <paramref name="mode"/> "held" an in-hand scan whose crop centre
        /// <paramref name="gripCentre"/> is in the holding wrist's frame.</summary>
        public IEnumerator NewScan(string mode,Vector3? gripCentre)
        {
            var body=new JObject{["name"]="Scan "+DateTime.Now.ToString("MMM d HH:mm",CultureInfo.InvariantCulture),["mode"]=mode};
            if(gripCentre is Vector3 g){body["target_center"]=new JArray(g.x,g.y,g.z);body["target_radius"]=.15f;}
            JToken made=null;yield return StorePanel.CallJson("POST","/scans",body,r=>made=r);
            if(made is JObject scan)
            {
                _scan=scan;_haveShot=false;_grip=0;
                if(mode!="held")AppStatus.Set("New scan · walk slowly around the object, keep it centred, then add a few views from above");
            }
            Render();
        }
        void ToggleHeld(){if(_held)StopHeld("In-hand scanning off");else StartCoroutine(StartHeld());}
        /// <summary>Turns on hand tracking next to the controller, waits for the free hand and starts an in-hand scan with
        /// auto photos.</summary>
        public IEnumerator StartHeld()
        {
            HeldHand.SetHandsWithControllers(true);
            AppStatus.Set("In-hand scan · keep the controller in one hand, put the other controller down and pick up the part with that hand");
            HeldHandSample hand=null;
            for(int i=0;i<300;i++){hand=HeldHand.Sample(RigRefs.Head);if(hand.Tracked)break;yield return new WaitForSeconds(.1f);}
            if(hand==null||!hand.Tracked){StopHeld("No free hand was tracked · put one controller down and hold the part in front of you with that hand");yield break;}
            yield return NewScan("held",Quaternion.Inverse(hand.Wrist.rotation)*(hand.GripCentre-hand.Wrist.position));
            if(_scan==null){StopHeld(null);yield break;}
            _held=true;_autoOn=true;_auto?.SetSelected(true);_heldButton?.SetSelected(true);_prevRelAt=0;
            AppStatus.Set("Hold the part 30–40 cm from your eyes, keep your head still and turn it slowly, pausing at each angle · New grip, then a new hold, shows the side under your fingers");
            Render();
        }
        void StopHeld(string message)
        {
            bool wasHeld=_held;_held=false;_autoOn=false;_auto?.SetSelected(false);_heldButton?.SetSelected(false);
            HeldHand.SetHandsWithControllers(false);if(message!=null)AppStatus.Set(message);if(wasHeld)Render();
        }
        void NewGrip()
        {
            if(!_held){AppStatus.Set("New grip is for in-hand scans · tap In hand first");return;}
            _grip=Mathf.Min(_grip+1,20);_haveShot=false;
            AppStatus.Set("Grip "+(_grip+1)+" · hold the part a new way so the hidden side shows, then keep turning it slowly");Render();
        }
        void ToggleAuto()
        {
            _autoOn=!_autoOn;_auto.SetSelected(_autoOn);
            if(_autoOn&&_scan==null)StartCoroutine(NewScan());
            AppStatus.Set(_autoOn?"Auto photos on · move slowly, pause briefly at each spot":"Auto photos off");
        }
        public IEnumerator Build(string quality="detailed")
        {
            if(_scan==null){AppStatus.Set("Start a scan and take photos first");yield break;}
            _autoOn=false;_auto?.SetSelected(false);StopHeld(null);
            JToken started=null;yield return StorePanel.CallJson("POST","/scans/"+(string)_scan["scan_id"]+"/reconstruct",new{quality},r=>started=r);
            if(!(started is JObject s))yield break;_scan=s;Render();
            AppStatus.Set("Building the scan on the PC · this takes a few minutes");
            while(_scan!=null&&(string)_scan["status"]=="reconstructing")
            {
                yield return new WaitForSecondsRealtime(2);
                JToken latest=null;yield return StorePanel.CallJson("GET","/scans/"+(string)_scan["scan_id"],null,r=>latest=r);
                if(latest is JObject l){_scan=l;Render();}
            }
            if((string)_scan?["status"]=="done"){Haptics.Pulse(.4f,.08f);AppStatus.Set("Scan ready · "+Measured(_scan["result"])+" · Import places it on the real object");}
            else AppStatus.Set("Scan not built: "+(string)_scan?["error"]);
        }
        IEnumerator Stop()
        {
            _autoOn=false;_auto?.SetSelected(false);StopHeld(null);
            if(_scan!=null&&(string)_scan["status"]=="reconstructing")yield return StorePanel.CallJson("POST","/scans/"+(string)_scan["scan_id"]+"/stop",null,r=>{if(r is JObject s)_scan=s;});
            Render();
        }
        /// <summary>Loads the finished mesh at its measured place and size. Returns the model through <paramref name="done"/>.</summary>
        public IEnumerator Import(Action<ParametricModel> done=null)
        {
            if(_scan==null||(string)_scan["status"]!="done"){AppStatus.Set("Build the scan first");yield break;}
            string id=(string)_scan["scan_id"];var result=_scan["result"];
            using var request=UnityWebRequest.Get(BackendClient.Instance.baseUrl.TrimEnd('/')+"/scans/"+id+"/mesh");request.timeout=120;
            yield return request.SendWebRequest();
            if(request.result!=UnityWebRequest.Result.Success){AppStatus.Set("Scan mesh download failed: "+request.error);yield break;}
            var task=BackendClient.LoadGltf(request.downloadHandler.data);while(!task.IsCompleted)yield return null;
            if(task.IsFaulted||task.Result==null){AppStatus.Set("Scan mesh could not be opened");yield break;}
            WorkspaceHistory.Record();
            var go=new GameObject("Scan "+(string)_scan["name"]);go.transform.SetParent(WorkspaceState.Models,false);
            var c=(JArray)result["center"];go.transform.SetPositionAndRotation(new Vector3((float)c[0],(float)c[1],(float)c[2]),Quaternion.identity);
            go.transform.localScale=Vector3.one/Mathf.Max(WorkspaceState.ViewScale,1e-6f);
            var model=go.AddComponent<ParametricModel>();model.DisplayName=(string)_scan["name"];model.ScaleCalibrated=true;model.IsLocked=true;
            model.Provenance="Photogrammetry scan · "+(int)result["registered"]+" of "+(int)result["frames_total"]+" photos · camera positions agree ±"+((double)result["alignment_rms_mm"]).ToString("0.0",CultureInfo.InvariantCulture)+" mm · measured, not editable CAD";
            if(!model.AdoptGltf(task.Result)){Destroy(go);AppStatus.Set("Scan file has no mesh geometry");yield break;}
            model.Select();_lastImported=id;
            if((string)result["mode"]=="held")
            {
                model.IsLocked=false;   // the part has left the hand, so there is no real object to stay aligned with
                AppStatus.Set("Scan placed where the part was in your hand · "+Measured(result)+" · grab it to move it; build CAD parts against it");
            }
            else AppStatus.Set("Scan placed on the real object · "+Measured(result)+" · it is locked; build CAD parts against it");
            done?.Invoke(model);
        }

        // ------------------------------------------------------------ display
        void BuildRing()
        {
            _ring=new GameObject("Scan coverage ring");
            for(int band=0;band<2;band++)for(int i=0;i<12;i++)
            {
                var cell=GameObject.CreatePrimitive(PrimitiveType.Cube);Destroy(cell.GetComponent<Collider>());cell.transform.SetParent(_ring.transform,false);
                float a=(i+.5f)*Mathf.PI*2/12;float radius=band==0?1f:.8f;cell.transform.localPosition=new Vector3(Mathf.Sin(a)*radius,band==0?0:.35f,Mathf.Cos(a)*radius);
                cell.transform.localRotation=Quaternion.Euler(0,(i+.5f)*30,0);cell.transform.localScale=new Vector3(.42f,.06f,.06f);
                var r=cell.GetComponent<Renderer>();r.sharedMaterial=UI3D.ColorMaterial(new Color(.4f,.4f,.45f));_cells.Add(r);
            }
            _ring.SetActive(false);
        }
        void Render()
        {
            if(_info==null)return;
            if(_scan==null){_info.text="New scan, turn on Auto, then walk slowly around the object\nkeeping it in the middle of your view. Add views from above.\nAbout 40–80 photos. Matte, textured objects scan best;\nshiny or plain surfaces need a dusting of powder or tape marks.\nSmall part? In hand: hold it in your free hand and turn it.";_ring.SetActive(false);return;}
            string status=(string)_scan["status"];int count=(int?)_scan["frame_count"]??0;var cov=_scan["coverage"];
            bool held=(string)_scan["mode"]=="held";
            var lines=new List<string>();
            if(held)lines.Add(count+" photos in hand · grip "+(_grip+1)+(cov!=null?" · "+(int)cov["directions_covered"]+" of 12 sides seen":"")+(_autoOn?" · auto":""));
            else lines.Add(count+" photos"+(cov!=null?" · "+(int)cov["directions_covered"]+" of 12 directions · "+(int)cov["high_views"]+" from above":"")+(_autoOn?" · auto":""));
            if(!((bool?)_scan["colmap"]??false))lines.Add("COLMAP is not installed on the PC; photos are kept for later");
            if(status=="capturing"&&held)lines.Add(count<12?"Keep turning slowly with your head still: at least 12 photos, 30+ is better":"Enough to Build · New grip and more turning shows the side under your fingers");
            else if(status=="capturing")lines.Add(count<12?"Keep going: at least 12 photos, 40+ is better":(cov!=null&&(int)cov["directions_covered"]<10?"Walk further around: some sides have no photos yet":"Enough to Build; more views from above improve the top"));
            if(status=="reconstructing")lines.Add(((string)_scan["stage"])+" · "+Mathf.RoundToInt(((float?)_scan["progress"]??0)*100)+"%");
            if(status=="failed")lines.Add("Not built: "+AssistantPanel.Wrap((string)_scan["error"],56));
            if(status=="stopped")lines.Add("Stopped.");
            if(status=="done")lines.Add(Measured(_scan["result"])+"\nImport places it over the real object at its measured size.");
            _info.text=string.Join("\n",lines);
            // Coverage ring around the estimated object.
            if(!held&&cov!=null&&_scan["estimated_center"] is JArray centre)
            {
                _ring.SetActive(status=="capturing");
                float radius=Mathf.Clamp(_scan["target"] is JObject aim?(float?)aim["radius"]??.18f:.18f,.08f,.4f);
                _ring.transform.position=new Vector3((float)centre[0],(float)centre[1],(float)centre[2]);_ring.transform.localScale=Vector3.one*radius;
                for(int band=0;band<2;band++)for(int i=0;i<12;i++)
                {
                    int n=(int)cov[band==0?"low":"high"][i];
                    _cells[band*12+i].sharedMaterial=UI3D.ColorMaterial(n==0?new Color(.4f,.4f,.45f):n<3?new Color(1f,.72f,.25f):new Color(.35f,.9f,.45f));
                }
            }
            else _ring.SetActive(false);
        }
        static string Measured(JToken result)
        {
            if(result==null||result.Type==JTokenType.Null)return "";
            var s=(JArray)result["size_mm"];
            return "Size "+((double)s[0]).ToString("0.0",CultureInfo.InvariantCulture)+" × "+((double)s[1]).ToString("0.0",CultureInfo.InvariantCulture)+" × "+((double)s[2]).ToString("0.0",CultureInfo.InvariantCulture)+" mm · camera positions agree ±"+((double)result["alignment_rms_mm"]).ToString("0.0",CultureInfo.InvariantCulture)+" mm · "+(int)result["registered"]+"/"+(int)result["frames_total"]+" photos used"
                +((int?)result["grips"]>((int?)result["grips_joined"]??0)?" · "+((int)result["grips"]-(int)result["grips_joined"])+" grip(s) could not be joined: re-grip with a smaller turn so scanned faces stay in view":"");
        }
        void OnDestroy(){if(_ring!=null)Destroy(_ring);if(_held)HeldHand.SetHandsWithControllers(false);}
    }
}
