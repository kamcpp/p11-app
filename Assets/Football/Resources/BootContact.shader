Shader "FootballPrompt/Boot Contact"
{
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Cull Off
            Offset -1, -1
            Blend Zero OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct App { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct Screen { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half density : COLOR0; };
            Screen vert(App v)
            {
                Screen o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.density = v.color.a;
                return o;
            }
            fixed4 frag(Screen i) : SV_Target
            {
                float r2 = dot(i.uv,i.uv);
                float fade = saturate(1-r2);
                return fixed4(0,0,0,fade*fade*i.density);
            }
            ENDCG
        }
    }
}
