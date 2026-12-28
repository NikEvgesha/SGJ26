Shader "LittlePlanet/CaveIce"
{
    Properties
    {
        _Latitude("Equatorial limit (sine)",Float)=0.258819
    }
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
                float _Latitude;
                float3 _LandingPad;
                float3 _ShuttleForward;
            CBUFFER_END

            struct Output
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 snow : TEXCOORD2;
                float3 local : TEXCOORD3;
            };

            Output Vert(float3 position : POSITION, float3 normal : NORMAL, float2 snow : TEXCOORD0)
            {
                Output o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.snow = snow;
                o.local = position;
                return o;
            }

            float Hash(float3 p)
            {
                p = frac(p * .1031);
                p += dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }

            half4 Frag(Output i) : SV_Target
            {
                float3 p=i.world;
                float3 delta=GetCameraPositionWS()-p;
                half3 v=normalize(delta);
                half3 n=normalize(i.normal);
                half fresnel=pow(1-saturate(dot(n,v)),3);
                float ripple=sin(dot(p,float3(1.7,2.1,1.3)))+.4*sin(dot(p,float3(4.1,-3.3,1.1)));
                float depth=i.snow.x;
                half snow=1-smoothstep(.03,.24,depth+.025*ripple);
                half seam=1-smoothstep(.002,.026+fwidth(i.snow.y),i.snow.y);
                half bands=pow(.5+.5*cos(depth*21+ripple),6);
                half grain=(Hash(floor(p*240))-.5)*saturate(1-length(delta)*.22);
                // Use the same planet-local latitude as the raycast, including cave walls.
                float3 up=normalize(i.local);
                half4 w=RegionWeights(up);
                float latitude=abs(up.y)-_Latitude;
                float width=max(.0006,fwidth(latitude)*.6);
                half hard=smoothstep(-width,width,latitude);
                half3 tint=RegionalFrost(w,up.y);
                half3 shallow=lerp(half3(.09,.60,.76)+.55*(tint-half3(.79,.90,1)),half3(.31,.24,.68),hard);
                half3 deep=lerp(half3(.016,.14,.31),half3(.095,.045,.245),hard);
                half3 frost=lerp(tint,half3(.38,.39,.83),hard);
                // Wind combs carry a trace of ochre over the sandstone basin.
                half drift=.5+.5*sin(dot(i.local,float3(1.1,-1.6,2.4))+.66*ripple);
                frost*=1-(1-hard)*drift*(.036+.095*w.y*(1-w.w));
                half3 ice=lerp(shallow,deep,saturate(depth*.55))+bands*half3(.025,.065,.09);
                half3 albedo=lerp(ice,frost-seam*half3(.20,.15,.1),snow);
                Light sun=GetMainLight();
                half daylight=saturate(dot(n,sun.direction)) * lerp(.28,1,snow);
                half lamp=saturate(dot(n,v))/(1+.45*dot(delta,delta));
                half3 ambient=lerp(half3(.15,.23,.38),half3(.48,.62,.78),snow);
                half3 color=albedo*(ambient+.52*daylight*sun.color+1.12*lamp*(1-.86*snow));
                color+=fresnel*half3(.12,.22,.26)+grain*.018;
                // Contact shadow attached to the ice, including after a cut under a skid.
                float3 offset=i.local-_LandingPad;
                float dist2=dot(offset,offset);
                if (dist2<5)
                {
                    float along=dot(offset,_ShuttleForward);
                    float d=dist2-.64*along*along;
                    half shade=saturate(1-d*.65);
                    color*=1-half3(.55,.48,.39)*shade*shade;
                }
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
