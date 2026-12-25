Shader "FootballPrompt/Goal Net Response"
{
    Properties
    {
        _Color ("Twine", Color) = (.80,.83,.78,1)
        _Glossiness ("Smoothness", Range(0,1)) = .16
        _Metallic ("Metallic", Range(0,1)) = 0
        _Braid ("Braided fibre", 2D) = "gray" {}
        _BraidStrength ("Fibre variation", Range(0,1)) = 0
        [HideInInspector] _NetHit ("Contact and amplitude", Vector) = (0,0,0,0)
        [HideInInspector] _NetPulse ("Direction and age", Vector) = (0,0,0,-1)
        [HideInInspector] _NetExtent ("Side, half width, height, depth", Vector) = (1,3.714,2.44,2.18)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:deform addshadow
        #pragma target 3.0
        struct Input { float2 cord; };
        half4 _Color;
        half _Glossiness, _Metallic, _BraidStrength;
        sampler2D _Braid;
        float4 _NetHit, _NetPulse, _NetExtent;

        void deform(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.cord=v.texcoord.xy;
            if (_NetPulse.w < 0) return;
            // Each knot sees the same wavefront regardless of which cord emitted the vertex.
            float3 p = v.vertex.xyz;
            float along = p.x * _NetExtent.x;
            float r = distance(p, _NetHit.xyz);
            float age = _NetPulse.w - r / 8.5;
            if (age <= 0 || r > 2.8) return;
            // Pin the mouth, anchor rope at turf level and tensioned rear corner stays.
            float lowerTie = smoothstep(.025, .14, p.y);
            float mouth = smoothstep(.015, .5, along);
            float top = smoothstep(_NetExtent.z - .55, _NetExtent.z, p.y);
            float corner = smoothstep(_NetExtent.y - .40, _NetExtent.y, abs(p.z));
            float free = lowerTie * mouth * (1.-top*corner);
            float phase = 18.5 * age;
            float ring = sin(phase) * exp(-6.2 * age);
            float amplitude = _NetHit.w * free * exp(-1.55 * r);
            v.vertex.xyz += _NetPulse.xyz * ring * amplitude;
            // Reorient the cylinder normals with the travelling bend, so the
            // narrow highlight follows the disturbed cords and returns to rest.
            float slope = amplitude * exp(-6.2 * age) *
                ((-1.55 + 6.2 / 8.5) * sin(phase) - (18.5 / 8.5) * cos(phase));
            float3 gradient = (p - _NetHit.xyz) * (slope / max(r, .001));
            v.normal = normalize(v.normal - gradient * dot(v.normal, _NetPulse.xyz)
                / max(.28, 1. + dot(gradient, _NetPulse.xyz)));
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            half4 braid=tex2D(_Braid,float2(IN.cord.x+.06*IN.cord.y,IN.cord.y*4.9));
            o.Albedo = _Color.rgb*(1.+(braid.r-.5)*.16*_BraidStrength);
            // A cord receives spill from the opposite gantry even in direct-key shadow.
            o.Emission = _Color.rgb * .065h;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness+(1.-braid.a-.22)*.21*_BraidStrength;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
