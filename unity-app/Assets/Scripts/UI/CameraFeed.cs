using System;
using System.IO;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.UI
{
    /// <summary>
    /// Live picture from a camera carried by the assembly (first-person view while test
    /// driving or flying). A library camera looks out of its marked lens; any other part
    /// gets a view from its surface in the direction the user faced when the view started.
    /// Renders mono at low resolution and frame rate (Quest budget) onto a screen quad on
    /// the robotics panel, and can save the current frame as a PNG for the AI bridge.
    /// </summary>
    public class CameraFeed : MonoBehaviour
    {
        public const int Width=320,Height=240;public const float FrameRate=15,DefaultFovDeg=60;
        public static bool Active=>_camera!=null&&_source!=null;
        public static ParametricModel Source=>_source;
        public static float HorizontalFovDeg{get;private set;}
        static Camera _camera;static RenderTexture _texture;static ParametricModel _source;static Renderer _screen;static float _next;static CameraFeed _runner;

        /// <summary>Shows the view from a part; the part already shown (or none) stops it.</summary>
        public static void Toggle(ParametricModel model)
        {
            if(model==null||model==_source){Stop();AppStatus.Set("Camera view off");return;}
            try{Begin(model,null);}catch(Exception e){AppStatus.Set(e.Message);}
        }
        public static object Begin(ParametricModel model,Vector3? worldDirection)
        {
            if(model==null)throw new ArgumentException("Select the part that carries the camera");
            Stop();
            Vector3 localPoint,localDir;float fov;
            if(model.OutputType=="camera"&&model.JointAxis.sqrMagnitude>.5f)
            {localPoint=model.JointPivot;localDir=model.JointAxis.normalized;fov=model.CameraFovDeg>0?model.CameraFovDeg:DefaultFovDeg;}
            else
            {
                var head=Camera.main!=null?Camera.main.transform.forward:Vector3.forward;
                var dir=(worldDirection??head);dir=dir.sqrMagnitude>1e-6f?dir.normalized:Vector3.forward;
                var bounds=WorldBounds(model);
                // Step out from the part's centre to its bounding surface along the view.
                var ray=new Ray(bounds.center+dir*(bounds.extents.magnitude*2+.01f),-dir);
                var point=bounds.IntersectRay(ray,out float distance)?ray.GetPoint(distance):bounds.center;
                localPoint=model.transform.InverseTransformPoint(point);localDir=model.transform.InverseTransformDirection(dir).normalized;fov=DefaultFovDeg;
            }
            var worldDir=model.transform.TransformDirection(localDir).normalized;
            var up=Vector3.ProjectOnPlane(Vector3.up,worldDir);if(up.sqrMagnitude<.01f)up=Vector3.ProjectOnPlane(model.transform.forward,worldDir);
            var go=new GameObject("Camera view");go.transform.SetParent(model.transform,false);
            go.transform.position=model.transform.TransformPoint(localPoint)+worldDir*.002f;
            go.transform.rotation=Quaternion.LookRotation(worldDir,up.normalized);
            _texture=new RenderTexture(Width,Height,16){name="Assembly camera view"};
            _camera=go.AddComponent<Camera>();_camera.enabled=false;_camera.targetTexture=_texture;_camera.stereoTargetEye=StereoTargetEyeMask.None;
            _camera.nearClipPlane=.003f;_camera.farClipPlane=60;_camera.cullingMask=~(1<<5); // the UI layer is not in the robot's view
            _camera.clearFlags=CameraClearFlags.SolidColor;_camera.backgroundColor=new Color(.16f,.17f,.19f);
            HorizontalFovDeg=fov;_camera.fieldOfView=2*Mathf.Atan(Mathf.Tan(fov*.5f*Mathf.Deg2Rad)*Height/Width)*Mathf.Rad2Deg;
            _source=model;_next=0;EnsureRunner();
            if(_screen!=null){_screen.material.mainTexture=_texture;_screen.gameObject.SetActive(true);}
            AppStatus.Set($"Camera view from {model.DisplayName}: {fov:0}° wide"+(model.OutputType=="camera"?" (lens from the supplier model; field of view assumed)":", looking the way you faced; select it again to stop"));
            return Report();
        }
        public static void Stop()
        {
            if(_camera!=null){_camera.targetTexture=null;Destroy(_camera.gameObject);}
            if(_texture!=null){_texture.Release();Destroy(_texture);}
            _camera=null;_texture=null;_source=null;
            if(_screen!=null){_screen.material.mainTexture=null;_screen.gameObject.SetActive(false);}
        }
        public static object Report()=>new{active=Active,source_id=_source!=null?_source.InstanceId:null,source=_source!=null?_source.DisplayName:null,
            horizontal_fov_deg=Active?HorizontalFovDeg:(float?)null,width=Width,height=Height,
            position_m=Active?V(_camera.transform.position):null,forward=Active?V(_camera.transform.forward):null};
        static float[] V(Vector3 v)=>new[]{v.x,v.y,v.z}; // Vector3 itself does not serialize (self-referencing 'normalized')
        /// <summary>Renders now and saves the frame to the exports folder; returns its path.</summary>
        public static string Capture()
        {
            if(!Active)throw new InvalidOperationException("Start a camera view first");
            _camera.Render();
            var previous=RenderTexture.active;RenderTexture.active=_texture;
            var image=new Texture2D(Width,Height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,Width,Height),0,0);image.Apply();
            RenderTexture.active=previous;
            string directory=Path.Combine(Application.persistentDataPath,"exports");Directory.CreateDirectory(directory);
            string path=Path.Combine(directory,"camera-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".png");
            File.WriteAllBytes(path,image.EncodeToPNG());Destroy(image);return path;
        }
        /// <summary>Screen quad (UVs 0..1) placed on a panel; hidden while no view runs.</summary>
        public static void AttachScreen(Transform parent,Vector3 localPosition,Vector2 size)
        {
            var go=new GameObject("Camera view screen");go.layer=5;go.transform.SetParent(parent,false);go.transform.localPosition=localPosition;
            var mesh=new Mesh{name="Camera screen"};float x=size.x*.5f,y=size.y*.5f;
            mesh.vertices=new[]{new Vector3(-x,-y,0),new Vector3(x,-y,0),new Vector3(x,y,0),new Vector3(-x,y,0)};
            mesh.uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};mesh.triangles=new[]{0,2,1,0,3,2};mesh.RecalculateNormals();mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh=mesh;_screen=go.AddComponent<MeshRenderer>();
            _screen.material=new Material(Shader.Find("Unlit/Texture")){mainTexture=_texture};
            go.SetActive(Active);
        }
        static void EnsureRunner(){if(_runner==null)_runner=new GameObject("Camera feed").AddComponent<CameraFeed>();}
        void LateUpdate()
        {
            if(_camera==null)return;
            if(_source==null){Stop();return;} // the part was deleted
            if(Time.unscaledTime<_next)return;_next=Time.unscaledTime+1/FrameRate;
            _camera.Render();
        }
        static Bounds WorldBounds(ParametricModel model)
        {
            var renderers=model.GetComponentsInChildren<Renderer>();if(renderers.Length==0)return new Bounds(model.transform.position,Vector3.one*.01f);
            var bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);return bounds;
        }
    }
}
