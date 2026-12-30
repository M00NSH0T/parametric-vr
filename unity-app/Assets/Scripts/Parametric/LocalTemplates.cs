using System;
using System.Collections.Generic;
using UnityEngine;

namespace ParametricVR.Parametric
{
    /// <summary>
    /// Built-in parametric templates that regenerate instantly on-device.
    /// The wine glass is the flagship: a surface of revolution whose profile is
    /// entirely parameter-driven — exactly the model a caliper will later bind to.
    /// </summary>
    public static class LocalTemplates
    {
        static readonly Dictionary<string, Func<IModelGenerator>> Registry =
            new Dictionary<string, Func<IModelGenerator>>(StringComparer.OrdinalIgnoreCase)
            {
                { "wine_glass", () => new WineGlassGenerator() },
                { "cylinder", () => new CylinderGenerator() },
                { "tube", () => new TubeGenerator() },
                { "box", () => new BoxGenerator() },
                { "hex_prism", () => new HexPrismGenerator() },
                { "spur_gear", () => new SpurGearGenerator() },
                { "sphere", () => new SphereGenerator() },
                { "cone", () => new ConeGenerator() },
                { "pyramid", () => new PyramidGenerator() },
                { "wedge", () => new WedgeGenerator() },
                { "torus", () => new TorusGenerator() },
            };

        public static IEnumerable<string> Ids => Registry.Keys;

        public static IModelGenerator Create(string templateId) =>
            Registry.TryGetValue(templateId, out var f) ? f() : null;
    }

    public class WineGlassGenerator : IModelGenerator
    {
        public string TemplateId => "wine_glass";
        public bool IsLocal => true;

        public ParameterSet CreateDefaultParameters() => new ParameterSet
        {
            parameters = new List<ParameterDef>
            {
                new ParameterDef("total_height",  "Total height",   200, "mm", 80, 400),
                new ParameterDef("base_diameter", "Base diameter",  75,  "mm", 30, 150),
                new ParameterDef("stem_diameter", "Stem diameter",  8,   "mm", 3,  30),
                new ParameterDef("stem_height",   "Stem height",    90,  "mm", 20, 250),
                new ParameterDef("bowl_diameter", "Bowl diameter",  85,  "mm", 30, 160),
                new ParameterDef("rim_diameter",  "Rim diameter",   60,  "mm", 20, 160),
                new ParameterDef("wall_thickness","Wall thickness", 1.5, "mm", 0.5, 6),
            }
        };

        public Mesh Generate(ParameterSet p)
        {
            float totalH = p.Meters("total_height");
            float baseR = p.Meters("base_diameter") / 2f;
            float stemR = p.Meters("stem_diameter") / 2f;
            float stemH = p.Meters("stem_height");
            float bowlR = p.Meters("bowl_diameter") / 2f;
            float rimR = p.Meters("rim_diameter") / 2f;
            float wall = p.Meters("wall_thickness");

            float baseH = Mathf.Max(0.003f, totalH * 0.02f);
            // Same rule as the backend solid: the stem never pushes the glass past
            // its stated total height, and the bowl keeps at least 20 mm.
            stemH = Mathf.Min(stemH, totalH - baseH - 0.02f);
            float bowlH = totalH - stemH - baseH;
            float bowlStart = baseH + stemH;
            float bellyY = bowlStart + bowlH * 0.35f;

            var profile = new List<Vector2>
            {
                new Vector2(0f, 0f),
                new Vector2(baseR, 0f),
                new Vector2(baseR * 0.96f, baseH),
                new Vector2(stemR * 1.6f, baseH + stemH * 0.12f),
                new Vector2(stemR, baseH + stemH * 0.35f),
                new Vector2(stemR, bowlStart - stemH * 0.05f),
                new Vector2(stemR * 2.2f, bowlStart + bowlH * 0.06f),
                new Vector2(bowlR * 0.85f, bowlStart + bowlH * 0.18f),
                new Vector2(bowlR, bellyY),
                new Vector2(Mathf.Lerp(bowlR, rimR, 0.55f), bowlStart + bowlH * 0.7f),
                new Vector2(rimR, baseH + stemH + bowlH), // outer rim
                // fold inward at the rim and go back down the inside of the bowl
                new Vector2(rimR - wall, baseH + stemH + bowlH),
                new Vector2(Mathf.Max(0.0005f, bowlR - wall), bellyY),
                new Vector2(0f, bowlStart + bowlH * 0.12f),
            };
            return MeshBuilderUtil.Revolve(profile, 96);
        }
    }

