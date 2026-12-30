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
            // A wide, thick bar (owner, Quest 2026-12-08: moving and pinning palettes was awkward): easy to hit at a third size.
            var go=new GameObject("Move panel grip");go.transform.SetParent(panel,false);go.transform.localPosition=new Vector3(-.04f,top+.03f,-.005f);
            go.layer=5;
            var collider=go.AddComponent<BoxCollider>();collider.size=new Vector3(.40f,.06f,.02f);
            UI3D.Quad(go.transform,Vector3.zero,new Vector2(.40f,.022f),new Color(.1f,.7f,.85f));
            go.AddComponent<PanelDragHandle>()._panel=panel;
            var anchor=panel.GetComponent<ControllerPaletteAnchor>();if(anchor==null)anchor=panel.gameObject.AddComponent<ControllerPaletteAnchor>();
            var pin=UI3D.IconButton(panel,new Vector3(.23f,top+.03f,-.007f),new Vector2(.075f,.065f),"pin","Pin",anchor.Toggle,UI3D.ViewTint);
            pin.gameObject.name="Pin or float palette";anchor.AttachPinButton(pin);
        }
        public void OnDragStart(Vector3 point)
        {
            var anchor=_panel.GetComponent<ControllerPaletteAnchor>();
            if(anchor!=null&&anchor.Pinned)
            {
                // Leaving the hand: grow to floating size around the grabbed bar so it stays under the ray.
                anchor.SetPinned(false,true);
            }
            _normal=RigRefs.Head==null?Vector3.forward:RigRefs.Head.forward;_offset=point;
            Place(point);
        }
        public void OnDrag(Vector3 point,Ray ray)
        {
            var plane=new Plane(_normal,_offset);
            Place(plane.Raycast(ray,out float t)?ray.GetPoint(t):point);
        }
        /// <summary>Puts the panel so its grab bar sits at the ray, facing the head (the bar's offset is in panel space,
        /// so the size change when it leaves the hand does not throw it off the ray).</summary>
        void Place(Vector3 barAt)
        {
            if(RigRefs.Head!=null)_panel.rotation=Quaternion.LookRotation(barAt-RigRefs.Head.position,Vector3.up);
            _panel.position=barAt-_panel.rotation*Vector3.Scale(transform.localPosition,_panel.localScale);
        }
        public void OnDragEnd(){_panel.GetComponent<ControllerPaletteAnchor>()?.DroppedAt(transform.position);}
    }
}
