// PROMPT_63: everything of the taxi target in the 3D world with ONE material: the box on the road, its light walls and corner posts, the beam, the pin, the light circle, the sign post, and the plates of the name card and the destination sign.
// uv.z tells which part a vertex belongs to. Unlit, premultiplied alpha (so a glow can add light without covering), no depth writing: cars, people and houses cover it by the normal depth test. No lights, no keywords.
Shader "RealDrive/TaxiMarker"
{
    Properties
    {
        [NoScaleOffset] _PinTex ("Pin", 2D) = "black" {}
        _Colour ("Colour", Color) = (1, 0.78, 0.05, 1)
        _Check ("Light checker field", Color) = (1, 0.78, 0.05, 1)
        _Size ("Box width, length, corner radius, margin", Vector) = (3.8, 9, 0.5, 0.4)
        _HeightL ("Ground on the left: back, middle, front", Vector) = (0, 0, 0, 0)
        _HeightR ("Ground on the right: back, middle, front", Vector) = (0, 0, 0, 0)
        _Vis ("Visible: box, pin and beam, plate; glow (weaker at night)", Vector) = (1, 1, 1, 1)
        _Flash ("White flash", Float) = 0
        _Pin ("Pin: bottom centre (world), height", Vector) = (0, 0, 0, 0)
        _Spot ("Light circle: centre (world), radius", Vector) = (0, 0, 0, 0)
        _Post ("Sign post: foot (world), height", Vector) = (0, 0, 0, 0)
        _PinAspect ("Pin width / height", Float) = 0.67
        _SignFade ("Sign post and circle visible", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+5" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "TaxiMarker"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_PinTex); SAMPLER(sampler_PinTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Colour, _Check;
                float4 _Size, _HeightL, _HeightR, _Vis, _Pin, _Spot, _Post;
                float _Flash, _PinAspect, _SignFade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 uv : TEXCOORD0; float4 plate : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; float4 plate : TEXCOORD1; };

            #define KIND_GROUND 0
            #define KIND_WALL 1
            #define KIND_POST 2
            #define KIND_BEAM 3
            #define KIND_PIN 4
            #define KIND_SPOT 5
            #define KIND_SIGNPOST 6
            #define KIND_PLATE 7

            /// Road height under a point of the box: straight lines between the six measured points, continued outside.
            float Ground(float2 p)
            {
                float z = p.y / (_Size.y * 0.5), x = p.x / _Size.x + 0.5;
                float l = z < 0 ? lerp(_HeightL.y, _HeightL.x, -z) : lerp(_HeightL.y, _HeightL.z, z);
                float r = z < 0 ? lerp(_HeightR.y, _HeightR.x, -z) : lerp(_HeightR.y, _HeightR.z, z);
                return lerp(l, r, x);
            }

            Varyings vert(Attributes v)
            {
                Varyings o; int kind = (int)(v.uv.z + 0.5); float3 w = 0; float3 q = v.positionOS.xyz; o.uv = v.uv; o.plate = v.plate;
                float3 camRight = UNITY_MATRIX_I_V._m00_m10_m20, camUp = UNITY_MATRIX_I_V._m01_m11_m21;
                float2 half2 = _Size.xy * 0.5;
                if (kind == KIND_GROUND) { float2 p = q.xz * (half2 + _Size.w); w = TransformObjectToWorld(float3(p.x, Ground(p), p.y)); o.uv.xy = p; }
                else if (kind == KIND_WALL) { float2 p = q.xz * half2; w = TransformObjectToWorld(float3(p.x, Ground(p), p.y)); w.y += q.y * 1.2; }
                else if (kind == KIND_POST)
                {
                    float2 p = q.xz * half2; w = TransformObjectToWorld(float3(p.x, Ground(p), p.y)); float d = distance(w, _WorldSpaceCameraPos);
                    w.y += q.y * 1.75; w += normalize(float3(camRight.x, 0, camRight.z)) * v.uv.x * max(0.07, d * 0.0012);
                }
                else if (kind == KIND_BEAM)
                {
                    float3 foot = TransformObjectToWorld(float3(0, Ground(0), 0)); w = lerp(foot, _Pin.xyz + camUp * _Pin.w * 0.06, q.y);
                    w += camRight * v.uv.x * _Pin.w * 0.17;
                }
                else if (kind == KIND_PIN) w = _Pin.xyz + camRight * (v.uv.x - 0.5) * _Pin.w * _PinAspect + camUp * v.uv.y * _Pin.w;
                else if (kind == KIND_SPOT) w = _Spot.xyz + float3(q.x, 0, q.z) * _Spot.w;
                else if (kind == KIND_SIGNPOST)
                {
                    float d = distance(_Post.xyz, _WorldSpaceCameraPos);
                    w = _Post.xyz + float3(0, q.y * _Post.w, 0) + normalize(float3(camRight.x, 0, camRight.z)) * v.uv.x * max(0.035, d * 0.0024);
                }
                else w = TransformObjectToWorld(q);
                o.positionCS = TransformWorldToHClip(w);
                return o;
            }

            // ---- shapes
            float RoundBox(float2 p, float2 h, float r) { float2 q = abs(p) - h + r; return length(max(q, 0)) + min(max(q.x, q.y), 0) - r; }
            /// 1 between a and b (metres from the edge), soft over one pixel w.
            half Band(float d, float a, float b, float w) { return saturate((d - a) / w + 0.5) * saturate((b - d) / w + 0.5); }
            half4 Over(half4 under, half3 c, half a) { return half4(under.rgb * (1 - a) + c * a, under.a * (1 - a) + a); }

            half4 Box(float2 p)
            {
                float2 h = _Size.xy * 0.5; float d = RoundBox(p, h, _Size.z); float w = max(fwidth(d), 0.004);
                half glow = _Vis.w, night = lerp(0.5, 1, glow); half3 c = _Colour.rgb; half4 o = 0;
                half inside = saturate(0.5 - d / w);
                // the fill, a little stronger towards the border
                o = Over(o, c * night, inside * (0.30 + 0.16 * saturate(1 + d / 0.9)));
                // three arrows running forward
                float reach = h.y - 1.75; float2 fz = float2(p.y + abs(p.x) * 0.5, p.x); float v = fz.x / 2.2 - _Time.y * 0.55; float vw = max(fwidth(fz.x) / 2.2, 0.004); float f = frac(v);
                half arrow = saturate((f - 0.30) / vw + 0.5) * saturate((0.52 - f) / vw + 0.5) * saturate((0.95 * h.x / 1.9 - abs(p.x)) / max(fwidth(p.x), 0.004) + 0.5) * saturate((reach - abs(p.y)) / 0.6);
                o = Over(o, 1, arrow * 0.8 * lerp(0.8, 1, glow));
                // checker strips at both ends: 2 rows of 8
                float2 half8 = float2(h.x - 0.55, 0.32); float2 cp = float2(p.x, abs(p.y) - (h.y - 0.95)); float2 pw = max(fwidth(p), 0.004);
                half strip = saturate((half8.x - abs(cp.x)) / pw.x + 0.5) * saturate((half8.y - abs(cp.y)) / pw.y + 0.5);
                float2 cell = (cp / half8 * 0.5 + 0.5) * float2(8, 2); float2 cw = pw / half8 * 0.5 * float2(8, 2);
                float2 tri = (abs(frac(cell * 0.5) - 0.5) - 0.25) * 2 / max(cw, 0.001); tri = clamp(tri, -0.5, 0.5) * 2 * saturate(1.5 - cw);
                half check = 0.5 + 0.5 * tri.x * tri.y;
                o = Over(o, lerp(half3(0.012, 0.012, 0.014), _Check.rgb * night, check), strip * 0.98);
                // border: thin dark line, colour, white core, colour, dark edge
                o = Over(o, 0.012, Band(d, -0.33, -0.28, w) * 0.7);
                o = Over(o, lerp(c * night, 1, _Flash), Band(d, -0.21, -0.02, w));
                o = Over(o, lerp(c * night, 1, saturate(lerp(0.75, 1, glow) + _Flash)), Band(d, -0.145, -0.075, w));
                o = Over(o, 0.012, Band(d, -0.03, 0.035, w) * 0.75);
                // light around it
                half light = d > 0 ? saturate(1 - d / _Size.w) : 0; light *= light * (0.45 * glow + 0.8 * _Flash);
                o = Over(o, lerp(c, 1, _Flash * 0.6), light * (1 - o.a));
                return o * (half)_Vis.x;
            }

            half Checker(float2 p, float size) { float2 c = floor(p / size); return fmod(abs(c.x + c.y), 2); }

            /// The plate of the name card and of the sign. Units: plate height = 1. plate = width, 0, 1 for the flag, 0.
            half4 Plate(float2 p, float4 plate)
            {
                float w = max(fwidth(p.y), 0.002); float2 c = float2(plate.x, 1) * 0.5; float d = RoundBox(p - c, c, 0.17); half3 col = _Colour.rgb; half4 o = 0;
                // pointer
                float px = abs(p.x - 0.5), tip = -0.17; float side = (px - (p.y - tip) * 0.85); half pointer = saturate(0.5 - side / w) * step(p.y, 0.05);
                o = Over(o, col, pointer);
                o = Over(o, half3(0.004, 0.006, 0.02), saturate(0.5 - (d - 0.03) / w) * (1 - pointer) * 0.55);
                o = Over(o, col, saturate(0.5 - d / w));
                o = Over(o, lerp(half3(0.0045, 0.011, 0.045), half3(0.013, 0.036, 0.15), saturate(p.y)), saturate(0.5 - (d + 0.05) / w));
                // icon on a round field
                float2 q = p - float2(0.51, 0.5); o = Over(o, col, saturate(0.5 - (length(q) - 0.33) / w)); half3 ink = half3(0.006, 0.012, 0.04);
                if (plate.z < 0.5)
                {
                    float head = length(q - float2(0, 0.10)) - 0.105; float2 b = q - float2(0, -0.20); float body = max(length(b * float2(1, 1.15)) - 0.19, -b.y);
                    o = Over(o, ink, saturate(0.5 - min(head, body) / w));
                }
                else
                {
                    float2 r = q - float2(0.02, 0.04); float flag = max(abs(r.x) - 0.20, abs(r.y) - 0.15); half inFlag = saturate(0.5 - flag / w);
                    o = Over(o, lerp(ink, 1, Checker(r + 4, 0.1)), inFlag); float pole = max(abs(q.x + 0.20) - 0.022, abs(q.y + 0.01) - 0.21); o = Over(o, ink, saturate(0.5 - pole / w));
                }
                return o * (half)_Vis.z;
            }

            half4 frag(Varyings i) : SV_Target
            {
                int kind = (int)(i.uv.z + 0.5); half glow = _Vis.w; half3 c = _Colour.rgb; half4 o = 0;
                if (kind == KIND_GROUND) o = Box(i.uv.xy);
                else if (kind == KIND_WALL) { half a = 1 - i.uv.y; a = a * a * 0.42 * lerp(0.5, 1, glow) + a * a * _Flash * 0.4; o = half4(lerp(c, 1, _Flash) * a, a * 0.75) * (half)_Vis.x; }
                else if (kind == KIND_POST) { half s = saturate(1 - abs(i.uv.x)); half a = s * (1 - i.uv.y) * lerp(0.55, 0.95, glow); o = half4(lerp(c, 1, 0.35 + 0.65 * s * (1 - i.uv.y)) * a, a) * (half)_Vis.x; }
                else if (kind == KIND_BEAM) { half s = saturate(1 - abs(i.uv.x)); half a = s * s * 0.7 * lerp(0.5, 1, glow); o = half4(lerp(c, 1, s * s * 0.5) * a, a * 0.7) * (half)_Vis.y; }
                else if (kind == KIND_PIN) { half4 t = SAMPLE_TEXTURE2D(_PinTex, sampler_PinTex, i.uv.xy); t.rgb *= lerp(0.8, 1, glow); o = half4(t.rgb * t.a, t.a) * (half)_Vis.y; }
                else if (kind == KIND_SPOT)
                {
                    float r = length(i.uv.xy), w = max(fwidth(r), 0.004); o = Over(o, c * lerp(0.62, 1, glow), saturate((0.86 - r) / w + 0.5) * 0.72); o = Over(o, lerp(0.6, 1, glow), Band(r, 0.84, 0.97, w)); o *= (half)(_Vis.z * _SignFade);
                }
                else if (kind == KIND_SIGNPOST) { half s = 1 - abs(i.uv.x); o = half4((0.30 + 0.45 * s) * lerp(0.6, 1, glow).xxx, 1) * saturate(s * 6) * (half)(_Vis.z * _SignFade); }
                else o = Plate(i.uv.xy, i.plate);
                return o;
            }
            ENDHLSL
        }
    }
}