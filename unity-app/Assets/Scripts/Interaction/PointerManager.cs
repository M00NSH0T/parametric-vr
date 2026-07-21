using ParametricVR.Core;
using ParametricVR.Parametric;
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
        float _dragDepth;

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
            if (!TryGetRay(out var ray, out bool pressed, out bool down, out bool up))
            {
                _laser.enabled = false;
                return;
            }

            bool hitSomething = Physics.Raycast(ray, out var hit, MaxDistance);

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

            if (down && hitSomething)
            {
                var draggable = hit.collider.GetComponentInParent<IPointerDraggable>();
                if (draggable != null)
                {
                    _dragTarget = draggable;
                    _dragDepth = hit.distance;
                    draggable.OnDragStart(hit.point);
                }
                else
                {
                    var clickable = hit.collider.GetComponentInParent<IPointerClickable>();
                    clickable?.OnPointerClick(hit.point);

                    var model = hit.collider.GetComponentInParent<ParametricModel>();
                    if (model != null) model.Select();
                }
            }

            if (pressed && _dragTarget != null)
            {
                _dragTarget.OnDrag(ray.origin + ray.direction * _dragDepth, ray);
            }

            if (up && _dragTarget != null)
            {
                _dragTarget.OnDragEnd();
                _dragTarget = null;
            }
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
