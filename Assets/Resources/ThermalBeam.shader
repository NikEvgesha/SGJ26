Shader "LittlePlanet/ThermalBeam"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
              float _Water, _Impact, _Scale;
              float3 _Up, _Back;
            CBUFFER_END
            struct V { float4 clip:SV_POSITION; float2 uv:TEXCOORD0; float life:TEXCOORD1; };
            V Vert(float3 p:POSITION,float2 uv:TEXCOORD0)
            {
                V o;
                o.life=0;
                if (_Impact>.5)
                {
                    float seed=frac((p.z+1)*.618034);
                    float age=frac(_Time.y*(2.4+seed*1.6)+seed*67.7);
                    float a=p.z*2.39996;
                    float3 side=normalize(cross(_Back,_Up)+.0001);
                    float3 outwards=cos(a)*side+sin(a)*cross(side,_Back);
                    float3 velocity=_Back*(.25+.9*seed)+outwards*(1.3-.62*seed)+_Up*.55;
                    float t=age*lerp(.29,.43,_Water);
                    float3 centre=TransformObjectToWorld(float3(0,0,0));
                    centre+=_Scale*(t*velocity+_Up*t*t*lerp(.7,-2.8,_Water)+_Back*.036);
                    float size=_Scale*(1-age)*(.016+.019*seed);
                    o.clip=TransformWorldToHClip(centre+size*(UNITY_MATRIX_V[0].xyz*p.x+UNITY_MATRIX_V[1].xyz*p.y));
                    o.uv=p.xy;
                    o.life=age;
                }
                else
                {
                    o.clip=TransformObjectToHClip(p);
                    o.uv=uv;
                }
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                if (_Impact>.5)
                {
                    float d=length(i.uv);
                    float3 colour=lerp(float3(3,.49,.027),float3(.04,.72,1.54),_Water);
                    return half4(colour+1.4*(1-smoothstep(.1,.7,d)),(1-smoothstep(.38,1,d))*(1-i.life));
                }
                float t=i.uv.x;
                float x=i.uv.y*2-1;
                float flow=t*23-_Time.y*32;
                float wave=sin(flow+sin(t*18+x*5));
                float d=abs(x+(.07*wave+.05*sin(flow*1.87))*t);
                float core=1-smoothstep(.03,.24,d);
                float edge=1-smoothstep(.28,.95+.04*wave,d);
                float flicker=.75+.25*sin(flow*1.64+x*6);
                float3 fire=lerp(float3(1.7,.095,.004),float3(3.5,1.45,.17),core)+float3(.54,.28,.08)*flicker*edge;
                float3 water=lerp(float3(.005,.12,.42),float3(.046,.77,1.55),edge);
                water+=1.15*smoothstep(.61,.96,sin(x*11+wave))*(.4+.6*flicker);
                return half4(lerp(fire,water,_Water),saturate(edge*(.63+.31*flicker)+core));
            }
            ENDHLSL
        }
    }
}
