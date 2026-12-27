// Dark unlit bird silhouette. Wings flap in the vertex shader: uv.x is 0 on the body and 1 at the wing tips.
Shader "RealDrive/Bird"
{
    Properties
    {
        _Color ("Colour", Color) = (0.07, 0.07, 0.08, 1)
        _FlapSpeed ("Flap speed", Float) = 9
        _FlapAmplitude ("Flap amplitude", Float) = 0.35
        _Phase ("Phase (per bird)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Bird"
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _FlapSpeed;
                float _FlapAmplitude;
                float _Phase;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 p = input.positionOS.xyz;
                p.y += sin(_Time.y * _FlapSpeed + _Phase) * input.uv.x * _FlapAmplitude;
                o.positionCS = TransformObjectToHClip(p);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return _Color; }
            ENDHLSL
        }
    }
}
