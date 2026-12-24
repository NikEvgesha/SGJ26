Shader "LittlePlanet/ThermalBeam"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct V { float4 clip:SV_POSITION; float2 uv:TEXCOORD0; };
            V Vert(float3 p:POSITION,float2 uv:TEXCOORD0)
            {
                V o;
                o.clip=TransformObjectToHClip(p);
                o.uv=uv;
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                float x=abs(2*i.uv.y-1);
                float pulse=.9+.1*sin(_Time.y*42-i.uv.x*32);
                half3 col=half3(1,.36,.065)*pow(1-saturate(x),3)*pulse;
                col+=half3(1,.78,.42)*(1-smoothstep(.02,.17,x));
                return half4(col,0);
            }
            ENDHLSL
        }
    }
}
