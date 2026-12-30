Shader "BastionMarch/Showcase/Quarry"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Background" }
        Pass
        {
            Name "Quarry air"
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Shade
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            float2 _Observer;
            struct View {float4 pos:SV_POSITION; float2 p:TEXCOORD0;};
            View Vert(float4 vertex:POSITION)
            {
                View o;
                float3 world = TransformObjectToWorld(vertex.xyz);
                o.pos = TransformWorldToHClip(world);
                o.p = world.xy - _Observer;
                return o;
            }
            float H(float2 p)
            {
                float3 a = frac(float3(p.x,p.y,p.x)*float3(.1031,.1030,.0973));
                a += dot(a,a.yzx+33.33);
                return frac((a.x+a.y)*a.z);
            }
            float N(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(H(i),H(i+float2(1,0)),f.x),lerp(H(i+float2(0,1)),H(i+1),f.x),f.y);
            }
            float cloud(float2 p)
            {
                float n=0., a=.5;
                [unroll] for(int j=0;j<5;j++)
                {
                    n+=a*N(p);
                    p=mul(float2x2(1.69,1.18,-1.18,1.69),p)+8.15;
                    a*=.5;
                }
                return n;
            }
            half4 Shade(View i):SV_Target
            {
                float2 p = i.p;
                float h = saturate((p.y+.6)/17);
                float2 wind = float2(_Time.y*.012,0);
                float v = cloud(p*float2(.10,.24)-wind);
                float smog = cloud(p*float2(.22,.54)+v*.6-wind*1.5);
                float grain = (H(floor(i.pos.xy))-.5)*.021;
                float3 haze = float3(.895,.78,.586);
                float3 sky = lerp(haze,float3(.285,.418,.445),pow(h,.86));
                float glow = length((p-float2(6.6,8.35))*float2(1.0,1.04));
                float veil = smoothstep(.39,.75,v*.72+smog*.38);
                sky += .16*veil*float3(1,.87,.70) - .08*smog;
                sky += exp(-glow*.21)*float3(.44,.30,.15);
                sky = lerp(sky,float3(1,.976,.778), (1-smoothstep(1.31,1.36,glow))*(1-veil*.41));
                // Distant terraces dissolve into dust above the hardpan.
                float ridge1 = 2.3 + cloud(float2(p.x*.095,12.7))*6.5 + .13*N(p*2.7);
                float ridge2 = 1.0 + cloud(float2(p.x*.165,7.8))*5.0 + .05*N(p*4);
                sky = lerp(sky,lerp(haze,float3(.54,.55,.49),.5+.25*v), .52*(1-smoothstep(ridge1-.1,ridge1+.09,p.y)));
                sky = lerp(sky,lerp(haze,float3(.39,.405,.38),.44+.3*v), .76*(1-smoothstep(ridge2-.03,ridge2+.035,p.y)));
                float3 col=sky;
                if(p.y<.34)
                {
                    float d = .34-p.y;
                    float2 grit=float2(p.x*3.4,d*10);
                    float fleck=N(grit);
                    float bed=cloud(float2(p.x*.59,d*2.9));
                    float3 ground=lerp(float3(.65,.556,.425),float3(.206,.195,.18),saturate(d*.14));
                    ground+=float3(.97,.875,.72)*((bed-.48)*.24+(fleck-.5)*.08);
                    ground+= (N(grit*4.)-.5)*.055;
                    float trail=abs(p.y+1.9+.024*(bed-.5));
                    ground*=1-.13*(1-smoothstep(.22,.47,trail))*(.4+fleck);
                    float penumbra = (smoothstep(-2.,1.4,p.x)*(1-smoothstep(36.3,40.,p.x)));
                    ground*=1-penumbra*(.41*(1-smoothstep(.35,1.77,abs(p.y+1.2)))+
                        .34*(1-smoothstep(.05,.4,abs(p.y+1.51))));
                    col=lerp(ground,haze,saturate(.6-d*.27)*.73);
                }
                col+=grain;
                #ifndef UNITY_COLORSPACE_GAMMA
                    col=SRGBToLinear(saturate(col));
                #endif
                return half4(col,1);
            }
            ENDHLSL
        }
    }
}
