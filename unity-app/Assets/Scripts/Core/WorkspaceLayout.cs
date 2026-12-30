using System.Collections;
using UnityEngine;
using UnityEngine.XR;

namespace ParametricVR.Core
{
    // Place palettes relative to the first tracked head pose, including seated use.
    // Panels stay in the room after placement and can be dragged by their headers.
    public class WorkspaceLayout : MonoBehaviour
    {
        IEnumerator Start()
        {
            // A fixed half-second wait placed the palettes around the untracked
            // origin pose when the runtime was slow to report the headset.
            float deadline=Time.realtimeSinceStartup+6f;
            while(RigRefs.IsXR&&!HeadTracked()&&Time.realtimeSinceStartup<deadline)yield return null;
            yield return null; // let the rig apply the first tracked pose
            Recenter();
        }
        static bool HeadTracked()
        {
            if(RigRefs.Head==null||RigRefs.Head.localPosition.sqrMagnitude<1e-6f)return false;
            var head=InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if(head.isValid&&head.TryGetFeatureValue(CommonUsages.isTracked,out bool tracked)&&tracked)return true;
            return OVRPlugin.GetNodePositionTracked(OVRPlugin.Node.Head);
        }
        public void Recenter()
        {
            var head=RigRefs.Head;if(head==null){AppStatus.Set("Recenter needs the headset's view");return;}
            var forward=Vector3.ProjectOnPlane(head.forward,Vector3.up);
            if(forward.sqrMagnitude<.01f)forward=Vector3.forward;
            transform.SetPositionAndRotation(head.position-Vector3.up*1.6f,Quaternion.LookRotation(forward.normalized,Vector3.up));
            AppStatus.Set("Workspace recentred in front of you");
        }
    }
}
