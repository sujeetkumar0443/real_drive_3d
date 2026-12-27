// Cheap cloud dome: tiling noise projected onto a flat layer above the viewer, scrolled by _Scroll, tinted by _Tint.
Shader "RealDrive/CloudLayer"
{
    Properties
    {
        _MainTex ("Cloud noise (R)", 2D) = "white" {}
        _Tint ("Tint (rgb) / opacity (a)", Color) = (1, 1, 1, 0.85)
        _Scroll ("Scroll", Vector) = (0, 0, 0, 0)
        _Scale ("Projection scale", Float) = 0.9
        _Coverage ("Coverage threshold", Range(0, 1)) = 0.48
        _Softness ("Edge softness", Range(0.01, 0.6)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-50" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Clouds"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float4 _Scroll;
                float _Scale;
                float _Coverage;
                float _Softness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.dir = normalize(input.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = max(d.y, 0.0);
                float2 uv = d.xz / (h + 0.18) * _Scale + _Scroll.xy;
                half n = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).r;
                half density = smoothstep(_Coverage, _Coverage + _Softness, n);
                half horizon = smoothstep(0.02, 0.28, h);
                half3 col = _Tint.rgb * lerp(0.78, 1.0, saturate(n * 1.4));
                return half4(col, density * horizon * _Tint.a);
            }
            ENDHLSL
        }
    }
}
