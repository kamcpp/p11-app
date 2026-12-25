Shader "FootballPrompt/Shelter polycarbonate"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float _MatchNight;
            struct Panel
            {
                float4 pos:SV_POSITION;
                half3 eye:TEXCOORD0;
                half3 normal:TEXCOORD1;
                float2 uv:TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };

            Panel vert(appdata_base vertex)
            {
                Panel output;
                output.pos=UnityObjectToClipPos(vertex.vertex);
                output.eye=UnityWorldSpaceViewDir(mul(unity_ObjectToWorld,vertex.vertex).xyz);
                output.normal=UnityObjectToWorldNormal(vertex.normal);
                output.uv=vertex.texcoord.xy;
                UNITY_TRANSFER_FOG(output,output.pos);
                return output;
            }

            half4 frag(Panel input):SV_Target
            {
                half3 eye=normalize(input.eye);
                half3 normal=normalize(input.normal);
                half cosView=dot(normal,eye);
                normal*=cosView>=0 ? 1. : -1.;
                half fresnel=pow(1.-saturate(abs(cosView)),2.4);
                half3 bounce=reflect(-eye,normal);
                half sky=smoothstep(-.09,.72,bounce.y);
                half low=1.-smoothstep(.04,.63,input.uv.y);
                half3 skyTint=lerp(half3(.16,.27,.32),half3(.53,.65,.69),sky);
                half3 nightTint=lerp(half3(.052,.090,.11),half3(.205,.29,.40),sky);
                half4 result=half4(lerp(skyTint,nightTint,_MatchNight),.049+.25*fresnel+.024*low);
                UNITY_APPLY_FOG(input.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
}
