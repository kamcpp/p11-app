Shader "FootballPrompt/Supporter cloth"
{
    Properties
    {
        _MainTex ("Woven emblems", 2D) = "white" {}
        _StadiumTime ("Match clock", Float) = 0
        _HomeGoalTime ("Home goal time", Float) = -20
        _AwayGoalTime ("Away goal time", Float) = -20
        _AwaySupport ("Away supporters", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            sampler2D _MainTex;
            float _MatchRealisticDaylight;
            float _StadiumTime, _HomeGoalTime, _AwayGoalTime, _AwaySupport, _MatchNight;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 motion : TEXCOORD1;
            };
            struct varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half folds : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                SHADOW_COORDS(3)
                float3 worldPosition : TEXCOORD4;
            };

            varyings vert(appdata v)
            {
                varyings o;
                float phase = v.motion.x + _StadiumTime * 3.8;
                float u = v.motion.y;
                float2 age = _StadiumTime-float2(_HomeGoalTime,_AwayGoalTime)-.23;
                float2 energy = smoothstep(0.,.45,age)*(1.-smoothstep(1.4,5.2,age));
                float cheer = lerp(energy.x,energy.y,_AwaySupport);
                float wave = sin(phase - u * 7.8) + .38 * sin(phase * 1.71 - u * 14.5);
                float3 position = v.vertex.xyz;
                position += v.normal * u * ((.22+.13*cheer) * wave);
                position.y += u * (.09+.19*cheer) * sin(phase * .85 - u * 5.4);
                v.vertex.xyz = position;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.worldPosition = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.folds = 1 + .10 * u * cos(phase - u * 7.8);
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            half4 frag(varyings i) : SV_Target
            {
                half4 c = tex2D(_MainTex, i.uv);
                // The cloth catches light on both sides. Evaluate the actual
                // tilted surface as the mesh unfolds in the wind.
                float3 normal = normalize(cross(ddx(i.worldPosition),ddy(i.worldPosition)));
                half diffuse = .72 + .28 * abs(dot(normal,_WorldSpaceLightPos0.xyz));
                c.rgb *= diffuse * i.folds * lerp(.65,1.,SHADOW_ATTENUATION(i));
                if (_MatchRealisticDaylight > .5)
                {
                    float x = i.uv.x*2.;
                    half pleats = sin(x*72.+i.uv.y*13.)*.091 + sin(x*132.+i.uv.y*7.)*.063;
                    half side = dot(normal,float3(.62,.38,-.16));
                    c.rgb *= half3(.91,.995,1.16) * (.93+side*.33+pleats);
                }
                c.rgb *= lerp(half3(1.,1.,1.),half3(.48,.54,.64),saturate(_MatchNight));
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    Fallback "Unlit/Texture"
}