    public class CylinderGenerator : IModelGenerator
    {
        public string TemplateId => "cylinder";
        public bool IsLocal => true;

        public ParameterSet CreateDefaultParameters() => new ParameterSet
        {
            parameters = new List<ParameterDef>
            {
                new ParameterDef("diameter", "Diameter", 40, "mm", 1, 500),
                new ParameterDef("height",   "Height",   60, "mm", 1, 500),
            }
        };

        public Mesh Generate(ParameterSet p)
        {
            float r = p.Meters("diameter") / 2f;
            float h = p.Meters("height");
            var profile = new List<Vector2>
            {
                new Vector2(0, 0), new Vector2(r, 0), new Vector2(r, h), new Vector2(0, h)
            };
            return MeshBuilderUtil.Revolve(profile, 64);
        }
    }

    public class TubeGenerator : IModelGenerator
    {
        public string TemplateId => "tube";
        public bool IsLocal => true;

        public ParameterSet CreateDefaultParameters() => new ParameterSet
        {
            parameters = new List<ParameterDef>
            {
                new ParameterDef("outer_diameter", "Outer diameter", 40, "mm", 2, 500),
                new ParameterDef("inner_diameter", "Inner diameter", 30, "mm", 1, 495),
                new ParameterDef("height",         "Height",         50, "mm", 1, 500),
            }
        };

        public Mesh Generate(ParameterSet p)
        {
            float or = p.Meters("outer_diameter") / 2f;
            float ir = Mathf.Min(p.Meters("inner_diameter") / 2f, or - 0.0005f);
            float h = p.Meters("height");
            return MeshBuilderUtil.Tube(or, ir, h, 64);
        }
    }

    public class BoxGenerator : IModelGenerator
    {
        public string TemplateId => "box";
        public bool IsLocal => true;

        public ParameterSet CreateDefaultParameters() => new ParameterSet
        {
            parameters = new List<ParameterDef>
            {
                new ParameterDef("width",  "Width",  60, "mm", 1, 500),
                new ParameterDef("depth",  "Depth",  40, "mm", 1, 500),
                new ParameterDef("height", "Height", 30, "mm", 1, 500),
            }
        };

        public Mesh Generate(ParameterSet p)
        {
            float w = p.Meters("width") / 2f;
            float d = p.Meters("depth") / 2f;
            float h = p.Meters("height");
            var poly = new List<Vector2>
            {
                new Vector2(-w, -d), new Vector2(-w, d), new Vector2(w, d), new Vector2(w, -d)
            };
            return MeshBuilderUtil.ExtrudeConvex(poly, h);
        }
    }

    /// <summary>A ball resting on its base point: the usual lump of clay to start sculpting from (Shapelab, Medium).</summary>
    public class SphereGenerator : IModelGenerator
    {
        public string TemplateId => "sphere";
        public bool IsLocal => true;

        public ParameterSet CreateDefaultParameters() => new ParameterSet
        {
            parameters = new List<ParameterDef> { new ParameterDef("diameter", "Diameter", 80, "mm", 2, 500) }
        };

