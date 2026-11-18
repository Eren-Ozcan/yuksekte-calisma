#ifndef WAH_VERTIGO_INCLUDED
#define WAH_VERTIGO_INCLUDED
// _VERTEX_WIND_SOFT: the same vertex wind at a tenth of the amplitude (indoor draft on the bedroom curtains). It turns
// on the _VERTEX_WIND code paths of the passes, so they only test _VERTEX_WIND.
#if defined(_VERTEX_WIND_SOFT) && !defined(_VERTEX_WIND)
    #define _VERTEX_WIND 1
    #define WAH_WIND_SCALE 0.1
#else
    #define WAH_WIND_SCALE 1.0
#endif
// Vertigo effect (DESIGN 12.6): world positions below the slab plane (y < 0) are stretched downward by the global
// _VertigoScale (1 = off). Set by VertigoEffect at run time; never set while baking, so lightmaps stay unstretched.
float _VertigoScale;
// Lightning (DESIGN 9: a brief global flash): added light as a multiple of the surface albedo, set by SceneEffects.
// The scene's light is baked, so changing a light's intensity would not reach static surfaces; this does.
float _LightningFlash;

// Where the stretch applies: xy = centre in world x, z (under the plank), z = radius of the full stretch, w = radius
// where it has faded out. Buildings farther away keep their shape, so looking around does not show them growing and
// shrinking (user feedback 2026-12-07). w <= 0 (never set): everywhere.
float4 _VertigoArea;

// The other vertigo variants (package 8; VertigoEffect sets all of them, 0 = off):
// _VertigoDrop: metres everything below -0.3 m moves straight down (Drop). The top slab's underside (-0.25) stays,
//   so the columns and walls under it lengthen instead of tearing away from it.
// _VertigoEye: xz = centre of the dolly widening (the trainee), w = slab height above the street.
// _VertigoWiden: extra horizontal scale about _VertigoEye.xz at street depth, growing linearly from 0 at the slab
//   (DollyZoom, with a matching _VertigoScale): every vertical line stays straight, the street keeps its angular size.
float _VertigoDrop;
float _VertigoWiden;
float4 _VertigoEye;

float3 VertigoStretch(float3 positionWS)
{
    if (positionWS.y >= 0.0) return positionWS;
    float k = 1.0;
    if (_VertigoArea.w > 0.0)
        k = 1.0 - smoothstep(_VertigoArea.z, _VertigoArea.w, distance(positionWS.xz, _VertigoArea.xy));
    float s = 1.0 + (max(_VertigoScale, 1.0) - 1.0) * k;
    float depth = _VertigoEye.w > 0.0 ? saturate(-positionWS.y / _VertigoEye.w) : 0.0;
    float3 p = positionWS;
    p.y = positionWS.y * s - _VertigoDrop * k * saturate((-positionWS.y - 0.3) / 0.2);
    p.xz = _VertigoEye.xz + (positionWS.xz - _VertigoEye.xz) * (1.0 + _VertigoWiden * k * depth);
    return p;
}

// Cheap vertex wind for cloth strips (plastic sheet, tarp, hazard tape loose end; DESIGN 14). The mesh's vertex colour
// red is the weight: 0 at the tie or snag, 1 at the free end. A few summed sines, phase-shifted by world position so
// neighbouring strips do not move in step. The wind comes from behind the trainee (+z). Material keyword _VERTEX_WIND.
// _WindGust (global, 0 calm .. 1 gust; unset = 0) strengthens it.
float _WindGust;

float3 WindSway(float3 positionWS, float weight)
{
    float t = _Time.y;
    float phase = dot(positionWS.xz, float2(0.9, 0.7));
    float flutter = sin(t * 5.3 + phase * 3.0) * 0.55 + sin(t * 9.7 + phase * 5.0) * 0.3 + sin(t * 2.1 + phase) * 0.5;
    float amplitude = weight * (0.06 + 0.08 * saturate(_WindGust)) * WAH_WIND_SCALE;
    positionWS.x += flutter * amplitude;
    positionWS.z += (0.6 + 0.4 * sin(t * 3.1 + phase * 2.0)) * amplitude;
    positionWS.y += sin(t * 7.0 + phase * 4.0) * amplitude * 0.4;
    return positionWS;
}
#endif
