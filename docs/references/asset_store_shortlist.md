# Unity Asset Store shortlist: city, construction, vehicles, people, industry

Researched 2026-12-07 for the Working at Height scene (Quest 2/3/3S, Unity 6000.3, URP 17).
Read-only research: nothing was bought, downloaded or signed into.

## How the facts were gathered

- Facts come from the product data embedded in each assetstore.unity.com product page, fetched
  with a plain HTTP request, plus a few rendered-page checks. Product IDs are the number at the end
  of each URL.
- Download sizes are approximate.
- Prices are in USD as the store showed them on 2026-12-07, before tax or VAT. Where a sale was
  running, both the list price and the sale price are given. Sales end, so check the price again
  before buying.
- **Pipelines** shows what the store's compatibility table says, and for which Unity version the
  publisher tested it. "URP (2022.3)" means the publisher tested URP on 2022.3, not on 6000.3.
  Only two packs list a Unity 6000.3 test (Construction Prop Pack and POLYBOX City Pack). For all
  others, Unity 6.3 / URP 17 support is **not verified**. "Not stated" means the table is empty,
  which does not prove the pack is Built-in only.
- **Rating** is "average (number of ratings / number of written reviews)". The store hides the
  average when there are too few ratings; that is shown as "not enough ratings", not as 0 stars.
- **License**: every pack below is an "Extension Asset" under the **Standard Unity Asset Store
  EULA**. None has a custom license. Each is sold as a Single Entity or Multi Entity seat licence.
- **No listing mentions Meta Quest by name.** "Mobile/VR" below means the listing claims mobile or VR
  suitability in general terms. Every pick still needs a triangle and draw-call check on a Quest 2.
- **Look was judged from the listing text only.** The listing images were not checked, so whether a
  pack actually looks realistic, European or Turkish is **not verified** for any pack, top picks
  included. Look at the screenshots before buying.
- No pack on the store has an Istanbul or Turkish residential look. The closest are generic
  European, Soviet or Eastern European mid-rise sets. Plastered facades and tiled roofs will
  probably need our own CC0 materials either way.

## Recommended picks

| Category | Top pick | Price | Budget alternative | Price |
|---|---|---|---|---|
| 1. Residential buildings | Urban City Buildings Pack | $34.99 | Moduler_Apartment_Buildings | $10.00 |
| 3. Vehicles (cars + lorry) | Gridlock - City Traffic Vehicle Pack | $59.99 | Traffic Cars - Pack #1 | $10.99 |
| 4. Pedestrians | Citizens Pro 2024 | $99.00 | Characters Pack NPC 30 Characters (+ free walk clips) | $13.00 |
| **Total (1 + 3 + 4)** | | **$193.98** | | **$33.99** |

- None of the six packs in this table was on sale on 2026-12-07, so list price equals current price. The
  total excludes tax or VAT.
- **Gridlock**: the listing says "cars and trucks" and gives the truck's triangle count. Whether the
  truck is a box lorry like the one in our scene is **not verified**; check the screenshots. The
  budget alternative, Hobex Traffic Cars Pack #1, explicitly includes a truck with container and
  trailer, and a tractor with trailers.
- **Citizens Pro 2024** is the only people pack found that combines a non-stylised description, a
  walk animation, a walking-path tool, Android support and URP on Unity 6. The listing never calls
  itself realistic; its look is **not verified**.
- **Category 2 (construction)**: Construction Prop Pack (PolySquid, $14.99). It is the only pack in
  this list tested on Unity 6000.3 with URP, and it includes rebar and cement bags.
- **Category 5 (industrial)**: Industrial Building Pack (Budgie Games, $5.99) for the chimneys and
  water tower. Add the Factory/Warehouse Exterior Modular Pack ($39.99) if the halls need to look
  closer than a distant backdrop.
- **Category 6 (street props)**: Road Elements Collection ($15.95).
- No formwork pack was found. Formwork, shuttering boards, props and the open concrete frame itself
  look like code-built work with CC0 materials.

---

## 1. Realistic modular city / apartment buildings