        public Mesh Generate(ParameterSet p)
        {
            float r = p.Meters("diameter") / 2f; const int lat = 24, lon = 48;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int a = 0; a <= lat; a++)
            {
                float phi = Mathf.PI * a / lat;
                for (int b = 0; b <= lon; b++)
                {
                    float th = b == lon ? 0 : 2 * Mathf.PI * b / lon; // the seam repeats the first column exactly
                    var d = a == 0 ? Vector3.up : a == lat ? Vector3.down
                        : new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    n.Add(d); v.Add(d * r + Vector3.up * r);
                }
            }
            for (int a = 0; a < lat; a++)
                for (int b = 0; b < lon; b++)
                {
                    int i = a * (lon + 1) + b, j = i + lon + 1;
                    if (a > 0) { t.Add(i); t.Add(i + 1); t.Add(j); }
                    if (a < lat - 1) { t.Add(i + 1); t.Add(j + 1); t.Add(j); }
                }
            var mesh = new Mesh { name = "Ball" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
            return mesh;
        }
    }

    public class HexPrismGenerator : IModelGenerator
    {
        public string TemplateId => "hex_prism";
        public bool IsLocal => true;

        public ParameterSet CreateDefaultParameters() => new ParameterSet
        {
            parameters = new List<ParameterDef>
            {
                new ParameterDef("across_flats", "Across flats", 19.05, "mm", 2, 200),
                new ParameterDef("height",       "Height",       12,    "mm", 1, 300),
            }
        };

        public Mesh Generate(ParameterSet p)
        {
            float acrossFlats = p.Meters("across_flats");
            float circumR = acrossFlats / (2f * Mathf.Cos(Mathf.PI / 6f));
            float h = p.Meters("height");
            var poly = MeshBuilderUtil.RegularPolygon(6, circumR, 30f);
            return MeshBuilderUtil.ExtrudeConvex(poly, h);
        }
    }

    // HSET-37 (owner, 2026-12-13): more starting shapes. Each matches its exact solid in backend/app/local_cad.py: standing
    // on y = 0, centred on the y axis (Unity x = -CAD x, z = -CAD y).

    /// <summary>A cone, or a frustum when the top diameter is above zero.</summary>
    public class ConeGenerator : IModelGenerator
    {
        public string TemplateId => "cone";
        public bool IsLocal => true;
        public ParameterSet CreateDefaultParameters() => new ParameterSet
        {
            parameters = new List<ParameterDef>
            {
                new ParameterDef("bottom_diameter", "Bottom diameter", 50, "mm", 1, 500),
                new ParameterDef("top_diameter",    "Top diameter",    0,  "mm", 0, 500),
                new ParameterDef("height",          "Height",          60, "mm", 1, 500),
            }
        };
        public Mesh Generate(ParameterSet p)
        {
            float rb = p.Meters("bottom_diameter") / 2f, rt = p.Meters("top_diameter") / 2f, h = p.Meters("height");
            var profile = new List<Vector2> { new Vector2(0, 0), new Vector2(rb, 0) };
            if (rt > 1e-6f) profile.Add(new Vector2(rt, h));
            profile.Add(new Vector2(0, h));
            return MeshBuilderUtil.Revolve(profile, 64);
        }
    }

    /// <summary>A rectangular-based pyramid.</summary>
    public class PyramidGenerator : IModelGenerator
    {
        public string TemplateId => "pyramid";
        public bool IsLocal => true;
        public ParameterSet CreateDefaultParameters() => new ParameterSet
        {
            parameters = new List<ParameterDef>
            {
                new ParameterDef("base_width", "Base width", 50, "mm", 1, 500),
                new ParameterDef("base_depth", "Base depth", 50, "mm", 1, 500),
                new ParameterDef("height",     "Height",     50, "mm", 1, 500),
            }
        };
        public Mesh Generate(ParameterSet p)
        {
            float w = p.Meters("base_width") / 2f, d = p.Meters("base_depth") / 2f, h = p.Meters("height");
            var b = new[] { new Vector3(-w, 0, -d), new Vector3(w, 0, -d), new Vector3(w, 0, d), new Vector3(-w, 0, d) };
            var apex = new Vector3(0, h, 0);
            var faces = new List<Vector3[]> { b };
            for (int i = 0; i < 4; i++) faces.Add(new[] { b[i], b[(i + 1) % 4], apex });
            return MeshBuilderUtil.ConvexFaces(faces, "Pyramid");
        }
    }

