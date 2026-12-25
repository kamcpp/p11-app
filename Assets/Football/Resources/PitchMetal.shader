Shader "Football/Powder-coated pitch fixtures"
{
    Properties
    {
        _Color ("Finish tint",Color) = (1,1,1,1)
        _Alloy ("Anodised alloy detail",2D) = "gray" {}
        _Glossiness ("Smoothness",Range(0,1)) = .35
        _Metallic ("Metalness",Range(0,1)) = .02
        _PowderCoat ("Powder coat coverage",Range(0,1)) = 0
        _Shelter ("Shelter panel or trim",Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard fullforwardshadows
        fixed4 _Color;
        sampler2D _Alloy;
        float _Glossiness, _Metallic, _PowderCoat;
        float _MatchRealisticDaylight, _Shelter;
        struct Input { float3 worldPos; float3 worldNormal; };
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            float3 p=i.worldPos, n=abs(i.worldNormal);
            float horizontal=lerp(p.x,p.z,step(n.z,n.x));
            float2 uv=float2(horizontal,p.y+.58*p.z);
            half4 metal=tex2D(_Alloy,uv*float2(12.,8.));
            half brush=(metal.r-.5)*lerp(.37,.105,_PowderCoat);
            half mottling=tex2D(_Alloy,uv*1.25).r-.5;
            half brown=(1.-smoothstep(.024,.36,p.y))*(.075+.055*mottling)*_PowderCoat;
            o.Albedo=lerp(_Color.rgb,half3(.32,.32,.25),brown)*(1.+brush);
            o.Smoothness=saturate(_Glossiness+(1.-metal.a-.19)*lerp(.56,.16,_PowderCoat)-brown*.20);
            o.Metallic=_Metallic;
            if (_Shelter > .5)
            {
                o.Albedo = _Color.rgb;
                o.Smoothness = _Glossiness;
                if (_MatchRealisticDaylight > .5)
                {
                    // Six curved roof panels span the bench. A gasket and a
                    // narrow reflected edge follow each joint down the back.
                    float x = mul(unity_WorldToObject,float4(p,1.)).x;
                    float spacing = 7.04/6.;
                    float joint = (frac(x/spacing+.5)-.5)*spacing;
                    float aa = max(.003,fwidth(x));
                    float rib = 1.-smoothstep(.017,.027+aa,abs(joint));
                    float rim = 1.-smoothstep(.007,.012+aa,abs(joint-.033));
                    half sky = saturate(i.worldNormal.y);
                    half3 sheen = half3(.90,.94,1.)*(.006+.066*sky+.016*mottling);
                    o.Albedo *= 1.-.56*rib;
                    o.Emission = _Shelter > 1.5 ? half3(.147,.156,.174) :
                        sheen*(1.-.92*rib)+rim*(.037+.06*sky);
                }
            }
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Standard"
}
