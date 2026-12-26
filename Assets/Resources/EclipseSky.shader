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
            CBUFFER_START(UnityPerMaterial)
                float _Surface;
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

            half4 Frag(Varyings i) : SV_Target
            {
                float2 screen = i.proj.xy / i.proj.w;
                float2 p = (screen - 0.5) * float2(_ScaledScreenParams.x/_ScaledScreenParams.y,1);
                if (_Surface>2.5) return half4(cabinSky(normalize(i.ray)),1);
                if (_Surface > 0)
                {
                    bool menu=_Surface>1.5;
                    float3 d=normalize(menu ? float3(p,1.1) : i.ray);
                    float3 cell=d*56;
                    float3 seed=RandomStar(floor(cell.xy));
                    float dist=length(frac(cell)-(.18+seed*.64));
                    float star=(1-smoothstep(.02,.16,dist))*pow(seed.y,3);
                    float sun=length(d-normalize(float3(-.6,.24,.77)));
                    float nebula=pow(saturate(1-abs(dot(d,normalize(float3(.45,.65,-.3))))),8);
                    half3 sky=half3(.002,.005,.014)+nebula*half3(.01,.024,.044);
                    sky+=half3(.57,.8,1)*star;
                    if (menu) return half4(sky,1);
                    sky+=half3(1,.74,.38)*(exp2(-sun*12)*.62+1-smoothstep(.033,.036,sun));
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
