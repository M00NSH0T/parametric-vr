using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Grip-button grabbing of models in XR:
    ///  - one hand: move + rotate the model with the controller
    ///  - both hands on the same model: uniform scale by hand separation
    /// Desktop fallback: hold G while pointing at a model to drag it in the
    /// camera plane; R + mouse X spins it.
    /// </summary>
    public class GrabManager : MonoBehaviour
    {
        Transform _grabbedL, _grabbedR;
        Vector3 _posOffsetL, _posOffsetR;
        Quaternion _rotOffsetL, _rotOffsetR;
        float _twoHandStartDist;
        Vector3 _twoHandStartScale;

        // desktop
        Transform _desktopGrab;
        float _desktopDepth;

        void Update()
        {
            if (RigRefs.IsXR) UpdateXR();
            else UpdateDesktop();
        }

        void UpdateXR()
        {
            UpdateHand(OVRInput.Controller.LTouch, RigRefs.LeftHand, ref _grabbedL, ref _posOffsetL, ref _rotOffsetL);
            UpdateHand(OVRInput.Controller.RTouch, RigRefs.RightHand, ref _grabbedR, ref _posOffsetR, ref _rotOffsetR);

            // Two-handed uniform scale when both hands grab the same model.
            if (_grabbedL != null && _grabbedL == _grabbedR)
            {
                float dist = Vector3.Distance(RigRefs.LeftHand.position, RigRefs.RightHand.position);
                if (_twoHandStartDist <= 0f)
                {
                    _twoHandStartDist = dist;
                    _twoHandStartScale = _grabbedL.localScale;
                }
                float factor = Mathf.Clamp(dist / _twoHandStartDist, 0.05f, 20f);
                _grabbedL.localScale = _twoHandStartScale * factor;
            }
            else
            {
                _twoHandStartDist = -1f;
            }
        }

        void UpdateHand(OVRInput.Controller controller, Transform hand,
            ref Transform grabbed, ref Vector3 posOffset, ref Quaternion rotOffset)
        {
            if (hand == null) return;

            if (OVRInput.GetDown(OVRInput.Button.PrimaryHandTrigger, controller))
            {
                var model = FindGrabbableModel(hand.position);
                if (model != null)
                {
                    grabbed = model.transform;
                    posOffset = hand.InverseTransformPoint(grabbed.position);
                    rotOffset = Quaternion.Inverse(hand.rotation) * grabbed.rotation;
                }
            }

            if (grabbed != null && OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, controller))
            {
                // Only follow one hand for position when two-hand scaling.
                bool isSecondaryDuringScale = grabbed == _grabbedL && grabbed == _grabbedR
                    && controller == OVRInput.Controller.LTouch;
                if (!isSecondaryDuringScale)
                {
                    grabbed.position = hand.TransformPoint(posOffset);
                    grabbed.rotation = hand.rotation * rotOffset;
                }
            }

            if (OVRInput.GetUp(OVRInput.Button.PrimaryHandTrigger, controller))
            {
                grabbed = null;
            }
        }

        static ParametricModel FindGrabbableModel(Vector3 handPos)
        {
            ParametricModel best = null;
            float bestDist = 0.35f; // grab radius in meters
            foreach (var model in FindObjectsByType<ParametricModel>(FindObjectsSortMode.None))
            {
                var bounds = model.GetWorldBounds();
                float d = Mathf.Sqrt(bounds.SqrDistance(handPos));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = model;
                }
            }
            return best;
        }

        void UpdateDesktop()
        {
            var cam = Camera.main;
            if (cam == null) return;

            if (Input.GetKeyDown(KeyCode.G))
            {
                var ray = cam.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out var hit, 10f))
                {
                    var model = hit.collider.GetComponentInParent<ParametricModel>();
                    if (model != null)
                    {
                        _desktopGrab = model.transform;
                        _desktopDepth = hit.distance;
                    }
                }
            }

            if (_desktopGrab != null && Input.GetKey(KeyCode.G))
            {
                var ray = cam.ScreenPointToRay(Input.mousePosition);
                _desktopGrab.position = ray.origin + ray.direction * _desktopDepth;
            }
            else
            {
                _desktopGrab = null;
            }

            if (Input.GetKey(KeyCode.R) && ParametricModel.Selected != null)
            {
                ParametricModel.Selected.transform.Rotate(
                    Vector3.up, -Input.GetAxis("Mouse X") * 4f, Space.World);
            }
        }
    }
}
