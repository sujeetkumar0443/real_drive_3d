// Soft additive glow without textures (traffic lights, street lamps). uv0 = corner (-1..1) for the round fade; uv1.x > 0: the quad is a camera-facing billboard of that half size
// around its vertex position, uv1.x = 0: it stays flat (the light pool on the road). Brightness goes from _DayStrength to _NightStrength with the global _RDNight.
Shader "RealDrive/Glow"
{
    Properties
    {
        [MainColor] _BaseColor ("Colour", Color) = (1,1,1,1)
        _DayStrength ("Strength by day", Float) = 0.35
        _NightStrength ("Strength at night", Float) = 1
        _Forward ("Billboard pull towards the camera (m)", Float) = 0.2
        _OneSided ("Hide when seen from behind (the vertex normal is the front)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Offset -1, -4
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _DayStrength, _NightStrength, _Forward, _OneSided;
            CBUFFER_END
            float _RDNight;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 size : TEXCOORD1; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; half fog : TEXCOORD1; };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                float3 view = TransformWorldToView(world);
                if (input.size.x > 0.0)
                {
                    view.xy += input.uv * input.size.x;
                    view *= 1.0 - _Forward / max(length(view), _Forward * 2.0);
                }
                o.positionCS = TransformWViewToHClip(view);
                if (_OneSided > 0.5 && dot(GetCameraPositionWS() - world, TransformObjectToWorldDir(input.normalOS)) <= 0.0) o.positionCS = float4(0, 0, 0, 0);
                o.uv = input.uv;
                o.color = input.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half a = saturate(1.0h - length(input.uv));
                a *= a;
                half3 c = _BaseColor.rgb * input.color.rgb * (a * input.color.a * lerp(_DayStrength, _NightStrength, (half)_RDNight));
                c = MixFogColor(c, half3(0, 0, 0), input.fog);
                return half4(c, 1.0h);
            }
            ENDHLSL
        }
    }
}
