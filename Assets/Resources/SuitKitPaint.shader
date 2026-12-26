Shader "LittlePlanet/SuitKit" {
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
  Pass {
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial)
     float4 _Cloth[20];
     float4 _SuitUp;
   CBUFFER_END
   struct V {
     float4 clip:SV_POSITION;
     float3 pos:TEXCOORD0;
     float3 normal:TEXCOORD1;
     float4 rest:TEXCOORD2;
     float4 dye:TEXCOORD3;
   };
   V vert(float3 pos:POSITION, float3 normal:NORMAL, float2 uv:TEXCOORD0, float2 xy:TEXCOORD1, float2 za:TEXCOORD2) {
     V o;
     o.pos=TransformObjectToWorld(pos);
     o.normal=TransformObjectToWorldNormal(normal);
     o.clip=TransformWorldToHClip(o.pos);
     o.rest=float4(xy,za);
     int zone=(int)clamp(round(uv.x*32),0,19);
     o.dye=float4(_Cloth[zone].rgb,round(uv.y*8));
     return o;
   }
   float seam(float u) {
     return 1-smoothstep(.012,.073,abs(frac(u+.5)-.5));
   }
   float noise3(float3 p) {
     p=frac(p*float3(.1031,.1030,.0973));
     p+=dot(p,p.yzx+33.33);
     return frac((p.x+p.y)*p.z);
   }
   float4 frag(V v):SV_Target {
     float3 n=normalize(v.normal), view=GetWorldSpaceNormalizeViewDir(v.pos);
     float3 up=normalize(_SuitUp.xyz);
     float3 side=cross(view,up);
     side=normalize(side+.00001);
     float3 key=normalize(.66*view-.57*side+.78*up);
     float3 fill=normalize(.18*view+.9*side+.24*up);
     float3 bounce=normalize(-.65*view+.43*side+.65*up);
     float3 r=reflect(-view,n);
     float nv=saturate(dot(n,view));
     float rim=1-nv;
     float ao=v.rest.w;
     float3 base=v.dye.rgb;
     int finish=(int)round(v.dye.a);
     if(finish==3) {
       // The reflected strip of cabin windows curves around the visor with the eye.
       float angle=atan2(dot(r,side),dot(r,view));
       float h=dot(r,up);
       float k=angle*3.75;
       float pane=(smoothstep(.04,.084,frac(k))-smoothstep(.91,.96,frac(k)))*
                  (smoothstep(.16,.21,h)-smoothstep(.4,.44,h));
       float band=smoothstep(.005,.65,abs(angle))*(1-smoothstep(1.42,1.66,abs(angle)));
       float3 glass=base*(.36+.64*saturate(h))+.019*pow(saturate(h),4);
       glass+=float3(.059,.15,.28)*pane*band*(.8+.35*sin(7*k));
       glass+=float3(.18,.32,.54)*smoothstep(.81,.99,h)*.29;
       glass+=float3(.28,.37,.55)*pow(rim,5)*.67;
       glass+=float3(.021,.011,.006)*pow(saturate(-h),4);
       glass+=.45*pow(saturate(dot(r,key)),216);
       glass+=float3(.11,.17,.23)*smoothstep(.39,.418,h)*(1-smoothstep(.42,.435,h))*band;
       return float4(glass*ao,1);
     }
     if(finish==6) {
       // The back cartridge is recessed behind a rounded, illuminated window.
       float x=v.rest.x/.0444;
       float y=(v.rest.y-1.299)/.083;
       float cell=saturate(1.12-.66*x*x-.59*y*y);
       float glint=pow(saturate(1-abs(x+.63)*4),2)*smoothstep(-.7,.85,y);
       float3 glow=base*(.84+.66*cell+.26*nv)+.017+.47*glint;
       glow+=float3(.105,.13,.14)*pow(saturate(dot(r,key)),23);
       return float4(glow*lerp(.73,1,ao),1);
     }
     // The stitch pattern follows the bind coordinates through all joint rotations.
     if (finish==0 || finish==2 || finish==1) {
       float3 p=v.rest.xyz;
       float2 w=float2(p.x+p.y+p.z*.46,p.y-p.x-p.z*.51)*27;
       float fade=1-smoothstep(.1,.5,max(fwidth(w.x),fwidth(w.y)));
       float edge=seam(w.x)+seam(w.y);
       float stitch=seam(w.x+.065)+seam(w.y+.065);
       float grain=noise3(floor(p*845))-.5;
       float amount=finish==0?1:(finish==2?.48:.22);
       base*=1+amount*fade*(.08*stitch-.116*edge+.10*grain);
     }
     float specExp=finish==1?87:(finish==5?54:26);
     float specAmt=finish==1?.26:(finish==5?.4:(finish==2?.055:.021));
     float keyTerm=saturate((dot(n,key)+.19)*.85);
     float fillTerm=saturate(dot(n,fill));
     float3 lit=float3(.30,.25,.23)+float3(.80,.79,.79)*keyTerm+
                float3(.27,.33,.37)*fillTerm+.095*dot(n,up);
     float3 result=base*lit;
     result+=specAmt*pow(saturate(dot(r,key)),specExp);
     result+=specAmt*.55*pow(saturate(dot(r,fill)),specExp);
     result+=float3(.83,.91,1)*(.46*smoothstep(.39,1,dot(n,bounce))+.082*pow(rim,3));
     result+=base*.18*saturate(-dot(n,up))*(1-nv);
     return float4(result*ao,1);
   }
   ENDHLSL
  }
 }
}
