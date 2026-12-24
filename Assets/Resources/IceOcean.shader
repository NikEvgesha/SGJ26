Shader "LittlePlanet/IceOcean"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _SeaLevel;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 local : TEXCOORD0;
                float3 world : TEXCOORD1;
                float depth : TEXCOORD2;
            };

            Varyings Vert(float3 positionOS : POSITION, float2 bed : TEXCOORD0)
            {
                Varyings o;
                o.local = positionOS * (2 * _SeaLevel);
                o.world = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(o.world);
                o.depth = _SeaLevel - bed.x;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // A levelled plateau can coincide with the water sphere.
                clip(i.depth - .00001);
                // Three oblique waves in planet space avoid seams at the poles.
                float3 p = i.local;
                float t = _Time.y;
                float3 phase = float3(dot(p, float3(9,17,5)), dot(p, float3(-13,26,8)),
                                      dot(p, float3(15,35,-9))) + t * float3(0.9,-1.2,1.5);
                float3 wave = sin(phase + 0.6 * sin(p.zxy * 4 + t * 0.37));
                float crest = dot(wave, float3(0.46,0.34,0.2));
                float3 normal = TransformObjectToWorldNormal(normalize(p) + wave * 0.064);
                float3 view = GetWorldSpaceNormalizeViewDir(i.world);
                Light sun = GetMainLight();
                half shine = pow(saturate(dot(normal, normalize(view + sun.direction))), 150);
                half fresnel = pow(1 - saturate(dot(normal, view)), 3);

                float depth = max(0, i.depth);
                half3 shallows = half3(0.018,0.66,0.71);
                half3 lagoon = half3(0.008,0.19,0.53);
                half3 water = lerp(shallows, lagoon, smoothstep(0,0.48,depth));
                water = lerp(water, half3(0.003,0.038,0.21), smoothstep(0.38,1.4,depth));
                water *= 0.76 + 0.28 * saturate(dot(normal,sun.direction)) + 0.12 * crest;
                half shore = 1 - smoothstep(0.006,0.042,depth + crest * 0.009);
                water = lerp(water, half3(0.53,0.98,1), shore * 0.84);
                water += half3(0.18,0.39,0.48) * fresnel + 0.55 * shine;
                water += half3(0.18,0.31,0.34) * smoothstep(0.79,0.99,crest);
                return half4(water,1);
            }
            ENDHLSL
        }
    }
}