| # | Name / publisher / URL | Price | Pipelines (tested on) | Poly / LOD | Mobile/VR claim | Updated | Rating | Fit / risk |
|---|---|---|---|---|---|---|---|---|
| 1 | **Urban City Buildings Pack** - Chandan kumar singh - [331243](https://assetstore.unity.com/packages/3d/environments/urban/urban-city-buildings-pack-331243) | $34.99 | Built-in + URP (2022.3.19) | 12 buildings, about 1k-12k tris (HQ); LODs drop to 100-1.5k tris; separate low-poly variants | Yes, "PC, console, mobile & VR" | v1.0, 2025-09-25 | not enough ratings (1/1) | Shared trim and tiling materials (plaster, brick) suit draw-call limits. Look not verified. Includes shop signs and flags we would hide. No street props. About 600 MB. |
| 2 | **Moduler_Apartment_Buildings** - A.M.K Studios - [291951](https://assetstore.unity.com/packages/3d/environments/moduler-apartment-buildings-291951) | $10.00 | URP + HDRP (2022.3.20) | Largest building: LOD0 12,977, LOD1 3,793, LOD2 567 tris; 3 LODs | "Optimized for phone and computer" | v1.0, 2024-08-12 | no ratings | Cheap mid-rise modular apartment set with recolourable facades. Unrated and quality unknown. |
| 3 | **USSR City - residential area** - Mixall - [258483](https://assetstore.unity.com/packages/3d/environments/ussr-city-residential-area-258483) | $29.99 | URP only (2020.3.38) | 32-71,100 tris per model (assembled building 37.5k, bicycle 71.1k, birch 40.2k); no LODs listed | Mentions "VR projects" | v1.0, 2023-06-20 | no ratings | Realistic textured Soviet-style blocks with good street clutter (drain pipes, transformers, antennas). Several props are far too heavy for Quest, and textures go up to 4K. About 1.5 GB. |
| 4 | **3D Urban** - TeresaLin0258 - [307819](https://assetstore.unity.com/packages/3d/environments/urban/3d-urban-307819) (sister pack [BuildingPackage_v2 308645](https://assetstore.unity.com/packages/slug/308645), also $25) | $25.00 | Built-in + URP (2022.3.36) | 10 buildings plus 5 houses, 190-8,806 tris; 3 LODs; colliders | Not stated | v1.0, 2025-02-07 | no ratings | Low tri counts with LODs. Each model has its own 2K PBR set (4 maps), which costs more texture memory and draw calls than a shared atlas. Style not verified. |
| 5 | **Low-Poly City Buildings Pack - With LOD & Night Lights Ready** - DGS STUDIO - [344298](https://assetstore.unity.com/packages/3d/environments/urban/low-poly-city-buildings-pack-with-lod-night-lights-ready-344298) | $49.99 | All listed (2021.3.16); ships Built-in, needs material conversion | 81 "European" buildings, 62-544 tris at LOD0; 2 LODs; 9 atlas materials | Says "medium-to-long distance" use | v1.0, 2025-12-16 | no ratings | Very cheap to render, so a good fit for distant neighbourhood fill. Too simple to stand next to the player. |
| 6 | **Modular European Town** - Evgenia - [283720](https://assetstore.unity.com/packages/3d/environments/urban/modular-european-town-283720) | $50.00 | Built-in + URP (2022.3.23) | Max 4,806 polys per mesh; no LODs; 1K textures | Yes, "mobile, desktop, and VR" | v1.1, 2024-09-13 | 5.0 (6/6) | Only rated pack here with a European theme, but it calls itself "lowpoly" and stylised. Likely clashes with a realistic look. |
| 7 | **Soviet Panels - Communist Eastern European Buildings Kit** - PolyGo Studios - [382516](https://assetstore.unity.com/packages/3d/environments/soviet-panels-communist-eastern-european-buildings-kit-382516) | $89.99 | Built-in + URP + HDRP (2022.3.62) | Up to 262k tris per mesh, trees 700k-1.08M; up to 5 LODs; textures up to 4K | Mentions VR projects | v1.0, 2026-06-09 | no ratings | Closest modular facade system (balconies, windows, roofs, electricity poles). Built for PC, so Quest would need heavy LOD and texture cuts. Download about 4.4 GB. |
| F | **FREE: CITY package** - 255 pixel studios - [107224](https://assetstore.unity.com/packages/3d/environments/urban/city-package-107224) | Free | Built-in (2022.3.5) | Not stated | Not stated | v1.0, 2024-04-22 | 5.0 (65/62) | Free and well rated, but the listing gives no content details. Style and poly count not verified, and it would need URP conversion. |

Also seen, lower fit: Modular Urban Buildings URP (Neo Star, $12.99, [207750](https://assetstore.unity.com/packages/3d/environments/urban/modular-urban-buildings-urp-207750), URP 2020.3, about 1,200 tris per piece, floor-stacking editor script, but high-rise style). Modular Apartment Building Package (Hipernt, $14.99, [233604](https://assetstore.unity.com/packages/3d/environments/urban/modular-apartment-building-package-233604), Built-in only, one building is 332.6k tris, too heavy). POLYBOX City Pack ($72.49 on sale from $144.99, [42685](https://assetstore.unity.com/packages/3d/props/exterior/city-pack-42685), URP on 6000.3.2, VR and mobile stated, but modern skyscrapers, wrong look).

## 2. Construction site props

| # | Name / publisher / URL | Price | Pipelines (tested on) | Poly / LOD | Mobile/VR claim | Updated | Rating | Fit / risk |
|---|---|---|---|---|---|---|---|---|
| 1 | **Construction Prop Pack** - PolySquid - [189802](https://assetstore.unity.com/packages/3d/props/industrial/construction-prop-pack-189802) | $14.99 | Built-in + URP (**6000.3.20**) | Not stated; 2K PBR textures | Not stated | v1.3.5, 2026-07-28 | not enough ratings (1/1) | Rebar, cement bags, drywall, planks, pallets, tarp, generator, cones, hard hat, tool crate. Recently updated on our exact Unity version. Poly counts unknown. |
| 2 | **Realistic Construction Site Asset Package** - Aligned Games - [176972](https://assetstore.unity.com/packages/3d/environments/realistic-construction-site-asset-package-176972) | $17.00 | Built-in + URP + HDRP (6000.0.41) | 37 assets, about 500 polys on average; textures 256-2048 | "Great performance" | v1.1, 2025-03-17 | no ratings | Beams, building parts, piles, bricks, planks, tarps, lamps, a bulldozer. Low poly, and tested on Unity 6. |
| 3 | **Game Ready Construction Site Assets** - Connor Wilding - [223623](https://assetstore.unity.com/packages/slug/223623) | $49.99 | Built-in only listed (2019.4.29) | 31 models, each with 1 LOD (cement bag 508/212, concrete foundation pillar 432/180, Jersey barrier 362/234, brick pile 23,328/2,584) | Not stated | v1.0, 2022-06-13 | no ratings | Best documented poly counts: cement bags, barriers, skip, wheelbarrow, buckets, fencing. Needs URP material conversion. Brick pile and rubble are heavy at LOD0. |
| 4 | **Industrial Utility - Construction Props Pack** - ArcTune Studio - [411034](https://assetstore.unity.com/packages/package/411034) | $24.99 | URP (2022.3.62) | 34 prefabs, 3 LODs, but "maximum polygon count: 1.4 M"; 2K-4K textures | Claims "optimized mobile game" use | v1.0.0, 2026-10-27 | no ratings | Cement bags, concrete blocks, mixer, barriers, signboards, hand tools. Check per-prop tris before use; some meshes are clearly heavy. |
| 5 | **Building Under Construction 3D Model** - Alan Mattano - [141520](https://assetstore.unity.com/packages/3d/environments/industrial/building-under-construction-3d-model-141520) | $17.00 | Not stated (Unity 5.6.7) | Concrete parts have 2 LODs; poly count not stated | Not stated | v1.0, 2019-03-22 | not enough ratings (1/1) | The only bare concrete-frame building found, useful as a reference or base for our crossing building. Old, and pipeline unknown. |
| F | **FREE: Concrete Props Pack HDRP/URP/SRP** - Sat Productions - [306471](https://assetstore.unity.com/packages/slug/306471) | Free | Built-in + URP + HDRP (2022.3.29) | 14 models, 2,686 polys total; 2 have LODs; 2K textures | Not stated | v1.1, 2025-02-24 | not enough ratings (1/1) | Concrete slabs, pipes and modular blocks. Light enough for debris and stacked elements. |

Also seen: Assorted Construction Site Props PBR (MNuss, $4.99, [148126](https://assetstore.unity.com/packages/3d/environments/industrial/assorted-construction-site-props-pbr-148126), pipeline not stated, Unity 2018: traffic barrel, cone, barricade, concrete barrier, cable, all with LOD groups). Construction buildings (Kobra, $15, [51332](https://assetstore.unity.com/packages/3d/environments/urban/construction-buildings-51332), 1.5k-2.5k tris per under-construction building, Unity 4.5, very old). Construction - Low Poly (ithappy, $79, stylised, wrong look).

## 3. Vehicles: cars and a lorry

| # | Name / publisher / URL | Price | Pipelines (tested on) | Poly / LOD | Mobile/VR claim | Updated | Rating | Fit / risk |
|---|---|---|---|---|---|---|---|---|
| 1 | **Gridlock - City Traffic Vehicle Pack** - Poly Ninja - [196085](https://assetstore.unity.com/packages/3d/vehicles/gridlock-city-traffic-vehicle-pack-196085) | $59.99 | Not stated (Unity 2019.1, Standard shader) | 7 cars and trucks; 3 LODs, about 1,500 (LOD2) to 4,500 (LOD0) tris, truck LOD0 7,900; 2K PBR; light meshes under 300 tris | Yes, "mobile ready" | v1.0, 2021-06-08 | 5.0 (10/10) | Best rated vehicle pack. Includes clean and rusty variants, and set up for the Gley traffic system. Needs URP material conversion. The listing says only "cars and trucks"; truck type not verified. About 640 MB. |
| 2 | **Traffic Cars - Pack #1** - Hobex Studio - [189672](https://assetstore.unity.com/packages/3d/vehicles/land/traffic-cars-pack-1-189672) | $10.99 | Not stated (Unity 2020.1.8) | Sedan 2,605, van 1,781, tractor 2,821, truck 3,275 tris (with interior); 2 LODs; 1K textures | Not stated | v1.0, 2021-02-18 | no ratings | Eastern European style, closer to Turkish streets than US packs. Truck with container and trailer included. Unrated. |
| 3 | **Low Poly PBR Car Pack** - Ozannnonen - [195797](https://assetstore.unity.com/packages/3d/vehicles/land/low-poly-pbr-car-pack-195797) | $15.00 | URP (2020.3.6), "tested only for URP" | 7 cars, 570-1,300 tris; 1K/2K/4K texture variants | Yes, "mobile and high-end" | v1.0, 2021-06-07 | no ratings | Very light and URP-native. Listing says "7 cars"; no truck or lorry is listed, so it needs a separate lorry. |
| 4 | **Realistic Cars Pack - Mobile Ready** - Artista Studio 3D - [332880](https://assetstore.unity.com/packages/3d/vehicles/land/realistic-cars-pack-mobile-ready-332880) | $30.00 | Built-in (2022.3.58) | 5,315-9,213 polys, no LODs; textures up to 1K | Yes, "optimized for mobile" | v1.0, 2025-09-26 | 5.0 (3/3) | Sedans, hatchbacks and SUVs; "realistic" is in the title only, look not verified. No lorry and no LODs, so too heavy for dense traffic. |
| F | **FREE: UAA - City Props - Vehicles** - Testmobile - [120339](https://assetstore.unity.com/packages/3d/vehicles/land/uaa-city-props-vehicles-120339) | Free | Not stated (Unity 5.6.3) | 204-1,000 tris, 1K atlas; includes truck, trailer rig, bus, van | Implied, traffic and background use | v2.0, 2019-10-02 | 4 (24/17) | Ultra-light distant traffic. "Urban American" look (taxis, US police car); fine only far away. |

Avoid for Quest: Truck low poly (free, [196393](https://assetstore.unity.com/packages/3d/vehicles/land/truck-low-poly-196393), 21,576 tris, no LOD). East EU Truck PBR ([65271](https://assetstore.unity.com/packages/3d/vehicles/east-eu-truck-pbr-65271), about 80k polys, desktop only). Realistic Mobile Car #03 (LOD0 31-37k tris).

## 4. Pedestrians / people

| # | Name / publisher / URL | Price | Pipelines (tested on) | Poly / LOD | Mobile/VR claim | Updated | Rating | Fit / risk |
|---|---|---|---|---|---|---|---|---|
| 1 | **Citizens Pro 2024** - AGLOBEX-Mobile - [143604](https://assetstore.unity.com/packages/3d/characters/citizens-pro-2024-143604) | $99.00 | Built-in + URP + HDRP (6000.0.40) | 121 characters, about 2,600 vertices each; 2K textures; LODs not stated | Android and iOS listed as targets | v2.0, 2025-03-17 | 4 (25/25) | Has Walk, Idle, Talk and Run clips plus a "Walking people" path tool. Includes elderly and summer and winter clothes. Look not verified; the listing does not call it realistic. About |
| 2 | **Advanced People Pack 2** - Alex Lenk - [170756](https://assetstore.unity.com/packages/3d/characters/humanoids/humans/advanced-people-pack-2-170756) | $49.00 | Built-in + URP + HDRP (2022.3.62, 6000.0.61, 6000.2.6) | About 2,000-7,000 tris depending on clothing; mesh combiner | Not stated | v2.8.4.4, 2025-11-04 | 5.0 (82/78) | Most reviewed, tested on Unity 6.2, with a Humanoid rig and modular clothing. The listing does not call it realistic, and the publisher's other packs are stylised, so check the look. **Walk clips not listed**; it says Mixamo-compatible, so we would add our own walk clip. |
| 3 | **Characters Pack NPC 30 Characters** - Rigonix3D - [269627](https://assetstore.unity.com/packages/3d/characters/humanoids/humans/characters-pack-npc-30-characters-269627) | $13.00 | Built-in + URP + HDRP (2021.3.30) | Each of the 30 has high, mid (11,202 tris), low (5,168 tris) and crowd (2,482 tris) meshes; 2K textures | Yes, "mobile games" | v1.0, 2024-01-16 | 5.0 (6/6) | Cheap, apparently realistic, with ready-made low and crowd meshes. **No animations**, and Humanoid rig not stated. Old specular texture workflow. |
| 4 | **City People Mega-Pack** - Denys Almaral - [203329](https://assetstore.unity.com/packages/3d/characters/city-people-mega-pack-203329) (smaller: [City People Lite 303059](https://assetstore.unity.com/packages/3d/characters/city-people-lite-303059), $49, 20 characters) | $99.00 | Built-in + URP (2022.3.62) | 123 characters, about 2,000 tris average, one 256 px palette texture, no LODs | Yes, "mobile, AR/VR, WebGL" | v1.4.0, 2025-12-17 | 5.0 (9/9) | Best on paper for Quest performance, includes 8 construction workers, 30+ basic animations, Humanoid. But "poly-art" stylised, so it fights the realistic look. |
| 5 | **Low Poly Animated People** - polyperfect - [156748](https://assetstore.unity.com/packages/3d/characters/humanoids/low-poly-animated-people-156748) | $15.00 on sale (list $30.00) | Built-in + URP + HDRP (6000.0.36) | 100+ characters, about 500-860 vertices; 85 clips incl. Walking, Walking_Talking, Walking_Mobile_Texting; wander script | Not stated | v3.02, 2025-11-30 | 5.0 (38/38) | Many walk variants and very light, but clearly stylised low-poly. Only for far-away figures. |
| F | **FREE: 100 People - Animated Characters Pack** - MARCIN'S ASSETS - [149966](https://assetstore.unity.com/packages/slug/149966) | Free | Not stated (2019.2) | Low poly, 1 material, 17 clips incl. walk | "Any platform" | v1.1, 2019-09-02 | 4 (13/6) | Free distant crowd filler. Stylised, and it needs URP conversion. |

- **Optional crowd logic:** Mobile Pedestrian System (Gley, [203706](https://assetstore.unity.com/packages/package/203706)), $54.50 on sale (list $109.00), all pipelines (2022.3.62), v1.5.12, 2026-11-11, 5.0 (7/7). This is AI and waypoints, not characters. A 2-3 minute linear scene probably doesn't need it; simple spline walkers are enough.
- **Off-store note:** "Low Poly + Realistic People - Humanoid Animated" is sold on Fab and CGTrader (about $29.99 on CGTrader), not on the Unity Asset Store. Per its listing it has realistic PBR versions at 5,410-6,564 tris, LOD groups, walk and idle clips, URP, and needs Unity 6.2+. These details come from search snippets; the listing was **not opened or verified**. Fab licensing differs from the Asset Store EULA.
- **Walk clips for packs without animation:** any Humanoid walk clip works, for example Mixamo or the store's animation packs. This was not researched further.

## 5. Industrial buildings (distant organised industrial zone)

| # | Name / publisher / URL | Price | Pipelines (tested on) | Poly / LOD | Mobile/VR claim | Updated | Rating | Fit / risk |
|---|---|---|---|---|---|---|---|---|
| 1 | **Industrial Building Pack** - Budgie Games - [180001](https://assetstore.unity.com/packages/3d/environments/industrial/industrial-building-pack-180001) | $5.99 | Not stated (Unity 2020.1.6) | 7 prefabs (4 chimneys incl. a huge one, factory building, large brick building, **water tower**); average 1,661 polys; 2K PBR | Not stated | v1.0, 2020-10-12 | no ratings | Exactly the skyline pieces we need, cheap and light. Needs URP material conversion. Brick look may read more European than Turkish. |
| 2 | **Factory/Warehouse Exterior Modular Pack** - Cybernetic Walrus - [252657](https://assetstore.unity.com/packages/3d/environments/industrial/factory-warehouse-exterior-modular-pack-252657) | $39.99 | Built-in + URP + HDRP (2020.3.32), via included packages | 146 meshes, 2-4,008 tris (average 300); LODs; trim and tiling textures | Yes, "Desktop, VR or Mobile" | v1.0, 2023-06-06 | not enough ratings (1/1) | Best technical fit for factory halls (material reuse, LODs, VR claim). Chimneys and a water tower are not mentioned in the listing. |
| 3 | **Factory buildings** - Savyulia - [303301](https://assetstore.unity.com/packages/3d/environments/industrial/factory-buildings-303301) | $4.99 | URP (2022.3.45); says all pipelines | 1 factory in 2 states (new, broken), 7,776 tris; 2K | "Well optimized" | v1.0, 2024-11-29 | no ratings | Cheap single factory for the backdrop. Low poly; style not verified. |
| 4 | **Warehouse & Factory - Essential Industrial Pack** - Cooking Polygons - [293721](https://assetstore.unity.com/packages/3d/environments/warehouse-factory-essential-industrial-pack-293721) | $14.99 | Built-in + URP + HDRP (6000.0.27) | 366 prefabs, average 1,000 polys, max 17,307; mostly 2K | Not stated | v1.0, 2024-12-04 | 5.0 (7/7) | Well rated and tested on Unity 6. Mostly modular walls, roofs, pipes and props, more for a close-up yard than a distant skyline. |
| 5 | **Low Poly Industrial Environment** - Immortal Factory - [90043](https://assetstore.unity.com/packages/3d/environments/industrial/low-poly-industrial-environment-90043) | $19.99 | Built-in + URP (2020.3.4) | Not stated | Not stated | v1.0, 2021-05-04 | 2 (4/4) | Has a water tower, chimneys and an industrial hall, but low-poly style and poor ratings. |

Avoid for Quest: Industrial Buildings Pack1 (32cm, $21.99, [244322](https://assetstore.unity.com/packages/3d/environments/industrial/industrial-buildings-pack1-244322), 700k tris total, 4K textures, several GB). Industrial Factory by Hivemind ($119.99, [370044](https://assetstore.unity.com/packages/3d/environments/industrial/industrial-factory-factory-warehouse-industrial-factory-modular--370044), HDRP-first, very large download).

## 6. Optional: street props

| # | Name / publisher / URL | Price | Pipelines (tested on) | Poly / LOD | Mobile/VR claim | Updated | Rating | Fit / risk |
|---|---|---|---|---|---|---|---|---|
| 1 | **Road Elements Collection** - Pampel Games - [309252](https://assetstore.unity.com/packages/3d/props/exterior/road-elements-collection-309252) | $15.95 | Built-in + URP + HDRP (2022.3.31) | 90+ meshes, about 450-6,000 polys, LODs about 50% each; textures 256-1K | "Low-poly models" | v1.0, 2025-02-20 | no ratings | Traffic lights, lamps, signs, construction elements, bus stops, bins, benches. "Realistic texture style" with small textures, the best Quest fit here. Sign designs may be non-Turkish. |
| 2 | **Streetlights Collection HQ** - VIS Games - [605](https://assetstore.unity.com/packages/3d/props/exterior/streetlights-collection-hq-605) | $19.95 | Built-in + URP + HDRP (2021.1.16, 6000.0.24) | 10 styles, 370 prefabs, 400-6,000 polys per lamp; LOD groups; 1 draw call per lamp | Not stated | v2.2, 2025-04-16 | no ratings | Tested on Unity 6. Textures are 2K-4K and should be downsized for Quest. |
| 3 | **Street Elements Package** - JahazArt - [140823](https://assetstore.unity.com/packages/3d/environments/urban/street-elements-package-140823) | $35.00 | Not stated (2019.3.15) | 50 items, "low poly", real scale | Not stated | v1.1, 2020-06-26 | not enough ratings (1/1) | Includes 4 high-voltage posts, signs, bins, a dumpster, lamp posts and a hydrant. Older, and pipeline unknown. |
| 4 | **Mega Props: Urban** - ReversedInt - [183728](https://assetstore.unity.com/packages/3d/props/exterior/mega-props-urban-183728) | $10.00 | Built-in + URP + HDRP (2019.4.3) | 65 props, about 200-7,000 tris; 4K atlases | Not stated | v1.0, 2020-12-02 | not enough ratings (2/2) | Good quality, but New York styling and 4K atlases; downsize before use. |
| 5 | **City Prop Collection** - Kobra Game Studios - [50426](https://assetstore.unity.com/packages/slug/50426) | $10.00 | Not stated (Unity 4.5.3) | 100-700 tris | Not stated | v1.0, 2017-04-11 | not enough ratings (1/0) | Cheap power poles, a grid tower, power boxes and street lamps. Very old, so expect shader rework. |

Not a fit: US Street Props (VIS Games, $9.95, US look).

## Delisted or unavailable (checked on 2026-12-07)

These came up in searches but the store says they are deprecated or not purchasable:
Flatbed trucks (2 LODs) [311344], Thera - Modular Cycladic Greece Town Kit [290333],
Big City Traffic Cars Pack - Mobile Ready [312174], City Traffic Cars Pack - Mobile Ready [305508],
Low-poly vehicle pack [261193], Characters_Realistic Style [274835], Urban Props Package [33393].

## Not verified

- Unity 6000.3 / URP 17 compatibility for every pack except Construction Prop Pack and City Pack.
  Most were tested only on 2020.3-2022.3. Built-in-only or "not stated" packs need material
  conversion (Edit > Rendering > Materials > Convert).
- Visual style (realistic vs stylised, European vs US) for every pack. The listing images were not
  viewed.
- Whether Gridlock's truck is a box lorry.
- Real triangle and draw-call cost on Quest 2. Published tri counts are per mesh, and textures
  of 2K-4K will need downsizing (ASTC, max 1K for most distant assets).
- Quest suitability: no listing names Meta Quest.
- Prices are as of 2026-12-07 in USD, before tax or VAT. Sales (polyperfect, Gley, POLYBOX) can end.
