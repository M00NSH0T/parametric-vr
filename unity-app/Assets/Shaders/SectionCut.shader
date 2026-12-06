// Section view material for parts: clips everything on the far side of the global plane
// _SectionPlane (xyz = normal, w = offset; kept where dot(n, p) + w >= 0) and paints the inside
// of the cut in a flat cap colour so a cut part reads as solid rather than hollow.
Shader "ParametricVR/SectionCut"
{
    Properties
    {
        _Color ("Color", Color) = (0.6, 0.65, 0.7, 1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
        _Metallic ("Metallic", Range(0,1)) = 0.2
        _CapColor ("Cut face", Color) = (0.95, 0.42, 0.18, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        Cull Off

        CGPROGRAM
        #pragma surface surf Standard addshadow
        #pragma target 3.0

        fixed4 _Color;
        fixed4 _CapColor;
        half _Glossiness;
        half _Metallic;
        float4 _SectionPlane;

        struct Input
        {
            float3 worldPos;
            float facing : VFACE;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            clip(dot(_SectionPlane.xyz, IN.worldPos) + _SectionPlane.w);
            if (IN.facing < 0)
            {
                o.Albedo = 0;
                o.Metallic = 0;
                o.Smoothness = 0;
                o.Emission = _CapColor.rgb;
            }
            else
            {
                o.Albedo = _Color.rgb;
                o.Metallic = _Metallic;
                o.Smoothness = _Glossiness;
            }
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
