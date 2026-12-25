Shader "FootballPrompt/Shelter upholstery"
{
    Properties
    {
        _Color ("Seat colour",Color)=(.31,.51,.47,1)
        _KnitTexture ("Seat weave and roughness",2D)="gray" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _KnitTexture;
        fixed4 _Color;
        struct Input {float2 uv_KnitTexture;};

        void surf (Input input,inout SurfaceOutputStandard output)
        {
            float2 uv=input.uv_KnitTexture;
            half4 knit=tex2D(_KnitTexture,uv*float2(5.6,11.4));
            half seam = smoothstep(.84,.95,abs(uv.x*2.-1.))*.19;
            half field=lerp(.94,1.,smoothstep(.037,.16,uv.y));
            output.Albedo=_Color.rgb*field*(1.+(knit.r-.5)*.23-seam);
            output.Smoothness=.16+max(0.,.73-knit.a)*.42;
            output.Occlusion=1.-seam;
            output.Alpha=1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
