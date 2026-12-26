Shader "LittlePlanet/DockField" {
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
  Pass {
   Cull Off ZWrite Off Blend One One
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial)
     float _Offset;
   CBUFFER_END
   struct V { float4 clip:SV_POSITION; float2 p:TEXCOORD0; };
   V Vert(float3 p:POSITION) {
     V o;
     o.clip=TransformObjectToHClip(p);
     o.p=p.xy;
     return o;
   }
   half4 Frag(V i):SV_Target {
     float2 d=float2(3.16,2.5)-abs(i.p);
     float margin=min(d.x,d.y);
     float r=length((i.p+float2(0,.2))*float2(.8,1));
     float pulse=exp2(-.32*_Offset*_Offset-4*abs(r-1.57+.32*_Offset));
     float2 s=float2(1,1.73205), p=i.p*4.3;
     float2 a=(frac(p/s)-.5)*s, b=(frac(p/s+.5)-.5)*s;
     float2 h=abs(dot(a,a)<dot(b,b) ? a : b);
     float edgeDistance=max(h.x,dot(h,float2(.5,.866025)));
     float mesh=smoothstep(.44,.5,edgeDistance);
     float glow=.013+.85*exp2(-16*margin)+.19*mesh*exp2(-3.6*margin);
     return half4(float3(.031,.62,1.12)*(glow+pulse*(.14+mesh*.28)),1);
   }
   ENDHLSL
  }
 }
}
