Shader "FootballPrompt/Night floodlight diffusion"
{
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" }
        Blend One One
        ZWrite Off
        ZTest LEqual
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float _MatchNight;
            struct varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half intensity:TEXCOORD1; UNITY_FOG_COORDS(2) };
            varyings vert(appdata_base v)
            {
                varyings o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy;
                float3 eye=normalize(_WorldSpaceCameraPos-mul(unity_ObjectToWorld,v.vertex).xyz);
                float facing=dot(eye,UnityObjectToWorldNormal(v.normal));
                o.intensity = saturate(_MatchNight)*smoothstep(.06,.66,facing);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(varyings i):SV_Target
            {
                float2 uv=i.uv*2.-1.;
                // Distance to the bank of emitters. A tight luminous core
                // fades within a metre outside the housing on each side.
                float2 edge=float2(max(abs(uv.x)-.50,0.)*2.15,uv.y);
                float dist=dot(edge,edge);
                float halo=exp2(-6.5*dist)*saturate(1.-dist);
                half brightness=(.20*halo+.29*exp2(-24.*dist))*i.intensity;
                half4 c=half4(half3(.84,.92,1.)*brightness,0.);
                UNITY_APPLY_FOG_COLOR(i.fogCoord,c,half4(0,0,0,0));
                return c;
            }
            ENDCG
        }
    }
}
