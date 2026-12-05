using System.Collections.Generic;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.Interaction;
using UnityEngine;

namespace ParametricVR.UI
{
    public static class PanelDock
    {
        static readonly List<GameObject> Panels=new List<GameObject>();
        public static void Register(GameObject panel){Panels.RemoveAll(p=>p==null);Panels.Add(panel);}
        public static void Toggle(GameObject panel)
        {
            if(panel==null)return;bool open=!panel.activeSelf;
            foreach(var other in Panels)if(other!=null)other.SetActive(false);
            panel.SetActive(open);
            if(open)DirectEditHandles.Enabled=false;
            foreach(var parameters in Object.FindObjectsByType<ParameterPanel>(FindObjectsInactive.Include,FindObjectsSortMode.None))parameters.gameObject.SetActive(!open);
            DimensionHandles.AttachTo(open?null:ParametricModel.Selected);
        }
    }
    public class PanelDragHandle : MonoBehaviour,IPointerDraggable
    {
        Transform _panel;Vector3 _offset,_normal;
        public static void Create(Transform panel,float top)
        {
            var go=new GameObject("Move panel grip");go.transform.SetParent(panel,false);go.transform.localPosition=new Vector3(0,top+.018f,-.005f);
            go.layer=5;
            var collider=go.AddComponent<BoxCollider>();collider.size=new Vector3(.17f,.028f,.02f);
            UI3D.Quad(go.transform,Vector3.zero,new Vector2(.17f,.008f),new Color(.1f,.7f,.85f));
            go.AddComponent<PanelDragHandle>()._panel=panel;
        }
        public void OnDragStart(Vector3 point){_offset=_panel.position-point;_normal=RigRefs.Head==null?Vector3.forward:RigRefs.Head.forward;}
        public void OnDrag(Vector3 point,Ray ray)
        {var plane=new Plane(_normal,_panel.position-_offset);if(plane.Raycast(ray,out float t))_panel.position=ray.GetPoint(t)+_offset;}
        public void OnDragEnd(){}
    }
}
