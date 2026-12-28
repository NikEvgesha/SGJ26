Shader "LittlePlanet/GardenTree"
{
    Properties { _Bloom ("From, to, start and rate", Vector) = (1,1,0,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Bloom;
            CBUFFER_END

            struct Varyings
            {
                float4 clipPos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 eye : TEXCOORD1;
                float4 blade : TEXCOORD2;
                float3 rest : TEXCOORD3;
            };

            Varyings Vert(float3 p:POSITION, float3 n:NORMAL, float4 blade:TEXCOORD0,
                          float4 fork:TEXCOORD1, float4 pivot:TEXCOORD2)
            {
                Varyings o;
                o.rest=p;
                o.blade=blade;
                float time=_Time.y;
                float g=lerp(_Bloom.x,_Bloom.y,saturate((time-_Bloom.z)*_Bloom.w));
                float branch=smoothstep(fork.w,fork.w+.362,g);
                float unfurl=smoothstep(pivot.w,pivot.w+.206,g);
                p=lerp(pivot.xyz,p,unfurl);
                p=lerp(fork.xyz,p,branch);

                // Continuous wind field keeps the stems, flowers and leaf bases
                // together. The finer motion starts away from the midrib.
                float breeze=sin(time*1.87+p.y*1.723+dot(p.xz,float2(2.13,3.09)));
                p.xz+=float2(breeze,cos(time*1.54+p.y))*.014*saturate(p.y)*p.y;
                if (abs(blade.z-1)<.25)
                    p.y+=.011*sin(3.1*time+blade.x*3.8+p.z*7)*blade.x*blade.x*branch*unfurl;
                float height=.097+.903*g;
                p.y*=height;
                p.xz*=height*(1+1.12*(1-height)*(1-height));
                o.normal=TransformObjectToWorldNormal(n);
                o.eye=GetWorldSpaceViewDir(TransformObjectToWorld(p));
                o.clipPos=TransformObjectToHClip(p);
                return o;
            }

            float Thread(float x,float width)
            {
                float aa=max(.001,fwidth(x));
                return 1-smoothstep(width-aa,width+aa,abs(x));
            }

            half4 Frag(Varyings i):SV_Target
            {
                int tissue=(int)round(i.blade.z);
                float t=i.blade.x, u=abs(i.blade.y), hue=i.blade.w;
                float3 n=normalize(i.normal);
                float3 v=normalize(i.eye);
                n=dot(n,v)<0 ? -n : n;
                float3 up=TransformObjectToWorldDir(float3(0,1,0));
                float3 sun=GetMainLight().direction;
                float3 key=normalize(up*.83+sun*.53+v*.26);
                float rim=pow(1-saturate(dot(n,v)),3);
                float diffuse=.39+.43*saturate(dot(n,key))+.26*saturate(dot(n,up));
                float spec=pow(saturate(dot(reflect(-v,n),key)),29);
                float3 c;
                if (tissue==1)
                {
                    // Lemon-green new growth above the broad turquoise lower leaves.
                    float3 tint=lerp(float3(.015,.46,.316),float3(.53,.83,.045),hue*hue);
                    c=lerp(float3(.008,.117,.099),tint,.21+.79*smoothstep(.05,.91,t));
                    float vein=t*7.4-u*(1.04+.47*u);
                    float ribs=Thread(frac(vein)-.5,.027)*saturate(1-u*u);
                    c+=float3(.36,.38,.05)*(Thread(u,.034)*(.97-.58*t)+ribs*.26);
                    c+=float3(.28,.32,.06)*smoothstep(.905,1,u);
                    c*=.83+.17*u;
                    c=c*(diffuse+.21*abs(dot(n,sun)))+.121*spec+float3(.14,.26,.15)*rim;
                }
                else if (tissue==2)
                {
                    float3 rose=lerp(float3(.87,.035,.162),float3(.64,.013,.255),hue);
                    c=lerp(rose,float3(1,.185,.052),smoothstep(.37,.95,t));
                    c*=.87+.10*cos(u*9+t*.9);
                    c+=float3(.49,.26,.118)*(smoothstep(.91,1,t)+.38*Thread(u,.026)
                        +.48*smoothstep(.87,.99,u));
                    float nectar=saturate(1.1-1.47*length(t-.62));
                    c=c*(diffuse+.22)+float3(.43,.145,.027)*nectar*nectar+.13*rim+.086*spec;
                }
                else if (tissue==3) c=float3(.96,.438,.075)*(.65+diffuse*.45);
                else if (tissue==4) c=float3(1.39,.731,.146)+(.37+.11*sin(_Time.y*2.4))*float3(1,.85,.64)*(1-rim);
                else if (tissue==5) c=float3(.15,.39,.033)*diffuse;
                else
                {
                    // Warm satin bark with lighter ridges running into the branches.
                    float fibre=sin(88*i.rest.x+75*i.rest.z+sin(i.rest.y*13)*2);
                    c=lerp(float3(.126,.039,.02),float3(.55,.194,.05),
                           saturate(.39+.29*i.blade.y+.25*t+.043*fibre));
                    c=c*diffuse*(.54+.46*smoothstep(0,.27,i.rest.y))+.043*spec+.073*rim;
                }
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
