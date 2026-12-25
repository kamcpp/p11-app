Shader "FootballPrompt/Touchline Materials"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows addshadow vertex:vert
        #pragma target 3.0

        float _MatchRealisticDaylight;
        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
            float4 color : COLOR;
            float4 surfacePoint;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.color = v.color;
            o.surfacePoint = v.texcoord;
        }

        float weave(float coordinate)
        {
            return cos(coordinate * 6.2831853) * (1 - smoothstep(.22, .56, fwidth(coordinate)));
        }

        void surf(Input IN, inout SurfaceOutputStandardSpecular o)
        {
            half3 color = IN.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
                color = GammaToLinearSpace(color);
            #endif
            float3 p = IN.surfacePoint.xyz;
            half material = IN.surfacePoint.w;
            half roughness = .78;
            half3 specular = half3(.036, .036, .036);

            if (material < .5)
            {
                float knit = weave((p.x + p.z * .53) * 158) * weave((p.y + p.z * .08) * 194);
                color *= 1 + .07 * knit;
                specular = half3(.023, .023, .023);
            }
            else if (material < 1.5)
            {
                roughness = .68;
                specular = half3(.031, .025, .020);
            }
            else if (material < 2.5)
            {
                roughness = .63;
            }
            else if (material < 3.5)
            {
                roughness = .44;
                specular = half3(.083, .090, .094);
            }
            else if (material < 4.5)
            {
                roughness = .13;
                specular = half3(.053, .088, .121);
            }
            else
            {
                float aggregate = weave(p.x * 81 + p.z * 73) * weave(p.z * 111 - p.x * 69);
                float wear = cos(p.x * 3.17 - p.z * 2.10) * sin(p.z * 1.94 + p.x * 1.31);
                color *= 1 + .060 * aggregate + .054 * wear;
                roughness = .88;
                specular = half3(.027, .029, .027);
            }

            o.Albedo = color;
            // Sky reflected from the apron lifts the bench crew under the shelter.
            if (_MatchRealisticDaylight > .5 && material < 3. && IN.worldPos.z > 34.)
                o.Emission = color*(.045+.25*saturate(IN.worldNormal.y-.5*IN.worldNormal.z));
            o.Specular = specular;
            o.Smoothness = 1 - roughness;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
