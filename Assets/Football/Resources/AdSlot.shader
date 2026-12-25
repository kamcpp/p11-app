// One ad spot drawn into the LED boards' texture (v6 Phase 5; kam, 2026-12-10: "consider each ad
// spot a full fledged LED display, use real images and videos even"): the ad on show, and while
// it changes the one before it, faded (`_Blend`) or slid out one side as the new comes in from the
// other (`_Slide`, -1 or 1), as the painted boards did.
Shader "Hidden/Vexus/AdSlot"
{
    Properties
    {
        _Now ("The ad on show",2D)="black" {}
        _Before ("The ad before it",2D)="black" {}
        _Blend ("How far the change is, 0 to 1",Float)=1
        _Slide ("A slide's way: -1, 0 (a fade) or 1",Float)=0
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _Now, _Before;
            float _Blend, _Slide;
            struct v2f { float4 position:SV_POSITION; float2 uv:TEXCOORD0; };

            v2f vert(appdata_img v)
            {
                v2f o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                return o;
            }

            half4 frag(v2f i):SV_Target
            {
                float k = smoothstep(0, 1, saturate(_Blend));
                if (_Slide != 0)
                {
                    // the old ad goes out one side as the new comes in from the other
                    float x = i.uv.x - _Slide * k;
                    if (x >= 0 && x < 1) return half4(tex2D(_Before, float2(x, i.uv.y)).rgb, 1);
                    return half4(tex2D(_Now, float2(x + _Slide, i.uv.y)).rgb, 1);
                }
                return half4(lerp(tex2D(_Before, i.uv).rgb, tex2D(_Now, i.uv).rgb, k), 1);
            }
            ENDCG
        }
    }
}
