Shader "LittlePlanet/OrbitalGlobe"
{
    Properties
    {
        _MeltMap("Surface openings", 2D) = "black" {}
        _ShowMelt("Show openings", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Biome.hlsl"
            TEXTURE2D(_MeltMap);
            SAMPLER(sampler_MeltMap);
            CBUFFER_START(UnityPerMaterial)
                float _ShowMelt;
                float _MenuGlobe;
            CBUFFER_END
            struct V { float4 clip:SV_POSITION; float3 p:TEXCOORD0; float3 world:TEXCOORD1; float2 uv:TEXCOORD2; };
            V Vert(float3 p:POSITION,float2 uv:TEXCOORD0)
            {
                V o;
                o.clip=TransformObjectToHClip(p);
                o.world=TransformObjectToWorld(p);
                o.p=p;
                o.uv=uv;
                return o;
            }
            float hash(float3 p)
            {
                p=frac(p*.1031);
                p+=dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }
            float noise(float3 p)
            {
                float3 i=floor(p),f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(lerp(hash(i),hash(i+float3(1,0,0)),f.x),
                                 lerp(hash(i+float3(0,1,0)),hash(i+float3(1,1,0)),f.x),f.y),
                            lerp(lerp(hash(i+float3(0,0,1)),hash(i+float3(1,0,1)),f.x),
                                 lerp(hash(i+float3(0,1,1)),hash(i+1),f.x),f.y),f.z);
            }
            half4 Frag(V i):SV_Target
            {
                float3 p=normalize(i.p);
                float3 n=TransformObjectToWorldDir(p);
                float3 v=GetWorldSpaceNormalizeViewDir(i.world);
                float light=dot(n,normalize(float3(-.84,.57,v.z>0 ? .46 : -.16)));
                float edge=1-saturate(dot(v,n));
                float3 q=p*4+noise(p*6)*.8;
                float field=noise(q)*.55+noise(q*2.7)*.25+noise(q*7)*.12+noise(q*20)*.08;
                float frost=smoothstep(.35,.68,field+.26*abs(p.y));
                float fissure=smoothstep(.007,.032,abs(field-.455));
                float seam=smoothstep(0,.044+fwidth(i.uv.x),i.uv.x);
                if (_MenuGlobe>0)
                {
                    half3 ice=lerp(half3(.035,.25,.44),half3(.86,.95,1),frost);
                    ice*=lerp(.72,1,fissure)*lerp(.83,1,seam)*(.88+.17*i.uv.y);
                    // The title camera looks across the terminator towards the rising sun.
                    float day=dot(n,normalize(float3(-.84,.58,.36)));
                    float dawn=pow(saturate(dot(n,normalize(float3(-.91,.42,0)))),5);
                    half3 shade=lerp(half3(.003,.012,.038),half3(.28,.55,.91),smoothstep(-.12,.66,day));
                    shade+=half3(.96,.36,.065)*smoothstep(.37,.88,day);
                    half3 lit=ice*shade+half3(.001,.004,.012);
                    lit+=half3(1,.36,.08)*dawn*(.48*pow(edge,3)+1.55*pow(edge,14));
                    return half4(lit,1);
                }
                half4 region=RegionWeights(p);
                half3 ice=lerp(half3(.035,.25,.44),RegionalFrost(region,p.y),frost);
                ice*=lerp(.72,1,fissure)*lerp(.83,1,seam)*(.88+.17*i.uv.y);
                float beacon=0;
                if (_ShowMelt>0)
                {
                    // Object space keeps the openings fixed as the planet turns.
                    float2 uv=float2(atan2(p.x,p.z)*INV_TWO_PI,p.y*.5)+.5;
                    half4 map=SAMPLE_TEXTURE2D_LOD(_MeltMap,sampler_MeltMap,uv,0);
                    beacon=map.a;
                    if (map.r>0)
                    {
                        float grain=noise(p*125);
                        float cover=map.r*(1+(grain-.5)*.34);
                        // Depth is 0..208, followed by a gap to 255 for water.
                        // Interpolate the bank first, then blend the green canopy.
                        float depth=map.g*(255.0/208.0);
                        half3 cut=lerp(half3(.05,.69,.88),half3(.005,.15,.28),saturate(depth));
                        cut=lerp(cut,GroundTint(region,p.y),smoothstep(.93,1,depth));
                        cut=lerp(cut,half3(.012,.62,.56),smoothstep(1,1.21,depth));
                        half3 grove=lerp(BedTint(region,p.y),LeafTint(region,p.y)*1.22,smoothstep(.21,.8,grain));
                        cut=lerp(cut,grove,map.b);
                        cut*=(.56+.64*grain)*lerp(.83,1,seam);
                        half3 rim=lerp(half3(.42,.85,1),half3(.018,.19,.29),smoothstep(.19,.62,cover));
                        rim=lerp(rim,half3(.016,.41,.14),map.b);
                        ice=lerp(ice,lerp(rim,cut,smoothstep(.52,.96,cover)),smoothstep(.06,.48,cover));
                    }
                }
                half3 c=ice*(.026+.97*smoothstep(-.25,.84,light));
                c+=half3(.04,.31,.57)*pow(edge,2.4)*(.55+.45*light);
                c+=half3(.58,.88,1)*pow(edge,8)*smoothstep(-.46,.38,light);
                if(v.z>0){
                    float glow=pow(edge,3.5);
                    c+=half3(.034,.45,.87)*glow+half3(.093,.185,.30)*pow(edge,9);
                }
                // A thin, warm locator with a coral blossom at the tree. The
                // distance field rotates with the ground, even at longitude 180.
                float aa=clamp(fwidth(beacon)*.52,.008,.084);
                float dist=abs(beacon-.36);
                float outline=1-smoothstep(.118-aa,.118+aa,dist);
                float ring=1-smoothstep(.055-aa,.055+aa,dist);
                float pulse=.9+.1*sin(2.6*_Time.y);
                float flower=smoothstep(.79-aa,.79+aa,beacon);
                c=lerp(c,half3(.014,.105,.08),outline*.88);
                c=lerp(c,half3(1,.88,.40)*pulse,ring);
                c=lerp(c,half3(1,.22,.12),flower);
                c+=half3(.3,.56,.18)*smoothstep(.84,.98,beacon);
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
