Shader "BastionMarch/First March/Haul road"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Shade
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            float4 _Vehicle;
            float4 _Opponent;
            struct View { float4 pos:SV_POSITION; float2 p:TEXCOORD0; };
            View Vert(float4 vertex:POSITION, float2 uv:TEXCOORD0)
            {
                View o;
                o.pos = TransformObjectToHClip(vertex.xyz);
                o.p = uv;
                return o;
            }
            float H(float2 p)
            {
                float3 n = frac(p.xyx * float3(.113,.097,.124));
                n += dot(n,n.zxy+31.7);
                return frac((n.x+n.y)*n.z);
            }
            float N(float2 p)
            {
                float2 i=floor(p), t=frac(p);
                t=t*t*(3-2*t);
                return lerp(lerp(H(i),H(i+float2(1,0)),t.x),lerp(H(i+float2(0,1)),H(i+1),t.x),t.y);
            }
            float shadow(float x, float y, float center, float radius)
            {
                return (1-smoothstep(radius-1.6,radius+.8,abs(x-center))) *
                    (1-smoothstep(.03,.46,abs(y+.12)));
            }
            half4 Shade(View i):SV_Target
            {
                float2 p=i.p;
                float2 q=p*float2(1,3.8);
                float gravel=N(q*4)+.48*N(q*15)+.25*N(q*26);
                float strata = N(q*.25)+.38*N(q*.53)+.22*N(q*1.3);
                float y=p.y+.049*(gravel-.87);
                float3 clay=lerp(float3(.33,.295,.25),float3(.64,.53,.409),saturate(strata-.29));
                float3 col=lerp(float3(.19,.178,.166),clay,saturate(.89+y*.095));
                col+=(gravel-.85)*.12+(N(q.yx*float2(1,.08))-.5)*.084;
                float rut = abs(abs(y+.04)-.63);
                col *= 1-.17*(1-smoothstep(.02,.31,rut));
                float stripe = (1-smoothstep(.04,.087,abs(y+1.48)))*(1-smoothstep(3.75,3.8,frac(p.x*.122)*8));
                col=lerp(col,float3(.91,.70,.41),stripe*.47*gravel);
                float track=abs(frac((p.x+.25*y)*2.65)-.5);
                col*=1-.16*(1-smoothstep(.05,.13,track))*(1-smoothstep(.26,.64,abs(y+.25)));
                col=lerp(col,float3(.69,.616,.49),smoothstep(.75,2.1,y)*.92);

                float x=p.x-_Vehicle.x;
                float ambient=(1-smoothstep(22,27,abs(x-24)))*(1-smoothstep(.14,1.58,abs(y+.11)));
                float contact=shadow(x,y,9,9)*_Vehicle.y + shadow(x,y,28.5,4.5)*_Vehicle.z +
                    shadow(x,y,42,6)*_Vehicle.w;
                float other=_Opponent.x-p.x;
                ambient+=(1-smoothstep(22,27,abs(other-24)))*(1-smoothstep(.14,1.58,abs(y+.11)))*_Opponent.y;
                contact+=shadow(other,y,9,9)*_Opponent.y + shadow(other,y,28.5,4.5)*_Opponent.z +
                    shadow(other,y,42,6)*_Opponent.w;
                col*=1-.44*ambient-.44*contact;
                col+=(H(floor(i.pos.xy))-.5)*.025;
                #ifndef UNITY_COLORSPACE_GAMMA
                    col=SRGBToLinear(saturate(col));
                #endif
                return half4(col,1);
            }
            ENDHLSL
        }
    }
}
