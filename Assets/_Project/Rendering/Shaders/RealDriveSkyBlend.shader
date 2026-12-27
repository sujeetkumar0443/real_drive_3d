// Lightweight three-way skybox: day / sunset(dawn) / night cubemaps blended by _Weights (x,y,z), each rotated about Y
// so the painted sun/moon follows the real sun/moon light. Maps with weight 0 are not sampled.
Shader "RealDrive/SkyBlend"
{
    Properties
    {
        [NoScaleOffset] _DayTex ("Day (cube)", Cube) = "grey" {}
        [NoScaleOffset] _SunsetTex ("Sunset/Dawn (cube)", Cube) = "grey" {}
        [NoScaleOffset] _NightTex ("Night (cube)", Cube) = "black" {}
        _Weights ("Weights day/sunset/night", Vector) = (1, 0, 0, 0)
        _Rotations ("Day cos,sin / Sunset cos,sin", Vector) = (1, 0, 1, 0)
        _NightRotation ("Night cos,sin", Vector) = (1, 0, 0, 0)
        _Exposure ("Exposure", Float) = 1
        _NightTint ("Night tint (factor)", Vector) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Background" "Queue"="Background" "RenderPipeline"="UniversalPipeline" "PreviewType"="Skybox" }
        Pass
        {
            Name "SkyBlend"
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURECUBE(_DayTex);    SAMPLER(sampler_DayTex);
            TEXTURECUBE(_SunsetTex); SAMPLER(sampler_SunsetTex);
            TEXTURECUBE(_NightTex);  SAMPLER(sampler_NightTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Weights;
                float4 _Rotations;
                float4 _NightRotation;
                float _Exposure;
                float4 _NightTint;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.dir = input.positionOS.xyz;
                return o;
            }

            // Rotates the sampling direction so the cubemap content turns by +delta (given as cos,sin) about Y.
            float3 RotateSky(float3 d, float2 cs)
            {
                return float3(d.x * cs.x - d.z * cs.y, d.y, d.x * cs.y + d.z * cs.x);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half3 col = 0;
                if (_Weights.x > 0.001)
                    col += _Weights.x * SAMPLE_TEXTURECUBE_LOD(_DayTex, sampler_DayTex, RotateSky(d, _Rotations.xy), 0).rgb;
                if (_Weights.y > 0.001)
                    col += _Weights.y * SAMPLE_TEXTURECUBE_LOD(_SunsetTex, sampler_SunsetTex, RotateSky(d, _Rotations.zw), 0).rgb;
                if (_Weights.z > 0.001)
                    col += _Weights.z * SAMPLE_TEXTURECUBE_LOD(_NightTex, sampler_NightTex, RotateSky(d, _NightRotation.xy), 0).rgb * _NightTint.rgb;
                return half4(col * _Exposure, 1);
            }
            ENDHLSL
        }
    }
}
