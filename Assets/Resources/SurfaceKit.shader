Shader "LittlePlanet/SurfaceKit"
{
    Properties { _Color("Finish",Color)=(1,1,1,1) _Glow("Heat",Float)=0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Glow;
            CBUFFER_END
            struct V { float4 clip:SV_POSITION; float3 world:TEXCOORD0; half3 n:TEXCOORD1; };
            V Vert(float3 p:POSITION,float3 n:NORMAL)
            {
                V o;
                o.world=TransformObjectToWorld(p);
                o.clip=TransformWorldToHClip(o.world);
                o.n=TransformObjectToWorldNormal(n);
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                if (_Glow>0) return half4(_Color.rgb*_Glow,1);
                float3 n=normalize(i.n);
                float3 v=GetWorldSpaceNormalizeViewDir(i.world);
                float3 l=GetMainLight().direction;
                float rim=pow(1-saturate(dot(v,n)),3);
                float gloss=pow(saturate(dot(n,normalize(l+v))),48);
                half3 col=_Color.rgb*(half3(.34,.43,.55)+.75*saturate(dot(n,l))+.15*saturate(dot(n,v)));
                return half4(col+half3(.17,.24,.31)*rim+.34*gloss,1);
            }
            ENDHLSL
        }
    }
}
