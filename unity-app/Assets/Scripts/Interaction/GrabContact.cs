using System.Collections.Generic;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Held parts are solid (owner: "I'd like these parts to be collidable. I should be able to
    /// mate them easier"). While a part or group is held outside the physics preview, each held
    /// part carries a convex-hull probe; after the hand moves it, the group is pushed back out of
    /// every other part it would sink into, so parts rest on, slide along and seat against one
    /// another, and a screw can still enter a hole (the other part keeps its exact mesh).
    /// A concave held part (an L bracket) uses its hull, so it stops at its outer envelope.
    /// </summary>
    public static class GrabContact
    {
        public static bool Enabled=true;
        class Set{public readonly List<Transform> parts=new List<Transform>();public readonly List<MeshCollider> probes=new List<MeshCollider>();public readonly HashSet<Collider> own=new HashSet<Collider>();}
        static readonly Dictionary<int,Set> Sets=new Dictionary<int,Set>();
        static readonly Collider[] Nearby=new Collider[64];
        const int ProbeLayer=2; // Ignore Raycast: probes never take the pointer's hits

        public static void Begin(int hand,IEnumerable<Transform> parts)
        {
            End(hand);var set=new Set();
            foreach(var part in parts)
            {
                if(part==null)continue;var model=part.GetComponent<ParametricModel>();var mesh=model!=null?model.GeometryMesh():null;
                set.parts.Add(part);foreach(var c in part.GetComponentsInChildren<Collider>())set.own.Add(c);
                if(mesh==null||mesh.vertexCount<4)continue;
                var probe=new GameObject("Contact probe"){layer=ProbeLayer};probe.transform.SetParent(part,false);
                var meshCollider=probe.AddComponent<MeshCollider>();
                try{meshCollider.sharedMesh=mesh;meshCollider.convex=true;meshCollider.isTrigger=true;}
                catch(System.Exception){Object.Destroy(probe);continue;}
                // The probe copies the part's collider transform (the collider sits on the part itself).
                var source=model.GetComponent<MeshCollider>();
                if(source!=null&&source.transform!=part){probe.transform.SetPositionAndRotation(source.transform.position,source.transform.rotation);probe.transform.localScale=source.transform.localScale;}
                set.probes.Add(meshCollider);set.own.Add(meshCollider);
            }
            Sets[hand]=set;
        }
        public static void End(int hand)
        {
            if(!Sets.TryGetValue(hand,out var set))return;
            foreach(var probe in set.probes)if(probe!=null)Object.Destroy(probe.gameObject);
            Sets.Remove(hand);
        }
        /// <summary>Push the held group out of other parts. Returns how far it was pushed (m).</summary>
        public static float Resolve(int hand)
        {
            if(!Enabled||AssemblySystem.IsSimulating||!Sets.TryGetValue(hand,out var set)||set.probes.Count==0)return 0;
            Physics.SyncTransforms();
            Vector3 total=Vector3.zero;
            for(int iteration=0;iteration<3;iteration++)
            {
                Vector3 push=Vector3.zero;
                foreach(var probe in set.probes)
                {
                    if(probe==null)continue;var bounds=probe.bounds;
                    int count=Physics.OverlapBoxNonAlloc(bounds.center,bounds.extents+Vector3.one*.001f,Nearby,Quaternion.identity,~(1<<ProbeLayer),QueryTriggerInteraction.Ignore);
                    for(int i=0;i<count;i++)
                    {
                        var other=Nearby[i];if(other==null||set.own.Contains(other)||!other.enabled)continue;
                        if(other.GetComponentInParent<ParametricModel>()==null)continue; // only parts are solid; panels and the floor UI are not
                        if(Physics.ComputePenetration(probe,probe.transform.position,probe.transform.rotation,other,other.transform.position,other.transform.rotation,out var direction,out float distance))
                        {
                            var step=direction*distance;
                            // keep the largest correction along each axis rather than summing overlapping contacts
                            push=new Vector3(Pick(push.x,step.x),Pick(push.y,step.y),Pick(push.z,step.z));
                        }
                    }
                }
                if(push.sqrMagnitude<1e-10f)break;
                foreach(var part in set.parts)if(part!=null)part.position+=push;
                total+=push;Physics.SyncTransforms();
            }
            if(total.sqrMagnitude>1e-8f&&Time.unscaledTime>_nextTick){_nextTick=Time.unscaledTime+.12f;Haptics.Pulse(.25f,.015f,hand==0);}
            return total.magnitude;
        }
        static float _nextTick;
        static float Pick(float a,float b)=>Mathf.Abs(b)>Mathf.Abs(a)?b:a;
    }
}
