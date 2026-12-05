using System.Collections;
using UnityEngine;

namespace ParametricVR.Core
{
    // Place palettes relative to the first tracked head pose, including seated use.
    // Panels stay in the room after placement and can be dragged by their headers.
    public class WorkspaceLayout : MonoBehaviour
    {
        IEnumerator Start()
        {
            yield return new WaitForSeconds(.5f);
            Recenter();
        }
        public void Recenter()
        {
            var head=RigRefs.Head;if(head==null)return;
            var forward=Vector3.ProjectOnPlane(head.forward,Vector3.up);
            if(forward.sqrMagnitude<.01f)forward=Vector3.forward;
            transform.SetPositionAndRotation(head.position-Vector3.up*1.6f,Quaternion.LookRotation(forward.normalized,Vector3.up));
        }
    }
}
