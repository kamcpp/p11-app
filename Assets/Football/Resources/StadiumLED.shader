Shader "FootballPrompt/Stadium LED"
{
    Properties
    {
        _MainTex ("Panel artwork",2D)="white" {}
        _LightOutput ("Panel brightness",Range(0,2))=1
        _DiodePitch ("Diode pitch in metres",Float)=.013
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _MatchRealisticDaylight;
            float _LightOutput, _DiodePitch, _MatchNight;
            struct vertexInput { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; };
            struct screenVertex
            {
                float4 position:SV_POSITION;
                float2 uv:TEXCOORD0;
                float3 world:TEXCOORD1;
                float3 normal:TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };

            screenVertex vert(vertexInput vertex)
            {
                screenVertex output;
                output.position=UnityObjectToClipPos(vertex.vertex);
                output.uv=vertex.uv;
                output.world=mul(unity_ObjectToWorld,vertex.vertex).xyz;
                output.normal=UnityObjectToWorldNormal(vertex.normal);
                UNITY_TRANSFER_FOG(output,output.position);
                return output;
            }

            half4 frag(screenVertex pixel):SV_Target
            {
                half3 art=tex2D(_MainTex,pixel.uv).rgb;
                art *= lerp(half3(1.,1.,1.),half3(.74,.85,1.04),_MatchRealisticDaylight);
                float facing=saturate(dot(normalize(pixel.normal),normalize(UnityWorldSpaceViewDir(pixel.world))));
                float axis=abs(pixel.normal.x)>abs(pixel.normal.z) ? pixel.world.z : pixel.world.x;
                float2 pitches=float2(axis,pixel.world.y)/max(.006,_DiodePitch);
                float2 spot=abs(frac(pitches)-.5);
                half fill=(1.-smoothstep(.27,.53,spot.x))*(1.-smoothstep(.29,.52,spot.y));
                half footprint=1.-smoothstep(.28,.85,max(fwidth(pitches.x),fwidth(pitches.y)));
                half brightness=_LightOutput*lerp(1.0,1.19,_MatchNight)*lerp(.76,1.,facing);
                half3 colour=art*brightness*(1.+footprint*(fill-.64)*.19);
                colour+=art*art*lerp(.040,.065,_MatchNight);
                half4 result=half4(colour,1.);
                UNITY_APPLY_FOG(pixel.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
    Fallback "Unlit/Texture"
}
