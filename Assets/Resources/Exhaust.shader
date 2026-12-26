Shader "LittlePlanet/Exhaust" {
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
  Pass {
   Cull Off ZWrite Off Blend One One
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct V { float4 clip:SV_POSITION; float3 local:TEXCOORD0; float3 eye:TEXCOORD1; };
   V Vert(float3 p:POSITION) {
     V o;
     o.clip=TransformObjectToHClip(p);
     o.local=p;
     o.eye=TransformWorldToObject(GetCameraPositionWS())-p;
     return o;
   }
   half4 Frag(V i):SV_Target {
     float z=saturate(i.local.z);
     float3 n=normalize(float3(normalize(i.local.xy),.6));
     float core=pow(abs(dot(n,normalize(i.eye))),2);
     float pulse=.9+.1*sin(30*z-62*_Time.y);
     return half4(lerp(float3(.034,.46,1.2),float3(1.38,2.36,3.21),core)*(1-z)*(1-z)*pulse,1);
   }
   ENDHLSL
  }
 }
}
