# Vehicle models: ready-made sources for the street traffic (2026-12-18)

Read-only research for the street below the plank (Quest 2, Unity 6000.3.25f1, URP). Nothing was
downloaded as an asset, bought, imported or signed into. Product pages and their preview images
were fetched over plain HTTP and looked at; Sketchfab data comes from its public API
(`api.sketchfab.com/v3/search` and `/v3/models/<uid>`).

Builds on, and does not repeat: `C:\Projects\turkey-street-references\vehicles\TECHNIQUES.md`
(section E, CC0 list) and `docs/references/asset_store_shortlist.md` (section 3, vehicles).

## How to read this

- **Fact** columns (licence, tris, materials, price, Unity version) come from the cited page or API
  on 2026-12-18. **Look** is my judgement from the listing screenshots and Sketchfab thumbnails; it is
  marked as judgement.
- **Tris**: Unity Asset Store numbers are what the listing or its wireframe screenshots state.
  Sketchfab numbers are the API `faceCount`, which the model page shows as "Triangles".
- **Separate wheels**: "yes (stated)" means the listing says so; "yes (inferred)" means the
  wireframe screenshots show bodies without wheels; "unknown" means nothing on the page settles it.
  Pivot placement at the axle is **not verified for any source**; it needs a look after download.
- Asset Store licence: every Asset Store pack is under the Standard Unity Asset Store EULA (see the
  earlier shortlist); compiled use in a delivered app is the normal case. The risk flagged below is
  **brand / trade dress** of replica bodies, which the EULA does not clear.
- Target from the task: near mesh about 3-8k tris per car, a far LOD, wheels separate, few
  materials (one atlas preferred), realistic or "realistic low-poly", not toy or cartoon.

## Tier 1: free CC0

| Name / URL | Kinds covered | Licence | Tris | Separate wheels | Materials / textures | Price | Look (judgement, from screenshots) |
|---|---|---|---|---|---|---|---|
| Kenney Car Kit, https://kenney.nl/assets/car-kit | sedan, hatchback-ish, taxi, delivery van, box truck, police, ambulance, tractors, karts (45 assets) | CC0 (page: "CC0 License") | not stated | yes (inferred: loose wheels shown in the preview) | not stated (Kenney kits use a small colour atlas) | free | Toy style: rounded chunky bodies, oversized wheels. Fails "not toy". The only free family that covers all five kinds. |
| Quaternius Cars Pack, https://quaternius.com/packs/cars.html | sedan, hatchback/wagon, taxi, sports, SUV, police (8 models) | CC0 (page) | not stated | unknown | flat colours, untextured (seen) | free | Faceted flat-shaded low poly with believable proportions. Reads as a car at 30-40 m, looks like a paper model up close. No van, no box truck in this pack. |
| Quaternius Truck and Pickup on Poly Pizza, https://poly.pizza/m/cXw6oiFtZ8 , https://poly.pizza/m/qn4grQgHm8 | box truck, pickup | CC0 1.0 (Poly Pizza) | not stated | unknown | flat colours | free | Same faceted style as the cars pack; the truck is a box/delivery truck. |
| Kay Lousberg Car Hatchback / Taxi on Poly Pizza, https://poly.pizza/m/BG0KAhmGDt , https://poly.pizza/m/u5PhZQ35XG | hatchback, taxi | CC0 1.0 | not stated | unknown | flat colours | free | Cartoon. |
| Poly Haven | none | CC0 | - | - | - | free | Re-checked via `api.polyhaven.com/assets?type=models`: no vehicle category; the only car is still the tarp-covered car. |
| Sketchfab, CC0 filter | none usable | CC0 | - | - | - | free | API search with `license=cc0` for car / vehicle / truck / van / taxi returned museum scans, karts and 1:24 printable cars; no usable traffic car. |
| OpenGameArt, https://opengameart.org/art-search-advanced?keys=car | mixed | varies per item | - | - | - | free | One search, top results by downloads: Kenney Car Kit, "Cartoon Vehicles Pack", "PSX Style Cars", "Low poly cars". All stylised or PS1-style; licences not checked per item. |

**Can a free CC0 family cover all five kinds?** Yes, but only in toy or faceted style: Kenney covers
all five, Quaternius (cars pack plus the Poly Pizza truck) covers four, with no light van. Neither
passes the "realistic, not toy" requirement, so neither fixes the user's complaint. At most
Quaternius could serve as very far filler (40 m+), which our current models already do.

## Tier 2: Sketchfab CC-BY (downloadable, attribution required)

