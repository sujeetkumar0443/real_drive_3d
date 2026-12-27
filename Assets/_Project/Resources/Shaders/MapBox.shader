// PROMPT_64: the map in the HUD. One opaque pass for ground, roads, buildings and the route: the colour is in the vertices, flat layers lie a few centimetres above each other, so the depth buffer sorts them. No lights, no textures, no keywords.
// uv.x = distance along the route (parts behind the car are left out; everything that is not route has a very large number), uv.y = how much soft grass pattern.
Shader "RealDrive/MapBox"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "MapBox"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _MapAlong;   // where the car is on the route (m)
            float _MapNight;   // 0 = day, 1 = night

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float4 data : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o; float3 w = TransformObjectToWorld(v.positionOS.xyz); o.positionCS = TransformWorldToHClip(w); o.color = v.color; o.data = float4(v.uv, w.xz); return o;
            }

            half Hash(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
            half Noise(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y); }

            half4 frag(Varyings i) : SV_Target
            {
                clip(i.data.x - _MapAlong);
                half3 c = i.color.rgb;
                half n = Noise(i.data.zw * 0.085) * 0.6 + Noise(i.data.zw * 0.31) * 0.4;
                c *= 1 + (n - 0.5) * 0.42 * (half)i.data.y;
                half route = step(i.data.x, 1e6);
                c *= lerp(half3(1, 1, 1), lerp(half3(0.50, 0.55, 0.68), half3(0.86, 0.88, 0.92), route), (half)_MapNight);   // the route stays bright
                #ifndef UNITY_COLORSPACE_GAMMA
                c = c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878);
                #endif
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}