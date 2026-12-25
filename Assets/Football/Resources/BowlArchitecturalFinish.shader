Shader "FootballPrompt/Stadium Surfaces"
{
    Properties
    {
        _MainTex ("Stadium palette", 2D) = "white" {}
        _FinishTex ("Aggregate and rolled steel", 2D) = "gray" {}
        _ConcreteTex ("Precast concrete", 2D) = "gray" {}
        _PrecastBlend ("Precast finish strength", Range(0,1)) = 0
        _AlloyTex ("Anodised aluminium",2D) = "gray" {}
        _AlloyBlend ("Anodised finish strength",Range(0,1)) = 0
        _TunnelEntrance ("Tunnel mouth Z",Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex, _FinishTex, _ConcreteTex, _AlloyTex;
        float _MatchNight, _PrecastBlend, _AlloyBlend, _MatchRealisticDaylight;
        float _TunnelEntrance;

        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
            float3 worldNormal;
        };

        void surf(Input input, inout SurfaceOutputStandard output)
        {
            float2 swatch = floor(input.uv_MainTex * 16.0);
            float index = swatch.x + 16.0 * swatch.y;
            half paving = step(120.,index)*(1.-step(123.,index));
            half concrete = max(1.0 - step(2.0,index),step(108.0,index) * (1.0 - step(116.0,index)));
            concrete = max(concrete,1.-step(.5,abs(index-120.)));
            concrete = max(concrete,1.0 - step(.5,abs(index - 20.0)));
            half coating = max(1.0 - step(.5,abs(index - 5.0)),1.0 - step(.5,abs(index - 6.0)));
            half sheet = step(7.0,index) * (1.0 - step(10.0,index));
            float3 p = input.worldPos;
            float3 weights = abs(input.worldNormal);
            // Choose a planar projection by face orientation. On the sloped
            // roof and long risers this keeps the finish pattern in metres.
            float first = lerp(p.z,p.x,step(weights.x,weights.z + weights.y));
            float second = lerp(p.y,p.z,step(.57,weights.y));
            float2 surface = float2(first,second);
            half2 grains = tex2D(_FinishTex,surface * .74).rg - .5;
            half patina = tex2D(_FinishTex,surface * .133).r - .5;
            half4 aggregate = tex2D(_ConcreteTex,surface*1.16);
            half weathering = tex2D(_ConcreteTex,surface*.47+.12).r-.5;
            half pore = lerp(grains.x,aggregate.r-.5,_PrecastBlend);
            half variation = (pore*.27 + grains.y*.06 + patina*.27+weathering*_PrecastBlend*.15) * concrete;
            half4 alloy=tex2D(_AlloyTex,surface*float2(5.1,2.3));
            half brushing=(alloy.r-.5)*_AlloyBlend;
            variation += (grains.y*.035 + patina*.105 + brushing*.19) * (sheet + coating*.48);
            // The top of the canopy is outside the light aimed at the pitch.
            // Keep the reflected night fill low without darkening the soffit.
            half night = saturate(_MatchNight);
            half roofNight = sheet * smoothstep(.35,.70,input.worldNormal.y) * night;
            half fascia = step(112.0,index) * (1.0 - step(115.0,index));
            half lowFascia = fascia * (1.0 - saturate((p.y - 2.0)*.16));
            output.Albedo = tex2D(_MainTex,input.uv_MainTex).rgb * (1.0 + variation);
            output.Albedo *= (1.0 - roofNight*.37) * (1.0 - lowFascia*night*.29);
            output.Smoothness = lerp(.155,.092 + grains.y*.044+
                (1.-aggregate.a-.14)*_PrecastBlend*.24,concrete);
            output.Smoothness = lerp(output.Smoothness,.33 + grains.x*.085,coating);
            output.Smoothness = lerp(output.Smoothness,.25 + grains.x*.07,sheet);
            output.Smoothness += (1.-alloy.a-.22)*.23*_AlloyBlend*(coating+sheet);
            output.Smoothness *= 1.0 - roofNight*.42;
            output.Metallic = coating*.22 + sheet*.12*(1.0 - roofNight*.31);
            output.Occlusion = lerp(1.0,.94 + patina*.066,concrete);
            if (_MatchRealisticDaylight > .5)
            {
                // Precast wall panels, recessed joints and water trails below the coping.
                half wall = 1.-step(.5,abs(index-112.));
                float seam = abs(frac((first+.36)/2.75)-.5)*2.75;
                float aa = max(.009,fwidth(first));
                float joint = 1.-smoothstep(.01,.017+aa,seam);
                half streak = tex2D(_FinishTex,surface*float2(.37,.017)).r;
                half drip = smoothstep(.44,.67,streak)*smoothstep(.1,1.3,p.y);
                half edge = smoothstep(.97,1.2,p.y)+1.-smoothstep(.26,.56,p.y);
                half mineral = clamp(1.+pore*.76+weathering*.59+patina*.44-.20*drip-.22*joint-.24*edge,.24,1.4);
                // Reflected light from the apron reaches the wall and the top of the rail.
                output.Albedo *= lerp(1.,mineral,wall);
                output.Emission = wall*mineral*half3(.076,.073,.065);
                half rail = coating*(1.-smoothstep(2.,2.8,p.y));
                output.Emission += rail*(.021+.102*saturate(input.worldNormal.y))*
                    half3(.80,.91,1.)*(1.+brushing*.32);
                output.Albedo *= 1.-.33*step(108.,index)*(1.-step(112.,index));
                half warning = 1.-step(.5,abs(index-16.));
                output.Emission += warning*half3(.105,.066,.013);
                half recess = (1.-step(.5,abs(index-14.))) + (1.-step(.5,abs(index-100.)));
                output.Albedo *= 1.-recess*.79;
                output.Occlusion *= 1.-recess*.67;
                if (paving > .5)
                {
                    half daylight = 1.-smoothstep(0.,3.8,p.z-_TunnelEntrance);
                    half reflected = exp2(-1.6*abs(p.x))*(1.+patina*.5+grains.x*.48);
                    output.Albedo = half3(.007,.008,.009)*daylight;
                    output.Emission = half3(.017,.017,.016)*daylight*daylight*(1.+weathering*.67)
                        +half3(.003,.002,.001)*reflected;
                    output.Occlusion = .2*daylight;
                    output.Smoothness = .03;
                }
            }
        }
        ENDCG
    }
    Fallback "Standard"
}
