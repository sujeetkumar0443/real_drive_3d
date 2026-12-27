// EDITOR-ONLY helper used by the Phase 06 builder to find where the sun/moon is painted in a cubemap.
// Pass 0 renders the cube as a lat-long image (u = longitude from +Z towards +X, v = latitude); pass 1 samples one direction.
Shader "Hidden/RealDrive/SkyProbe"
{
    Properties { _Cube ("Cube", Cube) = "grey" {} _Dir ("Direction", Vector) = (0,0,1,0) }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            samplerCUBE _Cube;
            float4 _Dir;
            float4 frag(v2f_img i) : SV_Target
            {
                float lon = i.uv.x * 6.28318530718;
                float lat = (i.uv.y - 0.5) * 3.14159265359;
                float3 d = float3(cos(lat) * sin(lon), sin(lat), cos(lat) * cos(lon));
                return texCUBElod(_Cube, float4(d, 0));
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            samplerCUBE _Cube;
            float4 _Dir;
            float4 frag(v2f_img i) : SV_Target { return texCUBElod(_Cube, float4(normalize(_Dir.xyz), 0)); }
            ENDCG
        }
    }
}
