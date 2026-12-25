Shader "FootballPrompt/Match floodlights"
{
    Properties { _MainTex ("Lamp colour", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _MatchNight;
            struct output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half angle:TEXCOORD1; UNITY_FOG_COORDS(2) };
            output vert(appdata_base v)
            {
                output o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy;
                float3 eye=normalize(_WorldSpaceCameraPos-mul(unity_ObjectToWorld,v.vertex).xyz);
                o.angle=saturate(dot(eye,UnityObjectToWorldNormal(v.normal)));
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(output i):SV_Target
            {
                half4 c=tex2D(_MainTex,i.uv);
                float2 lens=(frac(i.uv*16.)-.5)/.74;
                half rim=smoothstep(.32,.49,max(abs(lens.x),abs(lens.y)));
                half daytime=lerp(.39,.73,smoothstep(.07,.85,i.angle))*(1.-rim*.30);
                half intensity=smoothstep(.08,.74,i.angle)*(1.-rim*.50);
                float2 prisms=lens*float2(5.,4.);
                half rib=(1.-smoothstep(.25,.52,max(abs(frac(prisms.x)-.5),abs(frac(prisms.y)-.5)))) *
                    (1.-smoothstep(.22,.6,max(fwidth(prisms.x),fwidth(prisms.y))));
                #ifdef UNITY_COLORSPACE_GAMMA
                    c.rgb *= lerp(daytime*(.86+rib*.21),.54+intensity*(2.52+.36*rib),saturate(_MatchNight));
                #else
                    c.rgb *= lerp(daytime*daytime*(.86+rib*.30),.28+intensity*(5.6+.71*rib),saturate(_MatchNight));
                #endif
                UNITY_APPLY_FOG(i.fogCoord,c);
                return c;
            }
            ENDCG
        }
    }
    Fallback "Unlit/Texture"
}
