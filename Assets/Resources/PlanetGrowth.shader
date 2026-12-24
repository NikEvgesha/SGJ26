Shader "LittlePlanet/ShoreGrowth"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+20" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Growth);
            SAMPLER(sampler_Growth);
            CBUFFER_START(UnityPerMaterial)
                float4 _Cursor;
                float _Band;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 local : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.local = positionOS;
                return o;
            }

            // Wrap the lattice on the meridian, including the moving wind fields.
            float hash(float2 cell, float period)
            {
                cell.x = frac(cell.x / period) * period;
                float3 p = frac(cell.xyx * float3(0.1031,0.1030,0.0973));
                p += dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }

            float noise2(float2 uv, float period)
            {
                float2 p = uv * period;
                float2 f = frac(p);
                f = f*f*(3-2*f);
                float2 c = floor(p);
                return lerp(lerp(hash(c,period),hash(c+float2(1,0),period),f.x),
                            lerp(hash(c+float2(0,1),period),hash(c+1,period),f.x),f.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.local);
                float2 uv = float2(atan2(d.z,d.x) / TWO_PI, 0.5 + d.y * _Band);
                float2 growth = SAMPLE_TEXTURE2D_LOD(_Growth,sampler_Growth,uv,0).rg;
                float dist = length(d - _Cursor.xyz);
                float aa = max(fwidth(dist),0.00015);
                float ring = 1 - smoothstep(0.00045,0.00045+aa,abs(dist-abs(_Cursor.w)));
                float pixel = length(fwidth(d));
                clip(min(uv.y,1-uv.y));
                clip(max(growth.x, ring) - 0.003);

                float2 p = float2(uv.x,d.y/TWO_PI);
                float mossPatches = noise2(p,512);
                float grain = noise2(p,4096);
                float flecks = noise2(p,2048);
                float variation = mossPatches*0.43 + grain*0.24 + flecks*0.33;
                float edge = 0.52 - variation * 0.65;
                clip(max(growth.x - max(0.04,edge),ring-0.5));
                half3 moss = lerp(half3(0.009,0.065,0.038),half3(0.10,0.37,0.085),
                                  smoothstep(0.15,0.87,variation));
                moss += half3(0.16,0.22,0.045)*smoothstep(0.67,0.88,variation);
                moss *= 0.68 + 0.32*growth.x;
                half3 color = moss;

                if (growth.y > 0.001)
                {
                    // The wave and blades share one axis. Whole cycles in longitude
                    // keep the wave continuous where the planet texture wraps.
                    const float2 cycles = float2(-22,64);
                    const float2 wind = normalize(cycles);
                    float2 travel = wind * _Time.y;
                    float2 moving = p - travel*0.0062;
                    float breeze = noise2(moving,128);
                    float ripple = noise2(p - travel*0.0052,256);
                    // A lighter band travels through the blades. Nearby tufts
                    // bend in phase, while smaller gusts break up its leading edge.
                    float phase = dot(moving,cycles)*TWO_PI + 2.8*breeze + 1.2*ripple;
                    float gust = smoothstep(0.15,1,sin(phase) + (ripple-0.5)*0.45);
                    float across = p.x - p.y*(cycles.x/cycles.y);
                    float2 blades = float2(across, p.y*0.32 - (gust+0.2*ripple)*0.00013);
                    float tips = noise2(blades,8192);
                    tips = lerp(tips,0.5,smoothstep(0.0005,0.002,pixel));
                    half3 grass = lerp(half3(0.035,0.24,0.036),half3(0.26,0.64,0.064),
                                       saturate(0.63*tips+0.7*mossPatches-0.16));
                    grass += half3(0.37,0.32,0.105) * gust * (0.50+tips*0.68);
                    color = lerp(moss,grass,smoothstep(edge,edge+0.58,growth.y));
                }
                float3 normal = TransformObjectToWorldNormal(d);
                color *= 0.76 + 0.26 * saturate(dot(normal,GetMainLight().direction));
                half3 cursor = _Cursor.w > 0 ? half3(0.82,1,0.36) : half3(1,0.21,0.065);
                return half4(lerp(color,cursor,saturate(ring*2)),1);
            }
            ENDHLSL
        }
    }
}
