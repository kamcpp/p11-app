Shader "Football/Full player surface"
{
    Properties
    {
        _MainTex("Clothing atlas", 2D) = "white" {}
        _Fabric("Use clothing atlas", Float) = 0
        _Tint("Cloth dye", Vector) = (1,1,1,1)
        _Number("Preserve shirt number", Float) = 0
        [HideInInspector] _SquadPanels("Squad shirt panels", 2D) = "white" {}
        [HideInInspector] _SquadNumber("Squad shirt number", Float) = 0
        [HideInInspector] _FrontSquadNumber("Front squad heat transfer", Float) = 0
        _Gloss("Smoothness", Range(0,1)) = .2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
        #pragma target 3.5
        sampler2D _MainTex, _SquadPanels;
        half _SquadNumber, _FrontSquadNumber;
        half4 _Tint;
        half _Gloss,_Number,_Fabric;
        struct Input { float4 dressUV; float4 backWeight; float3 pigment; };
        void vert(inout appdata_full v, out Input o) {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.dressUV=float4(v.texcoord.xy,v.texcoord1.xy);
            o.backWeight=float4(v.texcoord2.xy,v.texcoord3.xy);
            o.pigment=v.color.rgb;
        }
        void surf(Input i, inout SurfaceOutputStandard o) {
            half3 c=i.pigment;
            if (_Fabric>.5) {
                half3 front=tex2D(_MainTex,i.dressUV.xy).rgb;
                half3 side=tex2D(_MainTex,i.dressUV.zw).rgb;
                half3 back=tex2D(_MainTex,i.backWeight.xy).rgb;
                if (_Number > .5 && _SquadNumber > .5 && abs(_SquadNumber - 8) > .4) {
                    float2 panel = (i.backWeight.xy - float2(.777903,.4430665)) / float2(.145434,.2694476);
                    float2 tile = float2(fmod(_SquadNumber,10),9-floor(_SquadNumber/10));
                    float2 inside = min(panel, 1-panel);
                    float blend = saturate(min(inside.x,inside.y)*40);
                    back = lerp(back,tex2D(_SquadPanels,(tile+clamp(panel,.004,.996))*.1).rgb,blend);
                }
                if (_FrontSquadNumber > .5 && _Number > .5 && _SquadNumber > .5) {
                    // Sample the same number sheet as the back. Source UVs make
                    // this smaller center-chest transfer follow the cloth.
                    float2 panel=(i.dressUV.xy-float2(.1128,.503))/float2(.070,.126);
                    float2 tile=float2(fmod(_SquadNumber,10),9-floor(_SquadNumber/10));
                    float2 edge=min(panel,1-panel);
                    half3 print=tex2D(_SquadPanels,(tile+clamp(panel,.004,.996))*.1).rgb;
                    half opacity=smoothstep(.30,.55,dot(print,half3(.2126,.7152,.0722)))*
                        saturate(min(edge.x,edge.y)*35.);
                    front=lerp(front,print,opacity*.96);
                }
                c=lerp(lerp(front,side,i.backWeight.z),back,i.backWeight.w);
                half number=_Number*saturate((dot(c,half3(.2126,.7152,.0722))-.24)/.28);
                c*=lerp(_Tint.rgb,half3(1,1,1),number);
            }
            o.Albedo=c;o.Smoothness=_Gloss;o.Occlusion=1;o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
