Shader "LittlePlanet/ContinuousIce"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Brush;
                float _Heating;
                float _Latitude;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 local : TEXCOORD1;
                half3 normal : TEXCOORD2;
                float depth : TEXCOORD3;
            };

            Varyings Vert(float3 positionOS : POSITION, float3 normal : NORMAL, float depth : TEXCOORD0)
            {
                Varyings o;
                o.world = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.local = positionOS;
                o.depth = depth;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.local);
                float3 n = normalize(i.normal);
                float3 view = GetWorldSpaceNormalizeViewDir(i.world);
                Light sun = GetMainLight();
                float latitude = abs(dir.y);
                half band = 1 - smoothstep(_Latitude - 0.016, _Latitude + 0.016, latitude);
                // Object-space striations have no UV seam at either pole or the date line.
                float3 p = dir * 16;
                float3 waves = sin(p + sin(p.zxy * 1.63) + 0.35 * sin(p.yzx * 3.9));
                float3 streaks = sin(9.4 * p.yzx + waves * 6 + sin(p.zxy * 19));
                half grain = saturate(0.5 + dot(waves, float3(0.18, 0.15, 0.13))
                    + dot(streaks, float3(0.055, 0.031, 0.043)));
                half3 polar = lerp(half3(0.38,0.68,0.91), half3(0.88,0.98,1), grain);
                half3 equator = lerp(half3(0.035,0.38,0.55), half3(0.21,0.90,0.93), grain);
                half3 ice = lerp(polar, equator, band);
                half rim = smoothstep(0, 0.19, i.depth) * (1 - smoothstep(0.19, 0.62, i.depth));
                ice = lerp(ice, half3(0.008,0.065,0.14), smoothstep(0, 1, i.depth));
                half diffuse = saturate(dot(n, sun.direction));
                half fresnel = pow(1 - saturate(dot(n, view)), 3);
                half shine = pow(saturate(dot(n, normalize(view + sun.direction))), 56);
                half3 color = ice * (half3(0.33,0.46,0.62) + diffuse * 0.65h);
                color += fresnel * half3(0.14,0.25,0.32) + shine * 0.34h + rim * half3(0.14,0.32,0.33);

                float brushDistance = length(dir - _Brush.xyz);
                float aa = max(fwidth(brushDistance), 0.00015);
                float ring = 1 - smoothstep(0.0006, 0.0006 + aa, abs(brushDistance - _Brush.w));
                half3 cursor = abs(_Brush.y) <= _Latitude ? half3(1,0.79,0.27) : half3(1,0.25,0.17);
                float spot = 1 - smoothstep(0, max(0.0001, _Brush.w), brushDistance);
                color = lerp(color, cursor, saturate(ring + spot * _Heating * 0.55));
                clip(0.9999 - i.depth);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
