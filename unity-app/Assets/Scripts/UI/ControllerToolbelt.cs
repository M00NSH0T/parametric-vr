using System;
using ParametricVR.Core;
using ParametricVR.Interaction;
using UnityEngine;

namespace ParametricVR.UI
{
    public enum WorkshopTool { Select, PushPull, Mate, Library, Robotics, Engineering, Camera, Create }

    /// <summary>Hold the right stick, flick toward a tool, release to commit.</summary>
    public class ControllerToolbelt : MonoBehaviour
    {
        public static ControllerToolbelt Instance;
        public static bool QuickOpen { get; private set; }
        public WorkshopTool ActiveTool { get; private set; }
        GameObject _wheel;TextMesh _hint;readonly UIButton[] _buttons=new UIButton[8];int _choice=-1;
        readonly string[] _names={"Select","Push / pull","Mate","Library","Robotics","Engineering","Camera","Create"};
        void Awake(){Instance=this;QuickOpen=false;}
        void Start()
        {
            _wheel=new GameObject("Controller quick tools");
            for(int i=0;i<8;i++)
            {
                int tool=i;float a=(90-i*45)*Mathf.Deg2Rad;
                _buttons[i]=UI3D.Button(_wheel.transform,new Vector3(Mathf.Cos(a)*.16f,Mathf.Sin(a)*.16f,-.004f),new Vector2(.112f,.045f),_names[i],()=>Activate((WorkshopTool)tool));
            }
            _hint=UI3D.Label(_wheel.transform,Vector3.zero,"Quick tools\nFlick · release",7,TextAnchor.MiddleCenter);
            _wheel.SetActive(false);
        }
        void Update()
        {
            if(!RigRefs.IsXR)
            {
                if(Input.GetKeyDown(KeyCode.Tab))WorkbenchPanel.Instance?.TogglePalette();
                return;
            }
            if(OVRInput.GetDown(OVRInput.Button.PrimaryThumbstick,OVRInput.Controller.LTouch))WorkbenchPanel.Instance?.TogglePalette();
            if(OVRInput.GetDown(OVRInput.Button.PrimaryThumbstick,OVRInput.Controller.RTouch))
            {
                if(OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.RTouch)||OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.RTouch)){AppStatus.Set("Release grip and trigger before choosing a tool");return;}
                QuickOpen=true;_choice=-1;_wheel.SetActive(true);
            }
            if(!QuickOpen)return;
            var axis=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,OVRInput.Controller.RTouch);
            int choice=axis.magnitude>.45f?Mathf.RoundToInt((90-Mathf.Atan2(axis.y,axis.x)*Mathf.Rad2Deg+360)/45)%8:-1;
            if(choice!=_choice){_choice=choice;for(int i=0;i<8;i++)_buttons[i].SetHover(i==choice);_hint.text=choice<0?"Quick tools\nFlick · release":_names[choice]+"\nRelease to select";}
            if(OVRInput.GetUp(OVRInput.Button.PrimaryThumbstick,OVRInput.Controller.RTouch))
            {QuickOpen=false;_wheel.SetActive(false);if(_choice>=0)Activate((WorkshopTool)_choice);}
        }
        void LateUpdate()
        {
            if(!QuickOpen||RigRefs.RightHand==null||RigRefs.Head==null)return;
            _wheel.transform.position=RigRefs.RightHand.position+RigRefs.Head.forward*.12f+Vector3.up*.05f;
            _wheel.transform.rotation=Quaternion.LookRotation(_wheel.transform.position-RigRefs.Head.position,Vector3.up);
        }
        public void Activate(WorkshopTool tool)
        {
            ActiveTool=tool;QuickOpen=false;if(_wheel!=null)_wheel.SetActive(false);
            PanelDock.CloseAll();
            DirectEditHandles.Enabled=tool==WorkshopTool.PushPull;
            if(tool!=WorkshopTool.Mate)AssemblySystem.PickingMate=false;
            CadToolsPanel.Instance?.CancelPlace();
            switch(tool)
            {
                case WorkshopTool.Mate:AssemblySystem.BeginMate();break;
                case WorkshopTool.Library:HardwareLibraryPanel.Instance?.Show();break;
                case WorkshopTool.Robotics:RoboticsPanel.Instance?.Toggle();break;
                case WorkshopTool.Engineering:EngineeringPanel.Instance?.Toggle();break;
                case WorkshopTool.Camera:AcquisitionPanel.Instance?.Toggle();break;
                case WorkshopTool.Create:WorkbenchPanel.Instance?.ShowPage("Create");break;
            }
            if(tool==WorkshopTool.Select)AppStatus.Set("Select / move · trigger to select · grip to move and turn");
            if(tool==WorkshopTool.PushPull)AppStatus.Set("Push / pull · touch a face or amber grip and move the controller");
        }
        void OnDestroy(){QuickOpen=false;if(_wheel!=null)Destroy(_wheel);}
    }

    public class ControllerPaletteAnchor : MonoBehaviour
    {
        public bool Pinned {get;private set;}
        bool _opened;
        public void Opened(){if(!_opened){_opened=true;if(RigRefs.IsXR)SetPinned(true);}}
        public void Toggle(){SetPinned(!Pinned);}
        public void SetPinned(bool value)
        {
            Pinned=value&&RigRefs.IsXR;transform.localScale=Vector3.one*(Pinned ? .72f : 1f);
            AppStatus.Set(Pinned?"Palette pinned to your left controller":"Palette floating · drag its cyan handle to reposition");
        }
        void LateUpdate()
        {
            if(!Pinned||RigRefs.LeftHand==null||RigRefs.Head==null||RigRefs.LeftHand.position.sqrMagnitude<.01f)return;
            transform.position=RigRefs.LeftHand.position+Vector3.up*.16f+RigRefs.Head.forward*.10f;
            var direction=transform.position-RigRefs.Head.position;
            if(direction.sqrMagnitude>.01f)transform.rotation=Quaternion.LookRotation(direction,Vector3.up);
        }
    }
}
