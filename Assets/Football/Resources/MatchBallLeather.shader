Shader "FootballPrompt/Match Ball Leather"
{
    Properties
    {
        _PanelPrint ("Panel artwork", 2D) = "white" {}
        _LeatherSurface ("Microfibre finish", 2D) = "gray" {}
        _LeatherBlend ("Microfibre strength", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows addshadow vertex:vert
        #pragma target 3.0

        struct Input
        {
            float4 color : COLOR;
            float3 surfacePoint;
            float4 panel;
        };
        sampler2D _PanelPrint, _LeatherSurface;
        half _LeatherBlend;

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.color = v.color;
            o.surfacePoint = v.vertex.xyz;
            o.panel = v.texcoord;
        }

        float emboss(float coordinate)
        {
            float visible = 1. - smoothstep(.20,.52,fwidth(coordinate));
            return visible * cos(coordinate * 6.2831853);
        }

        void surf(Input i, inout SurfaceOutputStandardSpecular o)
        {
            // Local 3D coordinates keep the texture attached as the match ball spins.
            // The embossed grain fades before it aliases against the panel edges.
            float3 p = i.surfacePoint * 250.;
            half grain = emboss(p.x + .49*p.y) * emboss(p.z - .37*p.y)
                        + .42 * emboss(p.y + .34*p.z) * emboss(p.x - .28*p.z);
            half3 color = i.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
                color = GammaToLinearSpace(color);
            #endif
            if (i.panel.z > .01)
                color = lerp(color,tex2D(_PanelPrint,i.panel.xy).rgb,i.panel.z);
            half4 grainMap = tex2D(_LeatherSurface,
                (i.panel.xy + i.surfacePoint.yz*float2(.34,.52))*1.88);
            half seam = i.panel.w;
            o.Albedo = color * (1. + grain*.019 + (grainMap.r-.5)*_LeatherBlend*.18) * (1.-seam*.12);
            o.Smoothness = saturate(i.color.a + grain*.019 + (.58-grainMap.a)*_LeatherBlend*.46);
            o.Specular = lerp(.037,.024,seam);
            o.Occlusion = 1.-.12*seam;
            o.Alpha = 1.;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
