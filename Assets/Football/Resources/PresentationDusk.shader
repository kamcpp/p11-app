Shader "Football/Evening sky"
{
    Properties
    {
        _SunDirection ("Sun direction", Vector) = (-.61,.67,.45,0)
        _CloudMap ("Cloud density", 2D) = "black" {}
        _CloudMapBlend ("Cloud density blend",Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float3 _SunDirection;
            float _MatchNight, _CloudMapBlend, _MatchBlueHour;
            sampler2D _CloudMap;
            struct varyings { float4 position : SV_POSITION; float3 direction : TEXCOORD0; };
            varyings vert(float4 position : POSITION)
            {
                varyings o;
                o.position = UnityObjectToClipPos(position);
                o.direction = position.xyz;
                return o;
            }
            float hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031, .1137, .0973));
                q += dot(q, q.yzx + 19.19);
                return frac((q.x + q.y) * q.z);
            }
            float noise(float2 p)
            {
                float2 cell = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0*f);
                return lerp(lerp(hash(cell), hash(cell+float2(1,0)), f.x),
                    lerp(hash(cell+float2(0,1)), hash(cell+1), f.x), f.y);
            }
            float4 frag(varyings i) : SV_Target
            {
                float3 ray = normalize(i.direction);
                float height = saturate(ray.y);
                float3 sun = normalize(_SunDirection);
                float alignment = max(0.,dot(ray,sun));
                float sunset = saturate(dot(normalize(sun.xz), normalize(ray.xz + .00001))*.5+.5);
                float3 horizon = lerp(float3(.55,.66,.78), float3(.89,.76,.64), pow(sunset,4.));
                float3 sky = lerp(horizon, float3(.17,.35,.59), pow(height,.63));
                // Project two cloud layers at different heights. The lower deck
                // receives warm light along its sunward edge and cool light below.
                float2 p = ray.xz / (.17+height) * float2(2.3,4.5) + float2(1.3,4.7);
                float broad = noise(p) * .54 + noise(p*2.02+3.2)*.28 +
                    noise(p*4.07+1.1)*.13 + noise(p*8.1)*.05;
                float edge = noise(p+.10*normalize(sun.xz));
                float2 azimuth = float2(atan2(ray.x,ray.z)*.15915494+.5,ray.y);
                float2 sheetUv = azimuth*float2(2.,3.55)+float2(.21,.09);
                float2 mapUv = lerp(sheetUv,ray.xz / (.42+height) *
                    float2(.37,.48)+float2(.67,.42),smoothstep(.09,.35,height));
                float traced = tex2D(_CloudMap,mapUv).r;
                float tracedEdge = tex2D(_CloudMap,mapUv+.018*normalize(sun.xz)).r;
                broad = lerp(broad,.34+.62*traced,_CloudMapBlend);
                edge = lerp(edge,.34+.62*tracedEdge,_CloudMapBlend);
                float dome = smoothstep(-.035,.044,ray.y);
                float cover = smoothstep(.45,.68,broad) * dome;
                float sunSide = saturate((broad - edge) * 5.15 + .48);
                float3 deck = lerp(float3(.48,.55,.67),float3(.69,.59,.54),pow(sunset,3.));
                float3 silver = lerp(float3(.94,.96,1.),float3(1.,.85,.69),pow(sunset,2.5));
                float3 clouds = lerp(deck,silver,sunSide);
                sky = lerp(sky,clouds,cover*.93);
                float highWisps = noise(p*float2(.68,4.2) + 17.)*.63 +
                    noise(p*float2(1.36,8.4) + 9.)*.37;
                highWisps=lerp(highWisps,tex2D(_CloudMap,mapUv*float2(.72,1.8)+.48).r,_CloudMapBlend*.70);
                sky += smoothstep(.54,.77,highWisps) * float3(.065,.060,.052) * smoothstep(.05,.52,height);
                sky += float3(.23,.14,.055)*pow(alignment,12.)*(1.-cover*.7);
                if (_MatchNight > .5)
                {
                    float3 blueHour = lerp(float3(.16,.205,.32),float3(.019,.034,.087),pow(height,.53));
                    blueHour += float3(.032,.027,.040)*exp(-height*10.)*sunset;
                    float twilight = pow(1.-saturate(height*5.),3.)*pow(sunset,2.);
                    blueHour = lerp(blueHour,lerp(float3(.13,.234,.47),float3(.035,.074,.20),
                        pow(height,.32))+twilight*float3(.14,.059,.032),_MatchBlueHour);
                    float3 litCloud = blueHour*.69+float3(.047,.056,.085)*sunSide;
                    sky = lerp(blueHour,litCloud,cover*.89);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                sky = GammaToLinearSpace(sky);
                #endif
                sky += (pow(alignment,450.)*.55 + smoothstep(.99982,.99996,alignment)*3.7)
                    * float3(1.,.83,.58)*(1.-cover*.86)*(1.-_MatchNight);
                return float4(sky,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
