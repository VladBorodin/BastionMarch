Shader "BastionMarch/Showcase/Plate"
{
    Properties
    {
        _LightLevel ("Light level", Range(0, 1)) = 1
        [HideInInspector] _Relief ("Projected side depth", 2D) = "black" {}
        [HideInInspector] _Hull ("Hull size, relief and exterior", Vector) = (0,0,0,0)
        [HideInInspector] _Livery ("Yard finish", Float) = 0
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
                float _Livery;
                float4 _Hull, _Across, _Up, _Battery;
                float4 _Discharge, _Embers, _TintFlash;
            CBUFFER_END

            TEXTURE2D(_Relief);
            SAMPLER(sampler_Relief);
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
                half4 paint : COLOR;
                half3 n : TEXCOORD1;
                float3 local : TEXCOORD2;
            };
            Sample Vert(Vertex v)
            {
                Sample o;
                o.p = TransformObjectToHClip(v.p.xyz);
                // Rigid components keep metal grain in their own frame.
                // A moving belt provides undeformed coordinates per shoe.
                o.surface = v.rest.z > .5 ? v.rest.xy : v.p.xy;
                o.n = TransformObjectToWorldNormal(v.n);
                o.paint = v.paint;
                float4 world = float4(TransformObjectToWorld(v.p.xyz), 1);
                o.local = float3(dot(world,_Across), dot(world,_Up), -v.p.z);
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
            float Relief(float2 at, float level)
            {
                return SAMPLE_TEXTURE2D_LOD(_Relief, sampler_Relief, at / max(1.,_Hull.xy), level).r * (255./64.);
            }
            // Project once in the undisturbed coordinates of the side mesh.
            // Patterns run over plate joints without following camera motion.
            float3 Disruptive(float2 p, float pixel, float3 paint)
            {
                float feather = .007 + .064 * pixel;
                float2 uv = float2(.089 * p.x - .055 * p.y, .157 * p.y + .018 * p.x);
                float3 swatch;
                UNITY_BRANCH if (_Livery < 4.5)
                {
                    // Irregular, overlapping fields of bark, lichen and shadow.
                    float a = stains(uv + 19.7) + .21 * (stains(uv * 3.79) - .5);
                    float b = stains(uv * 1.57 + 45.) + .18 * (stains(uv * 5.11) - .5);
                    swatch = lerp(float3(1.,1.,1.),float3(.50,.58,.64),smoothstep(.59-feather,.59+feather,a));
                    swatch = lerp(swatch,float3(1.37,1.235,1.17),smoothstep(.718-feather,.718+feather,b));
                    swatch = lerp(swatch,float3(.96,.75,.73),smoothstep(.85-feather,.85+feather,a+.18*b));
                }
                else
                {
                    // Broken, sharply cut sand-coloured splinters. Evaluate a
                    // linear gradient per triangle instead of tiling an image.
                    float2 cell = floor(uv);
                    float2 f = frac(uv);
                    bool upper = f.x + f.y > 1.;
                    float corner = upper ? grain(cell+1) : grain(cell);
                    float2 weights = upper ? 1.-f.yx : f;
                    float splinter = corner + dot(weights, float2(grain(cell+float2(1,0)),
                        grain(cell+float2(0,1))) - corner);
                    swatch = lerp(float3(.55,.48,.46),float3(1.,1.,1.),
                        smoothstep(.34-feather,.34+feather,splinter));
                    swatch = lerp(swatch,float3(.842,.71,.64),smoothstep(.58-feather,.58+feather,splinter));
                    swatch = lerp(swatch,float3(1.19,1.22,1.29),smoothstep(.73-feather,.73+feather,splinter));
                }
                return paint * swatch;
            }
            float flare(float2 p, float4 source)
            {
                float2 delta = (p - source.xy) * source.z;
                return source.w / (1 + dot(delta, delta));
            }
            // Use full detail for the lip and integrate progressively
            // wider footprints towards the sky. Point samples would print
            // several hard silhouettes of each bolt against the paint.
            float4 Joints(float3 q, float detail, float flow)
            {
                float2 pos = q.xy;
                float lod = 1. - detail;
                float4 nearZ = float4(Relief(pos+float2(.048,0),lod),Relief(pos-float2(.048,0),lod),
                    Relief(pos+float2(0,.048),lod),Relief(pos-float2(0,.048),lod));
                float4 block = saturate((nearZ - q.z - .009)*11.);
                float4 chip = saturate((q.z - nearZ - .015)*19.);
                float3 upper = float3(Relief(pos+float2(.048,.092),1.69),
                    Relief(pos+float2(.115,.243),2.76), Relief(pos+float2(.207,.457),3.64));
                float3 shelter = saturate((upper - q.z - float3(.042,.123,.241))*float3(9.,6.,4.7));
                float shadow = dot(block, float4(.099,.065,.127,.044)) +
                    dot(shelter,float3(.17,.145,.131));
                float drip = saturate((Relief(pos+float2(0.,.132+.638*flow),2.89)-q.z-.061)*4.);
                float rim = saturate(dot(chip,float4(.6,.3,1,.21)))*detail;
                return float4(shadow * (.67+.33*detail), rim,
                    saturate(chip.z+.28*block.w), saturate(drip+.41*block.z));
            }
            half4 Shade(Sample i) : SV_Target
            {
                float2 p = i.surface;
                float3 n = normalize(i.n);
                Light sun = GetMainLight();
                float d = dot(n,sun.direction);
                float3 patina = i.paint.rgb;
                // Fade the finest grain below a pixel instead of sparkling at a distance.
                float g = lerp(grain(floor(p * 98.0)), .5, saturate(length(fwidth(p))*43.));
                float coat = 1. - i.paint.a;
                float a = stains(p * lerp(float2(2.6,1.35),float2(.59,.93),coat));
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
                UNITY_BRANCH if (_Hull.x > 0)
                {
                    float3 q = i.local;
                    float2 pos = q.xy;
                    float pixel = length(fwidth(p));
                    float sharp = 1 - smoothstep(.012,.065,pixel);
                    float high = smoothstep(-1., _Hull.y + 1., pos.y);
                    float oil = stains(p*float2(1.7,.39)+float2(21.3,4.7));
                    float rust = stains(p*float2(7.7,.86) + float2(14.2,5.1));
                    float4 joint = 0;
                    bool plate = _Hull.z > .5 && _Hull.w > .5 && pos.y > .05 && pos.y < _Hull.y &&
                        abs(pos.x - p.x) + abs(pos.y - p.y) < .025;
                    // The suspension saddles straddle the lower edge of the
                    // projection. Let the road lighting take over gradually.
                    float coverage = smoothstep(.05,.387,pos.y);
                    UNITY_BRANCH if (plate) joint = coverage * Joints(q,sharp,.62*rust+.38*oil);
                    float pits = stains(p*float2(48.,41.));
                    float coarse = stains(p*float2(14.,21.)+45.7);
                    float fleck = lerp(.5,.53*pits+.28*coarse+.19*g,sharp);
                    float dry = smoothstep(.46,.79, .64*rust+.36*streak);
                    float3 undercoat = float3(.75,.417,.212);
                    float edge = saturate(joint.y+max(n.y,0.)*.63);
                    float broken = smoothstep(.603,.756,fleck+.13*(coarse-.52));
                    // Long vertical runoff belongs under seams and fittings.
                    // On broad sheet metal a quiet rolled finish keeps the
                    // overall shape legible even with no camouflage.
                    float wash = 1. - coat * saturate(.82 - 1.7 * joint.x - .62 * edge);
                    dry *= wash;
                    float stain = saturate(joint.x*1.6+dry*.22+edge*.21);
                    // Cool reflected light below, warm glancing light above.
                    float3 sky = lerp(float3(.749,.847,.913),float3(1.058,1.048,.993),high);
                    float openAir = max(_Hull.w, smoothstep(_Hull.y-.1, _Hull.y+.02,pos.y));
                    float relief = saturate(.35 + .38*(q.z-1.6));
                    float3 pigment = i.paint.rgb;
                    UNITY_BRANCH if (_Livery > 3.5 && i.paint.a < .5)
                        pigment = Disruptive(p,pixel,pigment);
                    float3 surface = pigment*(.962+(.26-.124*coat)*(a-.5)
                        +wash*(.17*(oil-.5)+.082*(streak-.5))
                        +(.135-.066*coat)*(dirt-.5)+.233*(fleck-.5));
                    surface *= (1.-.19*dry)*(.942+.12*relief);
                    surface = lerp(surface,undercoat,stain*broken*.57);
                    surface = lerp(surface,float3(.86,.814,.701),edge*broken*.58);
                    float sunlight = saturate(dot(n,float3(.366,.805,-.467)));
                    float key = .485+1.05*sunlight;
                    float3 glint = normalize(float3(.21,.426,-.88));
                    float spec = pow(saturate(dot(n,glint)),34.)*(.25+.75*fleck);
                    float rim = smoothstep(.61,.96,n.y);
                    float3 finish = sky * surface * key;
                    finish += float3(1,.84,.59) * (spec*.468 + rim*.161);
                    finish += float3(.022,.037,.048) * (1.-sunlight);
                    float ledge = .21*exp2(-abs(_Hull.y-pos.y)*6.)*step(pos.y,_Hull.y);
                    float2 foot = (pos-_Battery.xy) * float2(.43,1.98);
                    float cast = .32*exp2(-dot(foot,foot));
                    float shade = min(.67, joint.x*(.9+.43*coat)+ledge+cast);
                    finish = lerp(finish,finish*float3(.26,.32,.38),min(1.,shade*1.44));
                    finish += float3(.098,.088,.071)*edge*(.32+.68*fleck);
                    // Fine chips fade before the cast shadows do. Rust below
                    // a raised part follows gravity, while the top ledges and
                    // the lower skirt collect pale dust from the march.
                    UNITY_BRANCH if (plate)
                    {
                        float run = saturate((rust*.52 + streak*.24 + oil*.24 - .436)*3.16);
                        float wet = saturate(joint.w*.648 + .57*joint.x)*run;
                        float soot = saturate((1. - high) * .58 + .53*joint.x);
                        float ochre = smoothstep(.46,.79, .55*coarse+.45*oil);
                        float grit = saturate(joint.z*.55 + max(n.y,0.)*.63);
                        float roadDust = 1. - smoothstep(.224,2.673,pos.y + .56*(dirt-.5));
                        float dust = (.29*grit + .265*roadDust)*(.52+.79*a + .28*ochre);
                        float3 rubbed = finish * (1.-.39*wet);
                        rubbed = lerp(rubbed,float3(.439,.237,.128),wet*ochre*.26);
                        rubbed = lerp(rubbed,float3(.729,.601,.418),dust*(1.-.72*wet));
                        // Trim, polished edges and oil catch a narrower, cooler
                        // reflection than the rough oxide primer of the plates.
                        float polish = saturate(.42*(1.-coat)+.33*edge+.75*wet);
                        float highlight = pow(saturate(dot(n,glint)),lerp(11.,47.,polish));
                        rubbed += float3(.26,.32,.38) * polish * highlight * (1.-soot);
                        rubbed *= 1. - .113*soot + .084*(a-.5);
                        finish = lerp(finish,rubbed,_Wear*coverage);
                    }
                    // Alpha 192 is the in-mesh ink mask. The stencil has its
                    // own axes, including on an east-facing mirrored body.
                    UNITY_BRANCH if (_Hull.w > .5 && abs(i.paint.a - 192./255.) < .002)
                    {
                        float peel = smoothstep(.625,.773,.6*fleck+.28*coarse+.12*rust);
                        finish *= 1. - _Wear * (.041+.48*peel*sharp+.087*dry);
                    }
                    // The thin belts and tyres still need a diffuse bounce
                    // from the road, especially below the shadow of the hull.
                    float road = 1 - smoothstep(-.5,.45,pos.y);
                    finish = lerp(finish,patina * float3(.91,.957,1.01),.68*road);
                    patina = lerp(patina,finish,openAir);
                    patina += (.47+surface) * (flare(pos,_Discharge)*_TintFlash.rgb+
                        flare(pos,_Embers)*float3(1,.375,.073)) * openAir;
                }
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
