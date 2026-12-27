// PROMPT_58: CityLit for the merged city cells. The textures of many maker materials are layers of one texture array, and what differs between those materials travels with the vertices, so a whole cell is one draw call:
//   normal.w = metallic, colour = base colour (rgb) and smoothness (a), uv0 = uv with the tiling already applied, uv1 = albedo layer, emission layer (-1 = none), night emission, day emission.
// The light is the same as in CityLit. Built by MegaCityMerge.
Shader "RealDrive/CityArray"
{
    Properties
    {
        [NoScaleOffset] _BaseArray ("Albedo layers", 2DArray) = "" {}
        [NoScaleOffset] _EmissionArray ("Night emission layers", 2DArray) = "" {}
        _Tint ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
        CBUFFER_END
        TEXTURE2D_ARRAY(_BaseArray); SAMPLER(sampler_BaseArray);
        TEXTURE2D_ARRAY(_EmissionArray); SAMPLER(sampler_EmissionArray);
        float _RDNight;
        #include "RealDriveCityNight.hlsl"
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma require 2darray
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 normalOS : NORMAL;
                half4 colour : COLOR;
                float2 uv : TEXCOORD0;
                float4 layers : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                float fog : TEXCOORD3;
                half4 colour : TEXCOORD4;
                nointerpolation float4 layers : TEXCOORD5;
                nointerpolation half metallic : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs vn = GetVertexNormalInputs(input.normalOS.xyz);
                output.positionCS = vp.positionCS;
                output.positionWS = vp.positionWS;
                output.normalWS = vn.normalWS;
                output.uv = input.uv;
                output.colour = input.colour;
                output.layers = input.layers;
                output.metallic = (half)input.normalOS.w;
                output.fog = ComputeFogFactor(vp.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half4 tex = half4(SAMPLE_TEXTURE2D_ARRAY(_BaseArray, sampler_BaseArray, input.uv, input.layers.x).rgb * input.colour.rgb * _Tint.rgb, 1.0h);
                half3 emission = half3(0, 0, 0);
                float2 ddxUv = ddx(input.uv), ddyUv = ddy(input.uv);
                half glow = (half)lerp(input.layers.w, input.layers.z, _RDNight);
                if (input.layers.y > -0.5 && glow > 0.001h) emission = SAMPLE_TEXTURE2D_ARRAY_GRAD(_EmissionArray, sampler_EmissionArray, input.uv, input.layers.y, ddxUv, ddyUv).rgb * glow;

                SurfaceData s = (SurfaceData)0;
                s.albedo = tex.rgb;
                s.metallic = input.metallic;
                s.specular = half3(0, 0, 0);
                s.smoothness = input.colour.a;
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
                d.fogCoord = input.fog;
                d.bakedGI = SampleSH(d.normalWS);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);

                if (RDIsMinimap()) return half4(RDMinimapColour(tex.rgb, d.normalWS), 1.0h);
                half4 color = UniversalFragmentPBR(d, s);   // sun or moon + ambient; lamps and headlights come from the lamp map and the beam, not from light slots
                color.rgb += tex.rgb * RDCityNightLight(input.positionWS, d.normalWS, (half)_RDNight);
                color.rgb = MixFog(color.rgb, d.fogCoord);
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
            #pragma target 3.5
            #pragma require 2darray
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
            #pragma target 3.5
            #pragma require 2darray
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
