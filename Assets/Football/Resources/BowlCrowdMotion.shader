Shader "FootballPrompt/Supporters"
{
    Properties
    {
        _MainTex ("Clothing palette", 2D) = "white" {}
        _CrowdFaces ("Near terrace portrait atlas", 2D) = "gray" {}
        _PortraitBlend ("Portrait detail", Range(0,1)) = 0
        _StadiumTime ("Match clock", Float) = 0
        _HomeGoalTime ("Home goal time", Float) = -20
        _AwayGoalTime ("Away goal time", Float) = -20
        _AwaySupport ("Away supporters", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard vertex:move
        #include "UnityCG.cginc"

        sampler2D _MainTex, _CrowdFaces;
        float _MatchRealisticDaylight;
        float _StadiumTime, _HomeGoalTime, _AwayGoalTime, _AwaySupport, _MatchNight, _PortraitBlend, _MatchBlueHour;
        struct Input { float2 uv_MainTex; float standShade; };

        void move(inout appdata_full vertex, out Input data)
        {
            // Each figure has one phase. The movement tapers toward its hips,
            // keeping seats and feet planted while heads and shoulders shift.
            UNITY_INITIALIZE_OUTPUT(Input, data);
            // Terrace lighting falls off behind the front rail and beneath the canopy.
            data.standShade = lerp(.96,.73,saturate((vertex.vertex.y-1.3)*.068))
                * lerp(.73,1,saturate(vertex.texcoord1.y*2.6));
            half nocturnalFill = lerp(.88,.71,saturate((vertex.vertex.y-2.)*.11));
            data.standShade *= lerp(1.0,nocturnalFill,saturate(_MatchNight));
            float phase = vertex.texcoord1.x * 256.;
            // Soft garment shade varies per spectator. Changing camera LOD
            // preserves the same hue and visual depth for each occupied seat.
            data.standShade *= phase > 0. ? lerp(.89,1.06,frac(phase*.1188)) : 1.;
            float weight = vertex.texcoord1.y;
            float time = _StadiumTime;
            float sway = sin(time * (.8 + frac(phase) * .65) + phase);
            float delay = .025 + vertex.vertex.y*.014 + abs(vertex.vertex.z)*.004 + frac(phase*.742)*.16;
            float2 since = time - float2(_HomeGoalTime,_AwayGoalTime) - delay;
            float2 energy = smoothstep(0.,.44,since) * (1 - smoothstep(1.4,5.2,since));
            float joy = lerp(energy.x,energy.y,_AwaySupport);
            float disappointment = lerp(energy.y,energy.x,_AwaySupport);
            float cheerWave = sin(time*7.5 - vertex.vertex.x*.12 + phase*.27)*.5 + .5;
            // Signed offsets are packed within each point-sampled swatch.
            // Forearms converge at the clap while elbows stay anchored.
            float2 hands = (frac(vertex.texcoord.xy*16)-.5)*.5;
            float2 tile = floor(vertex.texcoord.xy*16.);
            float isFace = step(128.,tile.x+tile.y*16.)*(1.-step(192.,tile.x+tile.y*16.));
            float clap = saturate(sin(time*(6.8 + frac(phase*.7)*2.4) + phase)*.67+.43);
            vertex.vertex.xz += hands*clap*(1.-isFace);
            float cheering = pow(saturate(sin(time * .38 + phase * .74)), 8);
            vertex.vertex.x += (.023 * sway + .011 * sin(time * 2.0 + phase)) * weight;
            vertex.vertex.z += .024 * cos(time * 1.18 + phase) * weight;
            vertex.vertex.y += (joy * (.22 + .22 * cheerWave) - disappointment * .038) * weight;
            vertex.vertex.y += (.012 * sway + .12 * cheering * (sin(time * 3.4 + phase) * .5 + .5)) * weight;
        }

        void surf(Input input, inout SurfaceOutputStandard output)
        {
            float2 cell = floor(input.uv_MainTex*16.0);
            float swatch = cell.x + cell.y*16.0;
            half seat = step(84.0,swatch) * (1.0 - step(92.0,swatch));
            half3 colour = tex2D(_MainTex,input.uv_MainTex).rgb;
            if (swatch>=128. && swatch<192.)
            {
                float portrait=floor((swatch-128.)/8.);
                float2 tile=float2(fmod(portrait,4.),floor(portrait/4.));
                float2 local=saturate((frac(input.uv_MainTex*16.)-.02)/.96);
                half3 face=tex2D(_CrowdFaces,(tile+.025+.95*local)/float2(4.,2.)).rgb*2.;
                colour *= lerp(1.,face,_PortraitBlend);
            }
            output.Albedo = colour * input.standShade * lerp(1.,.62,_MatchBlueHour);
            // Preserve bright clothing in the shade while deepening recesses between seats.
            if (_MatchRealisticDaylight > .5)
            {
                half luma = dot(colour,half3(.2126,.7152,.0722));
                output.Albedo *= lerp(.27,2.1,smoothstep(.115,.47,luma)) * lerp(1.,.4,seat);
                // Keep low-poly faces and stewards legible in a shaded stand.
                half skin = (step(64.,swatch)-step(72.,swatch)) + step(128.,swatch);
                output.Albedo = lerp(output.Albedo,colour*input.standShade*1.28,skin);
                output.Emission = (1.-step(.5,abs(swatch-106.)))*half3(.48,.068,.004);
            }
            output.Occlusion = lerp(.80,.89,seat);
            output.Metallic = 0;
            output.Smoothness = lerp(.10,.27,seat);
        }
        ENDCG
    }
    Fallback "Diffuse"
}
