Shader "LittlePlanet/FieldPaint"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Water;
                float _Rank;
                float _Pulse;
            CBUFFER_END

            struct V
            {
                float4 clip:SV_POSITION;
                float3 normal:TEXCOORD0;
                float3 eye:TEXCOORD1;
                float4 finish:TEXCOORD2;
                float3 rest:TEXCOORD3;
            };
            V Vert(float3 p:POSITION,float3 n:NORMAL,float4 dye:COLOR,float2 uv:TEXCOORD0)
            {
                V o;
                o.clip=TransformObjectToHClip(p);
                o.normal=TransformObjectToWorldNormal(n);
                o.eye=GetWorldSpaceViewDir(TransformObjectToWorld(p));
                o.finish=float4(SRGBToLinear(dye.rgb)*uv.y,round(uv.x*16));
                o.rest=p;
                return o;
            }

            float3 FragColour(V i)
            {
                int finish=(int)round(i.finish.a);
                float3 base=i.finish.rgb;
                float3 col=base;
                // The radial dial, live circuit and three upgrade notches stay
                // legible on the night side of a planet and in the inventory.
                if (finish>=4 && finish<=10)
                {
                    float3 active=lerp(float3(1,.22,.022),float3(.03,.81,1),_Water);
                    float glow=.88+.96*_Pulse;
                    if (finish>=8) col=(_Rank>=finish-7) ? active*glow : float3(.052,.098,.098);
                    else if (finish==7) col=base*1.1;
                    else if (finish==6) col=active*glow;
                    else col=base*lerp(.13,glow,finish==4 ? 1-_Water : _Water)+.012;
                }
                else
                {
                    float3 n=normalize(i.normal), v=normalize(i.eye);
                    float3 up=normalize(TransformObjectToWorldDir(float3(0,1,0)));
                    float3 side=normalize(cross(v,up)+.0001);
                    float3 key=normalize(.64*v+.8*up-.57*side);
                    float3 fill=normalize(.31*v+.22*up+.84*side);
                    float3 refl=reflect(-v,n);
                    float ndv=saturate(dot(n,v));
                    float edge=pow(1-ndv,3);
                    float band=dot(refl,up);
                    float strip=smoothstep(.17,.23,band)*(1-smoothstep(.36,.46,band));
                    float3 lighting=float3(.32,.31,.3)+float3(.75,.7,.63)*saturate(dot(n,key)+.075)
                                  +float3(.24,.32,.43)*saturate(dot(n,fill))+.1*dot(n,up);
                    float spec=finish==1 ? .49 : (finish==2 ? .049 : .26);
                    float power=finish==1 ? 56 : (finish==2 ? 18 : 94);
                    col=base*lighting+spec*pow(saturate(dot(refl,key)),power);
                    col+=float3(.57,.78,1)*spec*(strip*.28+edge+.43*pow(saturate(dot(refl,fill)),power));
                    if (finish==3)
                    {
                        // Tinted pressure glass over moving liquid. Its opaque outer
                        // surface needs no second pass or transparent sorting.
                        float y=i.rest.y+.002*sin(i.rest.z*74+_Time.y*3)+.0025*sin(i.rest.x*53-_Time.y*4);
                        float waterline=.071-.008*_Pulse;
                        float water=1-smoothstep(waterline-.001,waterline+.002,y);
                        col=lerp(float3(.007,.109,.175),base*(.52+.6*ndv),water);
                        col+=float3(.05,.54,.72)*(1-smoothstep(.001,.004,abs(y-waterline)));
                        col+=float3(.22,.69,.84)*(.42*strip+.5*edge);
                        col+=.72*pow(saturate(dot(refl,key)),135);
                        col+=float3(.016,.24,.32)*water*_Pulse;
                    }
                }
                return col;
            }
            half4 Frag(V i):SV_Target { return half4(FragColour(i),1); }
            ENDHLSL
        }
    }
}
