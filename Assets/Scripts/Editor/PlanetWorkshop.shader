Shader "Hidden/LittlePlanet/Workshop"
{
    Properties
    {
        _Grid("Grid", Float) = 1
        _WaterRadius("Water radius", Float) = 0
        _WaterHeight("Water height", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct View { float4 clip : SV_POSITION; float3 p : TEXCOORD0; float2 uv : TEXCOORD1; };
            float _Grid, _WaterRadius, _WaterHeight;
            View vert(float3 position : POSITION, float2 uv : TEXCOORD0)
            {
                View o;
                if (_WaterRadius > 0) position = normalize(position) * _WaterRadius;
                o.clip = TransformObjectToHClip(position);
                o.p = position;
                o.uv = uv;
                return o;
            }
            half4 frag(View i) : SV_Target
            {
                float3 n = normalize(i.p);
                float3 face = normalize(cross(ddx(i.p), ddy(i.p)));
                face *= sign(dot(face,n));
                float h = i.uv.y;
                float3 c = lerp(float3(.55,.38,.18), float3(.19,.28,.22), smoothstep(.18,3.,h));
                c = lerp(c, float3(.125,.14,.18), smoothstep(3.,7.,h));
                c = lerp(c, float3(.88,.95,1.), smoothstep(6.,11.,h));
                c *= (.8 + dot(face-n,float3(-.6,.8,-.4))*.83) * (.64+.4*saturate(dot(n,float3(-.5,.7,.25))));
                if (_WaterRadius > 0)
                {
                    float depth = _WaterHeight-h;
                    clip(depth-.00001);
                    c = lerp(float3(.12,.95,1.),float3(.01,.18,.62),smoothstep(0.,.65,depth));
                }
                float edgeMask = 1.-smoothstep(0.,max(.004,fwidth(i.uv.x)*1.1),i.uv.x);
                c *= 1.-.32*edgeMask*_Grid;
                float latitude = abs(abs(n.y)-.258819);
                c = lerp(c, float3(1.,.73,.27), .78*(1.-smoothstep(.00045,.0006+fwidth(n.y),latitude)));
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
