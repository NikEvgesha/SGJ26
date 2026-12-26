float hash(float2 p) {
     float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
     q+=dot(q,q.yzx+33.33);
     return frac((q.x+q.y)*q.z);
   }
   float cloud(float2 p){
     float2 i=floor(p), f=frac(p);f=f*f*(3-2*f);
     return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
   }
   float stars(float2 q) {
     float2 id=floor(q);
     float h=hash(id);
     float2 d=frac(q)-.17-.66*float2(hash(id+41),hash(id+12));
     float m=max(length(fwidth(q)),.01);
     return exp2(-dot(d,d)*min(1580,4/(m*m)))*pow(h,11)*min(1,.09/m);
   }
   float3 cabinSky(float3 dir) {
     // Project the cloud on oblique axes, with no longitude seam through the aperture.
     float2 q=(dir.xy+float2(.58,-.31)*dir.z)*4.5;
     float gas=cloud(q)+.49*cloud(q*3.2)+.24*cloud(q*8);
     float veil=saturate(1-abs(dir.y+.32*dir.x-.46+.21*gas));
     float3 col=float3(.001,.007,.039)+float3(.006,.044,.171)*(gas+.15)*pow(veil,3);
     col+=float3(.034,.013,.122)*gas*gas*pow(veil,7);
     float3 w=dir*dir;w*=w;
     w/=w.x+w.y+w.z;
     float3 sky=float3(stars(dir.yz*41)*4.73+stars(dir.yz*101)*1.19,
                       stars(dir.zx*41)*4.73+stars(dir.zx*101)*1.19,
                       stars(dir.xy*41)*4.73+stars(dir.xy*101)*1.19);
     col+=float3(.68,.85,1.14)*dot(sky,w);
     col+=float3(.056,.184,.361)*pow(saturate(1-abs(dir.y+.321*dir.x+.158*gas-.54)),24)*gas*gas;
     col+=float3(.62,.8,1)*pow(saturate(dot(dir,normalize(float3(.48,.79,.43)))),88);
     float3 galactic=normalize(float3(.33,.81,-.012));
     float dust=dot(dir,galactic)+.18*(cloud(dir.xy*8)-.43);
     float rift=exp2(-12*abs(dust));
     col+=float3(.075,.082,.255)*rift*gas+.24*rift*cloud(dir.xy*43)*float3(.12,.46,.64);
     return col;
   }
