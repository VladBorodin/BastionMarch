Shader "BastionMarch/First March/Haul road"
{
    Properties
    {
        [HideInInspector] _Footprint ("Contact footprint", 2D) = "black" {}
        [HideInInspector] _SurveyFrame ("Route origin, width", Vector) = (0,0,0,0)
        [HideInInspector] _HullAxis ("Hull centre and direction", Vector) = (0,0,1,0)
        [HideInInspector] _Vehicle ("Range vehicle", Vector) = (0,0,0,0)
        [HideInInspector] _Opponent ("Range opponent", Vector) = (0,0,0,0)
    }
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

            TEXTURE2D(_Footprint);
            SAMPLER(sampler_Footprint);
            CBUFFER_START(UnityPerMaterial)
                float4 _SurveyFrame;
                float4 _HullAxis;
                float4 _Vehicle;
                float4 _Opponent;
            CBUFFER_END
            struct View { float4 pos:SV_POSITION; float2 p:TEXCOORD0; float2 road:TEXCOORD1; };
            View Vert(float4 vertex:POSITION, float2 uv:TEXCOORD0)
            {
                View o;
                float3 world = TransformObjectToWorld(vertex.xyz);
                o.pos = TransformWorldToHClip(world);
                o.road = float2(world.x,vertex.y-uv.y);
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
            // Both pieces of the survey receive the same orthogonal
            // projection. No material-local metres at the shared edge.
            float operationShadow(float2 road, float y)
            {
                float along = dot(road-_HullAxis.xy, _HullAxis.zw);
                float width = max(.001,_SurveyFrame.y);
                float edge = abs(along) - .5 * width;
                float ambient = (1-smoothstep(-1.85,2.4,edge)) * (1-smoothstep(.15,1.66,abs(y+.12)));
                float u = saturate(.5+along/width);
                float foot = SAMPLE_TEXTURE2D_LOD(_Footprint, sampler_Footprint, float2(u,.5), 0).r;
                float contact = foot * (1-smoothstep(-.25,.25,edge)) * (1-smoothstep(.03,.46,abs(y+.10)));
                return 1-.36*ambient-.42*contact;
            }
            half4 Shade(View i):SV_Target
            {
                float2 p=i.p;
                bool operation=_SurveyFrame.y>0;
                if(operation) p.x=i.road.x+_SurveyFrame.x;
                float2 q=p*float2(1,3.8);
                // Fade the frequencies beyond the footprint of a pixel.
                // Alternating tread lines otherwise reverse under the scout.
                float footprint=operation ? fwidth(p.x) : 0;
                float3 detail=1-smoothstep(.42,1.32,footprint*float3(15.2,57,98.8));
                float3 grain=float3(N(q*4),N(q*15),N(q*26));
                float gravel=dot(.5+(grain-.5)*detail,float3(1,.48,.25));
                float strata = N(q*.25)+.38*N(q*.53)+.22*N(q*1.3);
                float y=p.y+.049*(gravel-.87);
                float3 clay=lerp(float3(.33,.295,.25),float3(.64,.53,.409),saturate(strata-.29));
                float3 col=lerp(float3(.19,.178,.166),clay,saturate(.89+y*.095));
                col+=(gravel-.85)*.12+(N(q.yx*float2(1,.08))-.5)*.084;
                float rut = abs(abs(y+.04)-.63);
                col *= 1-.17*(1-smoothstep(.02,.31,rut));
                float dash=abs(frac(p.x*.122-.236+.5)-.5);
                float feather=.003+.061*footprint;
                float pattern=operation ? 1-smoothstep(.236-feather,.236+feather,dash) :
                    1-smoothstep(3.75,3.8,frac(p.x*.122)*8);
                float stripe = (1-smoothstep(.04,.087,abs(y+1.48)))*pattern;
                col=lerp(col,float3(.91,.70,.41),stripe*.47*gravel);
                float track=abs(frac((p.x+.25*y)*2.65)-.5);
                float tread=lerp(1-smoothstep(.05,.13,track),.18,smoothstep(.16,.53,footprint*2.65));
                col*=1-.16*tread*(1-smoothstep(.26,.64,abs(y+.25)));
                col=lerp(col,float3(.69,.616,.49),smoothstep(.75,2.1,y)*.92);

                if(operation)
                {
                    col*=operationShadow(i.road,y);
                }
                else
                {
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
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    col=SRGBToLinear(saturate(col));
                #endif
                return half4(col,1);
            }
            ENDHLSL
        }
    }
}
