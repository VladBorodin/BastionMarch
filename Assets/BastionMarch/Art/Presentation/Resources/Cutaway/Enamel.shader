Shader "BastionMarch/Operation/Enamel"
{
    Properties
    {
        [PerRendererData] _MainTex ("Interior atlas", 2D) = "white" {}
        [PerRendererData] _Distress ("Heat, bay index, wear and crop", Vector) = (0,0,0,0)
        [HideInInspector] _Playback ("Presentation seconds and effects", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "Equipment"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Shade
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Playback, _Distress;
            CBUFFER_END
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Vertex { float4 position : POSITION; float2 uv : TEXCOORD0; half4 data : COLOR; };
            struct Fragment
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 panel : TEXCOORD1;
                float3 state : TEXCOORD2;
            };
            Fragment Vert(Vertex input)
            {
                Fragment o;
                o.position = TransformObjectToHClip(input.position.xyz);
                o.uv = input.uv;
                // Same alpha byte for a batched sprite or a single URP draw.
                // DisplayPanel reserves bit 7 so even an offline panel is visible.
                uint flags = (uint)round(input.data.a * unity_SpriteColor.a * 255);
                bool wide = (flags & 16u) != 0;
                o.state = float3(flags & 15u, (flags >> 5) & 1u, (flags >> 6) & 1u);
                float2 pixels = float2(1536,1024);
                float2 grid = wide ? float2(2,4) : float2(3,3);
                float2 middle = round((floor(input.uv * grid) + .5) * pixels / grid);
                float2 size = wide ? float2(750,250) : float2(504,336);
                o.panel = (input.uv * pixels - middle) / size;
                o.panel.x *= 1 + _Distress.w;
                o.panel += .5;
                return o;
            }

            half4 Shade(Fragment i) : SV_Target
            {
                // All instruments follow the disclosed presentation frame.
                // No global shader clock. The work light freezes when paused.
                int mode = (int)round(i.state.x);
                float live = i.state.y, busy = live * i.state.z;
                float motion = _Playback.y * live;
                float t = _Playback.x * motion;
                float2 p = i.panel;
                float2 uv = i.uv;
                if (mode == 4)
                {
                    // Paired pump rods slide within their respective guides.
                    float shaft = min(min(abs(p.x - .19), abs(p.x - .334)),
                        min(abs(p.x - .48), abs(p.x - .63)));
                    float guide = smoothstep(.16,.29,p.y) * (1-smoothstep(.70,.8,p.y));
                    float side = abs(p.x - .405) < .14 ? -1 : 1;
                    uv.y += side * sin(t*3.2) * guide * (1-smoothstep(.035,.05,shaft)) * .074 * (250.0/1024.0);
                }
                half3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
                half luminance = dot(c, half3(.28,.62,.10));
                if (mode == 1)
                {
                    float2 d = (p-float2(.539,.666)) * float2(1.5,1);
                    half lens = 1 - smoothstep(.166,.184,length(d));
                    // The dial was painted with a sweep. Restore the symmetric
                    // graticule from the opposite quadrant before animating it.
                    if (lens > 0 && d.x > 0 && d.y >= 0)
                    {
                        float2 mirror = float2(1299.5, 226) * 2 / float2(1536,1024) - uv;
                        c = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, mirror, 0).rgb;
                    }
                    float a = atan2(d.y,d.x) + 2.45*t;
                    float rayLight = saturate((cos(a) - .986)*72);
                    c *= 1-lens*(1-live*.77);
                    c += lens * half3(.05,.81,.36) * (rayLight + .23*max(0,sin(a))) * busy;
                }
                if (mode == 2 && busy > .5)
                {
                    float dx = abs(p.x - .5);
                    float wave = .013*sin(p.x*48+t*21) + .008*sin(p.x*172-t*36);
                    float spark = abs(p.y-.507+wave);
                    float arc = (1-smoothstep(.006,.016,spark)) + .33*exp2(-spark*19);
                    c += half3(.39,.75,1)*arc*(1-smoothstep(.213,.282,dx));
                    c += half3(.03,.16,.28)*saturate(1-length((p-.5)*float2(2.1,3.8)));
                }
                if (mode == 3)
                {
                    half screen = saturate((c.b-c.r)*4);
                    float sweep = frac(p.x-t*.6);
                    c *= 1-screen*(1-live);
                    c += half3(.14,.79,1)*screen*busy*exp2(-sweep*18);
                }
                if (mode == 5 || mode == 8 || mode == 9)
                {
                    half source = mode == 5 ? saturate((c.b-c.r)*3) : mode == 8 ?
                        saturate(c.r-c.g*2) : saturate((luminance-.29)*2);
                    c *= 1 + source * (live-1 + motion*.18*sin(t*4.4+p.x*11));
                }
                if (mode == 6 || mode == 7)
                {
                    // Teal medical enamel matches the infirmary tiles.
                    float2 emblem = mode == 6 ? float2(.664,.708) : float2(.517,.684);
                    float2 span = mode == 6 ? float2(1.5,1) : float2(3,1);
                    if (length((p-emblem)*span) < .237 && c.r > c.g*2.15)
                        c = half3(.04,.74,.72)*max(.18,c.r);
                }
                if (mode == 10)
                {
                    float2 lens = (p-float2(.875,.807))*float2(2,1);
                    c += half3(.08,.84,.53)*live*saturate(1-35*length(lens));
                }

                // Recess the side faces and pick up the footlights on the deck.
                float2 edge = min(p,1-p);
                float bevel = smoothstep(0,.086,min(edge.x,edge.y));
                c *= (.55+.45*bevel);
                c += half3(.039,.022,.009)*exp2(-abs(p.y-.065)*43);
                half3 cold = (c*.49+luminance*.51)*half3(.24,.34,.45);
                c = lerp(cold, c*1.14, live) * lerp(half3(.26,.17,.13),half3(1,1,1),1-_Distress.z);
                if (_Distress.x > 0 || _Distress.z > .08)
                {
                    // Local coordinates keep char and reflected light on this
                    // compartment when the camera or the suspension moves.
                    float2 d = p - float2(.28+.44*_Distress.y, .29);
                    float streaks = saturate(.61 + .17*sin(37*d.x+2*d.y) + .21*sin(91*d.x-3*d.y));
                    float plume = saturate(1-abs(d.x)*2.65)*streaks*smoothstep(.15,.83,p.y);
                    c *= 1-plume*saturate(_Distress.z*1.5);
                    float pulse = 1+.17*_Playback.y*sin(14*_Playback.x + 19*_Distress.y);
                    float intensity = _Distress.x*_Playback.y*pulse*exp2(-dot(d,d)*6.5);
                    c += half3(.88,.16,.022)*intensity*(.087+luminance*2.9);
                }
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
