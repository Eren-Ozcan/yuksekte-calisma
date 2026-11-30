# How the Kiri '10 reference car is built (Sketchfab Model Inspector, 2026-12-18)

Looked at in the Sketchfab embed viewer's Model Inspector (no download, no login): wireframe, base colour, bump map,
AO map and matcap channels of DanielZhabotinsky's Kiri '10 (CC-BY, 13,035 triangles). Study only; nothing was
downloaded and nothing of it is used in the project.

## What carries the look

1. **The body shape is all geometry, shaded with smooth normals.** The matcap shows clean, continuous curvature on
   the bonnet, wings, doors and roof, with crisp breaks only at character lines and shut lines. There is no normal
   map on the paint: the bump channel shows detail only on the tyre sidewall lettering and tread and the grille mesh.
2. **Adaptive triangle density.** The mesh is triangulated and looks decimated from a smoother model: dense where the
   surface curves or the silhouette turns (nose, lamp housings, wheel arches, A-pillar, roof edge, mirror), long thin
   triangles over flat panels (doors, roof centre). Flat areas cost almost nothing.
3. **Shut lines are real geometry.** Door, bonnet and boot gaps are narrow grooves (double edge loops), so they catch
   light and shadow without a texture.
4. **Textures only where geometry would be wasted.** Base colour is one flat paint colour on the whole body. Texture
   detail is limited to the headlamp and tail-lamp internals, the grille mesh, the plates, the tyre sidewall and the
   rim. The AO map is white on the body; dark only in the wells, grille and glass surround.
5. **An interior is modelled** (seats, dashboard, door cards) and seen through tinted glass.
6. **Wheels are dense** (many rings on tyre and rim) because the round silhouette shows at every angle.
7. **Reflections do the rest.** In the viewer the paint and glass reflect a PBR environment; that is where most of
   the "real car" read comes from. Our scene now has the vehicle reflection shader
   (`Assets/Shaders/SimpleLitVertigoVehicle.shader`) for the same role.

## What this means for our game mesh (from the v11 blueprint high-poly)

- Get the shape from geometry: decimate the subdivided v11 body adaptively (keep triangles where curvature and
  silhouette need them), then transfer the high-poly's smooth normals onto the low-poly (Data Transfer, custom split
  normals), with sharp splits only at character lines and shut lines. A normal map is optional, not the main tool.
- Keep the shut-line grooves as geometry where the budget allows; otherwise a thin dark texture line.
- Spend texture on lamps, grille, plates, wheels and the interior seen through the glass; paint stays a flat colour
  per variant (smoothness in alpha as in v7).
- Budget is the hard limit: the Kiri is 13k; our near car is about 4k and the site has little headroom
  (`docs/PROGRESS.md`, RenderCost). Compare a 4k and a 6k version before deciding.