    /// <summary>A ramp: upright face at +x, sloping down to -x (the exact solid's upright face is at CAD -x).</summary>
    public class WedgeGenerator : IModelGenerator
    {
        public string TemplateId => "wedge";
        public bool IsLocal => true;
        public ParameterSet CreateDefaultParameters() => new ParameterSet
        {
            parameters = new List<ParameterDef>
            {
                new ParameterDef("width",  "Width",  60, "mm", 1, 500),
                new ParameterDef("depth",  "Depth",  40, "mm", 1, 500),
                new ParameterDef("height", "Height", 30, "mm", 1, 500),
            }
        };
        public Mesh Generate(ParameterSet p)
        {
            float w = p.Meters("width") / 2f, d = p.Meters("depth") / 2f, h = p.Meters("height");
            Vector3 a0 = new Vector3(w, 0, -d), b0 = new Vector3(-w, 0, -d), c0 = new Vector3(w, h, -d);
            Vector3 a1 = new Vector3(w, 0, d), b1 = new Vector3(-w, 0, d), c1 = new Vector3(w, h, d);
            var faces = new List<Vector3[]>
            {
                new[] { a0, b0, c0 }, new[] { a1, c1, b1 },   // triangular ends
                new[] { a0, a1, b1, b0 },                     // floor
                new[] { a0, c0, c1, a1 },                     // upright back
                new[] { b0, b1, c1, c0 },                     // slope
            };
            return MeshBuilderUtil.ConvexFaces(faces, "Wedge");
        }
    }

    /// <summary>A ring (doughnut) lying flat: ring diameter at the tube's centre line.</summary>
    public class TorusGenerator : IModelGenerator
    {
        public string TemplateId => "torus";
        public bool IsLocal => true;
        public ParameterSet CreateDefaultParameters() => new ParameterSet
        {
            parameters = new List<ParameterDef>
            {
                new ParameterDef("ring_diameter", "Ring diameter", 60, "mm", 2, 500),
                new ParameterDef("tube_diameter", "Tube diameter", 16, "mm", 1, 250),
            }
        };
        public Mesh Generate(ParameterSet p)
        {
            float big = p.Meters("ring_diameter") / 2f, r = Mathf.Min(p.Meters("tube_diameter") / 2f, big - .0005f);
            const int around = 64, tube = 24;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            // Seams share vertices (indices wrap), so the surface is closed exactly.
            for (int i = 0; i < around; i++)
            {
                float u = 2 * Mathf.PI * i / around; var radial = new Vector3(Mathf.Cos(u), 0, Mathf.Sin(u));
                for (int j = 0; j < tube; j++)
                {
                    float a = 2 * Mathf.PI * j / tube; var normal = radial * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                    v.Add(radial * big + normal * r + Vector3.up * r); n.Add(normal);
                }
            }
            for (int i = 0; i < around; i++)
                for (int j = 0; j < tube; j++)
                {
                    int i1 = (i + 1) % around, j1 = (j + 1) % tube;
                    int q = i * tube + j, q1 = i * tube + j1, next = i1 * tube + j, next1 = i1 * tube + j1;
                    // Clockwise seen from outside (Unity's front face): the cross product of the first two edges points out.
                    MeshBuilderUtil.AddOutward(t, v, q, next, q1, n[q]);
                    MeshBuilderUtil.AddOutward(t, v, q1, next, next1, n[q1]);
                }
            var mesh = new Mesh { name = "Torus" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
