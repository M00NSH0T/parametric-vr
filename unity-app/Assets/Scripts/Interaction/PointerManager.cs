using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Unified pointer for XR and desktop. In XR it raycasts from the right
    /// controller with a visible laser (trigger = click/drag); on desktop it
    /// raycasts from the mouse (left button = click/drag).
    /// Targets implement IPointerClickable and/or IPointerDraggable.
    /// </summary>
    public class PointerManager : MonoBehaviour
    {
        public static PointerManager Instance { get; private set; }

        const float MaxDistance = 6f;
        LineRenderer _laser;
        IPointerDraggable _dragTarget;
        // Sweep selection (survey V16: Blocks line select, Maquette needle): parts touched by the ray while the trigger is held.
        readonly System.Collections.Generic.HashSet<ParametricModel> _sweepSeen=new System.Collections.Generic.HashSet<ParametricModel>();
        float _dragDepth;
        public static bool NearDragging { get; private set; }
        /// <summary>The dimension grip or value label the ray is on this frame (the stick fine-tunes it).</summary>
        public static DimensionFocusTarget HoverDimension { get; private set; }
        /// <summary>The fabrication station when the ray is on it (the stick moves it nearer or farther).</summary>
        public static FabricationStation HoverStation { get; private set; }
        public static Ray LastRay { get; private set; }
        ParametricModel _hover;
        UIButton _hoverButton;
        string _hoverDimensionKey="";

        void Awake()
        {
            Instance = this;
            var laserGo = new GameObject("Laser");
            laserGo.transform.SetParent(transform, false);
            _laser = laserGo.AddComponent<LineRenderer>();
            _laser.startWidth = 0.002f;
            _laser.endWidth = 0.0035f;
            _laser.material = new Material(Shader.Find("Sprites/Default"));
            _laser.startColor = new Color(0.4f, 0.75f, 1f, 0.85f);
            _laser.endColor = new Color(0.4f, 0.75f, 1f, 0.25f);
            _laser.positionCount = 2;
            _laser.enabled = false;
        }

        void Update()
        {
            HoverDimension=null;HoverStation=null;
            if(ControllerToolbelt.QuickOpen){_laser.enabled=false;return;}
            // The sketch tool reads the trigger itself; the laser still shows where it points.
            bool sketching=SketchTool.CapturesPointer||PathCopy.CapturesPointer||Sculpt.SculptTool.CapturesPointer;
            if (!TryGetRay(out var ray, out bool pressed, out bool down, out bool up))
            {
                _laser.enabled = false;
                return;
            }
            LastRay=ray;

            bool hitSomething = Physics.Raycast(ray, out var hit, MaxDistance);
            bool near=false;
            if(RigRefs.IsXR && RigRefs.RightHand!=null)
            {
                var direct=new Ray(RigRefs.RightHand.position-RigRefs.RightHand.forward*.06f,RigRefs.RightHand.forward);
                if(Physics.Raycast(direct,out var close,.14f)){hit=close;hitSomething=true;near=true;}
            }
            var hover=hitSomething?hit.collider.GetComponentInParent<ParametricModel>():null;
            if(hover!=_hover){if(_hover!=null)_hover.SetHighlight(false);_hover=hover;if(_hover!=null)_hover.SetHighlight(true);}
            var button=hitSomething?hit.collider.GetComponentInParent<UIButton>():null;
            var dimension=hitSomething?hit.collider.GetComponentInParent<DimensionFocusTarget>():null;
            HoverDimension=dimension;HoverStation=hitSomething?hit.collider.GetComponentInParent<FabricationStation>():null;
            string dimensionKey=dimension!=null&&dimension.Model!=null?dimension.Model.InstanceId+":"+dimension.Parameter:"";
            if(dimensionKey!=_hoverDimensionKey){_hoverDimensionKey=dimensionKey;if(dimension!=null&&!ThumbstickDimensionEditor.Adjusting)dimension.Focus();}
            if(button!=_hoverButton){if(_hoverButton!=null)_hoverButton.SetHover(false);_hoverButton=button;if(button!=null)button.SetHover(true);}

            if (RigRefs.IsXR)
            {
                _laser.enabled = true;
                _laser.SetPosition(0, ray.origin);
                _laser.SetPosition(1, hitSomething ? hit.point : ray.origin + ray.direction * 2f);
            }
            else
            {
                _laser.enabled = false;
            }

            if (down && hitSomething && !sketching)
            {
                var draggable = hit.collider.GetComponentInParent<IPointerDraggable>();
                if(draggable is FacePushPull)draggable=null;
                var editModel=hit.collider.GetComponentInParent<ParametricModel>();
                if(draggable==null&&editModel!=null&&DirectEditHandles.Enabled&&!AssemblySystem.PickingMate)
                {
                    NearDragging=near;
                    var face=editModel.GetComponent<FacePushPull>();if(face==null)face=editModel.gameObject.AddComponent<FacePushPull>();
                    if(face.Begin(hit.point,hit.normal))draggable=face;
                }
                if (draggable != null)
                {
                    _dragTarget = draggable;
                    _dragDepth = hit.distance;
                    NearDragging=near;
                    draggable.OnDragStart(hit.point);
                }
                else Click(hit);
            }

            if (down)
            {
                _sweepSeen.Clear();
                var first = hitSomething ? hit.collider.GetComponentInParent<ParametricModel>() : null;
                if (first != null) _sweepSeen.Add(first);
            }
            else if (pressed && _dragTarget == null && SpatialSelection.Multi && hitSomething && !sketching)
            {
                var swept = hit.collider.GetComponentInParent<ParametricModel>();
                if (swept != null && _sweepSeen.Add(swept) && !SpatialSelection.Contains(swept)) { swept.Select(); Interaction.Haptics.Pulse(.2f, .015f); }
            }
            if (pressed && _dragTarget != null)
            {
                _dragTarget.OnDrag(ray.origin + ray.direction * _dragDepth, ray);
            }

            if (up && _dragTarget != null)
            {
                _dragTarget.OnDragEnd();
                _dragTarget = null;
                NearDragging=false;
            }
        }

        /// <summary>What a trigger click does where the ray meets something that is not dragged: press a button, or act on a
        /// part (place a screw / hole, pick for a tool, pick an edge or face of the selected part, or select it).</summary>
        static void Click(RaycastHit hit)
        {
            var clickable = hit.collider.GetComponentInParent<IPointerClickable>();
            clickable?.OnPointerClick(hit.point);

            var model = hit.collider.GetComponentInParent<ParametricModel>();
            if (model != null && (FocusArea.TryPick(model, hit.point) || FastenTool.TryPlace(model, hit.point, hit.normal) || GearMesh.TryPick(model) || MeasureTool.TryPick(model, hit.point, hit.normal) || CombineTool.TryPick(model))) { }
            else if (model != null && ParametricVR.UI.CadToolsPanel.TryPlace(model, hit.point, hit.normal)) { }
            // A click on the part that is already selected picks the edge or face under the ray (round, bevel, extrude, cut).
            else if (model != null && FeaturePick.TryClick(model, hit)) { }
            else if (model != null)
            {
                model.Select(toggle: true);
                AssemblySystem.Pick(model,hit.point,hit.normal);
                ParametricVR.UI.EngineeringPanel.PickBoundary(model,hit.point,hit.normal);
                ParametricVR.UI.RoboticsPanel.PickPivot(model,hit.point,hit.normal);
            }
        }
        /// <summary>Scripted input (tests, tool-built models): a trigger click with the ray coming in along -normal onto a world point,
        /// taking exactly the path a controller click takes. False when nothing is there.</summary>
        public static bool ClickAt(Vector3 worldPoint, Vector3 worldNormal)
        {
            var n = worldNormal.normalized;
            if (!Physics.Raycast(new Ray(worldPoint + n * .05f, -n), out var hit, .1f)) return false;
            LastRay = new Ray(worldPoint + n * .3f, -n);
            Click(hit); return true;
        }

        bool TryGetRay(out Ray ray, out bool pressed, out bool down, out bool up)
        {
            if (RigRefs.IsXR && RigRefs.RightHand != null)
            {
                ray = new Ray(RigRefs.RightHand.position, RigRefs.RightHand.forward);
                pressed = OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.RTouch);
                down = OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.RTouch);
                up = OVRInput.GetUp(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.RTouch);
                return true;
            }

            var cam = Camera.main;
            if (cam == null)
            {
                ray = default; pressed = down = up = false;
                return false;
            }
            ray = cam.ScreenPointToRay(Input.mousePosition);
            pressed = Input.GetMouseButton(0);
            down = Input.GetMouseButtonDown(0);
            up = Input.GetMouseButtonUp(0);
            return true;
        }
    }

    public interface IPointerClickable
    {
        void OnPointerClick(Vector3 worldPoint);
    }

    public interface IPointerDraggable
    {
        void OnDragStart(Vector3 worldPoint);
        void OnDrag(Vector3 projectedPoint, Ray pointerRay);
        void OnDragEnd();
    }
}
