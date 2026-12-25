Shader "Football/Stitched corner flags"
{
    Properties
    {
        _Color ("Dyed ripstop",Color) = (1,1,1,1)
        _Weave ("Fabric weave",2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard fullforwardshadows
        half4 _Color;
        sampler2D _Weave;
        struct Input { float2 uv_Weave; float3 worldNormal; float3 worldPos; };
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            float2 p=i.uv_Weave;
            half4 fabric=tex2D(_Weave,p*float2(4.5,3.0));
            float edge=min(min(p.x,1.-p.x),min(p.y,1.-p.y));
            half seam=1.-smoothstep(.018,.043,edge);
            half thread=1.-smoothstep(.002,.0065,abs(edge-.028));
            half varied=1.+(fabric.r-.5)*.24-seam*.13+thread*.065;
            half3 front=normalize(i.worldNormal);
            half3 eye=normalize(UnityWorldSpaceViewDir(i.worldPos));
            half3 sun=normalize(UnityWorldSpaceLightDir(i.worldPos));
            half transmitted=smoothstep(.01,.78,dot(sun,-eye))*(.56+.44*abs(dot(front,sun)));
            o.Albedo=_Color.rgb*varied;
            o.Smoothness=.145+(1.-fabric.a)*.16;
            o.Emission=o.Albedo*transmitted*.22;
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Standard"
}