Searched with the public API (`downloadable=true&license=by&max_face_count=30000-40000`) for about 40
queries (low poly car/sedan/taxi/van/truck, box truck, delivery van, doblo, kangoo, logan, egea,
taxi, generic sedan, and so on), then ranked by likes and checked thumbnails and model details.

### The one coherent family: DanielZhabotinsky "Low poly model" series

About 120 downloadable vehicles by one author, all fictional names with generic designs. The licence
is CC Attribution, and every description I read adds the author's own statement: "I unconditionally
give you permission to use this model at your discretion, modify it or implement it into a digital
product." No NoAI tag on the models below (API tags checked).

| Model / URL | Kind | Tris | Materials / textures (API) | Look (judgement) |
|---|---|---|---|---|
| Kiri '10, https://sketchfab.com/3d-models/kiri-10-low-poly-model-7fd6e15785fa4aa9bfd6e31eb7c97ba6 | compact sedan ("generic economy class sedan, asian design", updated 2025-03-21) | 13,035 | 8 / 20 | Best match for a Turkish compact sedan in any tier: Accent/Rio-class shape, clean PBR paint, no badge visible. Taxi by repaint and roof sign. |
| Ace '11, https://sketchfab.com/3d-models/none-055ff8a21b8d4d279debca089e2fafcd | hatchback (late 2000s city hatch) | 18,442 | 8 / 20 | Realistic, Aveo-like; reads as an ordinary car. |
| Urban '10, https://sketchfab.com/3d-models/none-2866efdfa943484391ef8313768e074d | compact SUV ("european urban design") | 16,577 | 8 / 20 | Duster-like; plausible on a Turkish street. |
| Milano '95, https://sketchfab.com/3d-models/none-122a22d210234596ad23623588d0d166 | 1990s Italian hatchback | 18,064 | 8 / 20 | Punto/Bravo-era; good as an older parked car. |
| Compact '07, https://sketchfab.com/3d-models/none-25c6874d173a4f6ca63e150bbd505686 | micro car | 15,081 | 8 / 20 | Very close to a Smart Fortwo silhouette; skip or use once. |
| Tozzo '98, https://sketchfab.com/3d-models/none-d43bb748da364af2b3f0a9348365f0fb | sedan (Japanese, late 1990s) | 17,928 | 8 / 20 | Realistic; a little sporty. |
| LCT 3000 '95, https://sketchfab.com/3d-models/lct-3000-95-low-poly-model-663a0953c038434a918cb85725c88ffa | box truck ("generic Japanese-made small-cabin truck", 3-ton cargo box) | 18,947 | 8 / 20 | Exactly the box truck we need; realistic. |
| LCT 3000 '07, https://sketchfab.com/3d-models/lct-3000-07-low-poly-model-3be03b6a43aa41898c9ca806b8787052 | box truck, newer cab | 15,846 | 8 / 19 | Same, newer cab. |
| French delivery van, https://sketchfab.com/3d-models/none-a350a422d200485ea57778dc42139edc | van (1950s-60s French style) | 6,963 | 9 / 11 | Realistic but a period vehicle; not a modern light van. |
| Shvan '92, https://sketchfab.com/3d-models/none-09d718c9cf72401b8534d265a06a803f | full-size American van | 23,045 | 8 / 20 | American, wrong for the street. |

- **Separate wheels: unknown** for all of them. The descriptions mention "new wheels" and "rims" but
  never say separate objects. Downloading needs a Sketchfab login (user step).
- **Budget gap (fact plus my estimate):** 13-19k tris, 8 materials and about 20 textures per car is
  2-4x our near budget and 8 draw calls per car. Each would need a Blender pass: decimate the body to
  about 5-6k tris, bake the 8 materials into one 1024 albedo+smoothness atlas, make a LOD1 of about
  1.5k, and split or re-pivot the wheels if they are merged. Our Blender scripts already do bakes and
  LODs, so this is repeatable work, but it is per car (my estimate: half a day each to get right).
- **Kinds:** sedan, hatchback, box truck yes; taxi by repaint; **no modern light van** (Doblo /
  Connect class) in the series.
- **Attribution text** must ship with the app (credits screen or licence file): model name, author,
  CC BY 4.0 link, and "modified" if decimated.

### Other CC-BY singles seen (not a family)

