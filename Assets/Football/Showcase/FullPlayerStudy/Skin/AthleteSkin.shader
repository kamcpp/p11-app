Shader "Football/Athlete skin"
{
 Properties { _MainTex("Limb colour",2D)="white" {} _BumpMap("Limb microrelief",2D)="bump" {} _Rough("Limb roughness",2D)="gray" {} }
 SubShader {
  Tags {"RenderType"="Opaque"}
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
  #pragma target 3.5
  sampler2D _MainTex,_BumpMap,_Rough;
  struct Input {float2 skinUV; float4 baseTone; float3 warmth;};
  void vert(inout appdata_full v,out Input o){UNITY_INITIALIZE_OUTPUT(Input,o);o.skinUV=v.texcoord.xy;o.baseTone=v.color;o.warmth=v.texcoord1.xyz;}
  void surf(Input i,inout SurfaceOutputStandard o) {
   half coverage=saturate(i.baseTone.a);
   o.Albedo=lerp(i.baseTone.rgb,tex2D(_MainTex,i.skinUV).rgb*i.warmth,coverage);
   o.Normal=normalize(lerp(half3(0,0,1),UnpackNormal(tex2D(_BumpMap,i.skinUV)),coverage));
   o.Smoothness=lerp(.17,(1-tex2D(_Rough,i.skinUV).r)*.66,coverage);o.Occlusion=1;o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Standard"
}
