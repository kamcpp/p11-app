Shader "Hidden/FootballPrompt/MatchHud"
{
    Properties
    {
        _MainTex ("HUD image", 2D) = "white" {}
        _ImageColour ("Use texture colour",Float) = 0
    }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed _ImageColour;

            struct Vertex
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };
            struct Fragment
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };
            Fragment vert(Vertex v)
            {
                Fragment o;
                o.position = UnityObjectToClipPos(v.position);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            fixed4 frag(Fragment i) : SV_Target
            {
                fixed4 image=tex2D(_MainTex,i.uv);
                return fixed4(i.color.rgb*lerp(fixed3(1,1,1),image.rgb,_ImageColour),i.color.a*image.a);
            }
            ENDCG
        }
    }
}
