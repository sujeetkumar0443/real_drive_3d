// Unlit vertex-coloured car lamps (all cars' lit lamps are one mesh, see CarLampBatcher). Only this mesh uses it, so no prop can glow from it.
Shader "RealDrive/CarLamp"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }
        Pass
        {
            Name "Lamp"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On
            Offset -1, -4

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; half fog : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.color = input.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // fogged half as much as the body, so a lamp still reads through haze at night
                half3 c = lerp(i.color.rgb, MixFog(i.color.rgb, i.fog), 0.5h);
                return half4(c, 1.0h);
            }
            ENDHLSL
        }
    }
}
