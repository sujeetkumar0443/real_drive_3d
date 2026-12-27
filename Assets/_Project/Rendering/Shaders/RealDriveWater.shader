// PLACEHOLDER-art water (PROMPT_33): ONE cheap transparent URP surface for river, lake and sea.
// No reflection probe, no refraction, no grab pass, no depth texture, no shadows (it neither casts nor receives them).
// Vertex colour RGB = water tint (shallow -> deep, painted by the mesh builder), vertex alpha = fake depth (clear in the shallows).
// Two cheap procedural ripple layers (scrolling sines) wiggle the normal for a sun glint and a slight brightness shimmer.
// SRP-Batcher compatible.
Shader "RealDrive/Water"
{
    Properties
    {
        _Tint ("Tint", Color) = (1,1,1,1)
        _RippleScale ("Ripple scale (1/m)", Float) = 0.35
        _RippleSpeed ("Ripple speed", Float) = 0.6
        _GlintStrength ("Sun glint strength", Float) = 0.55
        _GlintPower ("Sun glint sharpness", Float) = 90
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "IgnoreProjector"="True" }

        Pass
        {
            Name "ForwardWater"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _RippleScale;
                float _RippleSpeed;
                half _GlintStrength;
                half _GlintPower;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half4 color : COLOR;
                half fogFactor : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs vp = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = vp.positionCS;
                o.positionWS = vp.positionWS;
                o.color = input.color;
                o.fogFactor = ComputeFogFactor(vp.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float t = _Time.y * _RippleSpeed;
                float2 p = i.positionWS.xz * _RippleScale;
                // two crossing scrolling wave sets -> a cheap bumpy normal
                float2 g1 = float2(cos(p.x * 1.7 + p.y * 0.6 + t * 1.3), cos(p.y * 1.9 - p.x * 0.5 - t * 1.1));
                float2 g2 = float2(cos(p.x * 3.9 - p.y * 2.1 + t * 2.3), cos(p.y * 3.3 + p.x * 2.7 - t * 1.9));
                float3 n = normalize(float3((g1.x * 0.5 + g2.x * 0.25) * 0.10, 1.0, (g1.y * 0.5 + g2.y * 0.25) * 0.10));

                Light mainLight = GetMainLight();
                half3 ambient = SampleSH(half3(0, 1, 0));
                half sunUp = saturate(mainLight.direction.y);
                half3 lit = mainLight.color * (0.35h + 0.65h * sunUp) + ambient;

                half3 tint = SRGBToLinear(i.color.rgb) * _Tint.rgb;
                half shimmer = 0.975h + 0.05h * (half)(g1.x * g2.y);
                half3 col = tint * lit * shimmer;

                float3 V = normalize(GetCameraPositionWS() - i.positionWS);
                float3 H = normalize(mainLight.direction + V);
                half glint = pow(saturate(dot(n, H)), _GlintPower) * _GlintStrength * sunUp;
                col += mainLight.color * glint;

                col = MixFog(col, sqrt(saturate(i.fogFactor)));   // same reduced fog as the terrain it lies in
                return half4(col, saturate(i.color.a * _Tint.a));
            }
            ENDHLSL
        }
    }
}
