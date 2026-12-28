Shader "LittlePlanet/BiomeCanopy"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+21" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct V
            {
                float4 pos:SV_POSITION;
                half4 tint:COLOR;
                float3 world:TEXCOORD0;
            };
            V Vert(float3 p:POSITION,half4 color:COLOR)
            {
                V o;
                float3 up=normalize(p);
                float3 breeze=cross(up,float3(.76,.25,.60));
                p+=breeze*(.043*(color.a<.5?color.a:0)*sin(_Time.y*1.7+dot(p,float3(1.6,.4,-.9))));
                o.world=TransformObjectToWorld(p);
                o.pos=TransformWorldToHClip(o.world);
                o.tint=color;
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                float3 normal=cross(ddy(i.world),ddx(i.world));
                normal*=rsqrt(max(dot(normal,normal),1e-20));
                if(i.tint.a>.8)
                {
                    half2 q=i.tint.rg*2-1;
                    half contact=saturate(1-dot(q,q));
                    clip(contact-.01);
                    return half4(.012,.021,.027,.65*contact*contact);
                }
                half facing=abs(dot(normal,GetMainLight().direction));
                half mist=.35*smoothstep(10,43,length(GetCameraPositionWS()-i.world));
                return half4(lerp(i.tint.rgb*(.59+.66*facing),half3(.32,.56,.83),mist),1);
            }
            ENDHLSL
        }
    }
}
