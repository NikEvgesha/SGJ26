Shader "LittlePlanet/SurfaceBed"
{
    Properties { _SeaLevel("Water level",Float)=0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Biome.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _SeaLevel;
            CBUFFER_END
            struct V
            {
                float4 clipPos:SV_POSITION;
                float3 local:TEXCOORD0;
                half3 normal:TEXCOORD1;
                float2 bed:TEXCOORD2;
            };
            V Vert(float3 pos:POSITION,float3 normal:NORMAL,float2 bed:TEXCOORD2)
            {
                V o;
                o.clipPos=TransformObjectToHClip(pos);
                o.local=pos;
                o.normal=TransformObjectToWorldNormal(normal);
                o.bed=bed;
                return o;
            }
            float Grit(float3 p)
            {
                p=frac(floor(p)*.1031);
                p+=dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z)-.5;
            }
            half4 Frag(V i):SV_Target
            {
                float3 p=i.local;
                float3 up=normalize(p);
                half4 w=RegionWeights(up);
                float distanceToBed=length(GetCameraPositionWS()-TransformObjectToWorld(p));
                float soft=1-smoothstep(4,16,distanceToBed);
                float3 folds=sin(float3(dot(p,float3(.86,1.4,2.3)),dot(p,float3(2.9,6.1,-.8)),dot(p,float3(-8.5,1.6,4.2))));
                half crest=sin(dot(p,float3(.64,4.4,1.25))+1.1*folds.x);
                half ripple=sin(dot(p,float3(8.7,1.5,2.7))+3*crest+.65*folds.z);
                float3 ridges=sin(p.yzx*.44+sin(p.xyz*.67));
                half patches=dot(folds,half3(.08,.075,.065))+dot(ridges,half3(.21,.18,.11));
                float grain=Grit(p*81)*.11+Grit(p*22)*.085;
                // Sandstone shelves in the dry zone, slate seams in both polar zones.
                // Regional() masks desert hues at the poles. Apply that same
                // latitude mask to the desert-only textures and bare patches.
                half sand=w.y*(1-w.w);
                half3 soil=GroundTint(w,up.y);
                soil*=1+patches*.58+soft*grain;
                soil+=sand*half3(.16,.1,.037)*smoothstep(.42,.84,crest);
                soil*=1+(ripple*.06+.065*folds.y)*(sand+w.w);
                half3 grass=BedTint(w,up.y);
                grass=lerp(grass,soil,sand*(.38+.57*smoothstep(-.31,.35,patches)));
                grass*=1+patches*.72+soft*grain*1.5;
                grass+=sand*half3(.12,.064,.016)*smoothstep(.21,.95,crest);
                grass=lerp(grass,LeafTint(w,up.y),.17*smoothstep(.16,.43,patches+grain*soft));
                float bank=rcp(max(.0001,i.bed.y))-_SeaLevel;
                half3 albedo=lerp(soil,grass,i.bed.x*smoothstep(0,.05,bank));
                albedo*=lerp(.65,1,smoothstep(0,.19,bank));
                half3 n=normalize(i.normal);
                Light sun=GetMainLight();
                half3 light=half3(.72,.73,.78)+.42*sun.color*saturate(dot(n,sun.direction));
                half mist=.38*smoothstep(12,44,distanceToBed);
                return half4(lerp(albedo*light,half3(.32,.56,.83),mist),1);
            }
            ENDHLSL
        }
    }
}
