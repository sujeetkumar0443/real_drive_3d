// PLACEHOLDER-art shader for buildings, props, trees, lamps and signs. One shader, three modes (set by the material):
//   _Mode 0  props   : albedo = vertex colour RGB; vertex colour A = "emissive" mask (lamp heads, lit signs).
//   _Mode 1  facade  : albedo = _BaseMap RGB * vertex colour RGB on walls; vertex colour A = window factor (walls 1,
//                      roofs 0); _BaseMap A = window mask. Lit windows are chosen per window cell, switched on by the
//                      global float _RDNight (0 day .. 1 night, set by StreetLightingController).
//   _Mode 2  textured: albedo = _BaseMap * _BaseColor (sign atlas).
//   _Mode 4  terrain : albedo = vertex colour RGB (sRGB) with a cheap procedural 2-octave brightness variation from the world position (no texture); vertex alpha unused.
//   _Mode 5  car LOD : albedo = lerp(vertex colour RGB, _BaseColor, vertex alpha = paint mask); no emission (car lamps are drawn by CarLampBatcher, PROMPT_48).
//   _Mode 3  signal  : traffic-light head; vertex alpha encodes the lens (0.33 red, 0.66 yellow, 1.0 green); the lens matching _SignalState glows.
// SRP-Batcher compatible (everything in UnityPerMaterial) and GPU-instancing capable.
Shader "RealDrive/PlaceholderLit"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo (rgb) / window mask (a)", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        _Mode ("Mode (0 props, 1 facade, 2 textured)", Float) = 0
        _Smoothness ("Smoothness", Range(0,1)) = 0.1
        _WindowGlow ("Window glow colour", Color) = (1.0, 0.8, 0.5, 1)
        _WindowGlowStrength ("Window glow strength", Float) = 2.0
        _WindowLitFraction ("Fraction of windows lit at night", Range(0,1)) = 0.4
        _EmissionColor ("Prop emission colour", Color) = (1.0, 0.92, 0.65, 1)
        _EmissionDay ("Prop emission during the day", Range(0,1)) = 0.04
        _SignalState ("Traffic light state (mode 3): 0 off, 1 red, 2 yellow, 3 green", Float) = 0
        [HideInInspector] _FadeFar ("Gone at this camera distance (0 = never)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _WindowGlow;
            half4 _EmissionColor;
            half _Mode;
            half _Smoothness;
            half _WindowGlowStrength;
            half _WindowLitFraction;
            half _EmissionDay;
            half _SignalState;
            float _FadeFar;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        float _RDNight;
        #include "RealDriveCityNight.hlsl"
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma shader_feature_local_fragment _ _RD_FADE   // cars and people (PROMPT_58): dithered fade by the user value of the renderer, or near _FadeFar
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 color : COLOR;
                half4 fogAndVertexLight : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise2(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), f.x), lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), f.x), f.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs vn = GetVertexNormalInputs(input.normalOS);
                output.positionCS = vp.positionCS;
                output.positionWS = vp.positionWS;
                output.normalWS = vn.normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color;
                half3 vertexLight = half3(0, 0, 0);
                #ifdef _ADDITIONAL_LIGHTS_VERTEX
                    vertexLight = VertexLighting(vp.positionWS, vn.normalWS);
                #endif
                output.fogAndVertexLight = half4(ComputeFogFactor(vp.positionCS.z), vertexLight);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                #ifdef _RD_FADE
                    // parked cars have no renderer: they fade over the last 15 m before _FadeFar, measured to the car, not to the pixel
                    float parkedGone = _FadeFar > 0.0 ? saturate((distance(_WorldSpaceCameraPos.xz, float2(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m23)) - _FadeFar + 15.0) / 15.0) : 0.0;
                    RDFadeClip(input.positionCS.xy, max(unity_RendererUserValue, (uint)(parkedGone * 255.0)));
                #endif
                half3 albedo;
                half3 emission = half3(0, 0, 0);
                if (_Mode < 0.5h)
                {
                    albedo = SRGBToLinear(input.color.rgb) * _BaseColor.rgb;   // vertex colours are authored in sRGB
                    emission = _EmissionColor.rgb * input.color.a * lerp(_EmissionDay, 1.0h, (half)_RDNight);
                }
                else if (_Mode < 1.5h)
                {
                    half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                    half facade = input.color.a;
                    half3 wall = SRGBToLinear(input.color.rgb) * _BaseColor.rgb;
                    albedo = lerp(wall, wall * tex.rgb, facade);
                    float h = Hash21(floor(input.uv));
                    half lit = step(1.0 - _WindowLitFraction, h);
                    emission = _WindowGlow.rgb * _WindowGlowStrength * (tex.a * facade * lit * (half)_RDNight);
                }
                else if (_Mode < 2.5h)
                {
                    albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                }
                else if (_Mode > 4.5h)
                {
                    half3 part = SRGBToLinear(input.color.rgb);
                    albedo = lerp(part, _BaseColor.rgb, input.color.a);
                }
                else if (_Mode > 3.5h)
                {
                    float2 wp = input.positionWS.xz;
                    float n1 = Noise2(wp * 0.21), n2 = Noise2(wp * 1.3 + 17.0);
                    half variation = (half)(0.84 + 0.32 * (0.6 * n1 + 0.4 * n2));   // PROMPT_35: stronger small-scale grass detail (per pixel, no extra draw call)
                    albedo = SRGBToLinear(input.color.rgb) * _BaseColor.rgb * variation;
                }
                else
                {
                    albedo = SRGBToLinear(input.color.rgb) * _BaseColor.rgb;
                    half a = input.color.a;
                    half lens = a > 0.9h ? 3.0h : (a > 0.5h ? 2.0h : (a > 0.2h ? 1.0h : 0.0h));
                    half3 lensColour = lens > 2.5h ? half3(0.1h, 1.0h, 0.3h) : (lens > 1.5h ? half3(1.0h, 0.75h, 0.1h) : half3(1.0h, 0.1h, 0.05h));
                    if (lens > 0.5h && abs(lens - _SignalState) < 0.5h) emission = lensColour * 3.0h;
                }

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.metallic = 0.0h;
                s.specular = half3(0, 0, 0);
                s.smoothness = _Smoothness;
                s.occlusion = 1.0h;
                s.emission = emission;
                s.alpha = 1.0h;
                s.normalTS = half3(0, 0, 1);

                InputData d = (InputData)0;
                d.positionWS = input.positionWS;
                d.normalWS = normalize(input.normalWS);
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    d.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                    d.shadowCoord = float4(0, 0, 0, 0);
                #endif
                d.fogCoord = input.fogAndVertexLight.x;
                d.vertexLighting = input.fogAndVertexLight.yzw;
                d.bakedGI = SampleSH(d.normalWS);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(d, s);
                if (_Mode > 4.5h) color.rgb += albedo * RDLampLight(input.positionWS, d.normalWS) * (half)_RDNight;   // far cars under the street lamps of World_MegaCity (zero elsewhere)
                // terrain (mode 4) is fogged at about 70 % of the normal density so the far mountains stay readable; its outer edge still dissolves into the haze
                half fogF = _Mode > 3.5h ? sqrt(saturate(d.fogCoord)) : d.fogCoord;
                color.rgb = MixFog(color.rgb, fogF);
                color.a = 1.0h;
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings DepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }
    }
}
