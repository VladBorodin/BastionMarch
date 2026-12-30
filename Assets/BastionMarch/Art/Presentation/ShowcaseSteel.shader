Shader "BastionMarch/Showcase/Plate"
{
    Properties
    {
        _LightLevel ("Light level", Range(0, 1)) = 1
        _Wear ("Surface wear", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Painted steel"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Shade
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _LightLevel;
                float _Wear;
            CBUFFER_END

            struct Vertex
            {
                float4 p : POSITION;
                float3 rest : TEXCOORD2;
                float3 n : NORMAL;
                half4 paint : COLOR;
            };
            struct Sample
            {
                float4 p : SV_POSITION;
                float2 surface : TEXCOORD0;
                half3 paint : COLOR;
                half3 n : TEXCOORD1;
            };
            Sample Vert(Vertex v)
            {
                Sample o;
                o.p = TransformObjectToHClip(v.p.xyz);
                // Rigid components keep metal grain in their own frame.
                // A moving belt provides undeformed coordinates per shoe.
                o.surface = v.rest.z > .5 ? v.rest.xy : v.p.xy;
                o.n = TransformObjectToWorldNormal(v.n);
                o.paint = v.paint.rgb;
                return o;
            }
            float grain(float2 p)
            {
                float3 a = frac(float3(p.x, p.y, p.x) * float3(.1031,.1030,.0973));
                a += dot(a, a.yzx + 33.33);
                return frac((a.x + a.y) * a.z);
            }
            float stains(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(grain(i),grain(i+float2(1,0)),f.x),
                    lerp(grain(i+float2(0,1)),grain(i+1),f.x),f.y);
            }
            half4 Shade(Sample i) : SV_Target
            {
                float2 p = i.surface;
                float3 n = normalize(i.n);
                Light sun = GetMainLight();
                float d = dot(n,sun.direction);
                float3 patina = i.paint;
                // Fade the finest grain below a pixel instead of sparkling at a distance.
                float g = lerp(grain(floor(p * 98.0)), .5, saturate(length(fwidth(p))*43.));
                float a = stains(p * float2(2.6,1.35));
                float streak = stains(p*float2(32.,2.1));
                float dirt = stains(p*float2(6.,4.) + .3);
                float exposure = saturate(.48 + p.y*.085);
                float wear = (g-.5)*.064 + (a-.5)*.064 + (dirt-.5)*.044 + (streak-.5)*.022;
                patina *= (1 + _Wear * (wear*1.65 + (exposure-.5)*.06));
                patina += float3(.052,.031,.011) * smoothstep(.47,.78,dirt*streak) * _Wear;
                // The frontal authored colour is preserved. Bevels catch the high sun.
                float lighting = .51 + .76 * saturate(d);
                patina *= lerp(1,lighting,_Wear);
                patina += _Wear * smoothstep(.80,.98,d) * float3(.14,.125,.095);
                patina *= _LightLevel;
                #ifndef UNITY_COLORSPACE_GAMMA
                    patina = SRGBToLinear(saturate(patina));
                #endif
                return half4(patina,1);
            }
            ENDHLSL
        }
    }
}
