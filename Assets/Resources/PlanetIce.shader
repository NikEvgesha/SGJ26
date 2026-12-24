Shader "LittlePlanet/PlanetIce"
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
                float _Hover;
                float _Active;
                float _Snow;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 tint : TEXCOORD1;
                half3 edge : TEXCOORD2;
                half border : TEXCOORD3;
                half3 surfaceNormal : TEXCOORD4;
            };

            Varyings Vert(float3 position : POSITION, float4 data : TEXCOORD0)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.positionCS = TransformWorldToHClip(o.world);
                float id = data.x;
                half band = saturate(data.y);
                // Interpolate across the whole melting surface, including sloping areas.
                o.surfaceNormal = data.y > 1 ? TransformObjectToWorldNormal(position) : 0;
                half variation = frac(id * 0.618034) * 0.13h + 0.87h;
                half3 ice = lerp(half3(0.72,0.92,1), half3(0.13,0.86,0.95), band);
                half3 edge = half3(0.04,0.28,0.48);
                ice = lerp(ice,lerp(half3(.42,.64,.87),half3(.86,.95,1),band),_Snow);
                if (id == _Hover)
                {
                    ice = lerp(half3(0.6,0.56,0.72), half3(0.82,1,1), band);
                    edge = lerp(half3(1,0.24,0.2), half3(1,0.78,0.16), band);
                }
                if (id == _Active)
                {
                    ice = half3(0.55,1.14,1.21);
                }
                // Negative values store heat shared across adjacent triangles.
                ice = lerp(ice, half3(0.18,0.66,0.84), saturate(-data.w));
                o.tint = lerp(half3(0.014,0.09,0.21), ice * variation, data.z);
                o.edge = edge;
                // Negative values mark melted tops, positive values the outer bevel.
                o.border = data.y > 1 ? 2 - data.y : saturate(data.w);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 face = cross(ddy(i.world), ddx(i.world));
                float3 normal = normalize(dot(i.surfaceNormal, i.surfaceNormal) > 0.5 ? i.surfaceNormal : face);
                float3 view = GetWorldSpaceNormalizeViewDir(i.world);
                Light sun = GetMainLight();
                half diffuse = saturate(dot(normal, sun.direction));
                half frost = pow(1 - saturate(dot(normal, view)), 3);
                half shine = pow(saturate(dot(normal, normalize(view + sun.direction))), 42);
                half3 color = i.tint * (half3(0.23,0.34,0.54) + diffuse * 0.69h);
                if (_Snow > 0)
                {
                    float3 p = i.world * 110;
                    half grain = frac(52.982 * frac(dot(floor(p),float3(.06711,.005837,.02113))));
                    color += i.tint * (.14 + .055*grain);
                    color += smoothstep(.975,1,grain)*.16*saturate(dot(view,normal));
                }
                color += frost * half3(0.12,0.26,0.32) + shine * 0.26h;
                // A lake can still be below the base of the ice as its level rises.
                clip(i.border + 0.9999);
                return half4(lerp(color, i.edge, saturate(i.border) * 0.85h), 1);
            }
            ENDHLSL
        }
    }
}
