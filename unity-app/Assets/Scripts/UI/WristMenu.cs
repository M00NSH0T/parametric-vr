using System;
using ParametricVR.Core;
using ParametricVR.Interaction;
using UnityEngine;

namespace ParametricVR.UI
{
    /// <summary>
    /// Wrist quick menu (survey V01, Gravity Sketch / ShapesXR style wrist access). Turning the left
    /// controller palm-up in front of you (its top rolled outward past 55°, or turned right over)
    /// shows a ring of six picture buttons above it for frequent commands that are not on the
    /// right-stick wheel: undo, redo, measure, section, explode and save. The right ray or a poke
    /// presses them; turning the hand back (below 45°), lowering it out of view or gripping with the
    /// left hand hides the ring. It stays hidden while the left controller is busy (sketch plane,
    /// path copy, holding the section plane) or the quick wheel is open.
    /// </summary>
    public class WristMenu : MonoBehaviour
    {
        public static bool Open { get; private set; }
        GameObject _ring; float _since = -1;
        static readonly (string glyph, string caption, bool run, Action action)[] Items =
        {
            ("undo", "Undo", false, WorkspaceHistory.Undo), ("redo", "Redo", false, WorkspaceHistory.Redo),
            ("measure", "Measure", false, () => { MeasureTool.Toggle(); PanelDock.CloseAll(); }),
            ("section", "Section", false, SectionView.Toggle), ("explode", "Explode", false, ExplodeView.Toggle),
            ("save", "Save", true, Projects.Save),
            ("shrinkme", "Size", false, WorkspaceState.ToggleShrink),
            ("interference", "Collide", false, GrabContact.Toggle),
            ("focus", "Area", false, FocusArea.BeginPlacing),
        };

        /// <summary>Palm-up test for the left controller. Opens when its top is rolled outward (away from the body) past 55°
        /// or turned over past 105°, held in front of the head within 75 cm; once open it stays open until the top comes back
        /// within 45° of upright.</summary>
        public static bool PalmUp(Vector3 handPosition, Quaternion handRotation, Vector3 headPosition, Quaternion headRotation, bool wasOpen)
        {
            var toHand = handPosition - headPosition;
            if (toHand.magnitude > .75f || Vector3.Dot(headRotation * Vector3.forward, toHand.normalized) < .35f) return false;
            var up = handRotation * Vector3.up; var outward = -(headRotation * Vector3.right); outward.y = 0;
            if (outward.sqrMagnitude < 1e-6f) return false; outward.Normalize();
            return wasOpen ? up.y < .7f : Vector3.Dot(up, outward) > .82f || up.y < -.26f;
        }

        void Start()
        {
            _ring = new GameObject("Wrist quick menu");
            for (int i = 0; i < Items.Length; i++)
            {
                var item = Items[i]; float a = (90 - i * 360f / Items.Length) * Mathf.Deg2Rad;
                UI3D.IconButton(_ring.transform, new Vector3(Mathf.Cos(a) * .084f, Mathf.Sin(a) * .084f, -.004f), new Vector2(.052f, .05f), item.glyph, item.caption,
                    () => { item.action(); Haptics.Pulse(.4f, .03f); }, item.run ? UI3D.RunTint : UI3D.ViewTint);
            }
            _ring.SetActive(false);
        }

        void Update()
        {
            if (_ring == null) return;
            if (!RigRefs.IsXR || RigRefs.LeftHand == null || RigRefs.Head == null) { if (Open) Show(false); return; }
            bool busy = OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, OVRInput.Controller.LTouch) || SketchTool.Active || PathCopy.Active || SectionView.Held || FocusArea.Held || ControllerToolbelt.QuickOpen;
            bool palm = !busy && PalmUp(RigRefs.LeftHand.position, RigRefs.LeftHand.rotation, RigRefs.Head.position, RigRefs.Head.rotation, Open);
            if (!palm) { _since = -1; if (Open) Show(false); return; }
            if (Open) return;
            if (_since < 0) _since = Time.unscaledTime; // a short dwell, so a passing roll does not flash it
            else if (Time.unscaledTime - _since > .15f) Show(true);
        }

        void LateUpdate()
        {
            if (!Open || RigRefs.LeftHand == null || RigRefs.Head == null) return;
            var at = RigRefs.LeftHand.position + Vector3.up * .09f;
            _ring.transform.SetPositionAndRotation(at, Quaternion.LookRotation(at - RigRefs.Head.position, Vector3.up));
        }

        void Show(bool on) { Open = on; _ring.SetActive(on); if (on) Haptics.Pulse(.25f, .02f, true); }
        void OnDestroy() { Open = false; if (_ring != null) Destroy(_ring); }
    }
}
