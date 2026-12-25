Shader "FootballPrompt/Club enclosure glass"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float _MatchNight;
            struct varying { float4 pos:SV_POSITION; half3 view:TEXCOORD0; half3 normal:TEXCOORD1; float2 uv:TEXCOORD2; UNITY_FOG_COORDS(3) };
            varying vert(appdata_base v)
            {
                varying o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.view = _WorldSpaceCameraPos - mul(unity_ObjectToWorld,v.vertex).xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.uv = v.texcoord.xy;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(varying i):SV_Target
            {
                half3 v = normalize(i.view), n = normalize(i.normal);
                half grazing = pow(1 - saturate(dot(n,v)), 3);
                half3 r = reflect(-v,n);
                half gradient = saturate(.5 + r.y * 2);
                half3 reflection = lerp(half3(.12,.18,.19),half3(.47,.60,.69),gradient);
                // A soft reconstructed horizon replaces a cubemap. Dark mullions
                // and warm ceiling strips lie at different depths behind it.
                half stripe = 1.0 - smoothstep(.03,.16,abs(r.y-.015));
                reflection = lerp(reflection,half3(.11,.16,.19),stripe*.44);
                half4 colour = half4(reflection,.18 + grazing * .54 + gradient * .07);
                // The night sky's reflection recedes against warm occupied suites.
                // Each suite keeps a dark lower sill below its pool of ceiling light.
                float room=floor(i.uv.x);
                float occupancy=frac(sin(floor(room/2.)*37.2+11.7)*1456.35);
                float across=frac(i.uv.x);
                float wash=smoothstep(.06,.89,i.uv.y)*(.81+.19*sin(across*UNITY_PI));
                half3 sky=lerp(half3(.039,.068,.115),half3(.14,.22,.32),gradient);
                half occupied=smoothstep(.24,.75,occupancy);
                half3 night=lerp(sky,half3(.69,.44,.25),occupied*wash*.82);
                colour.rgb=lerp(colour.rgb,night,saturate(_MatchNight));
                colour.a=lerp(colour.a,.18+.34*grazing+.15*occupied*wash,saturate(_MatchNight));
                UNITY_APPLY_FOG(i.fogCoord,colour);
                return colour;
            }
            ENDCG
        }
    }
}
