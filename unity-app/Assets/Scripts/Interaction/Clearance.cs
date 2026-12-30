using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Live clearance and flush snap (survey D10 live clearance while dragging; D7/D8 snap assembly).
    /// While a part is held, short rays from its surface along the surface normals find the nearest
    /// other part, and the gap shows beside the held part ("gap 3.2 mm · box", or "touching").
    /// On release, a face that ends within 3 mm of a facing face of another part, and within 5° of
    /// parallel, turns parallel and closes flush (grouped parts move with it; X undoes).
    /// </summary>
    public class Clearance : MonoBehaviour
    {
        public struct Gap { public float mm; public Vector3 origin, direction, point, normal; public ParametricModel other; }
        public const float ShowMm = 30, FlushMm = 3, FlushDegrees = 5;
        static Clearance _instance;
        static readonly RaycastHit[] Hits = new RaycastHit[24];
        TextMesh _label; IList<ParametricModel> _held; int _frame; string _text = "";

        /// <summary>Nearest gap from the parts' surfaces (along their outward normals) to another part, up to maxMm.</summary>
        public static bool Nearest(IList<ParametricModel> parts, float maxMm, out Gap gap, int samples = 240)
        {
            gap = default; gap.mm = float.MaxValue; bool found = false;
            float scale = Mathf.Max(WorkspaceState.ViewScale, 1e-4f), reach = maxMm * .001f * scale, lift = .0002f * scale;
            var own = new HashSet<ParametricModel>(parts.Where(p => p != null));
            foreach (var part in own)
            {
                var mesh = part.GeometryMesh(); if (mesh == null || !mesh.isReadable) continue;
                var vertices = mesh.vertices; var triangles = mesh.triangles; var normals = mesh.normals;
                if (vertices.Length == 0 || triangles.Length < 3) continue;
                bool hasNormals = normals != null && normals.Length == vertices.Length;
                // Rays from points across each face (its centre and three inset corners), along the face
                // normal: corners alone graze the edges of a same-sized part and miss it.
                int faces = triangles.Length / 3, stride = Mathf.Max(1, faces / Mathf.Max(1, samples / 4));
                for (int f = 0; f < faces; f += stride)
                {
                    var a = part.transform.TransformPoint(vertices[triangles[3 * f]]);
                    var b = part.transform.TransformPoint(vertices[triangles[3 * f + 1]]);
                    var c = part.transform.TransformPoint(vertices[triangles[3 * f + 2]]);
                    var n = Vector3.Cross(b - a, c - a); if (n.sqrMagnitude < 1e-14f) continue; n /= Mathf.Sqrt(n.sqrMagnitude); // Normalize() zeroes anything under 1e-5 (small triangles in metres)
                    if (hasNormals && Vector3.Dot(n, part.transform.TransformDirection(normals[triangles[3 * f]] + normals[triangles[3 * f + 1]] + normals[triangles[3 * f + 2]])) < 0) n = -n;
                    var centre = (a + b + c) / 3;
                    for (int k = 0; k < 4; k++)
                    {
                        var origin = k == 0 ? centre : Vector3.Lerp(centre, k == 1 ? a : k == 2 ? b : c, .85f);
                        int count = Physics.RaycastNonAlloc(origin - n * lift, n, Hits, reach + lift, ~0, QueryTriggerInteraction.Ignore);
                        for (int h = 0; h < count; h++)
                        {
                            var other = Hits[h].collider.GetComponentInParent<ParametricModel>();
                            if (other == null || own.Contains(other)) continue;
                            float mm = Mathf.Max(0, Hits[h].distance - lift) / scale * 1000;
                            if (mm >= gap.mm) continue;
                            gap = new Gap { mm = mm, origin = origin, direction = n, point = Hits[h].point, normal = Hits[h].normal, other = other };
                            found = true;
                        }
                    }
                }
            }
            return found;
        }

        /// <summary>Show the live gap beside these held parts (null hides it).</summary>
        public static void Track(IList<ParametricModel> held)
        {
            if (_instance == null) { if (held == null) return; _instance = new GameObject("Clearance readout").AddComponent<Clearance>(); }
            _instance._held = held;
        }

        void LateUpdate()
        {
            if (_held == null || _held.Count == 0 || _held[0] == null || AssemblySystem.IsSimulating) { if (_label != null) _label.text = ""; _held = null; return; }
            if (_label == null) _label = UI3D.Label(transform, Vector3.zero, "", 7, TextAnchor.LowerCenter, UI3D.TextColor);
            if (++_frame % 5 == 0)
                _text = Nearest(_held, ShowMm, out var gap, 160) ? (gap.mm < .05f ? "touching " : "gap " + UnitsUtil.Format(gap.mm, "mm") + " · ") + gap.other.DisplayName : "";
            var bounds = _held[0].GetWorldBounds();
            transform.position = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z) + Vector3.up * .035f;
            if (RigRefs.Head != null) transform.rotation = Quaternion.LookRotation(transform.position - RigRefs.Head.position, Vector3.up);
            _label.text = _text;
        }

        /// <summary>Close a small, nearly parallel gap to another part's face when a part is let go.</summary>
        public static bool TryFlush(ParametricModel released, bool left = false)
        {
            if (!AssemblySystem.SnapOnRelease || released == null || released.IsLocked || AssemblySystem.IsSimulating || FastenTool.IsScrew(released)) return false;
            var group = SpatialSelection.Members(released);
            if (group.Any(m => m.IsLocked) || AssemblySystem.Links.Any(m => group.Any(g => g.InstanceId == m.a || g.InstanceId == m.b))) return false;
            if (!Nearest(group, FlushMm, out var gap) || gap.mm < .02f) return false;
            float angle = Vector3.Angle(gap.direction, -gap.normal); if (angle > FlushDegrees) return false;
            WorkspaceHistory.Record();
            // Turn about the nearest point so the faces are parallel, then close the gap along the target normal.
            var turn = Quaternion.FromToRotation(gap.direction, -gap.normal);
            var shift = -gap.normal * Vector3.Dot(gap.point - gap.origin, -gap.normal);
            foreach (var member in group)
                member.transform.SetPositionAndRotation(gap.origin + turn * (member.transform.position - gap.origin) + shift, turn * member.transform.rotation);
            Physics.SyncTransforms();
            Haptics.Pulse(.5f, .04f, left);
            AppStatus.Set("Flush against " + gap.other.DisplayName + " (closed " + UnitsUtil.Format(gap.mm, "mm") + (angle > .05f ? ", squared " + angle.ToString("0.#") + "°" : "") + ") · X undoes");
            return true;
        }
    }
}
