// Unlit alpha-blended decal strip for skid marks. Vertex colour alpha = intensity, _BaseColor alpha = fade.
Shader "RealDrive/SkidMark"
{
    Properties
    {
        _BaseColor ("Color", Color) = (0.02, 0.02, 0.02, 0.85)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-10" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "SkidMark"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -2, -2

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half edge = 1.0h - smoothstep(0.55h, 1.0h, abs(input.uv.x * 2.0h - 1.0h));
                half alpha = _BaseColor.a * input.color.a * edge;
                return half4(_BaseColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
