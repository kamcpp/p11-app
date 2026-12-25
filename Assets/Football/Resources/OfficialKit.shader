Shader "FootballPrompt/Match Officials"
{
    Properties
    {
        _Head ("Portrait and profile", 2D) = "white" {}
        _Body ("Shirt and limbs", 2D) = "white" {}
        _LowerKit ("Serrano shorts", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Official exclude_path:deferred fullforwardshadows addshadow vertex:vert
        sampler2D _Head, _Body, _LowerKit;
        struct Input
        {
            float4 maps;
            float3 part;
            fixed4 color : COLOR;
        };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.maps = v.texcoord;
            o.part = v.texcoord1.xyz;
            o.color = v.color;
        }

        // Match the Serrano players' wrapped skin and broad fabric lighting.
        half4 LightingOfficial(SurfaceOutput s, half3 L, half3 V, half atten)
        {
            half3 n = normalize(s.Normal);
            half nl = dot(n,L), nv = saturate(dot(n,V));
            half nh = saturate(dot(n,normalize(L+V)));
            half3 diffuse = saturate(nl);
            half spec = 0;
            if (s.Specular > .9) // eyes
            {
                diffuse = .26+.53*saturate(nl);
                spec = .025*pow(nh,34.)+.52*pow(nh,670.);
            }
            else if (s.Specular > .6) // skin
            {
                // Let a little daylight scatter into hard-edged kit shadows.
                #if defined(DIRECTIONAL) && defined(UNITY_PASS_FORWARDBASE)
                    atten = lerp(atten,1.,.28);
                #endif
                half3 wrap = half3(.76,.57,.45);
                diffuse = .855*lerp(saturate(nl),saturate((nl+wrap)/(1.+wrap)),half3(.85,.70,.58));
                spec = (.97+1.6*pow(1.-nv,4.))*(.53*pow(nh,32.)+.73*pow(nh,133.))*saturate(2.5*nl);
            }
            else if (s.Specular > .3) // cloth
            {
                diffuse = .91*saturate((nl+.14)/1.14);
                spec = (.035*pow(1.-nv,3.)+.0032*pow(nh,9.))*saturate(2.*nl);
            }
            else spec = pow(nh,28.)*saturate(2.*nl);
            return half4((s.Albedo*diffuse+spec*s.Gloss)*_LightColor0.rgb*atten,s.Alpha);
        }

        void surf(Input i, inout SurfaceOutput o)
        {
            half3 c = i.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
                c = GammaToLinearSpace(c);
            #endif
            float2 f = i.maps.xy, s = i.maps.zw;
            half2 w = i.part.xy;
            int id = (int)round(i.part.z);
            half spec = .45, gloss = .8;
            if (id == 1) // head
            {
                c = lerp(lerp(c,tex2D(_Head,s).rgb,w.y),tex2D(_Head,f).rgb,w.x);
                spec = .75;
                gloss = .045;
            }
            else if (id == 2) // arms and knees
            {
                c = lerp(c,lerp(tex2D(_Body,f).rgb,tex2D(_Body,s).rgb,w.y),w.x);
                spec = .75;
                gloss = .032;
            }
            else if (id == 3)
                c = lerp(c,lerp(tex2D(_Body,s).rgb,tex2D(_Body,f).rgb,w.x),w.y);
            else if (id == 4)
                c = lerp(c,lerp(tex2D(_LowerKit,f).rgb,tex2D(_LowerKit,s).rgb,w.x),.90)*w.y;
            else if (id == 5)
            {
                c = lerp(c,tex2D(_Head,f).rgb,.89);
                spec = 0;
                gloss = .03;
            }
            else if (id == 6 || id == 7)
            {
                spec = id == 6 ? 1 : 0;
                gloss = id == 6 ? .62 : .036;
            }

            // Fade out fine knit as the camera recedes.
            if (id == 0 || id == 3 || id == 4)
            {
                float2 yarn = f*float2(363,452);
                float2 threads = cos(yarn*6.2831853)*(1-smoothstep(.22,.56,fwidth(yarn)));
                c *= 1 + .068*(threads.x + threads.y);
            }
            o.Albedo = c;
            o.Specular = spec;
            o.Gloss = gloss;
            o.Emission = c*(id == 8 ? 1 : (id == 1 || id == 2 ? .16 : .08));
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
