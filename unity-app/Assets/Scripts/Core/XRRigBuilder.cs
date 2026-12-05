using System.Collections.Generic;
using ParametricVR.Interaction;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace ParametricVR.Core
{
    /// <summary>
    /// Creates the camera rig at runtime. On a headset this is a Meta OVRCameraRig
    /// with passthrough enabled (mixed reality); in the editor without a headset it
    /// falls back to a mouse/keyboard desktop rig so the app is testable anywhere.
    /// </summary>
    public static class XRRigBuilder
    {
        public static void Build(Transform parent)
        {
            bool useXR = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            useXR = true;
#else
            // A successfully initialized loader can precede the display's
            // first running frame and OVRManager's HMD cache. Recognize it
            // during Awake so a simulator session gets tracked controllers.
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            var loader = XRGeneralSettings.Instance?.Manager?.activeLoader;
            useXR = loader != null || displays.Exists(display => display.running) || OVRManager.isHmdPresent;
#endif
            if (useXR)
            {
                BuildOVRRig();
            }
            else
            {
                BuildDesktopRig();
            }

            var pointerGo = new GameObject("PointerManager");
            pointerGo.AddComponent<PointerManager>();
            var grabGo = new GameObject("GrabManager");
            grabGo.AddComponent<GrabManager>();
        }

        static void BuildOVRRig()
        {
            var rigGo = new GameObject("OVRCameraRig");
            var rig = rigGo.AddComponent<OVRCameraRig>();

            var manager = rigGo.AddComponent<OVRManager>();
            manager.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
            manager.isInsightPassthroughEnabled = true;

            var passthrough = rigGo.AddComponent<OVRPassthroughLayer>();
            // SDK 210 creates the passthrough layer as an underlay internally.
            passthrough.textureOpacity = 1f;

            // Transparent clear color lets passthrough show through.
            rig.EnsureGameObjectIntegrity();
            var cam = rig.centerEyeAnchor != null ? rig.centerEyeAnchor.GetComponent<Camera>() : Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.nearClipPlane = 0.05f;
            }

            RigRefs.IsXR = true;
            RigRefs.Head = rig.centerEyeAnchor;
            RigRefs.LeftHand = rig.leftControllerAnchor;
            RigRefs.RightHand = rig.rightControllerAnchor;
        }

        static void BuildDesktopRig()
        {
            var rigGo = new GameObject("DesktopRig");
            var rig = rigGo.AddComponent<DesktopRig>();
            RigRefs.IsXR = false;
            RigRefs.Head = rig.CameraTransform;
            RigRefs.LeftHand = null;
            RigRefs.RightHand = null;
        }
    }

    /// <summary>Global references to the active rig's key transforms.</summary>
    public static class RigRefs
    {
        public static bool IsXR;
        public static Transform Head;
        public static Transform LeftHand;
        public static Transform RightHand;
    }
}
