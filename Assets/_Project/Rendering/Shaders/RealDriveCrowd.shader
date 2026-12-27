// PROMPT_58: the people. One atlas, alpha-clipped hair and clothes, one keyword set. By day the same light as before (URP Lit without highlights). At night they get the lamps of the city's lamp map, the headlight beam of
// the player's car and a small floor, so they are dark figures instead of black holes and never glow. Dithered fade by the user value of the renderer (0 solid .. 255 gone).
Shader "RealDrive/Crowd"
{
    Properties
    {
        [MainTexture] _BaseMap ("Atlas", 2D) = "white" {}
        [MainColor] _BaseColor ("Colour", Color) = (1,1,1,1)
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0.5
        _Smoothness ("Smoothness", Range(0,1)) = 0.15
        _NightFloor ("Light that is always there at night", Range(0,0.2)) = 0.035
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            half _Smoothness;
            half _NightFloor;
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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; half3 normalWS : TEXCOORD2; half4 fogAndVertexLight : TEXCOORD3; };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = vp.positionCS; o.positionWS = vp.positionWS; o.normalWS = TransformObjectToWorldNormal(input.normalOS); o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                half3 vertexLight = half3(0, 0, 0);
                #ifdef _ADDITIONAL_LIGHTS_VERTEX
                    vertexLight = VertexLighting(vp.positionWS, o.normalWS);
                #endif
                o.fogAndVertexLight = half4(ComputeFogFactor(vp.positionCS.z), vertexLight);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                clip(tex.a - _Cutoff);
                RDFadeClip(input.positionCS.xy, unity_RendererUserValue);
                SurfaceData s = (SurfaceData)0; s.albedo = tex.rgb; s.smoothness = _Smoothness; s.occlusion = 1.0h; s.alpha = 1.0h; s.normalTS = half3(0, 0, 1);
                InputData d = (InputData)0; d.positionWS = input.positionWS; d.normalWS = normalize(input.normalWS); d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    d.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #endif
                d.fogCoord = input.fogAndVertexLight.x; d.vertexLighting = input.fogAndVertexLight.yzw; d.bakedGI = SampleSH(d.normalWS); d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS); d.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(d, s);
                color.rgb += tex.rgb * (RDCityNightLight(input.positionWS, d.normalWS, (half)_RDNight) + _NightFloor * (half)_RDNight * (0.6h + 0.4h * d.normalWS.y));
                color.rgb = MixFog(color.rgb, d.fogCoord);
                return half4(color.rgb, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings ShadowVert(Attributes input)
            {
                Varyings o; float3 ws = TransformObjectToWorld(input.positionOS.xyz), n = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 dir = normalize(_LightPosition - ws);
                #else
                    float3 dir = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, n, dir));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs; o.uv = TRANSFORM_TEX(input.uv, _BaseMap); return o;
            }
            half4 ShadowFrag(Varyings input) : SV_Target { clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a - _Cutoff); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings DepthVert(Attributes input) { Varyings o; o.positionCS = TransformObjectToHClip(input.positionOS.xyz); o.uv = TRANSFORM_TEX(input.uv, _BaseMap); return o; }
            half DepthFrag(Varyings input) : SV_Target { clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a - _Cutoff); RDFadeClip(input.positionCS.xy, unity_RendererUserValue); return input.positionCS.z; }
            ENDHLSL
        }
    }
}
