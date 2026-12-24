Shader "LittlePlanet/ShuttleFlight"
{
    Properties
    {
        [PerRendererData] _MainTex("Shuttle", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Flight; // elapsed, aspect, climb, intro
                float4 _Hull;   // offset, sine and cosine of bank
            CBUFFER_END

            struct V { float4 clip:SV_POSITION; float2 uv:TEXCOORD0; };
            V Vert(float3 p:POSITION,float2 uv:TEXCOORD0)
            {
                V o;
                o.clip=TransformObjectToHClip(p);
                o.uv=uv;
                return o;
            }

            float3 Hash(float2 p)
            {
                float3 n=frac(p.xyx*float3(.1031,.1030,.0973));
                n+=dot(n,n.yzx+33.33);
                return frac((n.xxy+n.yzz)*n.zyx);
            }

            float Cloud(float2 p)
            {
                float2 i=floor(p);
                float2 f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(Hash(i).x,Hash(i+float2(1,0)).x,f.x),
                            lerp(Hash(i+float2(0,1)).x,Hash(i+1).x,f.x),f.y);
            }

            // Elliptical kernels approximate a long exposure at three depths.
            float Streaks(float2 p,float2 scale,float speed,float blur)
            {
                p.x-=_Flight.x*speed;
                float2 cell=p*scale;
                float3 s=Hash(floor(cell));
                float2 d=(frac(cell)-.5-(s.xy-.5)*float2(.42,.82))/scale;
                d/=float2(blur*(.45+s.x),.00062+blur*.052);
                return exp2(-dot(d,d)*1.8)*s.z*s.z*s.z;
            }

            half3 Exhaust(float2 d,float power)
            {
                d.y-=d.x*.075;
                float x=max(0,d.x);
                float radius=.032+.046*x;
                float core=exp2(-2*d.y*d.y/(radius*radius)-12*x);
                float mist=exp2(-140*d.y*d.y-8*x);
                float ignition=exp2(-1100*d.x*d.x-210*d.y*d.y);
                return (half3(.28,.92,1)*core+half3(.02,.30,.96)*mist)*power*smoothstep(-.012,.03,d.x)
                     + half3(.12,.76,1)*ignition;
            }

            half4 Frag(V i):SV_Target
            {
                float2 p=(i.uv-.5)*float2(_Flight.y,1);
                float2 track=float2(p.x,p.y+p.x*_Flight.z*.09);
                float2 cloud=track*float2(1.7,4.2)-float2(_Flight.x*.042,0);
                float fog=Cloud(cloud+28)*.62+Cloud(cloud*2.2+6)*.27+Cloud(cloud*4.8+9)*.11;
                float band=track.y-track.x*.28+.36*(fog-.5);
                float mist=exp2(-11*band*band)*fog*fog;
                half3 sky=half3(.0012,.003,.011)+mist*lerp(half3(.036,.054,.21),half3(.012,.19,.28),saturate(.6-track.x));
                sky+=half3(.016,.03,.067)*exp2(-4*dot(p,p));
                float stars=Streaks(track,float2(26,38),.075,.0031)*.84
                           +Streaks(track+3.4,float2(10,22),.27,.011)*.68
                           +Streaks(track+1.6,float2(4,12),.55,.032)*.44;
                sky+=stars*half3(.64,.83,1);
                sky*=.28+.72*smoothstep(-.48,.04,p.y);
                sky*=1-.56*smoothstep(.32,1.08,length(p));

                float2 r=p-_Hull.xy;
                float2 q=float2(r.x*_Hull.w+r.y*_Hull.z,r.y*_Hull.w-r.x*_Hull.z);
                q/=min(.59,_Flight.y*.65);
                float2 uv=q*float2(1,1.5)+.5;
                half4 hull=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,saturate(uv));
                float power=.83+.11*sin(_Flight.x*17)+.06*sin(_Flight.x*31);
                half3 jets=Exhaust(q-float2(.386,.100),power)+Exhaust(q-float2(.401,-.066),power);
                half3 color=lerp(sky,hull.rgb,hull.a)+jets;
                return half4(color*_Flight.w,1);
            }
            ENDHLSL
        }
    }
}
