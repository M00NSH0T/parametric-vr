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
}
