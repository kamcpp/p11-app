Shader "FootballPrompt/Seated supporters"
{
    Properties
    {
        _MainTex ("Seated fan atlas", 2D) = "white" {}
        _Cutoff ("Silhouette", Range(0,1)) = .46
        _StadiumTime ("Match clock", Float) = 0
        _HomeGoalTime ("Home goal time", Float) = -20
        _AwayGoalTime ("Away goal time", Float) = -20
        _AwaySupport ("Away supporters", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Lambert vertex:move alphatest:_Cutoff addshadow
        sampler2D _MainTex;
        float _StadiumTime, _HomeGoalTime, _AwayGoalTime, _AwaySupport;
        struct Input { float2 uv_MainTex; float3 tint; float height; };

        void move(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            float phase = v.texcoord1.x * 256.;
            float weight = v.texcoord1.y;
            float sway = sin(_StadiumTime*(.8+frac(phase)*.65)+phase);
            float2 age = _StadiumTime - float2(_HomeGoalTime,_AwayGoalTime) - .21 - frac(phase)*.18;
            float2 cheer = smoothstep(0.,.44,age)*(1.-smoothstep(1.4,5.2,age));
            float lift = lerp(cheer.x,cheer.y,_AwaySupport);
            v.vertex.xz += float2(-v.normal.z,v.normal.x)*(.025*sway*weight);
            v.vertex.y += weight*(.012*sway+lift*(.29+.09*sin(_StadiumTime*6.+phase)));
            float3 dye = frac(phase*float3(.721,.448,.517));
            o.tint = (.75+.49*dye) * lerp(.45,1.18,frac(phase*1.72));
            o.height = weight;
        }

        void surf(Input i, inout SurfaceOutput o)
        {
            half4 fan = tex2D(_MainTex,i.uv_MainTex);
            // Deeper shade below the rail and under the row ahead. Keep skin neutral.
            half shade = lerp(.27,1.05,smoothstep(.04,.64,i.height));
            half3 dye = lerp(i.tint,1.,smoothstep(.54,.67,i.height));
            half luminance = dot(fan.rgb,half3(.2126,.7152,.0722));
            half contrast = lerp(.68,1.22,smoothstep(.03,.38,luminance));
            o.Albedo = saturate(fan.rgb*dye*shade*1.39*contrast);
            o.Alpha = fan.a;
        }
        ENDCG
    }
    Fallback Off
}
