// PROMPT_56: night light of the city without real lights. All values are globals; without World_MegaCity they are zero.
//  * lamp map: every street lamp baked from above (R = lamps that stand on the ground, G = lamps on the raised road), world x/z -> uv by _RDLampRect. Set by CityNightLighting.
//  * headlight beam of the player's car: a shaped beam instead of a spot light, so it can never lose its light slot on a large road piece. Set by PlayerHeadlightBeam.
#ifndef REALDRIVE_CITY_NIGHT_INCLUDED
#define REALDRIVE_CITY_NIGHT_INCLUDED

TEXTURE2D(_RDLampMap); SAMPLER(sampler_RDLampMap);
float4 _RDLampRect;      // min x, min z, 1 / size x, 1 / size z
half4 _RDLampColour;     // rgb * strength
float4 _RDBeamPos;       // between the headlights; w = strength (0 = off)
float4 _RDBeamFwd, _RDBeamUp;
half4 _RDBeamColour;     // w = reach in metres

half3 RDLampLight(float3 ws, half3 n)
{
    half2 m = SAMPLE_TEXTURE2D_LOD(_RDLampMap, sampler_RDLampMap, (ws.xz - _RDLampRect.xy) * _RDLampRect.zw, 0).rg;
    half low = saturate(1.0h - (half)(ws.y - 1.5) / 7.0h);                                                   // ground lamps: gone 8.5 m up, so the flyover and the towers get only a glow at the base
    half deck = (half)(smoothstep(1.0, 2.5, ws.y) * saturate(1.0 - (ws.y - 11.0) / 7.0));                     // flyover lamps: nothing on the road below
    return _RDLampColour.rgb * ((m.r * low * low + m.g * deck) * saturate(n.y * 0.5h + 0.5h));
}

half3 RDHeadlightBeam(float3 ws, half3 n)
{
    float3 rel = ws - _RDBeamPos.xyz;
    float z = dot(rel, _RDBeamFwd.xyz), h = dot(rel, _RDBeamUp.xyz), x = abs(dot(rel, cross(_RDBeamUp.xyz, _RDBeamFwd.xyz)));
    float reach = _RDBeamColour.w;
    float ahead = smoothstep(-0.5, 3.5, z) * (1.0 - smoothstep(reach * 0.55, reach * 1.25, z));               // clear to about 40 m, then a soft end
    float side = 1.0 - smoothstep(0.30, 0.85, x / (z + 3.5));                                                 // soft edges
    float dip = 1.0 - smoothstep(0.03, 0.22, (h - 0.2) / (z + 4.0));                                          // dipped beam: walls are lit low, the deck of a flyover ahead is not
    float below = saturate((h + 5.5) / 2.0);                                                                  // and nothing on the road under the flyover
    half face = saturate(saturate(n.y) * 0.95h + saturate(-dot(n, (half3)_RDBeamFwd.xyz)) * 0.8h);
    return _RDBeamColour.rgb * ((half)(ahead * side * dip * below) * (half)_RDBeamPos.w * face / (half)(1.0 + max(z, 0.0) * 0.012));
}

// Light that is multiplied with the albedo and added before the fog.
half3 RDCityNightLight(float3 ws, half3 n, half night)
{
    half3 l = half3(0, 0, 0);
    if (night > 0.001h) l = RDLampLight(ws, n) * night;
    if (_RDBeamPos.w > 0.001) l += RDHeadlightBeam(ws, n);
    return l;
}

// The minimap camera (the only orthographic one) gets the same light at every hour, no fog.
bool RDIsMinimap() { return unity_OrthoParams.w > 0.5; }
half3 RDMinimapColour(half3 albedo, half3 n) { return albedo * (half3(1.35, 1.35, 1.4) * (0.4h + 0.6h * saturate(n.y))); }

// Dithered fade of a whole cell near its cull distance: CityLod writes 0 (solid) .. 255 (gone) into the renderer's user value.
void RDFadeClip(float2 pixel, uint user)
{
    float gone = (user & 255u) / 255.0;
    float noise = frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715))));
    clip(noise - gone + 0.0001 + step(gone, 0.0));
}
#endif