| Name / URL | Kind | Licence | Tris | Separate wheels | Mat / tex | Look (judgement) and flags |
|---|---|---|---|---|---|---|
| Lowpoly Sedan & Wagon (Han66st), https://sketchfab.com/3d-models/none-e11a46478c674b279fe9d299b2125c30 | sedan + estate (one file) | CC BY | 7,798 (both) | unknown | 14 / 0 | Flat colours, believable 1990s Corolla E100 shape. Description: "based on Toyota Corolla" (brand-inspired body). |
| Lowpoly Generic SUV (mk2design), https://sketchfab.com/3d-models/none-edc994ad28ed438cb365c0e0389ac177 | SUV | CC BY | 8,024 | unknown | 5 / 5 | Realistic, but the thumbnail shows a BMW-style kidney grille despite "Generic"; brand flag. |
| European Delivery Van (evan.hiltz), https://sketchfab.com/3d-models/none-0b2f1ad95a79419f9a092420024d329c | van | CC BY | 21,317 | unknown | 5 / 20 | Realistic, "styled after a late 1970s Mercedes TN van"; period vehicle. |
| Dacia Logan Low Poly (solid3ddd), https://sketchfab.com/3d-models/none-aedc2d2f43fb40639d17b77f3f5c8d47 | sedan | CC BY | 21,899 | unknown | 3 / 8 | Realistic Logan II with the Dacia badge visible in the thumbnail; brand flag; heavy. |
| Low-Poly Sedan car / Small car (scailman), https://sketchfab.com/3d-models/none-aeb2699532b4402e8b75ec8888b800b9 | sedan, small car | CC BY | 6,348 / 7,292 | yes (stated) | 12 / 0 | Boxy, toy-like proportions. |
| low-poly Cars (MaX3Dd), https://sketchfab.com/3d-models/none-a6052152abde4da1bb103f09eb1b8b7c | 4 1980s US cars | CC BY | 4,636 | unknown | 1 / 2 | Textured, realistic-ish, wrong era and region. **Tagged NoAI.** |

## Tier 3: paid Unity Asset Store

Project Unity: 6000.3.25f1 (`ProjectSettings/ProjectVersion.txt`). "Tested on" is the store's
`supportedUnityVersions`.

