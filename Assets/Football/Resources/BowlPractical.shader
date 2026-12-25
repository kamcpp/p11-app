Shader "Football/Stadium aisle lamps"
{
    Properties { _MainTex ("Fixture colours",2D)="white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _MatchNight;
            struct varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_FOG_COORDS(1) };
            varyings vert(appdata_base v)
            {
                varyings o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(varyings i):SV_Target
            {
                half4 light=tex2D(_MainTex,i.uv);
                float cell=floor(i.uv.x*16.)+16.*floor(i.uv.y*16.);
                half aisle=1.-step(.5,abs(cell-31.));
                half output=lerp(.38,1.38,_MatchNight);
                light.rgb*=lerp(1.,output,aisle);
                UNITY_APPLY_FOG(i.fogCoord,light);
                return light;
            }
            ENDCG
        }
    }
    Fallback "Unlit/Texture"
}
