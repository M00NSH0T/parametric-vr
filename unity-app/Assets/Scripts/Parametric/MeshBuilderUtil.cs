using System.Collections.Generic;
using UnityEngine;

namespace ParametricVR.Parametric
{
    /// <summary>
    /// Procedural mesh helpers: surface-of-revolution (lathe), prism extrusion,
    /// and simple primitives. All dimensions in meters.
    /// </summary>
    public static class MeshBuilderUtil
    {
        /// <summary>
        /// Revolve a profile polyline around the +Y axis.
        /// Profile points are (radius, height) pairs, ordered bottom to top.
        /// Radius 0 points become poles. Produces hard-ish shading via smooth
        /// normals computed per ring.
        /// </summary>
        public static Mesh Revolve(IReadOnlyList<Vector2> profile, int segments = 64)
        {
            segments = Mathf.Clamp(segments, 8, 256);
            int rings = profile.Count;
            var verts = new List<Vector3>((segments + 1) * rings);
            var uvs = new List<Vector2>((segments + 1) * rings);
            var tris = new List<int>();

            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s <= segments; s++)
                {
                    float a = (float)s / segments * Mathf.PI * 2f;
                    float x = Mathf.Cos(a) * profile[r].x;
                    float z = Mathf.Sin(a) * profile[r].x;
                    verts.Add(new Vector3(x, profile[r].y, z));
                    uvs.Add(new Vector2((float)s / segments, (float)r / (rings - 1)));
                }
            }

            int stride = segments + 1;
            for (int r = 0; r < rings - 1; r++)
            {
                for (int s = 0; s < segments; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    // wind so outward faces are visible (profile radius on +X, revolve towards +Z)
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            var mesh = new Mesh { indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Extrude a closed 2D polygon (XZ plane, counter-clockwise) upward by height.
        /// Caps are triangulated with a simple fan (convex polygons only).
        /// </summary>
        public static Mesh ExtrudeConvex(IReadOnlyList<Vector2> polygon, float height)
        {
            int n = polygon.Count;
            var verts = new List<Vector3>();
            var tris = new List<int>();

            // side walls (duplicated verts for hard edges)
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var a0 = new Vector3(polygon[i].x, 0, polygon[i].y);
                var a1 = new Vector3(polygon[j].x, 0, polygon[j].y);
                var b0 = a0 + Vector3.up * height;
                var b1 = a1 + Vector3.up * height;
                int baseIdx = verts.Count;
                verts.Add(a0); verts.Add(a1); verts.Add(b0); verts.Add(b1);
                tris.Add(baseIdx); tris.Add(baseIdx + 2); tris.Add(baseIdx + 1);
                tris.Add(baseIdx + 1); tris.Add(baseIdx + 2); tris.Add(baseIdx + 3);
            }

            // bottom cap (fan, faces down)
            int bStart = verts.Count;
            for (int i = 0; i < n; i++) verts.Add(new Vector3(polygon[i].x, 0, polygon[i].y));
            for (int i = 1; i < n - 1; i++)
            {
                tris.Add(bStart); tris.Add(bStart + i); tris.Add(bStart + i + 1);
            }

            // top cap (fan, faces up)
            int tStart = verts.Count;
            for (int i = 0; i < n; i++) verts.Add(new Vector3(polygon[i].x, height, polygon[i].y));
            for (int i = 1; i < n - 1; i++)
            {
                tris.Add(tStart); tris.Add(tStart + i + 1); tris.Add(tStart + i);
            }

            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public static List<Vector2> RegularPolygon(int sides, float circumRadius, float rotationDeg = 0)
        {
            var pts = new List<Vector2>(sides);
            for (int i = 0; i < sides; i++)
            {
                float a = (rotationDeg + 360f * i / sides) * Mathf.Deg2Rad;
                // clockwise in XZ so ExtrudeConvex winding faces outward
                pts.Add(new Vector2(Mathf.Cos(-a) * circumRadius, Mathf.Sin(-a) * circumRadius));
            }
            return pts;
        }

        /// <summary>Tube / washer: outer cylinder minus inner cylinder, with flat ring caps.</summary>
        public static Mesh Tube(float outerRadius, float innerRadius, float height, int segments = 64)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            int stride = segments + 1;

            void Ring(float radius, float y)
            {
                for (int s = 0; s <= segments; s++)
                {
                    float a = (float)s / segments * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius));
                }
            }

            void Quads(int ringA, int ringB, bool flip)
            {
                for (int s = 0; s < segments; s++)
                {
                    int i0 = ringA * stride + s, i1 = i0 + 1;
                    int i2 = ringB * stride + s, i3 = i2 + 1;
                    if (!flip)
                    {
                        tris.Add(i0); tris.Add(i1); tris.Add(i2);
                        tris.Add(i1); tris.Add(i3); tris.Add(i2);
                    }
                    else
                    {
                        tris.Add(i0); tris.Add(i2); tris.Add(i1);
                        tris.Add(i1); tris.Add(i2); tris.Add(i3);
                    }
                }
            }

            Ring(outerRadius, 0);        // 0 outer bottom
            Ring(outerRadius, height);   // 1 outer top
            Ring(innerRadius, 0);        // 2 inner bottom
            Ring(innerRadius, height);   // 3 inner top

            Quads(0, 1, false);  // outer wall
            Quads(2, 3, true);   // inner wall (faces inward)
            Quads(0, 2, true);   // bottom ring cap
            Quads(1, 3, false);  // top ring cap

            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