| Name / publisher / URL | Kinds covered | Tris (stated) | Separate wheels | Materials / textures | Price | Tested on | Look (judgement, from screenshots) |
|---|---|---|---|---|---|---|---|
| **Gridlock - City Traffic Vehicle Pack** / Poly Ninja, https://assetstore.unity.com/packages/3d/vehicles/gridlock-city-traffic-vehicle-pack-196085 | hatchback, small sedan, large sedan, sports coupe, large SUV, large panel van, box truck (7) | 3 LODs, about 4,500 (LOD0) to 1,500 (LOD2); truck LOD0 7,900 per listing (wireframe shot shows 6,427); lights mesh under 300; wheels under 300 | yes (inferred: wireframe shots show bodies without wheels, and wheels are listed separately) | 3 materials per vehicle (body, other, lights); 2048 albedo, metallic-smoothness, normal, emission; clean and rusty sets; atlased non-overlapping UVs | $59.99 | 2019.1.0, Standard shader (URP conversion needed) | **Best look found in any tier:** convincing realistic low poly with good paint, glass and lamps. But every body is a real car: VW ID.3, Dacia Logan III (2021, the Renault Taliant sold in Turkey), Tesla Model S, BMW M4, Toyota Land Cruiser Prado, Ford Transit, Scania-type box truck. **The Dacia emblem is clearly modelled/textured on the grille** (front shot zoomed), and the BMW kidney grille is unmistakable. No taxi (repaint the Logan); the van is full-size, not a light van. |
| Traffic Cars - Pack #1 / Hobex Studio, https://assetstore.unity.com/packages/3d/vehicles/land/traffic-cars-pack-1-189672 | 1970s-80s sedan, minibus van, cab-over truck with tarp box and trailer, tractor with trailer | per the earlier shortlist: sedan 2,605, van 1,781, truck 3,275, 2 LODs, 1K textures | unknown | not re-checked | $10.99 | 2020.1.8 | Realistic but **Soviet-era**: Lada 2107 sedans, UAZ-452 vans, IFA W50-style trucks, Zetor-style tractors. This contradicts the earlier shortlist's "closer to Turkish streets": it reads as 1980s Eastern Bloc, not a modern Turkish street. Recognisable real models. |
| TFS Traffic Cars Pack #01, https://assetstore.unity.com/packages/3d/vehicles/tfs-traffic-cars-pack-01-290136 | sedan, taxi, police (one body) | 13.5k (car), 14.3k (taxi, police) | unknown | not stated | $8.50 | 2022.3.62 ("compatible with Unity 2022 and 6000, all pipelines" per listing) | Realistic low poly of a **Tofaş Şahin**, with a Turkish "POLİS" livery. Very local, but a recognisable branded body, police insignia, an old car (production ended about 2002), and twice our triangle budget. One or two parked as local colour at most. |
| Stylized City Retro Cars / (publisher not read), https://assetstore.unity.com/packages/3d/vehicles/land/stylized-city-retro-cars-12-vehicles-with-opening-doors-425396 | sedan, taxi, van, box truck, bus and more (12) | Lite cars about 4,000 avg LOD0; box truck Lite 3,588; 3 LODs | yes (stated: body and 4 wheels per Lite car; wheel spin script) | flat-colour URP Lit materials, no textures | $29.99 | 6000.3.0 | Clearly stylised 80s/90s American flat colour. Wrong look, but its structure (Lite traffic versions, 3 LODs, separate wheels, pivot rules) is the technical model we want. |
| Polygon Cars Pack, https://assetstore.unity.com/packages/3d/vehicles/land/polygon-cars-pack-423738 | coupe, sedan, hatchback, SUV, pickup, van (6) | 5,916-7,932, no LODs | yes (stated: body + 4 wheels) | 29 flat-colour materials, no textures | $4.99 | 6000.4.6 (newer than ours) | Faceted stylised; wrong look. |
| Low Poly PBR Car Pack / Ozannnonen, https://assetstore.unity.com/packages/3d/vehicles/land/low-poly-pbr-car-pack-195797 | 7 cars | 570-1,300 (earlier shortlist) | unknown | 1K/2K/4K PBR | $15.00 | 2020.3 (earlier shortlist) | Boxy toy-like cars with PBR dirt; wrong look. |
| Realistic Cars Pack - Mobile Ready, https://assetstore.unity.com/packages/3d/vehicles/land/realistic-cars-pack-mobile-ready-332880 | 64 prefabs, all car types | 5,315-9,213 polys, no LOD | unknown | 158 materials, 59 textures | $30.00 | 2022.3.58 (earlier shortlist) | Untextured-looking replicas of real cars (Golf, Peugeot 206, Mini, Mercedes, Rolls-Royce, Mustang...). Brand-heavy, no LODs. Reject. |
| Mobile HQ Vehicles - Vol.1, https://assetstore.unity.com/packages/3d/vehicles/land/mobile-hq-vehicles-vol-1-81923 | hatch, sedan, SUVs, muscle car, coach, bicycle | LOD0 7,184-13,205 polys, LOD1 1,276-2,502 | unknown | not read | $89.00 | 2023.1.11 | Realistic but replicas: VW Scirocco, Mitsubishi Lancer Evo, BMW X6, Range Rover Evoque, Chevrolet Camaro. Reject for brand. |
| LowPoly - Traffic Cars Pack / Amint3D, https://assetstore.unity.com/packages/3d/vehicles/land/lowpoly-traffic-cars-pack-63837 | sports cars, sedans, police, truck tractors | not stated | unknown | not stated | $15.00 | 2022.3 URP (search snippet) | Cartoon. Reject. |
| CubexCube - Street Cars Pack, https://assetstore.unity.com/packages/3d/vehicles/cubexcube-street-cars-pack-207431 | 13 street/tuner cars | 128-2,509 verts | unknown | 4 textures, 2048 | $10.00 | 2019.4 | Cartoon tuner style. Reject. |
| Traffic Cars (2016), https://assetstore.unity.com/packages/3d/vehicles/land/traffic-cars-52194 | 17 cars incl. vans, truck, minivan | not read | unknown | albedo, AO, metallic-smoothness | $25.00 | 5.3 | Dated realistic replicas (Golf, Smart, Ford pickup...). Reject (brand, age). |

### Seen but unavailable

- **Big City Traffic Cars Pack - Mobile Ready Modern Land Vehicles**,
  https://assetstore.unity.com/packages/3d/vehicles/big-city-traffic-cars-pack-mobile-ready-modern-land-vehicles-312174 .
  The page data says `product_unavailable` and shows no price (a search snippet quoted $29.99), so it
  cannot be bought now. Listing text: cars 1,646-2,342 tris, wheels 320 tris (5 wheel types),
  10 materials, 7 per-car 2048 texture sets, published 2025-03-17, tested 2022.3.41 on all three
  pipelines. **Look (judgement): the closest to what we want on paper**: generic, unbadged-looking
  modern sedans, hatchbacks, an estate, a minivan, a panel van and a taxi with roof sign, realistic
  low poly. No box truck. Publisher and whether it is sold elsewhere were not found.
- **FREE: UAA - City Props - Vehicles** (from the earlier shortlist): not re-checked this time.

## Top 3

