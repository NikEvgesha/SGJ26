Shader "LittlePlanet/EclipseSky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "OrbitBackdrop.hlsl"
            #include "Biome.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Surface;
                float3 _Horizon;
                float4 _MenuHorizon;
                float4 _Climate;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 proj : TEXCOORD0;
                float3 ray : TEXCOORD1;
            };

            Varyings Vert(float3 p : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(p);
                o.proj = ComputeScreenPos(o.positionCS);
                o.ray = p;
                return o;
            }

            float3 RandomStar(float2 p)
            {
                float3 n = frac(p.xyx * float3(0.1031,0.1030,0.0973));
                n += dot(n,n.yzx + 33.33);
                return frac((n.xxy + n.yxx) * n.zyx);
            }

            // Local vertical follows the explorer round the sphere. The first
            // air catches light along the long ray at the limb, then overhead.
            half3 TemperateSky(float3 ray,half3 space,float sun)
            {
                float air=_Climate.w;
                if (air<=0) return space;
                float altitude=dot(ray,_Horizon);
                half4 w=RegionWeights(_Climate.xyz);
                half3 shore=Regional(w,_Climate.y,
                    half3(.91,.82,.62),half3(.47,.94,.88),half3(1,.57,.28),
                    half3(.65,.86,.94),half3(.58,.96,1),half3(.87,.66,1));
                half3 zenith=Regional(w,_Climate.y,
                    half3(.034,.217,.63),half3(.014,.33,.65),half3(.104,.235,.53),
                    half3(.039,.196,.55),half3(.03,.118,.4),half3(.093,.067,.315));
                half height=saturate(altitude+.15);
                half limb=exp2(-height*8.6);
                half3 horizon=lerp(half3(.4,.75,1),shore,.78);
                half3 blue=lerp(zenith,horizon,limb);

                // Compress cloud bands along the local vertical at every
                // latitude. Oblique projections avoid seams at the poles.
                float3 uv=(ray+_Horizon*(altitude*2.2))*7+_Time.y*float3(.009,-.005,.004);
                float banks=.64*cloud(uv.xy+uv.z*float2(.74,-.66))
                           +.51*cloud(uv.zy*1.71+uv.x*.8+3)
                           +.33*cloud(uv.xz*3.1+uv.y*.97)
                           +.2*cloud(uv.zy*7.3+uv.x*2.55);
                float veil=smoothstep(.90,1.16,banks)*smoothstep(-.035,.105,altitude)*smoothstep(.07,.24,sun);
                // Polar cloud density must not depend on longitude.
                half coverage=lerp(lerp(.52,.16,w.y),.22,w.w);
                blue=lerp(blue,lerp(half3(1,1,1),shore,.23),veil*coverage*air);

                // Two colours at opposite poles, strongest just above the rim.
                float ribbon=.16+.085*sin(dot(ray,float3(7,2,4))+_Time.y*.12);
                half curtain=exp2(-abs(altitude-ribbon)*17)*w.w;
                blue+=(_Climate.y>0?half3(.05,.44,.25):half3(.43,.14,.44))*curtain;
                half density=air*lerp(.98,1.78,limb);
                half scatter=smoothstep(0,1,density);
                return lerp(space,blue,scatter);
            }

            half3 MenuSky(float2 p)
            {
                float2 rel=p-_MenuHorizon.xy;
                float radius=_MenuHorizon.z;
                float unit=max(_MenuHorizon.w,.00001);
                float y=348*unit;
                float2 sunrise=float2(-sqrt(max(0,radius*radius-y*y)),y);
                float d=length(rel-sunrise*.986)/unit;
                float edge=abs(length(rel)-radius)/unit;
                float warmth=exp2(-d*.005);
                float2 grid=p*16;
                float3 seed=RandomStar(floor(grid));
                float2 delta=(frac(grid)-.16-seed.xy*.68)*65;
                float star=exp2(-dot(delta,delta)*1.6)*pow(seed.z,9);
                half3 sky=half3(.0006,.001,.004)+star*half3(.14,.2,.3);
                sky+=half3(1,.21,.045)*warmth*(.14*exp2(-edge*.021)+.83*exp2(-edge*.17));
                sky+=half3(1,.29,.05)*exp2(-max(d-41,0)*.042);
                sky+=half3(1,.76,.35)*(1-smoothstep(42,44,d));
                return sky;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 screen = i.proj.xy / i.proj.w;
                float2 p = (screen - 0.5) * float2(_ScaledScreenParams.x/_ScaledScreenParams.y,1);
                if (_Surface>2.5) return half4(cabinSky(normalize(i.ray)),1);
                if (_Surface>1.5) return half4(MenuSky(p),1);
                if (_Surface > 0)
                {
                    float3 d=normalize(i.ray);
                    float3 cell=d*56;
                    float3 seed=RandomStar(floor(cell.xy));
                    float dist=length(frac(cell)-(.18+seed*.64));
                    float star=(1-smoothstep(.02,.16,dist))*pow(seed.y,3);
                    float sun=length(d-normalize(float3(-.6,.24,.77)));
                    float nebula=pow(saturate(1-abs(dot(d,normalize(float3(.45,.65,-.3))))),8);
                    half3 sky=half3(.002,.005,.014)+nebula*half3(.01,.024,.044);
                    sky+=half3(.57,.8,1)*star;
                    sky=TemperateSky(d,sky,sun);
                    // Reserve headroom for the disk above the bright horizon.
                    half halo=exp2(-sun*12)*.62;
                    sky*=1-_Climate.w*halo;
                    sky+=half3(1,.74,.38)*(halo*(1-.4*_Climate.w)+1-smoothstep(.033,.036,sun));
                    return half4(sky,1);
                }
                float2 cell = p*10;
                float3 star = RandomStar(floor(cell));
                float2 delta = (frac(cell)-0.07-star.xy*0.86)*(_ScaledScreenParams.y/12);
                float dist2 = dot(delta,delta);
                float light = exp2(-dist2/(0.22+star.z*0.42))*pow(star.z,5);
                float2 rel = p - float2(-0.2,0.31);
                float sun = exp2(-23*length(rel));
                float haze = exp2(-5*dot(p,p));
                half3 sky = half3(0.001,0.0018,0.003) + half3(.003,.005,.006)*haze;
                sky += half3(.47,.37,.26)*sun + half3(.67,.79,.92)*light;
                return half4(sky,1);
            }
            ENDHLSL
        }
    }
}
