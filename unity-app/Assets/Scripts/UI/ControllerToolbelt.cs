using System;
using ParametricVR.Core;
using ParametricVR.Interaction;
using UnityEngine;

namespace ParametricVR.UI
{
    public enum WorkshopTool { Select, PushPull, Mate, Library, Robotics, Engineering, Camera, Create, Sketch, Fasten, Gears, Sweep }

    /// <summary>Hold the right stick, flick toward a tool, release to commit.</summary>
    public class ControllerToolbelt : MonoBehaviour
    {
        public static ControllerToolbelt Instance;
        public static bool QuickOpen { get; private set; }
        public WorkshopTool ActiveTool { get; private set; }
        GameObject _wheel;TextMesh _hint;readonly UIButton[] _buttons=new UIButton[8];int _choice=-1;
        // Eight icon slots, clockwise from the top (owner: graphical menus, few words).
        static readonly (WorkshopTool tool,string glyph,string name)[] Slots={(WorkshopTool.Select,"select","Select"),(WorkshopTool.PushPull,"pushpull","Push / pull"),
            (WorkshopTool.Sketch,"sketch","Sketch / cut"),(WorkshopTool.Fasten,"fasten","Fasten"),(WorkshopTool.Mate,"mate","Mate"),
            (WorkshopTool.Library,"library","Parts"),(WorkshopTool.Gears,"ratio","Gears"),(WorkshopTool.Robotics,"robot","Robotics")};
        static Color Tint(WorkshopTool tool)=>tool==WorkshopTool.Select||tool==WorkshopTool.Library?UI3D.ViewTint:tool==WorkshopTool.Sketch?UI3D.CreateTint:tool==WorkshopTool.Robotics?UI3D.RunTint:UI3D.EditTint;
        void Awake(){Instance=this;QuickOpen=false;}
        void Start()
        {
            _wheel=new GameObject("Controller quick tools");
            for(int i=0;i<8;i++)
            {
                var slot=Slots[i];float a=(90-i*45)*Mathf.Deg2Rad;
                _buttons[i]=UI3D.IconButton(_wheel.transform,new Vector3(Mathf.Cos(a)*.16f,Mathf.Sin(a)*.16f,-.004f),new Vector2(.082f,.078f),slot.glyph,slot.name.Split(' ')[0],()=>Activate(slot.tool),Tint(slot.tool));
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
                if(ParametricVR.Interaction.GrabManager.RightHolding)return;
                if(OVRInput.Get(OVRInput.Button.PrimaryHandTrigger,OVRInput.Controller.RTouch)||OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger,OVRInput.Controller.RTouch)){AppStatus.Set("Release grip and trigger before choosing a tool");return;}
                QuickOpen=true;_choice=-1;_wheel.SetActive(true);
            }
            if(!QuickOpen)return;
            var axis=OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick,OVRInput.Controller.RTouch);
            int choice=axis.magnitude>.45f?Mathf.RoundToInt((90-Mathf.Atan2(axis.y,axis.x)*Mathf.Rad2Deg+360)/45)%8:-1;
            if(choice!=_choice){_choice=choice;for(int i=0;i<8;i++)_buttons[i].SetHover(i==choice);_hint.text=choice<0?"Quick tools\nFlick · release":Slots[choice].name+"\nRelease to select";}
            if(OVRInput.GetUp(OVRInput.Button.PrimaryThumbstick,OVRInput.Controller.RTouch))
            {QuickOpen=false;_wheel.SetActive(false);if(_choice>=0)Activate(Slots[_choice].tool);}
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
            CadToolsPanel.Instance?.CancelPlace();FastenTool.Cancel();GearMesh.Cancel();MeasureTool.Cancel();CombineTool.Cancel();
            if(tool!=WorkshopTool.Sketch&&tool!=WorkshopTool.Sweep&&SketchTool.Active)SketchTool.End();
            switch(tool)
            {
                case WorkshopTool.Mate:AssemblySystem.BeginMate();break;
                case WorkshopTool.Library:PartsLibraryPanel.Instance?.Show("sections");break;
                case WorkshopTool.Sketch:SketchTool.Begin();break;
                case WorkshopTool.Sweep:SketchTool.BeginSweep();break;
                case WorkshopTool.Fasten:FastenTool.Begin();break;
                case WorkshopTool.Gears:PartsLibraryPanel.Instance?.Show("ratio");break;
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
            Pinned=value&&RigRefs.IsXR;transform.localScale=Vector3.one*(Pinned ? .72f : 1f);if(Pinned&&isActiveAndEnabled)Claim();
            AppStatus.Set(Pinned?"Palette pinned to your left controller":"Palette floating · drag its cyan handle to reposition");
        }
        void OnEnable(){if(Pinned)Claim();}
        /// <summary>One palette on the left controller at a time (owner, Quest test 2026-12-06: a second menu pinned to the same
        /// controller blended into the first). The palette now shown takes the spot; any other palette pinned there is hidden,
        /// and the workbench comes back when the newer one closes. Floating palettes are left where the user put them.</summary>
        void Claim()
        {
            foreach(var other in FindObjectsByType<ControllerPaletteAnchor>(FindObjectsSortMode.None))
            {
                if(other==this||!other.Pinned||!other.gameObject.activeSelf)continue;
                if(other.GetComponent<WorkbenchPanel>()!=null)PanelDock.WorkbenchSteppedAside();
                other.gameObject.SetActive(false);
            }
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