Ranked by look first (the user's complaint), then by fit. Each names what it fails.

1. **DanielZhabotinsky CC-BY series (Sketchfab), free.** Kiri '10 (sedan, plus a yellow repaint for
   the taxi), Ace '11 and Milano '95 (hatchbacks), Urban '10 (compact SUV), LCT 3000 '95/'07 (box
   truck).
   - Why: realistic PBR look of the same quality as the paid packs; one author, so the styles match;
     generic invented designs with no visible badges; licence plus the author's own "use it in a
     digital product" statement; free.
   - Fails: triangle and material budget (13-19k tris, 8 materials, about 20 textures each), so every
     car needs decimation, an atlas bake and a LOD in Blender; separate wheels unknown; no modern light
     van; downloading needs a Sketchfab account (user step); attribution must ship with the app.
2. **Gridlock - City Traffic Vehicle Pack, $59.99.** Use the Logan (sedan, taxi repaint), ID.3
   (hatchback), Transit (van) and the box truck; leave out the BMW, Tesla and Prado.
   - Why: best look found, already inside the Quest budget with 3 LODs, separate wheels (inferred),
     atlased UVs, clean and rusty variants. The Logan III is a car Turkish streets actually have
     (sold as the Renault Taliant).
   - Fails: real-brand replica bodies with a visible Dacia emblem on the grille. Painting out badges
     removes logos, not the recognisable body shapes. This is a product or legal decision for the user,
     not a technical one. Also: no taxi, the van is full-size rather than Doblo class, tested only on
     Unity 2019.1 with the Standard shader (URP conversion), 3 materials and 2K maps per car (downsize
     to 1K for Quest), download about 640 MB.
3. **Mix for the gaps: keep our procedural light van, and optionally one or two TFS Tofaş Şahin
   ($8.50) parked as local colour.**
   - Why: no source in any tier has a modern Doblo or Connect-class light van, so ours stays. A Şahin
     makes the street read Turkish at a glance.
   - Fails: the Şahin is a branded body with police livery, an old car, and 13.5-14.3k tris (too heavy
     for moving traffic, acceptable for 1-2 parked cars with a LOD we make). Separate wheels unknown.

Mixing 1 and 2 is plausible (judgement: both are realistic PBR at similar detail). A free CC0 family
does not solve this: only toy or faceted families cover all five kinds. A mix is needed, because no
single source covers a realistic modern light van.

## Could not verify

- Wheel pivots at the axle: no source states it. For Gridlock, Hobex, TFS and all Sketchfab models,
  even whether the wheels are separate objects is inferred or unknown.
- Hobex materials and textures, Mobile HQ materials, and several publisher names were not read.
- Whether any Asset Store pack imports cleanly on 6000.3 URP. Only Stylized City Retro Cars
  (6000.3.0) matches our version; Polygon Cars needs 6000.4.6.
- The exact attribution wording the Sketchfab authors want (CC BY 4.0 standard wording assumed).
- Trademark exposure of replica bodies in a B2B training app: flagged, not assessed (not legal
  advice).
- Big City Traffic Cars: why it was delisted, and whether it is sold elsewhere.
- OpenGameArt items were not checked one by one; Poly Pizza was checked with four searches only
  (taxi, van, truck, sedan); all results were stylised.

## Used (2026-12-19)

Downloaded with the user's Sketchfab account (GLB, 2k textures) and reduced with
`Tools/Blender/daniel_vehicle.py` (badges, number plates, interior, steering wheel and suspension dropped; one 1024
atlas per colour; wheels rebuilt as round parts). Raw downloads and outputs sit in `Logs/daniel/` (not in git).

| Game models | Source | Triangles (near / LOD1) |
|---|---|---|
| Sedan_white, _silver, _black, _blue, _red; Taxi_taxi (+ roof sign) | Kiri '10 | 3,887 (taxi 3,899) / 600 |
| Hatchback_white, _silver, _black, _red, _blue | Ace '11 | 4,215 / 600 |
| BoxTruck_white_blue, _blue_grey, _white_white | LCT 3000 '07 | 3,982 / 600 |

Credits that must ship with the app (CC BY 4.0, https://creativecommons.org/licenses/by/4.0/):
- "Kiri '10 - Low poly model" by Daniel Zhabotinsky (https://sketchfab.com/DanielZhabotinsky), modified.
- "Ace '11 - Low Poly model" by Daniel Zhabotinsky (https://sketchfab.com/DanielZhabotinsky), modified.
- "LCT 3000 '07- Low poly model" by Daniel Zhabotinsky (https://sketchfab.com/DanielZhabotinsky), modified.
