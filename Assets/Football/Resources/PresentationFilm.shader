Shader "Hidden/Football/Broadcast film"
{
    Properties { _MainTex ("Camera image", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        sampler2D _Glow;
        sampler2D _ContactAO;
        float4 _ContactAO_TexelSize;
        float _ContactStrength;
        float _MatchNight, _MatchBlueHour, _MatchRealisticDaylight;
        float4 _MainTex_TexelSize;
        float2 _BlurAxis;
        half3 toLinear(half3 color)
        {
            #ifdef UNITY_COLORSPACE_GAMMA
                // GammaToLinearSpace is a polynomial approximation within [0,1].
                // Preserve high energy values from emissive lamp materials in HDR.
                return lerp(GammaToLinearSpace(saturate(color)), pow(max(color,0.),2.2), step(1.,color));
            #else
                return color;
            #endif
        }
        half3 isolate(float2 uv)
        {
            half3 c = max(toLinear(tex2D(_MainTex, uv).rgb), 0.);
            half peak = max(max(c.r,c.g),c.b);
            // A subpixel specular reflection should add a little glow. Limit its
            // energy before spreading it across the frame at reduced resolution.
            half energy = clamp(peak-1.12,0.,30.);
            half glow = 5.25*energy/(energy+2.9);
            return saturate(c / max(peak,.001))*glow;
        }
        half4 bright(v2f_img i) : SV_Target
        {
            float2 d = abs(_MainTex_TexelSize.xy);
            half3 highlights = isolate(i.uv+d) + isolate(i.uv-d)
                + isolate(i.uv+d*float2(-1,1)) + isolate(i.uv+d*float2(1,-1));
            return half4(highlights*.25,1);
        }
        half4 blur(v2f_img i) : SV_Target
        {
            half3 c = tex2D(_MainTex,i.uv).rgb * .227027;
            c += (tex2D(_MainTex,i.uv+_BlurAxis*1.384615).rgb +
                  tex2D(_MainTex,i.uv-_BlurAxis*1.384615).rgb) * .316216;
            c += (tex2D(_MainTex,i.uv+_BlurAxis*3.230769).rgb +
                  tex2D(_MainTex,i.uv-_BlurAxis*3.230769).rgb) * .070270;
            return half4(c,1);
        }
        half4 finish(v2f_img i) : SV_Target
        {
            half3 c = max(toLinear(tex2D(_MainTex,i.uv).rgb),0.);
            float2 glowUV = i.uv;
            #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0) glowUV.y = 1. - glowUV.y;
            #endif
            half obscurance = tex2D(_ContactAO,glowUV).r;
            c = c * 1.03 * (1. - _ContactStrength * obscurance)
                + tex2D(_Glow,glowUV).rgb*lerp(.20,lerp(.44,.26,_MatchBlueHour),_MatchNight);
            half sceneLuma = dot(c,half3(.2126,.7152,.0722));
            c *= lerp(lerp(.925,.95,_MatchNight),1.024,smoothstep(.008,.28,sceneLuma));
            half3 shadowGrade=lerp(half3(.966,.993,1.043),half3(.952,.990,1.068),_MatchNight);
            c *= lerp(shadowGrade,half3(1.008,1.,.988),smoothstep(.012,.38,sceneLuma));
            // Hold deep stand shadows below the sunlit midfield without crushing dark kits.
            if (_MatchRealisticDaylight > .5)
            {
                half openSky = smoothstep(.015,.26,sceneLuma);
                c *= lerp(half3(.76,.80,.85),half3(.99,.97,.935),openSky);
                c *= 1. - .12*smoothstep(.42,1.3,sceneLuma);
            }
            // Compress highlights without distorting hue or desaturating team colours.
            half peak = max(max(c.r,c.g),c.b);
            half shoulder = max(peak-.65,0.);
            c *= (min(peak,.65) + .42*shoulder/(shoulder+.42)) / max(peak,.0001);
            half luma = dot(c,half3(.2126,.7152,.0722));
            c = max(0.,lerp(luma.xxx,c,lerp(1.025,lerp(.97,1.03,_MatchBlueHour),_MatchNight)));
            float2 edge = i.uv-.5;
            c *= 1.-.075*dot(edge,edge);
            #ifdef UNITY_COLORSPACE_GAMMA
                c = LinearToGammaSpace(c);
            #endif
            return half4(c,1);
        }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment bright
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment blur
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment finish
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment pitchSideFocus
            #pragma target 3.0
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float _FocusDistance, _NearFocus;
            float subjectDepth(float2 uv)
            {
                #if UNITY_UV_STARTS_AT_TOP
                    if (_MainTex_TexelSize.y < 0) uv.y = 1. - uv.y;
                #endif
                return LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,uv));
            }
            half4 pitchSideFocus(v2f_img i) : SV_Target
            {
                half4 center = tex2D(_MainTex,i.uv);
                float depth = subjectDepth(i.uv);
                float farRadius = 4.4 * smoothstep(_FocusDistance+3.5,_FocusDistance+31.,depth);
                // The goal-line camera often looks through the near net. Light from
                // behind the cord fills its small out-of-focus disc on the sensor.
                float nearRadius = min(5.6, 34.*max(0.,1./max(.3,depth)-1./_FocusDistance))
                    * _NearFocus * smoothstep(.55,2.5,_FocusDistance-depth);
                float radius = max(farRadius,nearRadius);
                if (radius < .28) return center;
                const float2 aperture[8] = {
                    float2(.16,.35),float2(-.43,.18),float2(-.21,-.58),float2(.57,-.24),
                    float2(.67,.64),float2(-.60,.70),float2(-.76,-.51),float2(.43,-.88)
                };
                // A fixed sample pattern starts to separate into visible copies on
                // high-density displays if the points move too far apart in pixels.
                float samplingScale = min(_MainTex_TexelSize.z / 1600.,1.25);
                float2 pixel = radius * abs(_MainTex_TexelSize.xy) * samplingScale;
                half3 sum = center.rgb * 1.4;
                half weights = 1.4;
                [unroll] for (int k=0; k<8; k++)
                {
                    float2 uv = i.uv + aperture[k]*pixel;
                    // Focused foreground silhouettes must never contribute their kit colour
                    // to a far-away row of seats or to the grass immediately behind them.
                    float sampleZ = subjectDepth(uv);
                    half keep = nearRadius > .28 ? smoothstep(depth-.35,depth-.04,sampleZ) :
                        smoothstep(_FocusDistance+2.,_FocusDistance+5.,sampleZ);
                    sum += tex2D(_MainTex,uv).rgb * keep;
                    weights += keep;
                }
                return half4(sum/weights,center.a);
            }
            ENDCG
        }
        // Short-range ambient occlusion. Directions sample the same metric radius at
        // different lens lengths, and depth edges reject occluders on distant surfaces.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment contactAO
            #pragma target 3.0
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float3 eyePoint(float2 uv)
            {
                float z = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv));
                return float3((uv*2.-1.)*z / float2(unity_CameraProjection._m00,unity_CameraProjection._m11),z);
            }
            half4 contactAO(v2f_img i) : SV_Target
            {
                float2 uv = i.uv;
                #if UNITY_UV_STARTS_AT_TOP
                    if (_MainTex_TexelSize.y < 0) uv.y=1.-uv.y;
                #endif
                float3 p = eyePoint(uv);
                float fadeEnd = lerp(68.,100.,_MatchRealisticDaylight);
                if (p.z > fadeEnd) return 0.;
                float2 texel = abs(_MainTex_TexelSize.xy)*1.4;
                float3 l = p-eyePoint(uv-float2(texel.x,0));
                float3 r = eyePoint(uv+float2(texel.x,0))-p;
                float3 b = p-eyePoint(uv-float2(0,texel.y));
                float3 t = eyePoint(uv+float2(0,texel.y))-p;
                float3 normal = cross(abs(r.z)<abs(l.z)?r:l,abs(t.z)<abs(b.z)?t:b);
                normal *= rsqrt(max(dot(normal,normal),1e-14));
                if (dot(normal,p)>0.) normal = -normal;
                const float radius = .48;
                float2 scale = .5*radius*float2(unity_CameraProjection._m00,unity_CameraProjection._m11)/max(.3,p.z);
                const float2 taps[10] = {
                    float2(.19,.08),float2(-.11,.22),float2(-.26,-.11),float2(.15,-.29),
                    float2(.45,.36),float2(-.43,.42),float2(-.45,-.48),float2(.48,-.50),
                    float2(.15,.88),float2(-.19,-.91)
                };
                float sum=0.;
                [unroll] for (int k=0; k<10; k++)
                {
                    float3 v = eyePoint(uv + taps[k]*scale) - p;
                    float d2 = max(dot(v,v),.00001);
                    sum += saturate(dot(normal,v)*rsqrt(d2)-.055) * saturate(1.-d2/(radius*radius));
                }
                return saturate(sum*.40) * (1.-smoothstep(fadeEnd-25.,fadeEnd,p.z));
            }
            ENDCG
        }
    }
    Fallback Off
}
