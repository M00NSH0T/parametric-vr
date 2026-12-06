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
        static bool _restoreWorkbench;
        public static void Register(GameObject panel){Panels.RemoveAll(p=>p==null);Panels.Add(panel);}
        /// <summary>The workbench was hidden to make room for another palette on the controller: show it again when that closes.</summary>
        public static void WorkbenchSteppedAside(){_restoreWorkbench=true;}
        public static void CloseAll()
        {
            foreach(var panel in Panels)if(panel!=null)panel.SetActive(false);
            if(_restoreWorkbench&&WorkbenchPanel.Instance!=null)WorkbenchPanel.Instance.gameObject.SetActive(true);
            _restoreWorkbench=false;
            foreach(var parameters in Object.FindObjectsByType<ParameterPanel>(FindObjectsInactive.Include,FindObjectsSortMode.None))parameters.SetContextVisible(true);
            DimensionHandles.AttachTo(ParametricModel.Selected);
        }
        public static void Toggle(GameObject panel)
        {
            if(panel==null)return;bool open=!panel.activeSelf;
            foreach(var other in Panels)if(other!=null)other.SetActive(false);
            panel.SetActive(open);
            if(open)
            {
                if(WorkbenchPanel.Instance!=null){_restoreWorkbench|=WorkbenchPanel.Instance.gameObject.activeSelf;WorkbenchPanel.Instance.gameObject.SetActive(false);}
                panel.GetComponent<ControllerPaletteAnchor>()?.Opened();
            }
            else if(_restoreWorkbench&&WorkbenchPanel.Instance!=null){WorkbenchPanel.Instance.gameObject.SetActive(true);_restoreWorkbench=false;}
            if(open)DirectEditHandles.Enabled=false;
            foreach(var parameters in Object.FindObjectsByType<ParameterPanel>(FindObjectsInactive.Include,FindObjectsSortMode.None))parameters.SetContextVisible(!open);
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
            var anchor=panel.GetComponent<ControllerPaletteAnchor>();if(anchor==null)anchor=panel.gameObject.AddComponent<ControllerPaletteAnchor>();
            UI3D.Button(panel,new Vector3(.15f,top+.018f,-.007f),new Vector2(.09f,.029f),"Pin / float",anchor.Toggle);
        }
        public void OnDragStart(Vector3 point){_panel.GetComponent<ControllerPaletteAnchor>()?.SetPinned(false);_offset=_panel.position-point;_normal=RigRefs.Head==null?Vector3.forward:RigRefs.Head.forward;}
        public void OnDrag(Vector3 point,Ray ray)
        {var plane=new Plane(_normal,_panel.position-_offset);if(plane.Raycast(ray,out float t))_panel.position=ray.GetPoint(t)+_offset;}
        public void OnDragEnd(){}
    }
}
