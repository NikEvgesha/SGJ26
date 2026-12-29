Shader "LittlePlanet/Habitat" {
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
  Pass {
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
   TEXTURE2D(_ReflectionTex);
   SAMPLER(sampler_ReflectionTex);
   CBUFFER_START(UnityPerMaterial)
     float _Site;
     float _MirrorHeight;
     float4 _Pilots[8];
     float _PilotCount;
     float4 _Launch; // pad centre and local X axis in the plane of the deck
     float _StairX;
     float4 _Departure;
     float _Stow;
   CBUFFER_END
   struct V {
     float4 clip:SV_POSITION;
     float3 p:TEXCOORD0;
     float3 n:TEXCOORD1;
     float3 eye:TEXCOORD2;
     float4 surface:TEXCOORD3;
     float2 finish:TEXCOORD4;
     float4 screen:TEXCOORD5;
   };
   V vert(float3 pos:POSITION,float3 n:NORMAL,float4 color:COLOR,float2 uv:TEXCOORD0,float2 gear:TEXCOORD1) {
     V o;
     if(_Site==1) pos+=float3(-sign(pos.x)*gear.x,gear.y,abs(pos.z)>1 ? -sign(pos.z)*gear.x : 0)*_Stow;
     o.p=pos;o.n=n;
     o.eye=TransformWorldToObject(GetCameraPositionWS())-pos;
     o.clip=TransformObjectToHClip(pos);
     o.screen=ComputeScreenPos(o.clip);
     o.surface=float4(SRGBToLinear(color.rgb),color.a);
     o.finish=float2(uv.x*16,uv.y);
     return o;
   }
   #include "OrbitBackdrop.hlsl"
   float shadow(float2 p,float2 r) { p/=r;return exp2(-dot(p,p)); }
   float spot(float3 p,float3 r) {p/=r; return exp2(-dot(p,p));}
   float3 cabin(float3 r) {
     // Reflections of the window frames and warm service lights in enamel and metal.
     float band=smoothstep(.16,.22,r.y)*(1-smoothstep(.59,.64,r.y));
     float panes=smoothstep(.08,.23,abs(sin(atan2(r.x,r.z)*11)));
     float vault=smoothstep(.65,.93,r.y)*smoothstep(.07,.24,abs(sin(r.x*12)));
     return float3(.093,.20,.374)*(band*panes+.336*vault)+
         float3(1,.54,.17)*smoothstep(.948,.999,cos((r.y-.074)*4.18))*pow(abs(sin(r.x*8)),8);
   }
   float3 lamps(float3 p){
     float3 glow=float3(1,.35,.084)*(.57*spot(p-float3(1.31,2.59,12.54),float3(1.38,1.12,1.39))+
        .38*spot(p-float3(-12.85,3.27,9.71),float3(4.9,1.38,1.5))+
        .33*spot(p-float3(-12.67,2.7,13.2),float3(4.49,.81,1)));
     glow+=float3(.044,.38,.59)*spot(p-float3(10.15,1.66,2.2),float3(1.47,2.27,1.14));
     if(p.x>6 && p.z>7.5) {
       float blossom=spot(float3(0,p.y-3.9,p.z-10.8),float3(1,1.5,2.9));
       glow+=float3(.42,.135,.041)*blossom;
     }
     glow+=float3(.48,.061,.103)*spot(p-float3(0,4.42,9.35),float3(2.69,1.23,2.71));
     glow+=float3(1,.45,.114)*.4*spot(p-float3(-14,2.18,3.19),float3(5.8,.71,.893));
     float slot=abs(p.x+8.74)-1.69;
     glow+=float3(.32,.128,.03)*spot(float3(slot,p.y-1.446,p.z+2.76),float3(.392,1.47,.55));
     return glow;
   }
   float3 finishFloor(V v,float3 color,float nv,float grain,float ao) {
     float3 p=v.p;
     float2 uv=v.screen.xy/v.screen.w;
     uv.y=1-uv.y;
     float2 perturb=float2(hash(floor(p.xz*120)),hash(floor(p.xz*143)))-.5;
     uv+=.005*perturb;
     float3 reflected=SAMPLE_TEXTURE2D_LOD(_ReflectionTex,sampler_ReflectionTex,uv,1.35+.89*nv).rgb;
     float mirror=1-saturate(abs(_MirrorHeight-p.y)*15);
     float2 seam=abs(frac((p.xz+float2(1.58,.08))*.322)-.5);
     float join=1-smoothstep(.00062,.0026,min(seam.x,seam.y));
     float2 q=p.xz;
     float occ=1-.854*(1-.68*_Departure.y)*shadow(q-_Launch.xy+float2(0,_Departure.x),float2(2.315,2.22))-.25*shadow(q-float2(14,-3.62),float2(2.2,1.61));
     occ*=1-.51*shadow(q-float2(-14,-2.7),float2(3.8,1.33));
     for (int i=0;i<(int)_PilotCount;i++) {
       float2 d=q-_Pilots[i].xz;
       float airborne=saturate((_Pilots[i].y-p.y-1.53)*1.3);
       occ*=1-(.82-.49*airborne)*shadow(d,float2(.346,.235));
       occ*=1-.35*shadow(d-float2(.14,.284),float2(.418,.576));
     }
     float2 lamp=float2(abs(q.x-_StairX)-1.051,q.y-1.42);
     float3 stripes=float3(.73,.362,.086)*shadow(lamp,float2(.686,1.53));
     stripes+=float3(.03,.36,.73)*shadow(q-float2(10.15,.75),float2(1.34,1.5));
     float3 base=color*(.61+.35*cloud(q*1.28)+.16*grain-.35*join);
     float skylight=smoothstep(.05,.31,abs(sin(p.x*.87+.34*p.z)))*smoothstep(.05,.18,abs(sin(.93*p.z)));
     base+=float3(.048,.079,.088)*skylight;
     return (base+stripes+mirror*reflected*(.35+.36*pow(1-nv,3)))*ao*occ;
   }
   float4 frag(V v):SV_Target {
     float3 n=normalize(v.n),p=v.p,view=normalize(v.eye);
     float3 r=reflect(-view,n);
     float nv=saturate(dot(n,view));
     float3 c=v.surface.rgb;
     int type=(int)round(v.finish.x);
     float ao=v.finish.y;
     bool station=_Site<.5;
     if(type==1){
       if (station && p.x>6 && p.z>7.8 && p.y>2.61 && c.r>.85 && c.b<.2) {
         float pollen=.65*nv+.35*saturate(.5-.5*n.y);
         return float4(float3(1.15,.26,.035)+float3(2.31,1.86,.76)*pollen*pollen,1);
       }
       return float4(c*(3.21+3.64*nv)+float3(.09,.086,.04),1);
     }
     if(type==7){
       float3 space=cabinSky(-view);
       return float4(space+.048*cabin(r)+float3(.048,.122,.23)*pow(1-nv,3),1);
     }
     float2 xy=p.xy+p.zy*float2(.417,.637);
     float grain=hash(floor(xy*427))-.5;
     float3 key=normalize(float3(-.48,.84,-.325));
     float3 warm=normalize(float3(.79,.47,.282));
     float3 kick=normalize(float3(.42,.68,.75));
     float3 amb=float3(.18,.151,.145)+float3(.078,.104,.121)*n.y;
     float3 lit=amb+float3(.976,.891,.829)*saturate(dot(n,key)*.87+.166)
        +float3(.462,.31,.183)*saturate(dot(n,warm))+.112*nv;
     float3 light=0;
     if(station){
       light=lamps(p);
       float h=p.y-step(4,p.z)*1.08;
       lit*=.57+.43*smoothstep(0,1.38,h);
       float band=smoothstep(.13,.31,abs(sin((p.x-.54*p.y)*.896+.4*p.z)))*
                  smoothstep(.08,.21,abs(sin((p.z+.36*p.y)*1.04)));
       lit+=float3(.474,.34,.242)*band*saturate(dot(n,key));
       float club=spot(p-float3(.1,3,11.2),float3(5.7,4.75,5));
       lit*=1-.34*club;
       lit+=light*1.3;
       // Fixed display plinth under the rotating wardrobe model.
       if(abs(p.y-.188)<.012) lit*=1-.75*shadow(p.xz-float2(10.15,2),float2(.384,.324));
     }
     else {
       lit+=float3(.185,.221,.255)*saturate(n.y+.59);
       if(_Site>1.5) {
         float2 panel=abs(frac((p.xz+.026)/float2(3.04,3.92))-.5);
         float panelSeam=1-smoothstep(.003,.012+length(fwidth(p.xz))*.095,min(panel.x,panel.y));
         if(p.y>4.7 && type==0) {
           lit*=1-.37*panelSeam;
           float m=shadow(p.xz-float2(-15.21,0),float2(2.62,2.9))+shadow(p.xz-float2(-10.176,0),float2(3.04,2.71));
           m+=shadow(p.xz-float2(9.648,1.11),float2(6.092,6.163))+shadow(p.xz-float2(0,-6.86),float2(6.891,5.072));
           lit*=1-.535*saturate(m)*(1-smoothstep(6.75,7.25,p.y));
         }
         lit*=float3(.85,.89,.965)*(.73+.25*saturate(dot(n,key)));
       }
     }
     if(type==8)return float4(finishFloor(v,c*lit,nv,grain,ao),1);
     if(type==13) {
       // Soft upholstery. Sample all three axes to avoid stripes on horizontal seats.
       float3 cell=floor(p*380);
       float nap=hash(cell.xy+cell.z*float2(.37,.81))-.5;
       return float4((c*lit*(1+.082*nap)+.046*light+.029*pow(1-nv,3))*ao,1);
     }
     if(type==12) {
       // Matte potting soil. Fade the fine grains on distant shelf plants.
       float2 q=p.xz*310;
       float grit=(hash(floor(q))-.5)*(1-smoothstep(.35,1.1,length(fwidth(q))));
       float earth=.73+.54*cloud(p.xz*64)+.48*grit;
       return float4((c*lit*earth+.042*light)*ao,1);
     }
     if(type==3){
       float3 glass=c*(.263+.628*saturate(r.y))+cabin(r)*(.092+.45*saturate(r.y))*smoothstep(.027,.21,r.y);
       glass+=float3(.11,.226,.35)*pow(1-nv,3)+.77*pow(saturate(dot(r,key)),192);
       if(!station) {
         float az=atan2(r.x,r.z);
         float y=r.y+.063*cos(az*3);
         float frames=smoothstep(.126,.21,abs(sin(az*14)));
         float band=smoothstep(.254,.283,y)*(1-smoothstep(.422,.452,y));
         float glint=pow(saturate(dot(r,key)),96);
         glass=float3(.001,.003,.009)+float3(.013,.024,.061)*smoothstep(.27,1,r.y);
         glass+=float3(.128,.31,.573)*frames*band*(.24+.76*pow(saturate(cos(az*5)),2));
         glass+=float3(1,.58,.242)*pow(saturate(cos(az*7)),8)*exp2(-abs(y-.149)*68);
         glass+=float3(.168,.358,.533)*pow(1-nv,4)+1.25*glint;
         if(_Site>1.5)glass+=float3(.08,.157,.237)*saturate(n.y+.195)*(.49+.3*cos(az*24));
       }
       return float4(glass*ao+light*.17,1);
     }
     if(type==5) c*=.81+.233*cloud(float2(xy.x*4,xy.y*63));
     if(type==4){
       float2 w=float2(xy.x+xy.y,xy.x-xy.y)*12;
       float weave=pow(saturate(.5+.5*cos(w.x*6.28)*cos(w.y*6.28)),4);
       c*=1+grain*.229-.103*weave*(1-smoothstep(.18,.64,length(fwidth(w))));
     }
     if(type==11){
       float spark=pow(saturate(dot(n,normalize(float3(.48,.5,-.62)))),19);
       return float4(c*(.44+.76*nv+1.34*pow(1-nv,2))+.51*cabin(r)+spark*.45,1);
     }
     bool metal=type==2;
     float edge=pow(1-nv,4);
     float gloss=metal?.674:(type==4?.115:(type==5?.16:.278));
     float3 shine=cabin(r)*(metal?.64:.094)+pow(saturate(dot(r,key)),58)*1.24+
         float3(1,.74,.45)*pow(saturate(dot(r,warm)),34)*.68;
     shine+=float3(.42,.61,.84)*(.57*edge+.58*pow(saturate(dot(n,kick)),9));
     if(metal)shine*=lerp(float3(1,1,1),c,.54);
     float3 result=c*lit*(1+.054*grain)+gloss*shine+.186*light;
     if(type==9) {
       float2 dots=frac(p.xz*27)-.5;
       float holes=(1-smoothstep(.045,.089,length(dots)))*(1-smoothstep(.19,.47,length(fwidth(p.xz*27))));
       return float4(float3(.668,.811,.937)*(1-.32*holes)+.122*shine,1);
     }
     // Broad discs and long panels have no centre vertices for contact occlusion.
     if(station && n.y>.53) {
       if(p.y<.061 && all(abs(p.xz-_Launch.xy)<3.21)) {
         float2 q=p.xz-_Launch.xy+float2(0,_Departure.x);
         float2 padLocal=float2(dot(q,_Launch.zw),dot(q,float2(-_Launch.w,_Launch.z)));
         ao*=1-.794*(1-.74*_Departure.y)*shadow(padLocal,float2(1.497,1.912));
         ao*=1-.91*(1-_Departure.y)*shadow(abs(padLocal)-float2(1.28,1.49),float2(.443,.423));
         result+=float3(.03,.83,1.56)*_Departure.y*shadow(abs(padLocal)-float2(.66,.84),float2(.73,.72));
       }
       if(abs(p.y-1.107)<.013 && type==4) {
         float2 q=p.xz-float2(0,9.35);
         ao*=1-.639*shadow(q,float2(1.069,1.91));
         ao*=1-.9*shadow(abs(q)-float2(.697,1.396),float2(.229,.249));
       }
       if(abs(p.y-2.052)<.01 && p.x< -9 && p.z>7.8 && p.z<9.55) {
         float2 q=float2((frac((p.x+12.85)/2.75+.5)-.5)*2.75,p.z-8.45);
         // Match Galley's three settings: two cups and fruit, one cup, fruit only.
         if (abs(p.x+12.85)>1.375)
           ao*=1-.84*shadow(q-float2(0,.133),float2(.301,.206));
         if (p.x< -11.475) {
           float cupX=p.x< -14.225 ? abs(q.x) : q.x;
           ao*=1-.69*shadow(float2(cupX,q.y)-float2(.472,-.035),float2(.136,.119));
         }
       }
       if(abs(p.y-.19)<.014 && p.x>8.75)
         ao*=1-.78*shadow(p.xz-float2(10.15,2.31),float2(.375,.331));
       if(p.x>7 && p.z>8 && abs(p.y-1.87)<.023 && type==5) {
         float row=(p.z-9.54)/.654;
         float2 q=float2((frac((p.x-8.3)/3+.5)-.5)*3-.17*cos(3.14159*round(row)),.654*(row-round(row)));
         ao*=(1-.83*shadow(q,float2(.354,.286)))*(.33+.46*cloud(p.xz*79)+grain*.38);
       }
     }
     return float4(result*ao,1);
   }
   ENDHLSL
  }
 }
}


