Shader "LittlePlanet/CondensateGrowth"
{
    Properties { _SeaLevel("Ocean datum", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+20" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite On
            Offset -1, -1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Biome.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _SeaLevel;
            CBUFFER_END
            struct Varyings
            {
                float4 clipPos : SV_POSITION;
                float3 local : TEXCOORD0;
                float4 leaf : TEXCOORD1;
            };
            Varyings Vert(float3 p:POSITION, float4 data:TEXCOORD0)
            {
                Varyings o;
                float tip = max(0, data.y - 1);
                float wind = sin(dot(p,float3(2.9,0,3.1)) + 1.9*_Time.y + .8*data.z);
                p += cross(normalize(p),float3(0,1,0)) * (wind*.018*tip*tip*saturate(1.72*data.x-.72));
                o.clipPos = TransformObjectToHClip(p);
                o.local = p;
                o.leaf = data;
                return o;
            }
            float Mottle(float3 p)
            {
                p = frac(p*.1031);
                p += dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }
            half4 Frag(Varyings i):SV_Target
            {
                // Submerged roots disappear with the rising ocean but never
                // free up a second science reward.
                clip(i.leaf.w-_SeaLevel-.0001);
                float3 axis=normalize(i.local);
                half4 region=RegionWeights(axis);
                float3 up = TransformObjectToWorldNormal(axis);
                float light = .73 + .38*saturate(dot(up,GetMainLight().direction));
                float level = i.leaf.x;
                if (i.leaf.y > .5)
                {
                    float tip = saturate(i.leaf.y-1);
                    half3 fresh = lerp(BedTint(region,axis.y)*1.7,LeafTint(region,axis.y),.31+.69*i.leaf.z);
                    half3 blade = lerp(half3(.009,.12,.071),fresh,smoothstep(0,.92,tip));
                    blade += half3(.24,.18,.05)*pow(tip,6);
                    return half4(blade*light,1);
                }
                float3 p = i.local;
                float macro = sin(15*p.x+8*p.y-4*p.z)*cos(18*p.z-11*p.x);
                float detail = Mottle(floor(p*77))-.5;
                float fleck = Mottle(floor(p*27))-.5;
                clip(level-(.075+.028*macro+.056*fleck+.03*detail));
                float hue = saturate(.45+.23*macro+.28*detail+.46*fleck);
                half3 moss = BedTint(region,axis.y)*lerp(.28,1.44,hue);
                moss += half3(.10,.15,.022)*smoothstep(.69,.91,hue);
                half3 cover = lerp(half3(.013,.046,.039),moss,smoothstep(.06,.42,level));
                cover *= 1+.19*smoothstep(.42,1,level);
                return half4(cover*light,1);
            }
            ENDHLSL
        }
    }
}
