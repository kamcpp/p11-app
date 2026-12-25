Shader "Football/Coated broadcast optics"
{
    Properties { _Color ("Glass tint",Color) = (.083,.155,.17,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard
        half4 _Color;
        struct Input { float3 viewDir; };
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            half angle=saturate(normalize(i.viewDir).z);
            half scatter=(1.-angle)*(1.-angle);
            half3 tint=lerp(half3(.49,1.05,1.20),half3(1.09,.80,1.16),smoothstep(.28,.75,scatter));
            o.Albedo=_Color.rgb*tint;
            o.Metallic=.46;
            o.Smoothness=.92;
            o.Emission=.17*o.Albedo*scatter;
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Standard"
}
