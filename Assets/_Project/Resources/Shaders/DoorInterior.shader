// PROMPT_46: the inside of a car seen through an open door, one material for all cars.
// The mesh lies on the car's side; each pixel casts the view ray into a small virtual cabin (walls, floor, seat bench), so it has depth without opening the body.
// Mesh data (car space): uv0 = door rear/front z, uv1 = door bottom/top y, uv2 = (half width, side), uv3 = (1, window sill height) for the inner trim of the door (its uv0 is relative to the hinge), 2 = the outside window glass.
Shader "RealDrive/DoorInterior"
{
    Properties { _Unused ("Unused", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float _Unused;
            CBUFFER_END

            struct A { float4 pos : POSITION; float2 z : TEXCOORD0; float2 y : TEXCOORD1; float2 half_side : TEXCOORD2; float2 flags : TEXCOORD3; };
            struct V { float4 cs : SV_POSITION; float3 p : TEXCOORD0; float3 cam : TEXCOORD1; float4 box : TEXCOORD2; float4 half_side_flag : TEXCOORD3; };

            V vert(A i)
            {
                V o;
                o.cs = TransformObjectToHClip(i.pos.xyz);
                o.p = i.pos.xyz;
                o.cam = TransformWorldToObject(GetCameraPositionWS());
                o.box = float4(i.z, i.y);
                o.half_side_flag = float4(i.half_side, i.flags);
                return o;
            }

            // sRGB 0..255 to the working space
            float3 C(float r, float g, float b) { float3 c = float3(r, g, b) / 255.0; return SRGBToLinear(c); }

            // entry distance into a box, or a large number
            float Box(float3 o, float3 inv, float3 lo, float3 hi, out int axis)
            {
                float3 a = (lo - o) * inv, b = (hi - o) * inv;
                float3 n = min(a, b), f = max(a, b);
                float tin = max(n.x, max(n.y, n.z)), tout = min(f.x, min(f.y, f.z));
                axis = n.x >= n.y && n.x >= n.z ? 0 : (n.y >= n.z ? 1 : 2);
                return tin < tout && tin > 0.001 ? tin : 1e5;
            }

            half4 frag(V i) : SV_Target
            {
                float z0 = i.box.x, z1 = i.box.y, y0 = i.box.z, y1 = i.box.w, halfW = i.half_side_flag.x, side = i.half_side_flag.y;
                if (i.half_side_flag.z > 1.5)
                    return half4(frac((i.p.z + i.p.y * 1.3) * 1.7) < 0.22 ? C(70, 88, 108) : C(36, 48, 64), 1);
                if (i.half_side_flag.z > 0.5)
                {
                    // inner face of the door: window above the sill line (dark glass with a sky streak), trim and arm rest below
                    float sill = i.half_side_flag.w;
                    float inset = min(min(i.p.z - z0, z1 - i.p.z) - 0.07, min(i.p.y - sill - 0.02, y1 - 0.075 - i.p.y));
                    if (inset > 0) return half4(frac((i.p.z + i.p.y * 1.3) * 1.7) < 0.22 ? C(70, 88, 108) : C(36, 48, 64), 1);
                    if (inset > -0.015) return half4(C(30, 30, 33), 1);
                    float h = (i.p.y - y0) / max(0.01, sill - y0);
                    return half4(h > 0.55 && h < 0.72 ? C(72, 66, 58) : (h > 0.92 ? C(62, 62, 66) : C(50, 49, 49)), 1);
                }
                // door jamb: a frame just inside the outline
                float edge = min(min(i.p.z - z0, z1 - i.p.z), min(i.p.y - y0, y1 - i.p.y));
                if (edge < 0.05) return half4(edge < 0.012 ? C(36, 36, 39) : C(66, 66, 70), 1);

                // u = outwards from the car's middle
                float3 o = float3(side * i.p.x, i.p.y, i.p.z);
                float3 d = normalize(float3(side * (i.p.x - i.cam.x), i.p.y - i.cam.y, i.p.z - i.cam.z));
                d = float3(abs(d.x) < 1e-4 ? 1e-4 : d.x, abs(d.y) < 1e-4 ? 1e-4 : d.y, abs(d.z) < 1e-4 ? 1e-4 : d.z);
                float3 inv = 1.0 / d;

                float3 lo = float3(halfW - 0.85, y0 + 0.02, z0 - 0.12), hi = float3(halfW + 0.2, y1 + 0.05, z1 + 0.14);
                float3 t3 = max((lo - o) * inv, (hi - o) * inv);
                float t = min(t3.x, min(t3.y, t3.z));
                float3 col = t == t3.x ? C(44, 44, 47) : (t == t3.y ? (d.y < 0 ? C(40, 39, 39) : C(54, 52, 51)) : C(50, 49, 51));

                int axis;
                float seatTop = y0 + min(0.27, (y1 - y0) * 0.3);
                float cushion = Box(o, inv, float3(halfW - 0.8, y0 + 0.02, z0 + 0.02), float3(halfW - 0.17, seatTop, z0 + 0.62), axis);
                if (cushion < t) { t = cushion; col = axis == 1 ? C(86, 76, 63) : (axis == 0 ? C(66, 58, 49) : C(54, 48, 42)); }
                float back = Box(o, inv, float3(halfW - 0.8, seatTop - 0.02, z0 - 0.06), float3(halfW - 0.19, min(y1 - 0.14, y0 + 0.78), z0 + 0.17), axis);
                if (back < t) { t = back; col = axis == 2 ? C(78, 69, 58) : (axis == 0 ? C(62, 55, 47) : C(92, 82, 68)); }
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
