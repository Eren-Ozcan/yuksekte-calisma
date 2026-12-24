# Progress: Prototype milestone
Scope and order: `docs/BUILD_BRIEF.md`. Read this file first in a new session and continue from the first step that is not done.

## Step state
| Step | State | Verified on device | Notes |
|---|---|---|---|
| 1. Toolchain | builds; not verified on device | no (no Quest connected); frame rate not measured | APK inspected: ARM64 only, Quest VR category, hand tracking permission, supported devices quest2/3/3s |
| 2. The plank, film mode | built (APK 2026-12-06 23:40, 52 MB, with the surroundings rework after the user's look at the snapshots); editor tests pass; waiting for the user's feel check | no | Scene checked from editor snapshots and editor tests only. Meta setup report: 0 required items open. **Stop point: the user tries it in the headset before step 3** |
| 3. The fall | built 2026-12-07: variants A / B / C (`PrototypeSettings.fallVariant`), editor and play mode tests pass, desktop self-test | no | Variant A default. Drop at cut 3.97 m, eye 6.68 m above the street |
| 4. Timeline | built 2026-12-07: `CueTable` asset, `CueTimeline` on the narration's play position, `FilmDirector` | no | Audio sync not checked by ear |
| 5. Fear direction | partly built 2026-12-07: plank dip, drift, slip, sway, jolt, kick; vertigo; rain, lightning, grit; scripted truck and pedestrian | no | No 3D sound layers yet (only the narration mix) |
| 6. Session flow | built 2026-12-07 in film mode: Idle (3 s still, headset worn), run, bedroom, end, back to Idle; headset-off pause; "Yerinde kal" dim | no | Trainer menu and hand moments not built |
| 7. Walk mode | not started | | |
| 8. Close | not started | | |

## How to run things
Batch command pattern (no `-nographics`; it broke TMP atlases in other projects):
`Unity.exe -batchmode -quit -projectPath <repo> -buildTarget Android -executeMethod <Class.Method> -logFile <repo>/Logs/<name>.log`
Exit code 0 is not proof of success: grep the log for the method's own `[Tag]` lines and for `error CS`.

| Method | Does |
|---|---|
| `RenderPipelineSetup.Run` | Creates/assigns `Assets/Settings/URP_Quest.asset` (no HDR, MSAA 4x, no shadows, no extra lights, no depth/opaque textures) |
| `XrSetup.Run` | Player settings, OpenXR loader, Meta XR feature set, Meta Quest Support, controller profiles, hand tracking, manifest, `Boot.unity` |
| `XrSetup.BuildSite` | Player settings, manifest, then `SiteGreyboxBuilder.Build` (rebuilds `Site.unity`, the only build scene; hand edits to it are lost) |
| `SiteLighting.Bake` | Bakes lightmaps and light probes for `Site.unity` (about 1 min on the RTX 3060 laptop GPU). Run after every `XrSetup.BuildSite`: rebuilding the scene drops the bake. Settings in `Assets/Settings/SiteLighting.lighting`, output in `Assets/Scenes/Site/` |
| `SceneSnapshots.Run` | Renders `Site.unity` from fixed viewpoints to `Logs/snapshots/*.png` |
| `OVRProjectSetupCLI.GenerateProjectSetupReport` (Meta) | Setup check; add `-reportFile <file>` |
| `ProjectBootstrap.BuildAndroid` | Builds `Builds/WorkingAtHeight.apk` |
| `DesktopBuild.Build` (use `-buildTarget Win64`) | Windows preview without a headset: `Builds/Desktop/YuksekteCalisma.exe`. Builds a temporary copy of `Site.unity` without OVRManager, OVRCameraRig, the headset emulator and the hands, adds `DesktopPreview` and `PreviewCharacter`, then deletes the copy. The whole film runs with the narration. Two views, F switches: trainee's eyes (mouse look at 1.65 m) and a free camera (mouse, WASD, E up, Q down, Shift faster) where a grey-box worker stands where the trainee is, walks during the glides, holds the arms out on the plank and falls at `kick`. The film starts after 3 s without mouse movement or with Space; R back to Idle; 1 / 2 / 3 fall variant A / B / C; Esc frees the mouse. Run the exe with `-selfTest <folder>` to play the whole film (about 2.5 min) taking 13 screenshots (`desktop_01..13`) and quit; the self test ignores keyboard input and keeps running without focus (an unfocused player otherwise pauses). Switches the editor to Windows; the next `-buildTarget Android` run switches back. |

The first full build took 35 minutes (shader variants); later builds use the cache.

## Tests (editor, no headset)
Run with the editor closed; read the XML, not the exit code (`failed="0"` and the expected total):
- EditMode, 56 tests, about 90 s: `Unity.exe -batchmode -projectPath <repo> -buildTarget Android -runTests -testPlatform EditMode -testResults <repo>/Logs/editmode-results.xml -logFile <repo>/Logs/editmode.log`
- PlayMode, 14 tests, about 2 min: same with `-testPlatform PlayMode` and `playmode-results.xml`.

| File | Checks |
|---|---|
| `Assets/Tests/EditMode/ProjectConfigTests.cs` | Site is the only build scene; IL2CPP, ARM64 only, Vulkan only, linear, min API 32; URP asset on every quality level with the mobile VR budget; manifest has the Quest VR category and hand tracking not required |
| `Assets/Tests/EditMode/SiteSceneTests.cs` | Start spot (on slab, 0.6 m before edge, facing the plank); plank spans the gap with 20 cm+ bearing each end, top at slab level; street 9 m below; one RigPlacement, fully wired; demo and vignette wired; floor-level tracking and two hands; camera far clip beyond fog; only objects under Surroundings static; one light, no shadows; columns meet the top slab and the ground inside the slab outline; traffic on the street, OSB and city roads; factory within 20 degrees of straight ahead; static render-cost count |
| `Assets/Tests/EditMode/PrototypeSettingsTests.cs` | Glide targets in order over the gap; ease 0.2 s or less; plank longer than the gap; vignette and traffic ranges |
| `Assets/Tests/EditMode/FilmLogicTests.cs` | Cue table order and kick/cut offsets from jolt; the timeline fires every cue once at its own time, never waits or goes back, runs delayed actions on the same clock; fall drop formulas (A free fall, B none, C 0.6 m) and the eye at least 3 m above the street; vertigo ramp, hysteresis, plank-only, freeze and strength; plank dip, drift, slip, sway, jolt, kick and tip amplitudes; lightning envelope; feet stepping |
| `Assets/Tests/PlayMode/FilmDirectorTests.cs` | Stand-in rig, game time 4x: Idle black with text, start after 3 s of stillness, not while the headset is not worn; seated lift; the whole film in variant A (glides to s 0.5 and 1.5, no rig rotation, fall, cut, black, bedroom placement, fade in, end hold, text, back to Idle); variants B and C timing; headset-off pause and resume or Idle; "Yerinde kal" dim |
| `Assets/Tests/PlayMode/RigPlacementTests.cs` | Stand-in rig (empty transforms, head turned 30 degrees): head placed on the start spot facing the plank; both glides reach their s within 2 mm with peak speed 0.400 m/s, ease-in, no rotation, no vertical or sideways drift, expected duration; a second motion is refused; reset mid-glide returns to start and stops; lift raises only y |

Both suites were checked to turn red: a 10 % speed overshoot in `RigPlacement` failed the glide test, and `motionEase: 0.3` in the settings asset failed the settings test. Files were restored from copies afterwards.

To make tests possible the prototype scripts are in their own assembly `WorkingAtHeight.Prototype` (`Assets/Scripts/Prototype/WorkingAtHeight.Prototype.asmdef`, references `Oculus.VR`). Editor scripts still compile in the default editor assembly and see it automatically. Test assemblies are limited to `UNITY_INCLUDE_TESTS` and are not in the APK build log.

Results 2026-12-07 (film: timeline, effects, fall, bedroom): EditMode 56/56, PlayMode 14/14, one 2048 lightmap, static render cost 577 mesh renderers (125 not static batched), 121 materials, 59,198 triangles; APK and desktop preview rebuilt; desktop self-test played the whole film (vertigo reached 1.60 looking down, rig rotation unchanged at the kick, drop at cut 3.97 m). Earlier the same day (textures and baked lighting): EditMode 27/27, PlayMode 6/6, one 2048 lightmap, bake 18 s on a cached rebuild, desktop self-test passed. Before that (2-5 storey flats, connected streets, no road in the OSB): EditMode 26/26, PlayMode 6/6; flats 20 x 2, 45 x 3, 11 x 4, 7 x 5 storeys; static render cost 446 mesh renderers (94 not static batched, mostly cars and lorries), 28 materials, 5,896 triangles; APK and desktop preview rebuilt. Earlier, 2026-12-06 (after the surroundings rework): EditMode 23/23, PlayMode 6/6. Static render cost after the taller OSB (2026-12-07): 277 mesh renderers (86 not static batched, mostly cars), 25 materials, 3,868 triangles; APK rebuilt the same day. Glide times at 72 fps: s -0.60 to 0.50 in 2.96 s, s 0.50 to 1.50 in 2.71 s. Static render cost before the rework: 133 mesh renderers (42 not static batched), 14 materials, 1,596 triangles; the hands are not counted (their meshes come from the runtime).

Install on a connected Quest (adb from scrcpy is on this machine):
`adb install -r "Builds/WorkingAtHeight.apk"` then start it from the headset's app library (Unknown sources).

## Toolchain facts (step 1)
- Unity 6000.3.25f1. Project lives in the repository root next to `docs/`.
- Meta XR Core SDK, Interaction SDK Essentials, Interaction SDK OVR: 209.0.0 from the public scoped registry `https://npm.developer.oculus.com` (no sign-in). 210.0.0 existed but was four days old.
- Unity OpenXR Plugin 1.16.1 and XR Plug-in Management 4.6.1 (bundled with this editor). URP 17.3.0.
- Removed from Unity's default manifest: purchasing, analytics, collab-proxy, multiplayer center, 2D sprite/tilemap, analytics module.
- Player: IL2CPP, ARM64, Vulkan, linear colour, min API 32, target API 34, GameActivity, ASTC, install location auto.
- OpenXR (Android): Meta XR feature set (Meta XR Feature, Meta XR Foveation), Meta Quest Support, Oculus Touch and Meta Quest Touch Plus controller profiles. Hand tracking support: Controllers and Hands.
- Custom manifest `Assets/Plugins/Android/AndroidManifest.xml` generated by Meta's tool (`OVRManifestPreprocessor.GenerateOrUpdateAndroidManifest`), required by its setup check.
- Files Meta and Unity added under `Assets/` on their own: `Oculus/OculusProjectConfig.asset`, `Resources/` (DevAgentSettings, ImmersiveDebuggerSettings, InputActions, OculusRuntimeSettings, OVRBuildConfig, PerformanceTestRun*), `XR/`, `DefaultVolumeProfile.asset`, `UniversalRenderPipelineGlobalSettings.asset`.
- Side-effect check: no git yet, so files that existed before Unity ran (docs, audio, .claude, CLAUDE.md) are compared by hash after batch runs. Unchanged so far.

## Step 2 contents
- `Site.unity` (built by `Assets/Editor/SiteGreyboxBuilder.cs`), laid out to the user's site plan of 2026-12-07 (`docs/references/user_site_plan_2026-12-07.png`, see docs/scene.md): trainee's open concrete frame 8 m wide and 12 m deep (3 slabs, top at y = 0) at the front end of a row of attached flats; opposite frame 8 m wide and 5 m deep with its top slab level; 6 m gap over a one-lane street with a 1.5 m sidewalk each side; plank 6.6 x 0.25 x 0.05 m (was a 4 m gap and a 4.6 m plank); one overcast light without shadows. Columns run from the ground to the underside of the top slab, inside the slab outline.
- Industrial zone ahead (user feedback 2026-12-06: the OSB must read clearly, the opposite building narrower so more of it shows): halls in rows with light cladding, blue flat roofs or sawtooth roofs, three chimneys with red bands, a water tower. No roads or traffic inside the zone (user feedback 2026-12-07: the avenue slightly left was removed); the main road in front of it belongs to the neighbourhood. Second pass (user feedback: OSB too low in the snapshots): halls 11-18 m, about 20 % of slots are 20-28 m office blocks, factory 18 m with its window band at 13 m, chimneys 38-50 m, water tower about 33 m; most of the zone now rises above the trainee's eye level. The lit factory (`Factory`, window band `FactoryWindows`) stands straight ahead about 70 m out; the row in front of it leaves a yard so the sightline stays open.
- Neighbourhood (user's plan, 2026-12-07): on each side three strips of a two-lane side street (7 m road, 2.5 m sidewalks) and a 14 m deep row of attached flats 10-15 m long each; cross streets at z = -60 and -110. Flats are 2-5 storeys (user, 2026-12-07: some 2, mostly 3, now and then 4 or 5; weights 20/50/20/10 %), the middle row behind the trainee included. In front, past the opposite frame, the main road (16 m, median, sidewalks) with cars and lorries, then the OSB. Streets form one network (user feedback 2026-12-07: the streets between the houses did not connect): side streets run on to the main road, and sidewalks break at every junction (cross streets, the plank street, the main road). Replaced the earlier city grid behind the trainee. Building heights are assumed (trainee's building 9 m); the user has not confirmed them.
- Fog: linear 40-420 m (was 25-260), camera far clip 450 m. DESIGN 5 wants rain haze to hide the far distance; that is weather work for step 5 and must keep the OSB readable.
- Realism pass, first stage (2026-12-07, docs/PLAN.md D-006): `Assets/Editor/SiteLook.cs` gives the site two looks, chosen with `-siteLook greybox|textured` on the `XrSetup.BuildSite` command line (default textured). Textured: CC0 photo textures from Poly Haven (`Assets/ThirdParty/PolyHaven`, 9 sets, albedo and normal, license note in the folder): concrete frame, wet plank, asphalt, herringbone pavers, ground, clay roof tiles, profiled metal sheet for the OSB. Photos with a strong colour cast are desaturated into `Assets/Materials/Site/Generated` and coloured by the material tint. Facades are a generated 3 m x 3 m tile per colour (plaster, window with frame, mullion, sill, dirt streak, slab band). Boxes get generated meshes with UVs in metres (cached by size), so textures never stretch; leftover bays split evenly at both ends of a wall. Normal maps only on the near surfaces (concrete, plank, asphalt, pavement). Android import: ASTC 6x6, 2K for plank and concrete, 1K for the rest. Materials keep their names in both looks. Baked lighting (same day): one Mixed directional light in Subtractive mode with soft baked shadows (12 degree shadow angle), gradient sky ambient, baked ambient occlusion, 3 bounces, non-directional lightmaps, 8 texels/m near the trainee, 0.3 in the neighbourhood, 0.1 in the OSB and on the ground; 594 light probes around the plank and the street for moving things (plank, boots, cars, preview worker). One 2048 lightmap. The bake log ends with a harmless "Timeout after 300 seconds while waiting async operations" line after the bake has succeeded and saved; `Lightmap-1_comp_light.exr` in `Assets/Scenes/Site/` is left over from an earlier two-map bake and is not referenced. Not yet: road markings, curbs, rebar and site props, better cars, people.
- `StreetTraffic` now serves every road: per-road interval, half length and lane offset, and `prewarm` cars already on the road at start. `SceneSnapshots` calls `Prewarm` so the snapshots show traffic, and also renders an orthographic plan (`11_plan_top`, ahead is up) and side section (`12_section_side`, cut at x = 10, ahead is right).
- Proposals sketched for the user on 2026-12-06. Decided 2026-12-07: no scaffolding on the opposite building (it stays an open concrete frame); the OSB buildings are approved as they are. Still open, not built: a zebra crossing and a pedestrian right under the plank as size references, the city on a slope behind.
- `Assets/Scripts/Prototype/`:
  - `RigPlacement`: the single owner of the rig placement (DESIGN 12). Base pose + advance + lift - drop, no rotation after placement. `PlaceHeadAtStart` re-places the rig so the head stands on the start spot facing the plank (film mode; only while black).
  - `ComfortVignette`: drives Meta's `OVRVignette` to about 55 degrees during motion.
  - `FeetStandIn`: grey boots under the head.
  - `StreetTraffic`: cars every 6-10 s.
  - `PlankFeelDemo`: temporary driver until the timeline exists (step 4). Fades in at the start spot, glide to s = 0.5 after 8 s, glide to s = 1.5 after 8 more, fades and restarts after 30 s. Controller A or right-hand pinch held 1 s: next glide now. Controller B: restart.
  - `PrototypeSettings` (asset `Assets/Settings/PrototypeSettings.asset`): every tunable number.

## Deviations and notes
- Plank top sits 1 cm above the slab (not 5 cm) so the real floor matches it in walk mode.
- The street between the buildings is one lane wide (user's plan: one lane, two sidewalks, 6 m gap); cars come from either end.
- Looking sideways from the plank, the nearest flats row (12 m away across the side street) fills part of the view; with mostly 3-storey flats (2026-12-07) the city beyond now shows over most of it.
- The APK declares `android.permission.INTERNET` (Unity default) and Meta's manifest carries `com.oculus.telemetry.project_guid`. DESIGN 9 says no network and no analytics. Not changed yet; to be decided with the user (removing INTERNET is possible if nothing needs it; Meta's telemetry setting needs checking in the SDK).
- Meta's manifest sets `com.oculus.handtracking.frequency` to `LOW` (`OculusProjectConfig` handTrackingFrequency 0). Enough for the pinch in step 2; check on the headset whether the hand moments in later steps need a higher setting.
- Unity test and batch runs re-save `Assets/Oculus/OculusProjectConfig.asset` and `Assets/XR/Settings/OpenXR*.asset` and created `Assets/Resources/OVRPlatformToolSettings.asset`. Checked after the test runs: hand tracking still Controllers and Hands, the enabled Android OpenXR features are still the five from step 1.
- From the open frame, the floors below the opposite slab are visible through the gap; DESIGN 13.2 wants the depth held back before the plank. Revisit in step 5.

- The vertigo effect stretches geometry in the site shader instead of scaling one group (PLAN D-007). Everything that should stretch must use `WorkingAtHeight/Simple Lit Vertigo`; rain particles do not. Culling bounds below the slab plane are widened at start (`VertigoEffect.WidenCullingBounds`).
- Lightning is a global shader term (`_LightningFlash`), because the light is baked.
- `PlankFeelDemo.cs` (step 2 debug driver) is no longer in the scene; the file is kept until the user decides.
- The scripted truck uses the same lane as the pooled cars of the street below and may overlap one of them.
- Text in VR (Idle, "Yerinde kal", "Gözlüğü çıkarabilirsin") is a built-in TextMesh with the legacy font, drawn over the fade at queue 5000.

## Assumed values (user to confirm)
| Item | Value | Where |
|---|---|---|
| Application id | `com.placeholder.workingatheight` | `ProjectBootstrap.cs` |
| Company name | `Placeholder` | `ProjectBootstrap.cs` |
| Product name | `Yuksekte Calisma` | `ProjectBootstrap.cs` |
| Comfort vignette while moving | 55 degrees vertical | `PrototypeSettings` |
| Trainee's building height | 3 storeys, 9 m (neighbours 2-5 storeys, mostly 3, per the user) | `SiteGreyboxBuilder.cs` |
| Gap and plank | 6 m gap, 6.6 m plank | `PrototypeSettings` |

## Not verified
- Film (2026-12-07): only editor tests and the desktop self-test. Not checked on a headset: the vertigo shader under Quest multiview, the TextMesh font in both eyes on Android, the headset-off pause (OVRManager HMD events and `isUserPresent`), the timing of cues against the spoken words, comfort of the fall variants.
- Not built yet: walk mode, trainer menu, hand moments (palm, watch, harness, check_body), 3D sound layers.
- Nothing has run on a headset: no Quest was connected over adb. Hand tracking, frame rate, glide comfort, sense of height: all unverified.
- The textured look has not run on a Quest: texture memory, fill rate and frame rate are unmeasured.
- The editor snapshots show layout and colours only; they are not the headset's view (no stereo, no lens, no 72 Hz).
- The desktop preview (2026-12-07) was checked with its self test only: it starts, both glides run, the free camera shows the worker falling, landing and the loop restarting. Mouse look, flying and keys were not tried by hand.
- The Windows build starts Meta's telemetry (`OVRTelemetry startSession` in the player log) and an adb daemon. Same open point as the APK's telemetry GUID. It shows no stereo depth, so it cannot judge the sense of height.

## Advisor log
- Before step 1: confirmed the order (SDK facts from docs first, no `-nographics`, hash check instead of git diff, placeholder identity, debug signing only).
- During step 2: caught that no URP asset was assigned (the built-in pipeline would have run) and that the boots were static-batched. Both fixed; snapshots added as the only visual check without a headset.

## Blender art pass (2026-12-07, D-009)
- `Tools/Blender/vehicles.py`: 15 vehicles (hatchback, sedan, taxi, van, box truck) plus a reduced far version in `Assets/Models/Vehicles/LOD1/` (about 380 triangles). Lights, bumpers, grille and door handles sit inside the rounded body. Used by street traffic (full detail only under the plank), the scripted truck and the parked cars (full detail within 30 m of the plank street).
- `Tools/Blender/facade_tiles.py`: apartment facade tiles rendered with Cycles from a real 3D bay (window reveal, sash frames, lowered roller shutter, net curtain, sill, rain streaks). `SiteLook.FacadeTexture` uses `Facade3_<colour>.png` when present.
- `Tools/Blender/shop_tiles.py`: five lit shop interiors (market, eczane, kuafor, cafe, emlak). Every apartment block now has shops along the whole ground floor of its street faces (user request), plus the main-road front.
- `Tools/Blender/site_props.py`: brick pallet, cement bags, plywood stack, steel prop, rebar bundle, mortar tub; on both slabs and as the props under the opposite slab.
- Unity side: `Assets/Editor/VehicleKit.cs` (`VehicleKit`, `PropKit`, `PaletteModels`): one palette material per kit on the vertigo shader, smoothness from palette alpha, palette without mipmaps or compression.
- Results: EditMode 56/56, PlayMode 14/14, APK and desktop build succeeded, desktop self-test played the whole film (drop at cut 3.97 m, back to Idle). RenderCost: 586 renderers, 107 dynamic, 137 materials, 192,358 triangles for the whole scene (guard rail raised from 150k to 250k).
- Not done yet: people, a 360 far backdrop, visibility trimming (not needed at the current count), OSB hall detail.
- Later the same day:
  - `Tools/Blender/osb_tiles.py`: OSB hall wall tiles (trapezoidal cladding, loading dock, personnel door, ribbon window) for the white, grey and blue-grey halls.
  - `Tools/Blender/backdrop.py`: a 360 degree far skyline (hills, about 1500 buildings, minarets, pylons) on an inward cylinder at R = 300 m (`Generated/Backdrop.png` and `.json`, `BuildBackdrop` in SiteGreyboxBuilder).
  - Shop roller shutters are always rolled up now (user report: the blue EMLAK shop showed only a shutter).
- People (user: the code-built mannequins were "very bad"): `Tools/Blender/people_mpfb.py` builds them with MPFB 2.0.18 (MakeHuman for Blender) and the MakeHuman system asset pack, both CC0 for the assets.
  - Install: the extension goes into the portable Blender's `user_default` repository; the asset pack is unzipped into `%APPDATA%/Blender Foundation/Blender/5.3/extensions/.user/user_default/mpfb/data`.
  - Seven figures: low-poly proxy bodies, clothes, shoes, hair and eyes, posed with the game-engine rig. Suit textures are recoloured per figure for a rainy day.
  - Everything shares one 2048 atlas (`People/PeoplePalette.png`, mipmapped and compressed).
  - Triangles: 1800 per figure within 20 m of the plank street, and a 550-triangle `LOD1` copy farther away. Sidewalks now have 1-2 passers-by plus the shopkeeper.
  - The walker is cut into body and legs at the hips (hips in `People/People.json`).
  - `people.py` (the mannequins) is superseded.
- RenderCost now logs the largest groups. Result: 235,819 triangles (people 43k, parked cars 83k). EditMode 56/56.
- Snapshots 13 and 14 are street-level views of the shopfronts and people.
- People, round two (user: "both"):
  - More CC0 clothing packs (suits01, shirts01, pants01, hats01, shoes01) are unzipped into MPFB's data folder: jackets and suits, fisherman sweater, polo, wool and cargo trousers, newsboy cap, cloche hat, ankle boots. The CC-BY packs (hoodies, cardigans and similar) are not used, so no attribution is needed.
  - 10 standing variants, now with more umbrellas, in one 4096 atlas.
  - Four sidewalk walkers (`PedA`-`PedD`, `SidewalkWalker` component): they walk up and down the first side streets for the whole session, independent of the film timeline. Two use the curb side of the shop sidewalks and two the inner sidewalks beside the trainee's row, turning at the plank-street corner.
  - Standing shop people stay within 1.5 m of the shop face, so the curb lane stays clear.
  - Leg hips for every walker come from `People/People.json`.
- Results: 241,803 triangles. EditMode 57/57 (new `SidewalkWalkers_WalkTheSideStreetSidewalks`), PlayMode 14/14. APK and desktop builds succeeded (one APK attempt first failed with "JDK not found" and passed on retry). Desktop self-test passed.
- Trees and vehicles, round two (user: "vehicles, trees, more asset work", then "trees must be better"):
  - `Tools/Blender/trees.py` (new): street trees from Poly Haven scans (CC0) `tree_small_02` and `island_tree_02`, turned into billboard clouds. The leaves are clustered by k-means, and each cluster gets three upright cards 60 degrees apart.
    - Tiles are rendered with Cycles under a uniform white sky, so each leaf keeps its albedo times the whole tree's occlusion (`transparent_max_bounces` 64, or deep crowns turn black).
    - Card normals point out of the crown ellipsoid, so Unity lights the crown as one volume. The vertigo shader does not flip back-face normals, which this relies on.
    - The poplar is grown from twigs cut out of the small tree (240 linked copies in a column); each tile shows only its own cluster's twigs, so outlines are ragged.
    - One 4096 atlas (`Trees/TreesAtlas.png`, mip coverage kept, alpha clip 0.5, cull off).
    - Street trees 428 triangles (decimated scan trunk, 260), poplar 186.
    - `TREES_REUSE=1` reuses rendered tiles (atlas and meshes only, about 1 minute instead of 15).
  - `SiteDetails.Trees`: poplars along the OSB side where the cones were; street trees at the main-road curb every 11-15 m, off the side-street mouths. Trees are probe-lit, not lightmapped.
  - `Tools/Blender/vehicles.py`, car bodies rebuilt:
    - The body is lofted from cross-sections (sills, door bulge, shoulder, greenhouse leaning in), with stations at every break of the side outline, one subdivision level and a light collapse.
    - Wheel arches are boolean cuts; tyres have shoulders and recessed rims.
    - Lights and plates are seated on the curved nose and tail by ray casts (yaw and pitch follow the panel). The lower nose and tail are a dark bumper band.
    - Hard edges at part boundaries; door shut lines are dropped.
    - The old extruded version is in `Tools/Blender/previous/vehicles_v1.py` (the first tree script is there too).
    - Cars about 3.3k triangles near, 420 in `LOD1`. Parked cars use full detail only within 22 m of the plank street (was 30 m).
  - Results: 239,169 triangles (parked cars 70k, people 43k, traffic and walkers 39k, trees 11.6k). EditMode 57/57, PlayMode 14/14.
  - The APK is now 96.4 MB (was 84.7 MB; the 4096 tree atlas). The desktop build passed its self-test (drop at cut 3.97 m, back to Idle).
  - APK batch builds kept failing with "JDK not found" (an empty JDK path, three times in a row while other Unity 2021 editors were open). `ProjectBootstrap.BuildAndroid` now sets the editor's embedded OpenJDK when the path is empty, via `AndroidExternalToolsSettings.jdkRootPath` read by reflection.

## Scene logic fixes (2026-12-07 evening)

User report: "two different buildings' windows drawn as one", plus vehicle placement, people, buildings and street.

- **Merged windows:** the facade texture is a 3 m window bay laid from the wall centre, so a wall whose length
  was not a multiple of 3 m ended in a cut window; two attached blocks' half windows met at the shared wall as one
  window. `SiteLook.BoxMesh(size, wholeBays)` now stretches u on window facades (City* materials) to a whole number
  of bays; balconies use the same bays (`SiteDetails`). Test: `FlatFacades_EndOnWholeWindowBays`.
- **Attached blocks:** a block never shares the facade colour or storey count of its neighbour (`FlatsRow`).
  Test: `AttachedFlats_ReadAsSeparateBuildings`.
- **People and cars:** walkers keep to the free strip between parked cars and shop faces; standing people stand
  0.35 to 0.65 m out from the shop face; parked cars moved to 3.65 m from the street centre (mirrors were 0.27 m
  from the outer lane). Test: `SidewalkWalkers_DoNotWalkThroughParkedCarsOrStandingPeople`.
- Rules and their tests: `docs/SCENE_RULES.md`.

Results: EditMode 59/60 at 20:49 (the only failure was the 0.27 m mirror gap, fixed after); triangles 242,851;
snapshots checked by eye (adjacent blocks read as separate, no cut or merged windows).

**Not verified:** EditMode after the car move, PlayMode, APK and desktop builds. Since 19:52 most Unity launches
crash in `OVRPlugin.dll` 1.209 (Win64OpenXR, Meta XR SDK) at `Telemetry_Init: startSession`, exception
0xc0000409 (uncaught C++ exception), sometimes logged as "No mapping for the Unicode character exists in the
target multi-byte code page" (system ANSI code page is 1252). Ruled out: adb server (separate port, mDNS off),
network (dead proxy), build target (Win64 too), launch mode (-runTests and -executeMethod), parent shell
(bash and PowerShell), environment variables, non-1252 names in AppData, Temp and the project's own paths
(only the sign materials, which existed since 06:33 without trouble).

Resolved 2026-12-07 night: the OVRPlugin crash stopped after a Windows restart; every batch run since then passed.

## Traffic, plank and comfort fixes (2026-12-07 night)

User feedback after playing the desktop build: cars come out of buildings, appear and vanish mid-street and drive
through each other; parked cars on sidewalks; sidewalks flicker; plank does not rest on the far building and is
too thin; the edge darkening around 54 s looks bad; feet look bad; buildings visibly stretch when looking around;
traffic too dense.

- **Traffic routes:** `StreetTraffic` has a route mode. Every neighbourhood car follows a fixed polyline that
  starts and ends at a far main-road end (x = ±320, behind the 300 m backdrop). Side streets are one way and
  alternate; every turn is a right turn; corners are rounded. Cars keep 9 m to the one ahead on the same route
  and a car only spawns when the entry is clear. Main road: one direction per lane, same follow rule. Traffic is
  light (counts and intervals lowered). Test: `TrafficRoutes_StartAndEndAtTheFarMainRoadEnds_AndStayOnTheAsphalt`.
- **Parked cars** stand on the road at the curb (2.55 m from the street centre), not on the sidewalk.
- **Flicker:** coplanar road and sidewalk boxes overlapped (z-fighting). Side-street sidewalks now stop at the
  neighbourhood front and cross streets are split between side streets. Test:
  `RoadAndSidewalkSurfaces_DoNotOverlapAtTheSameHeight`.
- **Plank:** 7.2 m long (rests on both slabs), 8 cm thick, bottom on the slab tops. Side effect: the plank top is
  8 cm above the slab floor.
- **Vignette:** softer and wider (moving FOV 85, falloff 35, transition 1 s).
- **Vertigo:** the stretch only applies near the plank (full within 8 m of the gap centre, none past 25 m), so
  distant buildings no longer visibly stretch when looking around (`_VertigoArea`).
- **Feet:** walkers no longer bob; the hip drops with the leg swing so the feet stay on the ground.
- **Editor preview:** menu "Working at Height > Open Desktop Preview Scene (Play without headset)" builds
  `Assets/Scenes/SiteDesktopPreview.unity` so the scene can be played in the editor with mouse and keyboard.
  Do not keep the editor open while batch commands run (project lock).

## Feet, signs, parked cars and fall variants (2026-12-08)

User feedback after playing: parked cars face against the one-way traffic; the cars look bad; shop signs look
uniform and balconies sit over them; the box feet look bad and the legs should show; the fall still looks bad (the
buildings bend) and two variants should be tried: everything vanishes (a void), and a better version of the current.

- **Parked cars** face the traffic of their one-way street (`StreetTraffic.SideStreetIsSouthbound`).
- **Signs:** `Tools/signs.py` renders 30 sign faces with real typefaces (OFL fonts, `Tools/Fonts`), varied colours,
  borders, badges and second lines, 12:1, into `Assets/Textures/Signs` with `signs.json`. The ground floor was
  re-stacked so the sign board (2.45-2.88 m) stays under the first-floor balcony slabs (2.90 m).
- **Feet and legs:** `Tools/Blender/boots.py` builds leather work boots with a round toe cap, rubber soles and laces,
  trouser legs and hips (`Assets/Models/Boots`). `FeetStandIn` stretches each leg from its boot to a hip joint at
  55 % of the eye height, so the legs follow the steps.
- **Fall:** the vertigo stretch returns to none at `kick` in every variant (the frozen stretch bent the buildings).
  Variants A and the new **Void** show upward rain streaks around the head. Void hides the whole world at `kick`
  and falls through a dark grey space. Desktop build: key 4 selects Void (1 / 2 / 3 = A / B / C).
- **Cars:** Blender models being reworked (`Tools/Blender/vehicles.py`).

## Faster pipeline (2026-12-08)

User decision: preview first (an edited asset is shown on its own: Blender render or contact sheet; a scene change by
the snapshot of that spot), build only after the user agrees, and only as much as the change needs.
`Tools/pipeline.sh quick|test|ship [shots]` runs the scene steps in one Unity process (`Pipeline.Scene`: build site,
bake, snapshots, optional desktop preview scene); `test` adds the EditMode and PlayMode tests, `ship` the APK and the
desktop exe. `shots` limits the snapshots (`none`, `audit`, or view name prefixes such as `13_,audit_05`).

## Open at the end of the 2026-12-08 night session (handoff)

- Done and verified: EditMode 65/65, PlayMode 15/15 (01:15); snapshots checked by eye: signs under the balconies,
  parked cars facing their street's traffic. Triangles 238,187 of 250k (before the new cars).
- **Cars:** `Tools/Blender/vehicles.py` reworked (lights, shut lines, pillars, rims, mirrors, plates; 3.6-3.8k
  triangles, LOD1 420; old script in `Tools/Blender/previous/vehicles_v2.py`). The FBX files in
  `Assets/Models/Vehicles` are already re-exported, but the scene was built before that. Waiting for the user's
  approval of the previews (`Logs/blender/vehicles_after_*.png`). Then: `Tools/pipeline.sh quick 13_,audit_05` and
  check the triangle count (budget 250k). The car lines in "Blender art pass" above still describe the old models.
- Not yet seen by eye in a running build: the new boots and legs, fall variant A (streaks, no stretch) and Void.
  No exe or APK has been built since these changes (last exe 00:23, last APK 00:05, both without them).
- `Tools/pipeline.sh` has never been run yet.
- Leftover debug images `Logs/blender/vehicles_dbg_*.png` can be removed (ask first).

## Section 14 timeline effects and placeholders (2026-12-08)

User decisions in DESIGN 14 that need no final art. Code only; no APK or exe built.

- **Intro:** the fade-in uses the bedroom's 1.2 s eyes-opening curve (`ViewFader.OpenEyes`, smoothstep). A distant
  flash at 2.4 s mostly lights the fog: the fog colour and the eye camera's background glow, the surfaces barely
  change (`SceneEffects.Lightning(twice, surface)`). The thunder is a hook 1.6 s later.
- **Voices fog:** the linear fog closes from 40-420 m to 7-24 m, starting 0.8 s after `voices` and taking 3 s. It
  opens again over 2.5 s at `one_more`. Only `RenderSettings` fog distances change, never the camera.
- **Sway:** the boots shake by up to 6 mm at 9 Hz and the trouser legs follow from the hem
  (`FeetStandIn.Tremble`). It grows from `sway` to `jolt` and stops at `kick`. A thin controller rumble does the
  same while a Touch controller is held (`ControllerHaptics`, `OVRInput.SetControllerVibration`, re-sent every
  0.5 s). There is also a short pulse at the foot slip. The view and the rig never move.
- **Bedroom:**
  - Window in the right wall with a sky panel outside, and two curtains with a 20 cm gap.
  - A baked spot outside the window puts warm light through the gap.
  - The door to a lit hallway is left 30 degrees ajar.
  - The partner's side is empty (dented pillow, blanket thrown back): she is heard, never seen.
  - Moving parts sit outside the baked room in `BedroomEffects`: the sunbeam sheet (faint at the fade-in, full at
    `nightmare`), the hallway glow (comes up with the slippers, `wake` + 3.6 s) and two rain streak layers
    scrolling on the glass.
  - Bedroom lightmap density raised to 3 (24 texels/m).
- **Anchors and placeholders:** `BedsideClockAnchor` (right nightstand) and `WorkClothesChairAnchor` (front right
  corner, floor) are empty transforms with +z facing the trainee.
  - Bedside clock placeholder (red digits 07:47) under its anchor; not static, probe-lit.
  - Seagull placeholder (`Seagull`, child `Model` with `WingLeft`/`WingRight`) on the slab edge at x -1.5, outside
    the walk lane. It takes off 1.2 s after `must_cross` and climbs across the gap towards the OSB for 7 s, then
    hides.
  - Wristwatch (`Wristwatch`, 07:47) on the back of the tracked left wrist. Its frame is computed from joint
    positions (`HandFrame`), so it does not depend on the OVR or OpenXR bone axes. With a controller it sits at an
    assumed spot behind the grip.
- **Palm moment (`PalmRain`):** open from `palm` to `factory`. The right palm must face up (within 50 degrees) for
  0.3 s. Then drops splash on the palm (two small world-space particle systems), about 7 per second. A held right
  controller in an assumed palm-up roll gets light ticks instead. Doing nothing changes nothing. No wet sheen: the
  hand uses Meta's material.
- **Sound hooks (`SoundCues`), no sounds:** thunder (intro distant, `plank` near), gust at the nape, rain dip at the
  sigh (71.4 s), boot squeak, rain on the window, slippers away, stop all. The heartbeat is a clock that raises a
  beat at each beat time. It runs at 72 bpm from `step_on` and rises to 132 bpm through the sway. It falls silent
  one beat before `kick`. In the bedroom a calm 58 bpm heartbeat starts at `nightmare`.
- **Tests and render cost:** EditMode 79/79 and PlayMode 16/16 (2026-12-08, 06:37 run). RenderCost 238,181
  triangles, 610 renderers, 145 materials, one 2048 lightmap.
- **Snapshots:** `15_intro_flash_ahead`, `16_voices_fog_*`, `17_bedroom_*`, `18_seagull_*`, `18_watch_on_wrist`.
- **Not verified:** nothing has run on a headset. Unchecked so far:
  - controller rumble strength;
  - the assumed controller-grip poses for the watch and the palm;
  - palm detection on real hand tracking;
  - whether the distant flash reads in motion (in a still frame it is subtle);
  - the sunbeam sheet, which is faint in the snapshots.
- **Not built:** the voice B dry/close placement and the `check_body` chest heartbeat on the controller. Both need
  stems or the chest-touch hand moment.
- **Seagull snapshots:** taken before the builder posed the wings folded, so they show them spread. The pose fix
  (2026-12-08) is not yet built.


## Package 2 integration (2026-12-08)

- **Bedroom:** darker overcast sky panel behind the window, rain sheets readable through the 20 cm gap, droplets on
  the glass (`WindowDroplets.png`). Curtains moved to x 1.91 (the sill no longer pokes through, no hem wedges). The
  right wall is one mesh with the window hole (`WallWithOpening`), so the light seam below the window is gone. The
  morning beam and hallway glow are alpha-blended sheets now (additive ones did not render); a second beam sheet
  crosses the gap. Sun 12.
- **Vehicles (round 2):** 15 FBX, `LOD1/` and `VehiclePalette.png` copied over `Assets/Models/Vehicles`; the `.meta`
  files were kept, so import settings did not change. Parked cars use full detail within 18 m of the plank street
  (was 22 m), LOD1 elsewhere; traffic on far roads uses LOD1.
- **Props (`Assets/Models/Props`, `ScenePropKit`):** starter bars (bare and capped) on the columns, a column stub,
  helmet, bucket, trowel, wheelbarrow, mixer, shovel, hammer, hazard tape between two stakes with its loose end at
  the +X stake, the torn plastic sheet on a bare starter, the blue tarp on two steel props behind the start. The
  tape end, plastic sheet and tarp sway with the vertex wind (`_VERTEX_WIND`, weight from vertex colour R). Bedroom
  chair with clothes, the alarm clock (Display child, 07:47), the wristwatch (Face child, 07:47), the seagull
  (`Standing`, then `Flying` with Wing_L/Wing_R flapping). `SafetyNet_Hung.fbx` is not used. Nothing in the walk
  lane (`ClearOfLane`).
- **Audio (`FilmAudio`, `Assets/Audio/Voice`, `Assets/Audio/Sfx`):** `voice_full_clean.wav` is the narration track
  (128 s, same timing). The 7 inner-voice clips and the woman play from their places (A behind on the slab, B close
  in front, the woman left of the bed). The track is muted 82.30-84.20, 85.95-97.30 and 112.26-118.04 s, so nothing
  is heard twice. Beds, placed loops (tarp, plastic sheet, rain on the plank) and one-shots run on the cues and the
  `SoundCues` hooks (new hook: `Grit`). The plank stress sequencer follows the manifest (sway to kick). The
  heartbeat plays on the beat clock. The cut to black stops the site's sound. Import: Vorbis; streamed over 20 s,
  compressed in memory over 1.5 s, decompressed on load below that; voice track forced to mono.
- **Tests and render cost:** EditMode 81/81, PlayMode 17/17 (new: `FilmAudio_PlacesTheVoices_...` in edit mode,
  `FilmAudio_PlankStress_...` in play mode). RenderCost 245,055 triangles, 611 renderers (112 dynamic),
  141 materials.
- **New snapshots:** `17_bedroom_beam`, `17_bedroom_gap_rain`, `17_bedroom_chair(_close)`,
  `18_seagull_midflight(_close)`, `19_car_close`, `19_street_wide`, `20_site_props_left/right/behind/tape_close`.
- **Not deleted (unused now):** `Assets/Audio/narration_48k.wav`; placeholder materials `GullWhite`, `GullGrey`,
  `GullBeak`, `GullLegs`, `ClockCase`, `WatchCase`, `WatchFace`, `WatchStrap` (still used only by the fallback when
  the Blender models are missing).
- **Not verified:** nothing has been heard on a headset. Levels, the mix balance and the 3D placement need a listen.


## Package 3 fixes (2026-12-08)

- **Wristwatch:** the scene saves it hidden (`Model` off). At run time it shows only on a tracked left wrist or a
  left controller whose position and rotation are both tracked; otherwise it is hidden, never left at a resting spot.
  Only the staged shot `18_watch_on_wrist` turns it on.
- **Bedroom window rain:** thin slanted grey-blue streaks fall outside the glass on two sheets (about 4 m/s,
  `RainOutsideTexture`). On the glass: round drops with uneven outlines and a few trails (`GlassDropsTexture`), no
  star shapes. The sky beyond is a grey overcast morning.
- **Tests:** EditMode 81/81, PlayMode 17/17. RenderCost unchanged (245,055 triangles).
- **Unused generated textures (not deleted):** `Assets/Materials/Effects/WindowRain.png` and `WindowDroplets.png`.
- **RenderCost split (lead decision):** the scene test counts the site and the bedroom separately (renderers
  within 50 m of `BedroomOrigin` are the bedroom). Site under 250k triangles, bedroom under 40k. They never draw in
  the same frame (600 m apart, far clip 450 m). Also stated in DESIGN 9.

## Package 4: bedroom kit v2 (2026-12-08)

- The v2 kit from `Logs/blender/bedroom_staging/` is in `Assets/Models/Bedroom/` (13 FBX + `BedroomPalette.png`), imported through `BedroomKit` (shared palette material, secondary UVs for the bake). `Curtains_Pair.fbx` (v1) is still in the folder but unused.
- The room keeps its original shell: window opening 1.60 x 1.30, sill 0.90, centre z 0.25, in a 0.10 wall; door opening 0.90 x 2.05 at x -1.45..-0.55 in a 0.10 wall. `DoorFrame` and `WindowFrame` fit the openings; the `Door_Interior` leaf opens 30 degrees into the room; the hallway glow and the floor spill are kept.
- Curtains: `CurtainRod` plus `CurtainPanel_Left` / `_Right`, rod axis 0.07 off the wall at y 2.58, a 0.20 gap centred at z 0.25. The fabric (1.86 m) would hang onto the marble sill, so each panel is scaled in height (about 0.904) to end 1 cm above the sill. They use the soft indoor draft (`_VERTEX_WIND_SOFT`) and probe lighting. Two shadow-only plates behind the panels close the window in the bake except at the gap (light slipping behind the panels blotched the ceiling).
- Bed_Double against the back wall, nightstands at x +-1.15 (clock on the +x one, top 0.54), wardrobe on the left wall at z 0.9, rug between the bed foot and the door, picture at 1.5 m on the front wall, ceiling lamp (off). Slippers are not placed.
- Eye: on the trainee's (right, +x) pillow, `bedHeadAboveMattress` 0.30, so 0.17 above the pillow top (0.682) and 0.08 towards the foot.
- Morning fill light moved to (0.6, 1.7, 0.5) so it leaves no hot spot on the ceiling; the crossing beam plane uses the soft glow texture.
- Tests: Glass under WindowFrame is exempt from the static-batching check (it carries the moving drops); the curtain test checks both panels for the soft draft, the gap on the sun's line and the hem above the sill.
- Results: EditMode 81/81, PlayMode 17/17. RenderCost site 242,967 triangles, bedroom 14,437 (budget 40k).
- Known: a faint shadow smudge remains on the ceiling near the window (visible only looking straight up); a thin light line along the left wall/ceiling junction.
- Kit v4 (final, same sizes and pivots): new `Bed_Double` (duvet), `Rug` + `Rug.png`, `Slippers_Pair`, `BedroomPalette.png` (insole cell added) and re-simulated curtain panels copied in. The rug has its own material `Assets/Materials/Site/BedroomRug.mat` (`BedroomKit.RugMaterial`: Rug.png sRGB, opaque, mipmaps, max 1024, smoothness 0.05). Results: EditMode 81/81, PlayMode 17/17, bedroom 14,623 triangles, site 242,967.
- Eye back to DESIGN 6.4 / 12.7 (lead's decision): sitting up on the right half, `bedHeadAboveMattress` 0.75 (head 1.30 above the floor), head 0.15 in front of the pillow centre (about 0.42 m in front of the headboard). The "Eye: on the trainee's pillow, 0.30" line above is superseded. `17_bedroom_ahead` (pitch 16, yaw 8) is the main bedroom check.
- Morning beam rebuilt as a soft shaft (`SunShaft` in SiteGreyboxBuilder): the gap's rectangle traced along the sun with raycasts against the bedroom (temporary mesh colliders), widening 0.06 per metre, three soft faces down its height (texture `BedroomSunShaft`, alpha 0.2) and a warm patch draped over the landing points (`MorningSunPatch`, alpha 0.3). Replaces the old two-sheet beam that read as a rod.
- Curtain panels and rod cast no shadows; the shadow-only blackout plates stop the sun (tested). Walls run 0.1 into the floor and the ceiling.
- Results: EditMode 81/81, PlayMode 17/17, bedroom 14,703 triangles, site 242,967. Still visible: a faint bake smudge on the ceiling above the window and a thin light line at some wall/ceiling junctions (not fixed by the wall overlap; likely lightmap resolution or bake samples).

## Package 5: offline audio mixdown (2026-12-08)

- `Tools/pipeline.sh mix` (about 4 min, no scene rebuild): runs the PlayMode test `AudioMixdown.FilmMix_RendersToWav` (`Assets/Tests/PlayMode/AudioMixdown.cs`) with `-audioMix`. In the normal test run it is skipped (PlayMode shows 18 total, 17 passed, 1 skipped).
- What it does: loads the built Site scene, resets audio to 48 kHz stereo, disables OVRCameraRig tracking and the cameras, holds the head (the AudioListener on CenterEyeAnchor) at 1.65 m on a scripted look path taken from the narration beats (palm, factory, watch, look around, harness, plank, street below, slip, forced step, sway, bedroom, body check), starts the film (default settings: film mode, fall variant A) and captures the mixed output with `AudioRenderer` at a fixed 72 fps until the film returns to Idle, plus 1 s.
- Output: `Logs/audio/film_mix.wav` (48 kHz stereo, 32-bit float) and `Logs/audio/film_mix_cues.txt` (cue and one-shot times on the film clock, with the capture time beside each).
- Frames are paced to real time: unpaced, the streamed voice track and beds stalled and fell up to 3 s behind the capture. Paced, cues land within 0.07 s of their capture time.
- The editor's "Mute Audio" preference also mutes AudioRenderer; the tool turns it off for the run and restores it.
- First result: 135.96 s, peak -2.2 dBFS (no samples at or over full scale), integrated loudness -21.0 LUFS (BS.1770, gated), max momentary -11.1 LUFS; black at 110 s is -75 dBFS RMS.
- Voice A fix (lead's finding: "Çıkma!" and "Önceliğin, güvenliğin" were lost in the mix):
  - `Tools/match_voices.py` writes loudness-matched copies to `Assets/Audio/Voice/Matched/` (originals kept): B and the woman at -20 dBFS voiced RMS, A at -22, each gain capped so the peak stays at or under -1 dBFS (A_03 +8.1 dB, A_02 +3.6, A_01 +2.0, B_01 +3.5, B_02 +2.4, B_03 -0.4, B_04 -1.1, woman +2.0). The scene uses the copies.
  - A is placed 1.1 m behind and 0.35 m left of the head (following it), min distance 1.2 m, max 20 m, spatial blend 0.8 (was a fixed point on the slab 3-4 m behind, min distance 1.5).
  - `FilmAudio` ducks everything but the voices (beds, creaks, stress, heartbeat, one-shots) by 6 dB under each A and B line, 80 ms attack and 350 ms release (`lineDuck`, `LineDuckTarget`, tested).
  - Mix after the fix: peak -1.5 dBFS, integrated -20.8 LUFS. faster-whisper (medium, tr) on the mix recognises all seven inner lines: "Çıkma!" (81.8-84.0), "Bir şey olmaz. Ama sistem yok. Sisteme gerek yok. İki dakikada geçişle karşıya." (86.0-91.9; "geç işte" heard as "geçişle"), "Önceliğin güvenliğin. İşine karışan kimse yok. Sen dikkat edersin zaten." (91.9-97.5).

## Package 6: audio swap (2026-12-08)

- `sfx_fall_rush_v2_a.wav` (stereo, 1.2 s) replaces `sfx_fall_wind_rush` at `kick` (2D, starts with the cue, stopped by the cut); `sfx_boot_skid_v2_b.wav` (mono, 0.8 s) replaces the four boot squeaks at `slippery` (3D at the foot). Both copied to `Assets/Audio/Sfx/` and imported by the same rules; b/c variants not imported. The old clips stay in the folder, unused.
- Results: EditMode 81/81, PlayMode 17/17. Mix: peak -1.5 dBFS (at 113.8 s, the woman's line), integrated -20.6 LUFS, max momentary -10.4 LUFS; kick to cut (108.3-109.6 s) peaks at -2.05 dBFS, no clipping.

## Package 7: vehicles v6 (2026-12-08)

- `Logs/blender/vehicles_staging/` (15 near FBX, `LOD1/` 15, `VehiclePalette.png`) copied over `Assets/Models/Vehicles/`, .meta files kept. `VehicleKit.ConfigureModel` now also enforces Model Import > Normals = Import (the LOD1 cars carry custom normals); all 15 LOD1 metas show `normalImportMode: 0` (Import).
- New shot `19_car_rear_close` (the nearest full-detail car from behind and a little to the side).
- Results: EditMode 81/81, PlayMode 17/17. RenderCost site 246,637 triangles (was 242,967; budget 250k), bedroom 14,703. Near-car radius unchanged at 18 m.
- Overlap check (lead's finding in 19_car_close): the "parked sedan" there is a moving car, `Traffic/Car0` (the full-detail plank-route traffic; parked cars are merged into one mesh and never named "Body"), on the main road's near eastbound lane. The LOD1 car inside it was traffic from another `StreetTraffic` component on the same lane: the routes share streets (the plank route, the side-street loops, the cross-street loops all use that lane), and a car only kept its gap to cars of its own route. Fix in `StreetTraffic`: every car keeps the follow gap to any car of any traffic ahead in its lane (a lane 1.8 m wide that widens to 3 m ahead so a car that just turned still counts; oncoming cars ignored); spawns and straight-mode prewarm wait for a clear spot; a car held more than 4 s minds only its own route for 3 s (no deadlock where two lanes meet at right angles).
- Parked cars leave empty footprint markers (`ParkedCarSpots`); new EditMode test `ParkedCars_StandClearOfEveryTrafficLane_AndOfEachOther` (every route and straight lane, swept 1.0 m each side, 1.35 m for trucks): passes, so no parked car stands in a lane. New PlayMode test `StreetTrafficTests` (two traffics on one route: no two cars closer than 5 m).
- Snapshots seed the traffic (`Random.InitState(1234)` before prewarm), so the car shots are the same every run.
- Results: EditMode 82/82, PlayMode 18/18 (+ the skipped mix). Site 246,637 triangles.

## Handoff at the end of the 2026-12-08/09 session (read this first)

State when the session ended. Package 8 was in progress in a teammate session (scene-effects) and may be partly done:
check file dates and the tests before trusting this list.

- **Done and verified by the lead:** vehicles v6 in the scene (site 246,637 of 250k triangles), traffic no longer
  drives through itself, parked cars clear of every lane (tests). EditMode 82/82, PlayMode 18/18 at package 7.
  Desktop exe rebuilt 2026-12-08 23:09 (`Builds/Desktop/YuksekteCalisma.exe`). No APK since 2026-12-08 00:05.
- **User feedback after playing the exe (2026-12-08), package 8:**
  1. Harness not visible: it had never been modelled. `Tools/Blender/harness.py` v2 (3624 tris, six-pallet stack,
     top 0.864 m) approved for placement; staging in `Logs/blender/harness_staging/`, to be copied to
     `Assets/Models/Harness` and placed right of the start spot, harness at stack-local (0, 0.864, 0.10), the
     stack's +Z long side facing the player. v2 is still weak (big round loops on the right, a little spidery);
     v3 is planned with Blender MCP (below).
  2. Ambience drowns the narrator: duck every non-voice sound 8-10 dB under narration and inner voices; target the
     narration at least about 10 dB above the bed. Mix stems were being rendered (full, bed, voice).
  3. Plank width: user decision 40 cm (was 25), still 8 cm thick and 7.2 m long. Update DESIGN.md (says 25 cm).
  4. Vertigo: the user wants to see all variants as video and then choose: a) stretch (current), b) rigid drop,
     c) dolly zoom done with geometry, d) blur and heartbeat sway, e) none. Same 12 s camera path,
     `Logs/video/vertigo_*.mp4`. Copy them to the desktop folder for the user.
- **Blender MCP installed** (2026-12-09): addon `blender_mcp.py` enabled in Blender 5.3
  (`C:\Users\ereno\Tools\blender-5.3.0-windows-x64\blender.exe`), server on port 9876 when Blender is open,
  Claude Code entry `blender` (`uvx mcp-for-blender`, `DISABLE_TELEMETRY=true`, local scope for this project).
  Its tools load only in a new session. Plan: hand-shape models that look too regular when built from code (harness
  v3 first); keep code-built models (cars, kits) in their scripts.
- **Harness v3 notes (blender-assets):** break up the right-hand bunch, which reads as round rings. Leg loops should be
  flattened ovals folded over themselves with tight on-edge folds, the belt a zigzag pile, not arcs. Shorten the four
  X arms a little so it reads less spidery. Give the D-ring plate a moulded pad shape instead of the flat black square.
  Add one strap lying partly under another with a visible sag between crossings. Keep 3.6k tris max, the pivot and
  the stack-local placement (0, 0.864, 0.10) unchanged so the Unity placement stays valid; check
  `harness_v3_start.png` (eye 1.65 m, 35 degrees down) first.
- **Desktop progress folder** for the user: `C:\Users\ereno\Desktop\YuksekteCalisma_gidisat\` (01 cars up to
  v10_vehicles_v6, 02 props, 03 bedroom, 04 other, 05 scene snapshots, 06 harness v1-v2). Add each new version there.
- **Waiting for the user:** listen to `Logs/audio/film_mix.wav` after the package 8 mix; choose a vertigo variant;
  whether to delete orphan files (old sounds, old materials, test renders; recommend keeping the fallback
  placeholder materials).
- **Git repository since 2026-12-16** (local only, nothing pushed, no remote). Git LFS holds binaries, audio,
  the Blender source scenes and the two 36 MB scenes: about 977 MB, near GitHub's free 1 GB LFS storage, so check the
  plan before the first push. Kept out (`.gitignore`): `Backups/`, `Builds/`, `Logs/`, the 188 MB
  `audio/narration_full_mix.aif`, `audio/staging/`, `audio/separated/`, and `Assets/Resources/DevAgentSettings.asset`
  (Meta Immersive Debugger dev-agent settings with a local access token). The history starts from the pre-slice-3
  snapshot, so the slice 3 commits show its real diff. `core.autocrlf` is false in this repository (per-file line
  endings kept as they are).

### Package 8 state from the Unity scene agent (end of session, 2026-12-09 ~00:00)

No Unity process left running. No commits. Code compiled cleanly at the last scene build (23:38, `Logs/Pipeline.log`,
0 `error CS`), but the files marked "not compiled yet" below were edited after that build. **Tests were not run for
package 8.** Next run: `Tools/pipeline.sh quick 03_,17_,21_`, then the mix retune, then `Tools/pipeline.sh video`,
then `Tools/pipeline.sh test`.

1. **Plank width 40 cm: done, tests pending.** `PrototypeSettings.plankWidth` is now 0.4 (in the .cs default and in
   `Assets/Settings/PrototypeSettings.asset`). In `docs/DESIGN.md` section 5 now reads gap 6 m, plank 7.2 m x 40 cm x
   8 cm, and the optional floor tape in section 3 is 40 cm. The stand-in plank in `Assets/Tests/PlayMode/FilmDirectorTests.cs`
   is 0.4 x 0.08 x 7.2. Feet (boots at x = ±0.11), vignette and the sideways limits (0.35 m) needed no change. The scene was
   rebuilt and `Logs/snapshots/03_s0.5_down.png` shows the wider plank with the boots on it.
2. **Mix ducking: implemented and measured, target not met yet.**
   - `FilmAudio` ducks every non-voice source (beds, loops, one-shots) to `lineDuck` 0.33 (-9.6 dB) under every spoken
     line, the narrator included. Attack is 0.15 s and starts 0.15 s before the line; release is 0.6 s. The narrator's
     spans (`speechSpans`, 19 spans covering 87.5 s) are measured by `SiteGreyboxBuilder.SpeechSpans` from
     `voice_full_clean.wav` (-45 dBFS gate, gaps under 0.4 s bridged, the voice mute windows cut out). The inner
     voices and the woman duck from their clip spans.
   - Stems: `Tools/pipeline.sh mix voice` writes `Logs/audio/film_mix_voice.wav` and `Tools/pipeline.sh mix bed`
     writes `Logs/audio/film_mix_bed.wav`. The margin script is `Tools/mix_margin.py` (args: voice.wav bed.wav 0.021 0.021).
   - Results (`Logs/pipeline_pkg8_mix.out`): full mix `Logs/audio/film_mix.wav` peaks at -1.53 dBFS, integrated
     -23.3 LUFS, no clipping. Voice-over-bed margin during speech: start (0-45.5 s) **+3.7 dB**, plank (45.5-80.7)
     **+8.2 dB**, voices (80.7-97.6) +15.7 dB, plank end (97.6-108.3) +14.4 dB, bedroom +17.3 dB. Start and plank
     are under the 10 dB target: the narrator sits about -27 LUFS there against rain and wind beds about -31.
   - Next step: lower the site beds by about 6 dB (`FilmAudio.bedLevel` 0.8 to about 0.4, or the rain and wind
     `StartLoop` levels at `intro`/`weather`), run the three mix runs again, then re-measure. The test
     `SiteSceneTests.FilmAudio_*` checks the duck depth (between -8 and -10.5 dB) and the speech spans.
3. **Vertigo variants: code written, videos not rendered.**
   - `PrototypeSettings.vertigoVariant` takes Stretch (the default and reference), Drop, DollyZoom, BlurSway or None.
     The new settings are `vertigoDrop` (5 m), `vertigoBlurRadius`, `vertigoGhostOffset` and `vertigoSwayAmplitude`.
   - `Assets/Shaders/Vertigo.hlsl`: `VertigoStretch` adds `_VertigoDrop` (rigid below -0.3 m, so the top slab
     underside stays and the columns under it lengthen), `_VertigoWiden` with `_VertigoEye` (the dolly: a stretch
     plus horizontal widening about the trainee, which keeps vertical lines straight and the street's angular size
     constant), and `_VertigoSway`.
   - `Assets/Shaders/VertigoBlur.shader` uses 6 taps (peripheral blur and a double image) on a FullScreenPassRendererFeature
     named "VertigoBlur". The feature is on `URP_Quest_Renderer` and saved inactive (`RenderPipelineSetup.VertigoBlurFeature`).
     `VertigoEffect` turns it on only while BlurSway is above zero. Its cost on Quest 2 has **not been measured**:
     the pass forces an intermediate colour target and an extra full-screen blit. Expect roughly 1.5-3 ms of GPU
     time, which has to be measured on a device before this variant can be chosen.
   - `VertigoEffect` is rewritten: progress 0..1 on the same trigger and ramps, per-variant globals, the heartbeat
     sync through `SoundCues`, and culling bounds widened for every variant. The CPU mirror `VertigoEffect.Deform`
     is there for the tests.
   - Desktop preview: the V key cycles the variants (on-screen label "Baş dönmesi").
   - Videos: `Assets/Editor/VertigoVideos.cs`. Run `Tools/pipeline.sh video` to render 14 s at 1280x720, 30 fps,
     vertical FOV 75, eye at mid-plank. The camera looks ahead for 1.5 s, tilts to 65 degrees, holds 6 s, lifts to
     25 degrees and holds while the effect returns. ffmpeg then writes `Logs/video/vertigo_a_stretch.mp4` …
     `vertigo_e_none.mp4`. Not run yet. Traffic and rain are frozen in these renders (edit mode).
   - Note for the user: the dolly is mainly a stereo effect. In a flat video the street keeps its size and position,
     and only the walls between slide, so the video undersells it. Comfort risk: depth changes while the image
     stays the same, which is a vergence mismatch; test it carefully on the headset.
   - New EditMode tests in `FilmLogicTests` (not compiled yet): `VertigoDrop_*`, `VertigoDolly_*`, `VertigoBlurSway_*`
     and `VertigoNone_*`. `Freeze()` still holds the current value, as before.
4. **Harness: files copied, placement written, not built.**
   - `Assets/Models/Harness/` holds Harness.fbx, PalletStack.fbx, PalletStack_Low.fbx (unused) and HarnessAtlas.png,
     all v2 from staging. Unity creates the .meta files on the next import.
   - `HarnessKit` in `Assets/Editor/VehicleKit.cs` (atlas material on the site shader, so the global `harness`
     lightning lights it).
   - `SiteGreyboxBuilder.BuildHarness` places the stack under NearBuilding (static, lightmapped) at centre
     (0.85, 0, -0.8), yaw -90, so its +Z long side faces the start spot. That face is 0.45 m to the right, and the
     stack ends 0.2 m before the slab edge. The harness is a non-static child at stack-local (0, 0.864, 0.10), which
     puts it about 0.8 m from the eye.
   - Check after the build: if the FBX root carries a rotation, the stack-local offset may need re-checking.
   - New snapshots `21_harness_start_right` (yaw 60, pitch 35), `21_harness_close` and `21_harness_flash` (at the
     lightning peak). New EditMode test `Harness_LiesOnPallets_RightOfTheStartSpot_InReach_ClearOfTheWalkAndTheEdge`.
   - Not compiled yet. Grab and slip are out of scope.
- Budget (RenderCost) not re-measured; the harness adds about 5.1k triangles (site was 246,637 of 250k, so it may go
  over: check after the build).

## Audit fixes (2026-12-09, docs/AUDIT_2026-12-09.md)
The user approved all 19 audit recommendations ("Olur"). Done in code and assets. Checked at the end of the pass (`pipeline.sh test none`, then `pipeline.sh mix`, `mix voice`, `mix bed`): see "Measured" below.
- Privacy: `AndroidPrivacyPostprocess` strips `INTERNET` and the Meta telemetry project GUID from the generated Gradle manifests (test `AndroidPrivacy_StripsNetworkAndTelemetry`).
- Scene cost: parked cars only within 20 m of the plank, full detail within 12.5 m; car undersides deleted in `vehicles.py` and all 30 vehicle FBX re-exported (73,145 to 71,548 triangles).
- Harness stack 8 cm closer; reach measured from the right shoulder (under 0.75 m); the stack is exempt from the walk-lane test.
- Tracking origin Stage. Pause on headset off, focus loss and tracking loss (`FilmDirector.PauseReason`, DESIGN 11.7): glides snap to their end, after `kick` the view goes black and the run continues into the bedroom, tracking loss shows "Takip kayboldu" and waits with no timeout.
- Fall driven by `Time.deltaTime` from `kick`. Vertigo variant BlurSway removed (shader, URP feature, material, videos entry); Stretch, Drop, DollyZoom and None stay.
- Plank traffic every 6-10 s (7 cars, 3 prewarmed); blob shadows under moving cars.
- Audio: narration levelled per phrase (`Tools/level_voice.py`, `voice_full_leveled.wav`, Normalize off on import); bed 0.6; nape gust, close thunder and gull about 6 dB down; drone on D from `voices` to `kick` (`Tools/make_drone.py`); `MasterLimiter` on the listener (+4 dB, -1 dBFS ceiling) towards -18 LUFS. Credits in `Assets/Audio/CREDITS.md`.
- Cue times re-checked: harness 30.7, dirty 35.2, nobody 56.6, kick 108.4, cut 109.3, nightmare 119.0, end 126.3; plank thunder 2.0 s, slippers 4.6 s, door 4.9 s after the slippers.
- Trainer controls for the headset test (`TrainerControls`): A/X next fall variant, thumbstick click next vertigo variant, trigger start, B/Y held 1.5 s restart. Test procedure: `docs/PROTOTYPE_TEST.md`.
- Unused files moved (not deleted) to `Backups/removed_2026-12-09/`: PalletStack_Low, Curtains_Pair, SafetyNet_Hung staging FBX, eight old facade tiles (Facade_*, Facade2_*; Facade3_* are used), the grey75 pavement copy, the VertigoBlur shader and material. `harness.py` no longer builds PalletStack_Low. Poly Haven photos stay: the generators read them.
- Boots no longer sink into the plank: `FeetStandIn` stands them on the plank's top face over its footprint (it lies on the slab, top 8 cm above the rig floor) and they follow its sway and rock (test `Feet_StandOnThePlankTop_NotInsideIt_AndDropWithTheFall`).
- Art freeze until the headset measurement (decision 1). Previews waiting for the user (scratchpad, not exported): work boots v2 (no subdivision, 4,256 to 1,664 triangles each; thicker lugged sole with a heel block, rubber toe bumper, higher toe box, criss-cross laces, matte tan leather; straighter trouser legs with a bunched hem); brick pallet without the 45 hidden interior bricks (2,808 to 2,268) and cement bags with one bevel segment (1,824 to 1,056).
- Tests 2026-12-09 15:40: EditMode 91/91, PlayMode 23/23 (AudioMixdown skipped outside `pipeline.sh mix`).
- Measured 2026-12-09 15:00: film mix -18.4 LUFS integrated, sample peak -1.00 dBFS (the limiter is in the captured output). Narrator over bed (Tools/mix_margin.py): start 8.8 dB (was 3.7), plank 11.3, voices 15.3, plank end 10.8, bedroom 19.9; all speech 10.7 dB. The start section is still 1.2 dB under the +10 target: the weather bed at 5-30 s.
- Not verified on a device: the privacy strip on a real APK (`Assets/Plugins/Android/AndroidManifest.xml` is regenerated by Meta's tools with the GUID on every run; the strip runs on the Gradle project at build time), the trainer controls, the limiter on Quest audio, Stage tracking, the pause paths with a real headset.
- Follow-up 2026-12-09 (user approved): boots v2 and the trimmed brick pallet and cement bags exported to Assets (`boots.py`, `site_props.py`; v1 boots script kept in `Backups/removed_2026-12-09/Tools/Blender/`); boot leather in Unity is matte tan (0.46, 0.36, 0.25), smoothness 0.12. Opening trim in `FilmAudio` (`openingTrim` 0.6, intro to step_on): weather loops, car passes, horn and side gusts; rain and traffic return to the full bed at step_on. Re-measured: start 10.3 dB, plank 11.9, voices 15.5, plank end 10.9, bedroom 19.9 (all sections over +10); -18.3 LUFS, peak -1.00 dBFS. Tests EditMode 91/91, PlayMode 23/23.

## Vehicles v7: rebuild started 2026-12-09 (user: "the vehicles are not good; research, go step by step, build one good vehicle, a subagent builds it and you audit")
- Research (CC licensed photos, real dimensions, readability at 10-40 m, techniques): `C:\Projects\turkey-street-references\vehicles\` (PROPORTIONS.md target sedan 4.50 x 1.78 x 1.48 m, wheelbase 2.64; READABILITY.md; TECHNIQUES.md; SOURCES.csv).
- Fixed review renders for every version: `Tools/Blender/vehicle_review.py` (side, front, top orthographic, front and rear 3/4, plank view at Quest 2 pixel density). v6 baseline: `Logs/blender/v7/review_v6_baseline.png`.
- New generator `Tools/Blender/vehicles_v7.py` (only the compact sedan so far): body lofted from stations with character lines as sharp edges and weighted normals; quarter glass; real tyre and rim profile; per-model 1024 texture baked in Cycles (AO, panel lines, lamps, plates, rim spokes, fake interior under the glass), smoothness in alpha, paint colours composited from one bake. Outputs only to `Logs/blender/v7/` (6 colours incl. taxi, near 3,962 tris; `LOD1/` far versions sharing the same texture). v6 script kept as `Tools/Blender/previous/vehicles_v6.py`.
- Stages 1-5 audited and accepted by the lead (`Logs/blender/v7/stage*_review.png`, `stage5_closeups.png`). LOD1 nose fixed and accepted: 540 tris per colour (taxi 552), smooth nose, headlamp faces on the real lamp texels (`stage5_lod_check.png`); at 20 m its bumpers and tail are still flat paint, at 40 m it matches the near car.
- 2026-12-10 (user: put the new sedan in, desktop build): v7 sedans (white, silver, black, blue, red) and the taxi copied over `Assets/Models/Vehicles/Sedan_*`, `Taxi_taxi` (+ `LOD1/`, + `<name>.png`); old ones in `Backups/removed_2026-12-10/Models/Vehicles/`. `VehicleKit.Material(model)`: a per-model material (`Assets/Materials/Site/Vehicles/Vehicle_<name>.mat`, texture mipmapped, ASTC 6x6 at 1024 on Android) when `<name>.png` exists, else the shared palette; callers in SiteDetails and SiteGreyboxBuilder pass the model; the 19_car_close snapshot accepts any `Vehicle*` material. Tests EditMode 91/91, PlayMode 23/23; snapshot `19_car_close` shows the new sedan facing and grounded. Desktop exe rebuilt (`Builds/Desktop/YuksekteCalisma.exe`, data 01:43); APK not rebuilt. Hatchback, van and box truck still v6.

## 2026-12-10: black ground under the plank, traffic, variant builds

- **Black hole under the plank (vertigo Stretch).** The ground under the neighbourhood was a 700 m box with only far
  corners, so the vertex stretch (`_VertigoArea` around the plank) never moved it; the stretched streets sank below it
  and the gap showed its unlit top as black. Now `SiteGreyboxBuilder.GroundPlane`: a 4 m grid 72 m square around the
  plank, closed by an outer ring to 350 m. Checked with a temporary PlayMode capture (look down 60 deg, 1 s before
  `kick`): the street renders. Thin dark slits remain at some curb edges at full stretch.
- **Plank traffic.** Cars went into the left side street, under the plank and straight back out to the main road.
  The right side street (R0) is now southbound too (`StreetTraffic.SideStreetIsSouthbound`), the plank route drives
  on down R0, east along cross street -60 and out up the next northbound street (`NextNorthboundStreet`, x = 62). The
  L0 pair loop leaves by the same street. Parked cars on R0 now face south.
- **Scripted truck.** It drove straight along the plank street through both rows of flats. `ScriptedMover` now takes
  a path; the truck comes 100 m along the main road's outer lane, turns into L0, under the plank, down R0 and away into
  the cross street behind the flats. `FilmDirector` schedules it at `step_on`, LeadTime early, so it is under the plank at
  `nobody` + `truckUnderPlank` (8 s, replaces `truckDelay`). The spray sound starts 5 s before the plank.
- Tests: EditMode 92/92 (new `ScriptedTruck_KeepsToTheStreets`, one-way test updated), PlayMode 23/23.
- **Variant builds** (`Assets/Editor/VariantBuilds.cs`): one build per vertigo variant, all with the Void fall.
  Desktop: `-buildTarget Win64 -executeMethod VariantBuilds.Desktop` to `Builds/Variants/<n>_<Variant>/`.
  Quest: `-buildTarget Android -executeMethod VariantBuilds.Quest` to `Builds/Variants/WorkingAtHeight_<n>_<Variant>.apk`,
  each with its own application id (`.v<n>`) and name so all four install side by side.

## 2026-12-10: dark fog vertigo, plank creaks on the words

- The user rejected all four distortion variants (the world visibly warps, and looking around makes it worse) and
  chose **DarkFog** (`VertigoVariant.DarkFog = 5`), now the default in `PrototypeSettings`. From `step_on` the fog
  closes in to `darkFogStart`/`darkFogEnd` over `darkFogRampTime`, fully at `sway`; it breathes a little with each
  heartbeat (`darkFogPulse`). Cleared at the kick, before the void. `SceneEffects.SetDarkness`, driven by
  `FilmDirector.UpdateDarkFog`.
- Fog is now radial and per pixel (`VertigoSimpleLitForwardPass.hlsl`: distance from the camera, not view depth), so
  the dark edge is a circle that does not swing with the head and does not flicker on large triangles.
- Background and sources: `docs/references/vertigo_research_2026-12-10.md`.
- **Plank creaks on the narration's words** (word times from the separated voice, faster-whisper): `step_on` creaks at
  +1.6 / +2.5 / +3.9 s ("kalasin" / "cikiyorsun" / "cikmaman gerektigini"), `one_more` at +0.8 / +2.2 / +3.6 s
  ("atiyorsun" / "durduramiyorsun" / glide end). Before, one creak played on each cue's first word, before the foot
  landed. The slip (plank jolt, boot squeak, a creak, haptic) moved from `slippery` (76.3, "Kalas islak") to
  +`slipDelay` 3.6 s = 79.9 ("ayakkabinin alti kayiyor"). All offsets in `PrototypeSettings` ("Plank creaks").

## 2026-12-10: torso, paving joints, side-street markings, cars and people, legs in the fall

- **Torso.** Looking down showed only the flat top of the hips. `Tools/Blender/boots.py` now also builds `Torso.fbx`
  (work jacket from inside the belt to the chest; v3 flat in front, about 0.05 m ahead of the hips' centre, still behind
  the eyes; 1,040 tris). `FeetStandIn` stands it on the hips and stretches it so its top stays `TorsoClearance` (0.22 m)
  under the eyes. Preview: `Logs/blender/torso_preview_straight_down.png`. Material `Jacket` (dark grey-green).
- **Paving joints.** Pavement and asphalt boxes now take world-space UVs (`SiteLook.BoxMesh(size, wholeBays, anchor)`),
  so the paver pattern runs on across the joints instead of restarting in each piece. A faint line can remain where
  two pieces meet (each piece has its own lightmap).
- **Side-street markings.** Side and cross streets get a dashed centre line (2 m dashes, 4 m gaps, broken at the
  junctions) and a stop line at the main road (`SiteDetails.SideStreetMarkings`; they were unmarked on purpose before).
- **Cars and people.** `StreetTraffic` cars never knew about pedestrians. Now every `TrafficYield` person (the four
  sidewalk walkers and the scripted pedestrian) makes a car in whose path they are slow from 12 m and stand 4 m short,
  with no give-up timer (`StreetTraffic.YieldFactor`). Checked by playing the whole film in the Site scene to the kick
  (temporary test, moved to `Backups/removed_2026-12-10/Tests/`): without yielding no car came within 0.3 m of a
  person in that run (closest 0.67 m, a walker at the plank-street corner), but nothing prevented it; with yielding
  also none (closest 0.52 m: the scripted pedestrian steps off the curb next to a waiting car).
- **Legs in the fall.** `FeetStandIn.Hidden`: boots, legs and torso are hidden at the kick (the upright legs dropping
  under the view looked wrong) and come back in the black.
- Tests: EditMode 93/93, PlayMode 24/24 (2 ignored).

## 2026-12-10: sidewalk seams, gloves and arms, flicker audit

- **Sidewalk seams.** The faint line between sidewalk pieces came from lightmap resolution: the inner sidewalks near
  the plank baked at the Surroundings scale (0.3) next to the Street pieces (1). `ConfigureStatic` gives every inner
  sidewalk within `RowHalf + 3` m of the plank axis the Street scale.
- **Torso slimmer.** `boots.py` torso sections v2 (slimmer, chest leaning back), `TorsoClearance` 0.30 m. Looking
  straight down the belly still covers the heels: the boots stand under the body, behind the eyes; the toes show.
- **Gloves** (`HandGloves`, built by `SiteGreyboxBuilder.BuildGloves`): tracked hands wear the work-glove material
  (`Glove`) from the watch moment to the black. Gloved fists on the controllers and short jacket sleeves were built the
  same day and dropped at the user's review (they looked cut off from the body); the models and `hands.py` are in
  `Backups/removed_2026-12-10/`. With controllers no hand is shown, as before. The wristwatch is unchanged and sits
  on the left wrist (tracked hand or controller).
- **Flicker audit** (user report: some assets flicker when looking around). `Assets/Editor/FlickerAudit.cs` lists
  faces of different renderers that face the trainee and lie in one plane, or closer than twice the depth resolution
  at their distance (near 0.1 m, 24-bit), plus very thin objects. Output `Logs/flicker_audit.md`. Found and fixed:
  - building columns flush with slab edges, brick infill and hoarding, right under the plank (columns 0.40 to 0.42 m);
  - curbs flush with the sidewalk side faces along every street (curbs 4 mm proud, painted ends 3 mm more);
  - main-road paint 1.2 cm over the asphalt (now 4 cm; it fought beyond about 100 m);
  - shop sign faces 6 mm and shop interiors 15 mm in front of their boards and glass (now 15 mm and 30 mm);
  - industrial trim bands 4 cm proud (now 8 cm), sawtooth roof teeth sharing end planes (every other one 6 cm
    shorter), AC units flush with the balcony walls (1 cm smaller).
  - Left: small curb end faces at junctions (0.1-0.35 m²), fence posts and wires far off. Moving objects (cars,
    walkers) are not checked: in the saved scene they are pooled at the origin.
- Render budget test: limit for non-static renderers raised from 150 to 160 (torso parts).
- Tests: EditMode 93/93, PlayMode 24/24 (1 ignored).

## 2026-12-10: planted steps, bending plank, boots on the plank, traffic at junctions

User review of the desktop build: boots sank into the plank at the start, the steps looked like a walk animation,
cars drove into each other in a few places, the plank went into the concrete while swaying.

- **Boots on their own surface.** Each boot stands on the highest surface under its toe and heel
  (`FeetStandIn.StandOnSurface`): at the plank's start the root stood on the slab while the boots were over the plank.
- **Planted steps** (`FeetStandIn.StepFeet`): a boot stays on its spot while the body is carried over it; the trailing
  boot lifts heel first, swings past the other and sets down heel first (0.55 s, 0.06 m lift, lands 0.15 m past the
  body), one boot at a time with a 0.2 s pause; when the glide stops the trailing boot is brought up beside the other.
  Checked frame by frame in the first glide: left, then right, alternating, the planted boot never slides.
- **The plank bends** (`PlankMotion`): side, dip and rock are applied to the mesh vertices over the gap, most under
  the trainee (`BendWeight`, quarter sines to the slab edges), nothing on the slabs; the transform stays at rest. The
  plank mesh is cut into 10 cm strips along its length (`SiteLook.BoxMesh` zSegments). The boots read the bent top
  (`PlankMotion.TopAt`). Checked from beside both ends during the sway: the ends lie on the slabs.
- **Traffic at junctions** (`StreetTraffic`), found by playing the whole film and testing every pair of vehicle
  footprints each frame (temporary test, in `Backups/removed_2026-12-10/Tests/`): 4 overlaps before (a car turning
  into a truck beside it, cross traffic at junctions, cars driving on after the 4 s give-up timer). Now: real vehicle
  sizes from their meshes (trucks are twice a car), crossing bodies count only when they reach out in front of the
  bonnet, a car about to turn checks from the poses it will have and gives way to cars coming up in the lane it turns
  into, and two cars waiting for each other resolve by who is further on (the give-up timer is gone). Four full runs:
  no overlaps, longest standstill 1.4 s.
- Tests: EditMode 94/94, PlayMode 24/24 (1 ignored).
- **Standing and the lower body** (same day, user: "the trainee seems to lie, not stand", then "the legs look like
  pipes" and "the body is cut off"): when a glide stops both boots step back under the body (they had stayed 0.3-0.4 m
  ahead, slanting the legs); boots set down 0.06 m past the body (was 0.15). Trouser legs reshaped in
  `Tools/Blender/boots.py` (hem breaking over the boot, narrow shin, calf, knee forward, thigh widening, no wider than
  the hips). The hips were a subdivided box that shrank to a ball narrower than the legs, so the leg tops stuck out:
  now a lofted trouser seat from the crotch to the belt that holds the leg tops, with a belt band the jacket hem
  tucks into. A longer jacket over the hips was tried and dropped (the user wants the waist and belt visible).
  Torso v3: flat front, about 0.05 m ahead of the hips' centre. Checked only from the trainee's eye.
- **Parts fitted together** (user: "the parts are fine, they do not sit on each other"): checked from the eye at
  pitch 55/72/88 and yaw -35/0/+35. The trouser seat and belt now fit just inside the jacket hem (the seat bulged out
  on both sides), the seat is no deeper than the thigh tops and the crotch is higher, so the thighs come out under the
  belt; the body keeps facing along the plank while the head looks around and turns only past 50 degrees
  (`FeetStandIn.BodyForward`; before, looking aside turned the boots across the plank). A wider jacket hem was tried
  and dropped: it hid the belt and the legs.

### Idea kept for later (user, 2026-12-10): a taller torso

The user likes the body as it is now but wants this idea kept: raise the jacket's top toward the eyes with the camera
unchanged (`FeetStandIn.TorsoClearance`, now 0.30 m under the eyes). Preview from the eye (`Logs/tall_torso.png`,
clearance 0.30 / 0.20 / 0.12 at pitch 45 / 62 / 80): no change at 45 and 62 degrees; at 80 degrees the jacket fills
more of the view and, because the chest leans forward in `build_torso`, starts to hide the boots at 0.12. If taken up:
try 0.20 with an upright chest (no forward shift in the upper sections), so the body reads fuller and the boots stay
in view. 0.22 was tried once before and hid the boots on the plank (with the old, deeper torso).

## 2026-12-11: first headset run (editor over Virtual Desktop)

User feedback: steps good, plank bend good, no sickness, the body stayed along the plank when turning the head.
Fixed:
- **Looking far down the body swung round by 90 degrees.** The head's facing fell back to `-head.up` when the
  forward vector was vertical, which points backward. Now `FeetStandIn.HeadYawForward` fills in with the up vector
  (steady at any pitch) and the body keeps its facing while the head looks more than ~58 degrees down.
- **The fall went straight down through the plank.** The fall now slips off the side the plank swings to
  (`RigPlacement.FallSlip`, 0.5 m by a drop of 1.2 m, so the eyes clear the plank before they reach its top;
  `FallSide` set at the kick from `PlankMotion.Side`, else the head's lean).
- **Cars overlapped once or twice.** The overlap check had sized every traffic vehicle as a car (trucks are twice
  as long); with real sizes and long frames (`-trafficDt 0.05`, the editor streaming to a headset) a side-street car
  turning into a main-road truck reproduced. Added a last guard: a step that would put a car's footprint onto another
  vehicle it was not touching is undone (`StreetTraffic.MovedIntoAnother`). Checked at 20 fps, 30 fps and real frame
  times over the full film: 0 overlaps, longest standstill 1.0 / 2.1 / 3.5 s.
- Particle warning "velocity curves must all be in the same mode": the fall streaks mixed constant modes.
Open from the run: "the body looks mismatched when looking down" (details pending from the user); the headset showed
the real room now and then: the guardian boundary (stationary boundary radius ~1 m; leaning or stepping out shows
passthrough; not controllable from the app over PC streaming).
Tests: EditMode 96/96, PlayMode 24/24.

## 2026-12-13: APK with the headset-run fixes; device test waiting for developer mode

- `Builds/WorkingAtHeight.apk` rebuilt 2026-12-13 04:18 with the 12-11 fixes (body facing when looking down, fall
  slipping off the plank's side, traffic footprint guard, particle warning). Desktop exe rebuilt 04:14.
  Tests after the build: EditMode 96/96, PlayMode 24/24 (1 ignored).
- Not tested on the headset yet. The Quest (serial 1WMHHB4EV62165) shows in `adb devices` as `unauthorized`, but the
  headset has no Developer tab in Settings: developer mode was never enabled. It needs a Meta developer organization
  and a verified account first (developers.meta.com/horizon/manage/organizations/create/, then .../manage/verify/),
  then the Developer Mode toggle in the Meta Horizon phone app, a headset restart, and the USB debugging prompt.
  The user does not have the account passwords at hand; put off.
- Once authorized, the device pass is: install the APK, play the film through with a recording, frame rate against
  72 fps on Quest 2, logcat for errors, and whether the real room still shows through when running on the headset
  itself (it did over Virtual Desktop).
- adb note: the Bash tool ends the adb server with each command, so the headset prompt would vanish; keep the server
  alive in a background command while waiting for the prompt.
- Open: in the first `pipeline.sh ship` run of the night the PlayMode step and three APK tries exited with code 127
  right after start (no error line in the logs); a second run of each alone succeeded. Cause unknown; it coincided
  with the headset being plugged in and the adb server being restarted.

## 2026-12-13: headset-free review (four read-only agents, every finding checked before a fix)

The user asked for a detailed check without the headset. Four agents read the code (fall, body, traffic, device
path); each finding was reproduced with a failing test or a measurement before it was fixed. Probe images (eye view)
are in `Logs/probe/` (`before_*`, `after_*`, `after2_*`).

**Fixed and measured**

- **Fall went through the plank** (user, headset run). The sideways slip went to the side the kicked plank snaps to,
  so a centred or left-leaning trainee passed 0.00 to 0.10 m from the plank. Now `RigPlacement.FallSide` is set at the
  kick to the side away from the plank's centre (`FallSideFor`), and only for the variants that pass the plank (A,
  Void). Probe on the real scene: nearest eye-to-plank 0.50 m centred, 0.40 m leaning right, 0.80 m leaning left
  (was 0.098 m). Test: `Fall_PassesWellClearOfTheKickedPlank_WhicheverWayTheTraineeLeans`.
- **Body mismatched when looking down, ~90 degrees when looking far down** (user). Causes found: the body kept its
  old facing after the rig was placed anew; the facing froze above 58 degrees of pitch and jumped when it thawed; the
  heading came from the projected forward vector, which swings by up to 37 degrees when a tilted head nods; the root
  followed the eyes instead of the neck, so nodding slid the body 3 to 6 cm; steps went along the body axis instead
  of the way the trainee was carried. `FeetStandIn` now takes the heading from the head's right vector, pivots at the
  neck (0.075 m below, 0.0805 m behind the eyes), eases back to the scene axis after a glance, and resets on
  re-placement. Probe sweeps: largest root step 0.15 cm (was 5.98 cm), heading steps 0.10 degrees at pitch 88.
  `RigPlacement.HeadYaw` uses the same heading (bedroom placement was 44.6 degrees off for a head hanging down and
  tilted).
- **Boots hovered 8 cm at the start spot; plank edge too wide; crouch.** Boots sample the surface under their own
  centre, the plank's rest bounds are used (not the widened renderer bounds), the step onto the plank is eased over
  8 to 10 cm, the torso stays 30 cm under the eyes down to a 0.6 m crouch (was 8.4 cm at 1.2 m).
- **Cars overlapped; cars stood still for good; vehicles touched the pedestrian.** Three separate causes:
  1. The 12-11 guard (`MovedIntoAnother`) made a turning car and a main-road truck block each other for good: 5 of 8
     film runs had a standstill of 11 to 100 s. The earlier check only logged it.
  2. The film's scripted truck was outside the traffic rules and drove through about one vehicle per pass (8 to 14
     overlaps per 600 s with a pass every 45 s), also on the plank street right under the trainee. Likely what the
     user saw.
  3. Vehicles were posed at their centre along the route's tangent, so the tail swung out in every turn (a truck's
     by over 2 m); with the pedestrian replayed in the check, a vehicle touched them in 15 of 126 crossings.
  Changes: `MainRoadTrucks` drive west only (the eastbound outer lane is crossed by every turning car); the scripted
  truck drives in the cars' lane, joins the traffic rules (`StreetTraffic.Join`, `SpeedAmongTraffic`, `SteppedInto`),
  starts where there is room (`ScriptedMover.FreeStart`, between 100 and 50 m west of the plank's line, behind the
  rows of flats as seen from the near half of the plank; a start further out was tried and dropped, because the film
  starts the truck on the `step_on` cue and the drive must fit in the 13.8 s to its moment: it is 12.6 s now, and
  `SiteSceneTests` checks it) and paces itself (0.7 to 1.3 x speed) to be under the plank on time; vehicles keep both axles on the route in a turn
  (`AxleFromCentre`); the pedestrian crosses within 4 m of the plank's line (was 7 m) and stands rather than walk
  into a vehicle's side (`BesideVehicle`, `TrafficYield.WaitingFor`). `Footprints` no longer allocates.
  New permanent check `SiteTrafficTests` (PlayMode, real scene, fixed frame steps and seeds, a truck pass every 45 s
  with the pedestrian as late after it as in the film). 21 runs x 300 s at 10, 20 and 30 fps: **0 vehicle overlaps,
  0 people touched** (last sweep of the final state; three sweeps in a row at 0 overlaps), longest stand 20 to 27 s
  (a car waiting for a gap at a junction; the deadlocks stood 74 to 390 s), truck under the plank up to 4.0 s late
  (in an earlier sweep about 10 s late in 4 of 126 passes, when it had to stop for the pedestrian).
  In the film itself (probe, real time): fixed film, truck under the plank at `nobody` + 12.1 s (planned + 8; held up
  by cars) just as the pedestrian set off, who crossed the plank's line 3.4 s later with the truck gone; in a
  VoiceWaits run at `nobody` + 8.2 s.
  Limits in the test were set after measuring: stand 60 s, truck 20 s late. Wider runs:
  `-trafficRuns "0.05:1;0.1:2" -trafficSeconds 600`.
  Seen once: `Pipeline.Scene` ended with "Timeout after 300 seconds while waiting async operations"; the pipeline's
  second try passed.
- **Device path** (read from the SDK source, not seen on a headset):
  - Hand skeleton and mesh types were the old OVR ones; the project runs the OpenXR hand skeleton, so the hands could
    stay invisible or bind wrongly. `XrSetup.AddHand` now sets `XRHandLeft/Right` and unpacks the prefab instance:
    as a prefab instance the left hand's types were dropped from the scene file (the SDK corrects the prefab in
    memory, so "no difference" was saved). `SiteSceneTests` reads the scene text for 4 and 5.
  - `OVRMeshRenderer` puts its own material back every tracked frame, so the gloves would last one frame.
    `HandGloves` now tells it (`SetMaterial`). Test: `Gloves_AreKnownToTheSdksHandRenderer_SoTheyStayOn`.
  - Headset off for over 60 s went back to idle only if tracking came back first; now whichever order
    (`longestAway`). Test: `HeadsetOffForLong_GoesToIdle_AlsoWhenTrackingComesBackLast`.
  - `AndroidPrivacyPostprocess` ran before the SDK's own manifest step, which put the telemetry project id back.
    Order raised to 100000. **Not verified**: needs an APK build, then read the built manifest for
    `com.oculus.telemetry.project_guid`.

**Open: needs the headset or a user decision**

- Fall slip (0.5 m sideways over the first 1.2 m of drop) against DESIGN 12.3 "straight down": comfort cannot be
  judged without the headset. Alternative: straight drop with a larger plank snap (changes the 2026-12-07 kick
  decision). Tagged `[test]` in DESIGN 12.3.
- Torso from above reads as a flat dark-green shape without shoulders or arms (`Logs/probe/after2_start_p85.png`).
- Dark fog stays frozen at full during the fall in variant A with DarkFog (review fall F6).
- "Real room showed through away from the boundary": nothing in the app shows passthrough. Leading candidate is the
  Guardian: the film is placed wherever the trainee stands, also at the edge of the play area. Options: the trainer
  puts the trainee in the middle; the app refuses to start near the edge; leave it.
- Frame rate on Quest 2 is unmeasured (MSAA 4, render scale 1, no foveation level set, about 2240 rain particles, no
  occlusion culling, Android quality level Medium).
- Controllers lying in view may take the hands' place; the system pinch gesture; app suspend; no spatializer (the
  voice "behind you" is plain stereo); a possible hitch when the Void variant hides the street.
- Low priority, not fixed: the drop is not clamped if the narration clock stalls (fall F8); the kick does not check
  for a head that stepped back over the slab (F9); the Void variant does not hide cars activated after the kick
  (F10); the fall slip eases in and stops within 0.5 s (F4); traffic allocates per frame (boxed enumerators,
  `new Active`) and checks every pair; a truck cab sweeps a sidewalk corner in a turn; cars stop for walkers on the
  sidewalk in the plank-street turn; stops are instant; a car waits up to about 25 s for a gap at the two side-street
  junctions.

**First run on the device, when developer mode is on**: install, check hands visible and gloved in the dream, film
through with a recording, the voice stopping and going on cleanly at a wait (seek and resume of the streamed clip
are proven in the editor only), palm and watch detected by the tracked hands, a real step onto the plank, frame rate (OVR Metrics), logcat, headset off for 10 s and for 70 s, Guardian edge,
controllers in view, the fall's slip for comfort, the built manifest for the telemetry id.

**Builds are stale**: `Builds/WorkingAtHeight.apk` (2026-12-13 04:18) and the desktop exe predate all of the above.
Not rebuilt (builds only on request).

## 2026-12-13: interaction, slice 1 (model B: the voice waits)

User decisions 2026-12-13: the experience is to be interactive ("whatever the recording says, have the trainee do it,
inside tight limits"), model B (the voice waits), build it with an agent, check it, have another agent test it.
Plan, action table and build contract: docs/INTERACTION_PLAN.md. A baseline of scripts, tests and docs from before
the build is in `Backups/snapshot_2026-12-13_pre_interaction/`.

**Built** (by a build agent from the contract; read line by line and compiled by the supervisor)
- `CueTimeline`: gates. The clock stops at a closed gate at the end of a line, the narration pauses on that sample
  and resumes from it; `Holding`, `HeldFor`, `TotalHeld`, `AddGate`, `Tick`. A hold is not a pause: headset off stops
  the hold's timer too.
- `GuidedActions` / `GuidedAction`: eight actions (palm, factory, watch, look around, look across, look at the
  plank, the step onto the plank, one more step), each with its window, detection, limit and hold point. Not done at
  the end of the line: the voice waits 6 or 8 s, then the film does it (`Assisted`). Nothing waits from `one_more`.
- `FilmDirector`: with `PrototypeSettings.interaction = VoiceWaits` (default) the step onto the plank (dip, the void
  opening in the sound, heartbeat, glide) happens when the step action completes; a real step moves the
  stay-in-place spot; the factory lightning comes on the look or at the assist. `FixedFilm` is the film as before.
- Scene: `GuidedActions` object with its three targets, wired by `SiteGreyboxBuilder`.
- Supervisor's changes after reading the agent's report: three hold points sat inside speech or a breath (checked on
  the voice track, 50 ms RMS) and got their own lead (`factory` 18.62 s, `alone` 30.40 s, `step_on` 56.27 s); the
  plank's gaze target moved from the plank's middle to one metre onto it (a level gaze counted as "looking down at the
  plank"); the audio mixdown and the desktop self test run as FixedFilm; hold time is summed in double.

**Tested**
- Acceptance tests written by a second agent from the contract text only (it was told not to read the
  implementation): `GuidedActionsTests` (EditMode, 47) and `GuidedFilmTests` (PlayMode, 10). First run: one failure,
  `TotalHeld` 46.015 s against 46 s plus one frame: float drift over a few thousand frame times, fixed in the clock
  (not in the test).
- Suites: EditMode 156/156, PlayMode 36/37 (1 ignored: the mixdown).
- Real scene, real voice clip, real time, nobody acting (temporary probe, `Backups/removed_2026-12-10/Tests/
  GuidedProbeTemp.cs`, `-guidedProbe`): every hold stops the voice on the gate's sample and resumes from it (film
  and voice positions equal to the millisecond, playing again 0.5 s later), voice-to-clock drift at most 43 ms, kick
  at 108.40 s of film time, run 169.5 s on the wall clock with 34 s of holds. A level gaze completes `factory` and
  `must_cross` at once; looking down 60 degrees the whole time completes `plank` only (40 s of holds, 175.4 s).

**Not built, open**
- The harness (grab, turn, put back), hints (glow on the thing, ghost hand), arms for balance, the bedroom body check.
- No answer yet for `alone` and `must_cross`; `plank` answers with a creak only.
- While the voice waits the rain and wind beds come up again (`FilmAudio`: no line duck during a hold; not listened
  to, no test covers the sound), but sounds timed on film time (car passes, gusts) stand still.
- A level gaze counts as looking at the factory and across: `factory` completed 0.5 s into its line in the probe, so
  the lightning answers before the voice has named the factory. Left as it is; to be judged on the headset.
- Real steps and the Guardian: two real steps of 0.25 to 0.45 m take the head up to 0.9 m from where the trainee
  stood, against a stationary boundary of about 1 m. The trainee has to start well inside the play area, or seated
  trainees are carried (decision 3).
- Real scene with a real step (probe, head turned 30 degrees at the start, 0.3 m along the plank 1 s into the line):
  `step_on` Done at once, no hold, glide follows.
- The harness line has no silence before the next line (quietest point 34.90 s, -41 dB): hold point to be decided.
- Needs the headset: whether hands are tracked well enough for palm and watch in the dark scene, how a real step
  followed by being carried feels, whether the waits weaken the pull of the voice (VISION open question), how long a
  wait may be.
- Decisions 2 to 6 of the plan still run on defaults (hints on the thing itself, seated trainees carried by the
  scene, nothing stored, controllers as fallback, no written brief from the client).

## 2026-12-13: second headset run (editor over Virtual Desktop, interaction slice 1)

- Recorded with the new editor-only `Assets/Editor/PlaySessionRecorder.cs` (Game view every 2 s, state every 0.5 s,
  `Logs/playcap/<start>/`). The 2 s Game view capture itself costs frames (dips to 47 to 50 fps right after each
  shot); lower it before judging hitches.
- **Real room seen through the scene: Virtual Desktop's own "environment" passthrough option** (Streaming tab).
  Turned off by the user, gone. The app's blend mode is opaque and Virtual Desktop gives the app no passthrough
  extension. Add to the trainer brief for any Virtual Desktop run.
- **No hands over Virtual Desktop**: it enables `XR_EXT_hand_tracking` but not `XR_FB_hand_tracking_mesh` or
  `_capsules`, which the Meta SDK's hand mesh needs. The watch then sits at the assumed controller spot by the left
  hand anchor and looks unattached. On the headset itself the FB extensions are there (not checked yet).
- Run: film to the end, 26 s of holds; done by the trainee: watch, look at the plank, the step onto the plank
  (2.9 s into its line); assisted: palm, factory, look around, look across; no second step.
- User feedback (to act on): no hands; watch unattached and readable from behind; no walking (walk mode was
  expected); leaning far down shows the body is incomplete; a teleport or freeze when stepping onto and off the
  plank; harness cannot be taken; inner voices: the woman from the right, the man from the left and around, harder;
  no hint text and arrows after a wait; start text to say "press any button when ready"; the stay-in-place text and
  dim to change now that there is walking.

## 2026-12-13: interaction slice 2, parts A and B (walk only, the voice waits with hints)

Built by two agents from the contract (docs/INTERACTION_PLAN.md, slice 2), read and compiled by the supervisor; the
acceptance tests by a third agent from the contract text. Snapshot before: `Backups/snapshot_2026-12-13_pre_slice2/`.
- Part A: the run starts with any of the four triggers; gloves on the held controllers (`ControllerHands`, pose on
  the controller assumed `[test]`); the voice waits until each action is done (`waitForever`), `one_more` too, hint
  text and arrow after 6 s (`HintDisplay`); trainer escape: both index triggers held 2 s (desktop: N); watch face only
  from the front; voice A (woman) right of the head, B (man) left, +3 dB, with two delayed doubles.
- Part B: `VoiceWaits` is walk mode: real walking plus left stick walk (0.6 / 0.35 m/s), right stick snap turn 30
  degrees (`WalkControls`, new `RigPlacement` offsets walk and turn); DESIGN 11.5 limits as transparent walls
  (shown within 0.25 m); `step_on` at s >= 0.3, `one_more` at s >= 1.2; landing sound and heartbeat at the first
  s > 0 after `step_on`, no dip, no glide; backward limit 0.6 after `one_more` once reached.
- Supervisor's fixes: a duplicate local (CS0136); the `one_more` hold point moved from 99.05 s (inside a breath) to
  the silence at 98.35 s (lead 0.85, only when it holds); the `one_more` hint arrow pointed back at the feet (target
  4 m ahead now); wall show distance 0.4 to 0.25 m (a centred head on the plank is 0.35 m from both side walls); the
  renderer guard 160 to 170 for the eight walls (off while invisible).
- Tests: EditMode 225/225, PlayMode 40/41 (1 ignored: the mixdown). Street sweep 21 x 300 s: 0 overlaps, 0 people
  touched; one earlier 300 s run had one overlap of the truck and a car turning out of the cross street at the
  truck's start (x -99), not seen again.
- Not built: part C (harness, upper body). Not checked without the headset: glove pose, hint legibility, stick
  comfort, wall look, inner voice placement by ear.

## 2026-12-16: third headset run (editor over Virtual Desktop, slice 2) and slice 3 start

- Feedback from the run is in docs/BACKLOG.md (hands too basic, watch strap not on the wrist, no steps when walking,
  harness cannot be taken, the right stick turns in steps, hints can be missed; walls; early fall).
- User decisions the same day: walls stay; early fall approved (VISION "Early fall"), its narrator line an empty slot
  for later recording; smooth turn like a mouse; do every backlog fix and part C with agents, audited one by one, then
  one general test; scene rebuilds and tests without preview approval, exe and APK at the end.
- The hands seen were the primitive gloves on the controllers; the watch is the bedside model (strap lying open), so
  it cannot sit on a wrist.
- Contract: docs/INTERACTION_PLAN.md, slice 3 (W1 hints and smooth turn, W2 hands/watch/arms/steps, W3 harness,
  W4 early fall). Baseline copy: `Backups/snapshot_2026-12-16_pre_backlog/`.

## Slice 3 (2026-12-16): every backlog fix and part C, built by agents, audited one by one

Contract: docs/INTERACTION_PLAN.md "Build contract, slice 3" (with its build notes). Each step was built by one agent,
read and checked by the supervisor, then a separate agent wrote acceptance tests from the contract text only
(`Slice3AcceptanceTests`, `Slice3AcceptanceFilmTests`: 48 tests).

- **W1 hints and smooth turn.** The hint panel follows the head's pitch (clamped -55..+35) and yaw with a 0.35 s lag;
  a 0.3 m arrow under the text points at targets within 25 degrees, otherwise sits on a 20 degree ring on the target's
  side; a target nearer than the panel (palm, watch, harness) gets the projected direction, never pointing back at the
  eye. Right stick: smooth turn by default (dead zone 0.15, up to 90 deg/s, rate eased over 0.1 s, vignette in
  proportion to the rate); snap turn with `smoothTurn` false.
- **W2 hands, watch, arms, steps.** `Tools/Blender/gloves.py`: gloves holding the controller grip (2,062 tris each,
  `SleeveEnd` and `WatchMount` empties), a worn wristwatch whose strap closes round the cuff, jacket sleeves (upper arm,
  forearm) and `Torso_v4` with a closed collar and shoulders (`Assets/Models/Hands`, `Assets/Models/Boots`; old
  `Torso.fbx` moved to `Backups/removed_2026-12-16/`). The watch sits on the left glove's `WatchMount`. `ArmRig`: two-bone
  arms from the torso shoulders to the glove's `SleeveEnd` (0.30 + 0.192 m, stretch up to 10 %, then short). The torso
  is stretched from the level eye height, so the shoulders do not move with a nod. Walk mode: world-planted boots that
  step when the body is 0.2 m from their middle or has turned 35 degrees; FixedFilm keeps the glide steps.
- **W3 harness.** `HarnessGrab`: hand or index trigger (or a pinch) within 0.15 m of the harness takes it; it follows
  the hand; released within 0.4 m of the pallet top it goes back (0.3 s), elsewhere it falls to the slab or plank, over
  the gap to the street (hidden after 2 s); slips at `must_cross`; back at Idle. Guided action `harness`, hold at
  41.1 s (quiet 40.75-41.40 s on the voice track), done after 1.5 s held while looked at within 30 degrees. Desktop
  preview: hold G to grab.
- **W4 early fall.** In a VoiceWaits run before `kick`, the head over the gap more than 0.45 m from the plank's rest
  line (0.85 m at the slab corner, s <= 0.25) for 0.6 s: instant black with the fall rush, site sound off, open actions
  `Cancelled`, 2 s of black, the empty `FilmAudio.earlyFallLine` slot (narrator line to record), then the timeline jumps
  to `black` and goes on to the bedroom and `end`. The stick can never cause it. The plank's side walls stand along
  the whole gap (`WalkLimits.plankSidesTo`), so they warn before it also before `step_on` (the one gap the acceptance
  tests found; fixed by the supervisor).
- **Docs:** DESIGN 11.5, 11.6, 11.9, the principle and 6.2 notes, BUILD_BRIEF 10, INTERACTION_PLAN B2/B3 and slice 1
  test 7 rewritten for the early fall; BACKLOG fixes marked built, the wall replacement marked declined.

Results (general test 2026-12-16 10:47, `Tools/pipeline.sh test all`): EditMode 346/346, PlayMode 53/54 (the mixdown
skipped as always), no `error CS`. RenderCost: site 242,715 triangles (limit 250k), bedroom 14,703, 164 dynamic
renderers (guard 170). Snapshots looked at: `22_eye_body_pitch45/70/88`, `22_eye_watch_glance(_close)`,
`21_harness_*`, `w3_harness_on_slab`; copies in the desktop folder `08_Eller_kollar_saat_2026-12-16`.

**Needs the headset** (nothing of slice 3 has run on one):
- the arrow drawn over the scene in both eyes, and how the panel trails during a fast turn (about 31 degrees at 90 deg/s);
- smooth-turn comfort;
- the glove pose on a real Touch controller (wrist offset `[test]`);
- straight down (pitch 88) the upper arms and torso fill much of the view: judge whether that helps or hurts the
  height;
- step cadence while walking;
- grab reach and feel; a grip held when the hand arrives must be pressed again (edge-triggered); holding the harness
  with one index trigger while squeezing the other for 2 s fires the trainer escape;
- the early-fall threshold and dwell (lean versus a real step off), the comfort of the instant black while moving,
  whether seeking the streamed narration hitches on Quest.
- The early fall cannot be reached in the desktop preview. `SiteTrafficTests` failed once after a scene rebuild (W4
  agent) and passed on the next rebuild with the same code: the traffic order depends on the rebuilt scene.
- Builds 2026-12-16 (rebuilt 11:40 after the hint fixes below): `Builds/WorkingAtHeight.apk` (94.5 MB) and the
  desktop exe, both with slice 3. The
  APK's built manifest has no `android.permission.INTERNET` and no `com.oculus.telemetry.project_guid` (the privacy
  strip, open since the 2026-12-13 review, is now verified on a real APK). Desktop self-test: the whole film (FixedFilm),
  13 shots, back to Idle; the player log's OpenXR "Uncaught Exception" reports are the usual no-headset noise.
- **Eye probe (walk mode on the real scene).** `Assets/Tests/PlayMode/Slice3EyeProbe.cs` (`[Explicit]`, run with
  `-testFilter Slice3EyeProbe`) runs a VoiceWaits film from Idle to Idle with held controllers and saves 8 eye frames to
  `Logs/probe/s3/` (palm and harness hints, harness held, `step_on` hint, the side wall before `step_on`, mid-plank
  walking, the fall, the bedroom); copies in the desktop folder `09_Yurume_modu_probe_2026-12-16`. It found three hint
  bugs, fixed the same day (INTERACTION_PLAN build note D): a near target on the gaze line got an arbitrary arrow (now
  pointed at from the arrow across the line of sight: up at a held harness); a far target in near mode put the arrow
  end-on (depth tilt now clamped to 30 degrees); the panel back was hidden by a near sleeve while text and arrow drew
  over it (back, text and arrow now one over-scene layer). After the fix: EditMode 349/349, PlayMode 53/55 (mixdown and
  the probe skipped). Left for the headset: the arrow (about 0.29 m) is longer than its slot under the text, so in near
  mode its tip touches the text and its tail passes the panel's edge; a target just past the panel and in line with the
  arrow can flip it between down and up as the head nods (about 9 degrees below the gaze for the `step_on` mark).
  In the probe's first frame only, the editor showed the water tower with a shop sign and yellow factory yards; later
  frames and the built exe show them plain (an editor first-frames artefact, not seen in a build).
- Mix after slice 3 (`Tools/pipeline.sh mix`, 11:48): -18.0 LUFS integrated, sample peak -1.0 dBFS (was -18.3 / -1.00);
  136.36 s, 159 events. The narration track reads volume 0 near 89.8 s while a placed voice speaks (by design).
  Desktop build log still counts "errors 1" (the licensing token line; the build succeeds).

## 2026-12-16 afternoon: fourth headset run (editor over Virtual Desktop) and fixes in progress (paused)

Recorded runs: `Logs/playcap/20261216_142638/` (early fall during the plank wait, harness assisted) and
`Logs/playcap/20261216_142929/` (full run, every action done by the trainee); screen video
`Logs/playcap/video/run_20261216_142848_fixed.mp4`. No errors or exceptions in the editor log.

User feedback: the wheelbarrow behind the start has bars that do not meet; the hands have no physicality and bend
unnaturally at the wrist; the hand model is poor; the held harness looks like a flat sheet and should be 3D and swing
like a real one; the walk-mode steps rock side to side; looking down, the torso is a flat plate. Supervisor's own
findings from the frames: the sleeve end shows as a hollow tube when the hand is far; legs cross or stretch into long
diagonals; the harness took 19 s and was assisted in run 1; in run 1 the head moved about 1.8 m sideways in 2 s before
the early fall (stick or a real walk: being checked).

State when paused:
- **Done, approved by the supervisor (renders looked at):**
  - Wheelbarrow: every bar joins (`Tools/Blender/scene_props.py` `wheelbarrow()`); `Assets/Models/Props/Wheelbarrow.fbx`
    replaced (same names, origin, scale, slots). Shows only after the next scene rebuild (slab props are merged).
  - Gloves v8, sleeves, Torso_v5 (`Tools/Blender/gloves_v8.py`, `gloves.py --tag v8`): real gloved hands with empty
    fists, closed sleeve hems with lining, a glove cuff reaching 4.1 cm into the sleeve, a jacket torso with volume,
    zip, pockets and muted hi-vis bands. Exports in `Logs/blender/slice4/staging/`, imported into `Assets/` on 2026-12-17 (u-body note below). All v8
    parts use one material (GlovesPalette): sleeves and torso must use the GlovesKit palette material, not the
    Jacket materials in SiteGreyboxBuilder; Torso_v5.fbx replaces the Torso_v4 path.
  - Harness v3 (`Tools/Blender/harness.py --tag v3`): `Harness_Resting.fbx` (heap on the pallet, same spot) and
    `Harness_Held.fbx` (hangs from the dorsal D-ring, 15-bone rig: `Root`, `Strap_ShoulderL/R_01..04`,
    `Strap_LegL/R_01..03`, `GripPoint` at the origin), in `Logs/blender/slice4/staging/harness/`. Not in `Assets/` yet.
    Unity work it needs: HarnessKit file names, `HarnessGrab.MeshBox` must read the skinned mesh, swap resting to held on
    grab matching the GripPoint position only, keep the held root upright, spring chains on the strap bones, snap the
    GripPoint to the hand, keep the 0.75 m hang clear of the pallet.
  - Renders: desktop folder `10_Geri_bildirim_2026-12-16/` (hands, harness, wheelbarrow).
- **Done (not committed):** gait (no side-to-side rocking, no crossing legs) and wrist (the arm follows the hand, wrist
  limits, forearm twist), in `FeetStandIn.cs`, `ArmRig.cs`, `PrototypeSettings.cs` and tests; see the u-body note below.
- **Next:** the v8 kit is imported (u-body note below); one Unity agent imports harness v3, wires the spring chains,
  rebuilds the scene, runs all tests and the eye probe; then the supervisor checks the frames and commits.

## u-body: gait and wrist (2026-12-17, headset verdict of 2026-12-16)

- **Cause of the rocking:** walk-mode hips, torso and step trigger sat under the raw neck point, so every head sway or
  lean moved the hips and stepped; the landing target counted the step time twice (boots ~0.3 m ahead) and the trailing
  boot reached ~0.5 m behind; the sideways foot choice let the legs cross.
- **Gait (`FeetStandIn.cs`, walk mode only; FixedFilm glide unchanged):** filtered body point (`walkSwayFilter`), hips
  held over the boots with the torso leaning to the neck (`LeanTorso`, at most 13 deg since round 3; the rest is the
  unseen neck), a walking gate, body facing with a dead zone (follows a head held steady under 10 deg/s for 0.8 s),
  trailing-boot trigger, crossed-foot guard, landing kept on its own side and on the plank top, hips kept between the
  boots (on one foot 0.05 m inside the planted boot), side-step leads with the boot on the side of the motion, settle
  steps aim under the body point, a turn that is over brings the boots round. Stance about hip width (+-0.11 m).
- **Round 3 (supervisor review, same day):** walking on (travel over 0.2 m/s within 40 deg of the head) turns the body
  to the travel direction over 0.3 s (the old gate read the `walking` factor, which stays near 0 in a steady gait, so
  the earlier attempt never ran): body within 15 deg 0.75 s after a quick head turn. Turning faster than 30 deg/s a boot
  6 deg behind pivots (the one further round), landing ahead by 0.45 s of the turn rate (at most 40 deg): boots trail a
  90 deg/s stick turn by 19.9 deg (was 59). Settle steps aim under the whole body point: hips rest 2-4 cm from it after
  a walk (was 7). Setting off forward counts as walking from 0.17 m, steps 0.34 s (`walkStepTime`, was 0.4): the
  trailing boot 0.27 m behind at the first step (was 0.35). `armShoulderReach` 0.09 (was 0.06).
- **Wrist (`ArmRig.cs`):** the elbow is chosen from the glove's turn (limits `armWristFlex` 60, `armWristSide` 25); near
  full reach a second try stretches the bones (up to 15 %), the scale easing 0.002 a frame and the elbow turning at most
  4 deg a frame (largest elbow move in a sweep 0.6 cm a frame); hem slide `armCuffSlide` 0.04, forearm twist 0.5; beyond
  `ArmRig.ReachLimit` straight, ending short. "Fingers up" at full reach still bends 47 deg sideways (57 at 0.06): the
  arm is straight there, so no elbow avoids it.
- **v8 kit imported:** gloves, worn watch, sleeves, `Torso_v5` from `Logs/blender/slice4/staging/` (old `.meta` GUIDs
  kept; `Torso_v5.fbx.meta` made from v4's importer settings); `Torso_v4.fbx` moved to
  `Backups/removed_2026-12-17/Models/Boots/`. Torso and sleeves use the GlovesKit palette material (no Jacket
  materials). Scene rebuilt (also picks up the wheelbarrow).
- **Open after round 3:** the site was 250,491 triangles, over the 250k guard (v8 gloves 4,936 each, sleeves 3,520,
  torso 3,176); 246,335 after the harness work, guard passes. In the recorded run (wall 150-155 s) the body is past 45 deg from the head for 2.9 s (was 4.1): the head sweeps
  ~210 deg at ~55 deg/s while the neck point moves 90-160 deg off the gaze (a glance, not a walk on), so the walk
  alignment rightly stays off and the body follows at the clamp; in the one stretch where travel was within 40 deg of
  the head (2.1 s in) the body came from 60 to 32 deg in 0.4 s.
- **Round 4, the dark blade (harness frames):** with the hand up and to the left the upper arm passed 4.5 cm from the eye
  and the headset's near plane (`CenterEyeAnchor`, then 0.10 m) cut it open into thin dark blades across the view (body
  geometry: the frame without the body had none). The black shape under the right sleeve in `11_drop_slab_rested` is the
  slab's bucket, not the body.
  - **Near clip 0.05 m** (supervisor decision): `RigPlacement.EyeNearClip`, set on the rig's `CenterEyeAnchor` camera by
    `SiteGreyboxBuilder` (saved as a prefab override in `Site.unity`; the desktop preview scene and its free camera copy
    it; nothing at run time changes it, and the XR eye projections take the camera's clip planes). Far clip stays 450 m:
    the farthest site geometry is the ground (500 m to its bounds corner) and the backdrop (300 m cylinder) beyond the
    fog end (420 m), and with a standard projection the far clip barely moves the depth precision (450 to 425 m: under
    0.01 %), so shrinking it wins nothing.
  - **Arms:** `ArmRig.SolveHand` keeps both sleeve axes `EyeClearance` (0.15 m) from each eye (`EyeHalfSpacing` 0.032 m
    either side of the centre; sleeves at most 0.054 m round). The elbow's choice pays most for passing nearer; where no
    elbow can (the arm near straight or out of reach) the shoulder end and the elbow move off the eyes (at most
    `EyeShift` 0.14 m; the shoulder end is behind the eyes) so the sleeve stays on the glove, and only what is left turns
    the arm away. No sleeve or torso vertex lies inside either eye's near plane anywhere in its view (tested to 56 by 50
    degrees) in the 8 raised and far-out poses, and within reach the sleeve stays on the glove (its hem on the cuff).
    Out of reach (the harness held high and across, 1.13 of the reach limit) it ends 0.10 m short, straight along the
    arm, as before.
  - Also: the shoulder give for a wrist past its limits is continuous (it overshot its 0.09 m budget and threw the elbow
    up to 8.7 cm in a frame), and for a smoothly moving hand the elbow moves at most 2 cm (or 1.5 times the hand) a
    frame plus what the shoulder end moves.
  - **Flicker audit** (`FlickerAudit.Run`, now `-flickerNear` to compare; it also lists the farthest geometry): site
    pairs 115 at near 0.10 before, 162 at 0.05 after raising the offsets that the halved precision reached (road paint
    6.5 cm over the street, manholes 2.2 cm higher, shop sign faces 3.5 cm proud of their boards, curbs 8 mm and painted
    ends 14 mm proud, every other sawtooth roof tooth 12 cm shorter). None of the 49 newly listed pairs has a gap under
    one depth step at its nearest point; the nearest could start to fight beyond 100 m (a painted curb), the rest beyond
    130 to 300 m, under 16 to 70 % fog. The coplanar pairs left from 2026-12-10 (62) are unchanged.
- **Early fall check** (run `20261216_142638`): a real walk, not the stick; no fix.
- **Probe:** `-quit -executeMethod BodyProbe.Run -probeLabel <label>` (segments walk, turn_side, sway, recorded, wrist,
  high; `-probeOnly gait,wrist,high` runs some), output `Logs/probe/body/<label>/`; `before`, `after`, `after2` (v8 kit,
  with `22_eye_body_pitch*` and the `Slice3EyeProbe` frames) `after3` (eye clearance at near 0.10: `high_*`
  strips and the harness probe's frames) and `after4` (near 0.05) in the desktop folder `10_Geri_bildirim_2026-12-16/body/`.
- **Tests:** EditMode 389/389 (site 246,335 triangles after the harness agent's work), PlayMode 53 of 56 (3 skipped),
  `Slice3EyeProbe` and `HarnessV3Probe` passed (both explicit, so counted as skipped in the full run, with
  `AudioMixdown.FilmMix_RendersToWav`), 2026-12-17 (round 4, near 0.05; the eye probe logs the eye camera's near 0.050).

## Harness v3 (2026-12-17)

- **Models:** `Assets/Models/Harness/Harness_Resting.fbx` (heap on the pallets, MeshFilter, 3,708 tris) and
  `Harness_Held.fbx` (skinned, 3,996 tris, 15 bones: Root with `GripPoint` and two strap chains `Strap_Shoulder*_01..04`,
  `Strap_Leg*_01..03`), new `HarnessAtlas.png`. Both imported with `bakeAxisConversion` off (on, the model turns 180
  degrees and the sides swap); the held one Generic, no avatar, no animation (`HarnessKit.InstantiateHeld`). The old
  `Harness.fbx` is in `Backups/removed_2026-12-17/Models/Harness/`.
- **Grab (`HarnessGrab`):** reach 0.2 m (was 0.15); a press in reach takes at once; an input already down when the hand
  arrives takes after `harnessArriveHold` 0.3 s in reach, only off the pallets or the ground (taking it over from the
  other hand needs a fresh press); a hand it slipped from must let go first. On a take the heap hides and the held
  harness shows with its `GripPoint` in the palm, upright, yaw from the fingers, turned `harnessHeldTurn` 35 degrees;
  within 0.25 m of the surface under it, it tips to lie flat, headed as the heap and back pad down (round 2: back side
  up, as the heap lies, its rigid shoulder arch stood 13.5 cm into the pallets). A put back ends with the held harness
  lying where the heap lay (round 2: no swap to the heap's other shape; restart shows the heap); a fall onto the
  pallets, the plank or the slab ends the same way, the held harness lying back down where it came down (round 3; the
  street still swaps and hides it after 2 s). The harness hint hides while the harness is in a hand and shows again if it
  is put down before the action is done (round 2). The look check of `harness` takes the nearest point of the hanging line (grip to
  lowest strap): at a natural hold (hand 0.35 m under the eye, 0.4 m ahead, gaze 35 degrees down) 10.5 degrees off
  (23.5 off the centre).
- **Straps (`HarnessStraps`):** Verlet at fixed 72 Hz steps (at most 4 a frame), damping 5/s, pull to the hanging shape
  2.5/s (not for points lying on a surface), bend limit 40 degrees (12 at the back pad), 3 passes of lengths, chain
  separation (5 cm) and collision (pallets, plank, slab; strap radius 12 mm), friction on contact, a 3 m/s cap on the
  motion kept from a step, a reset when the hand jumps 0.4 m in a frame. Round 2: a turn snap of over 20 degrees in a
  frame carries the straps round rigidly (90 degree snap: 0.03 m/s whip, 0.3 cm off); while the film lays it down and
  for 2 s after, straps are carried with the body (points on a surface stay) and move at most 1.5 m/s beyond that
  (was a 4.7 m/s peak), then stop ticking. A bone on or within 8 cm of a surface turns about its own axis (eased, 8/s)
  so its webbing lies flat (a leg loop's ring, the strap's front and back layers): mesh in the pallets, deepest vertex,
  lying after a put back 0 mm, just taken off the heap 0 mm, hand held 0.25 m over the pallets 42 mm (824 vertices
  over 1 cm, mostly the left leg loop; was 75 mm, 1,690). Round 3: out of the hand (laid down, falling, lying) a
  point is held up by how far its webbing reaches below it (the leg loops' rings stand across their bones, so lying
  they reach ~4 cm below the bone line; eased in and out): fallen onto the slab the lowest vertex is 11 mm above it
  (was 43 mm below); in the hand this stays off (it fought the bend limits). Settles in under 2 s; no allocation per tick. Settings
  `harnessStrapDamping`, `harnessStrapStiffness`, `harnessStrapBend`.
- **Render cost:** both triangle guards count SkinnedMeshRenderers too, and the heap and the held harness as one item
  (the larger) since they are never shown together. Site 246,335 triangles (limit 250,000).
- **Tests:** `HarnessV3Tests` (13, real models); round 3: EditMode 380/380, PlayMode 53 of 56 (3 skipped: the explicit
  audio mixdown, eye probe and harness probe; `Slice3EarlyFallFilmTests` no longer waits for a hint while the harness
  is held), 2026-12-17. Probe `-testFilter HarnessV3Probe` (explicit), frames in `Logs/probe/harness_v3/`, copied to
  `10_Geri_bildirim_2026-12-16/harness_unity/`.
- **Open:** at the natural hold the harness seen from the eye is a foreshortened bundle half behind the right sleeve
  (`03c`; it reads as 3D from the side or with the hand raised). With the hand above the eye a thin dark blade
  crosses the view: body kit geometry (sleeve or torso), not the harness (gone with the body hidden,
  `05_swing_5_without_body`). Taken up again from lying on the pallets, straps that lay there swing down off the edge
  at up to ~3 m/s (gravity).

## 2026-12-17: the VR training platform embeds this scenario (keep its contract)
- `C:\Projects\vr-egitim-platform` compiles `Assets/Scripts/Prototype` (same .meta GUIDs) into its player and loads
  `Site.unity` as an encrypted Addressables bundle. Its copy is refreshed only from a committed state: send the
  platform session the commit hash once this work is committed.
- Keep, or tell the platform session before changing: one entry scene `Site.unity`; no runtime SceneManager,
  Resources.Load, StreamingAssets or file-path loading; `FilmDirector.Phase` order and meaning, `Current`,
  `UserPresent`, `StartRun()`, `TrainerEscape()` (false when nothing waits), `Paused`, `EarlyFell` (read at Ending),
  `EarlyFallTime`, `EarlyFallLineAt`, and `CueTimeline.Holding` / `HeldFor` (the player's adapter and dev autopilot
  read them); runtime `Shader.Find` only for shaders a scene material already uses;
  no XR, ProjectSettings or OVRManager setting changes from the scenario.
- Its adapter: start = leaving Idle, done = Ending, aborted = Idle before Ending; the full-play test calls `StartRun()`
  and `TrainerEscape()` every frame while Running. Start in the player is the trainer's Touch trigger (no hand-tracking
  start needed). The player holds slice 3 from commit 249e7a6 (ran end to end on Quest 2, 2026-12-18); it still lacks
  `HarnessStraps.cs` and the 0.05 m eye near clip until those are committed.

## 2026-12-18: turning wheels on the moving near vehicles
- **Models:** `Tools/Blender/vehicle_wheels.py` splits a single-mesh vehicle FBX into `Body`, `WheelsFront` and
  `WheelsRear` (left and right wheel of an axle in one mesh, origin on the axle line) and writes the axles to
  `Wheels.json` (Unity axes: centre, tyre radius, rolling radius = axle height, spokes). It finds the wheels itself
  (loose parts standing on the ground and round in side view, grouped by axle; then every loose part inside an axle's
  tyre cylinder), copies positions, UVs and custom normals loop by loop and checks the round trip. All 16 shipped near
  FBX were split from the files in `Assets/Models/Vehicles` (no re-bake, the v7 texture is untouched) into
  `Assets/Models/Vehicles/Wheeled/`; the single-mesh FBX stay for parked cars and the far versions, nothing was
  replaced or removed (16 FBX: 4 hatchbacks, 5 sedans, the taxi, 3 vans, 3 box trucks). Round trip: every loop matches except the v7 tyres' ground vertices (8 per car, 40 loops), which
  the generator had flattened onto the ground and the split rounds out again (11 mm; a turned flat spot would roll
  round). The box truck's inner twin tyres have only a lower tread: that open tread stays in the body (plain tread looks
  the same turned), their discs turn. Axles: v7 sedan/taxi y 0.305, tyre 0.316; hatchback 0.315; van 0.325; box truck
  0.42 (front single, rear dual). Preview before integration: `Logs/blender/wheels/wheels_split_preview.png` (all 16
  rows; first five in `wheels_split_preview_main5.png`): exploded, then the front axle turned 0/36/90/180 degrees.
- **Generators:** `vehicles.py` and `vehicles_v7.py` call `vehicle_wheels.split_file` after each near FBX and write
  `<out>/Wheeled/`. Checked for `vehicles.py` (run to `Logs/blender/wheels/gen_v6`, 15 splits, same axles); not run for
  `vehicles_v7.py` (a run re-bakes the texture in Cycles; it names its output `Sedan_v7_<colour>`: copy as
  `Sedan_<colour>` / `Taxi_taxi` and fix the names in `Wheels.json`, or split the copied Assets FBX with the CLI, which
  is how the shipped files were made).
- **Wheel contract** (any replacement model; full text at the top of `vehicle_wheels.py`): one FBX with `Body` and one
  object per axle named `Wheels*`, origin on the axle, turning about local +X, one material shared with the body; an
  entry in `Wheels.json`; the wheels round and whole (no open tread, no flattened contact patch). A single-mesh model
  can be brought to the contract with `vehicle_wheels.py` if its tyres are separate loose parts.
- **Unity:** `VehicleKit.HasWheels / WheeledBody / Wheels` (JSON axles; the FBX node transforms are not used);
  `SiteGreyboxBuilder.MovingVehicle` gives the 7 plank-street cars (`Traffic`, near tier) and the scripted truck the
  wheeled body, two axle children (same material, `probeAnchor` = Body: probes sampled at the vehicle origin) and
  `WheelSpin`. Far traffic (main road, side and cross streets, LOD1) and parked cars stay one mesh. The reason is mainly
  cost (two more renderers for every far pooled car). Far cars pass 15 m from the eye at the nearest (the side streets
  beside the plank), mostly 30 m and more; the v6 LOD1 rims are flat discs, but the v7 LOD1 rims show their painted
  spokes, standing still (a 0.6 m wheel is about 2 degrees across at 15 m). Revisit if the lead finds it visible.
- **`WheelSpin`** (`Assets/Scripts/Prototype`, new file: the VR platform compiles this folder, tell its session with the
  commit): in `LateUpdate`, turn = travel along the heading since the last frame / rolling radius. Held or yielding cars
  do not move, so the wheels stand; a step `SteppedInto` takes back nets to zero in the frame; a jump over 3 m (pool
  reuse) and the first frame after enabling only record the position. No allocation per frame.
- **Strobe (wagon wheel):** rims have 5 spokes (period 72 degrees, reads backwards above 36 a frame). At 72 fps cars at
  6-12 m/s on 0.305-0.325 m turn 15-31 degrees a frame, the truck (6.3-11.7 m/s on 0.42) 12-23: under the limit, but
  31 is close to it, and at 36 fps (Quest reprojection) 12 m/s is 63 degrees, which reads backwards. `WheelSpin` caps
  the turn per frame at 0.35 of the spoke period (25.2 degrees): exact rolling up to 9.7 m/s (sedan) to 13.3 m/s
  (truck) at 72 fps, above it a forward turn a little slower than rolling. No shader change.
- **Render cost:** site triangles unchanged (246,335); dynamic renderers 165 to 181, the guard in
  `RenderCost_StaysInsideAPrototypeBudget` raised from 170 to 186 with the reason in the test (+16 counted for the
  8 pooled vehicles, about 3-4 drive at once).
- **Snapshots:** `SceneSnapshots.WheelFrames` (in `Run`, or `-executeMethod SceneSnapshots.RunWheels`): one plank
  street car driven on by 1/72 s at 9 m/s per frame with its own `WheelSpin`, `Logs/snapshots/wheels_0..2.png`
  (Traffic/Car1, hatchback, 0 / 22.7 / 45.5 degrees; `wheels_close_strip.png` crops the wheel).
- **Tests:** `WheelSpinTests` (EditMode, 7: angle x radius = distance below the cap, held and undone steps stand,
  strobe cap, placement jumps, every car kind has a wheeled version with its pivots on the axles, wheeled body + axles
  = the single mesh in positions, UVs and triangles, scene wiring near and far) and `WheelSpinTrafficTests` (PlayMode:
  a route car, a person steps in front for 3 s; every frame turn x radius = distance within 0.1 mm, exactly 0 while it
  stands). Red check: a 3.6 % wrong radius in `WheelSpin` failed the two roll tests. Full suites 2026-12-18 after
  `Tools/pipeline.sh quick`: EditMode 396/396; PlayMode 54 of 57 (3 explicit skipped), `SiteTrafficTests` passed.
  In one full PlayMode run `StreetTrafficTests` failed ("several cars on the route at once": 1 seen); it passed in the
  three other full runs and twice on its own. Cause not established. Same symptom seen in `WheelSpinTrafficTests`
  while its road sat at the origin (571 of 576 moving frames inside the suite, fine alone); moved 5 km out it passes
  with the full 8 s. Likely vehicles or people registered by an earlier fixture near the origin (StreetTraffic minds
  every registered one, height aside); `StreetTrafficTests` still drives at the origin.

## 2026-12-18: environment reflection on vehicle paint and glass (prototype)
- **Why:** gap study 2026-12-18 section 2.1: cars rendered with no environment term (no skybox, no reflection probe),
  so glass was near black and roofs one flat value.
- **Chosen:** a small static cubemap sampled in the vehicles' forward pass (option a). Rejected: URP's
  `GlossyEnvironmentReflection` with a probe or a Lighting-settings cubemap (needs the same shader change, and it is
  scene-wide state for every shader that samples `unity_SpecCube0`); a matcap (view-space: it turns with the head and
  cannot put the sky above a roof seen from the plank).
- **Code:** `VehicleReflection` in `Assets/Shaders/VertigoSimpleLitForwardPass.hlsl`, compiled only under
  `WAH_VEHICLE_REFLECTION`, after `UniversalFragmentBlinnPhong` and before the fog (the dark-fog variant still hides the
  cars). New shader `WorkingAtHeight/Simple Lit Vertigo Vehicle` (`SimpleLitVertigoVehicle.shader`): a copy of the
  plain shader's ForwardLit pass with the define and a `_VehicleEnvCube` property; every other pass was `UsePass` of the
  plain shader (replaced by copies on 2026-12-23: the UsePass passes did not reach the player and the cars drew
  magenta; see that day's section). A separate shader, not a
  keyword: the plain shader's materials and variants stay untouched (a new property would be written into every Simple
  Lit Vertigo material the builder saves). Strengths are `#define`s (no new `UnityPerMaterial` scalar, SRP Batcher
  layout unchanged): F0 paint 0.05, glass 0.10; grazing cap 0.25 / 0.5. The two texture schemes are told apart by
  the base map's width (`_BaseMap_TexelSize.z`, already in `UnityPerMaterial`): v7 textures (1024 px) glass = alpha
  above 0.885 (glass 0.92, black paint 0.88), and paint damped by albedo darkness (the baked AO: wheel arches and gaps
  must not pick up the sky; black v7 paint reflects about half); v6 palette (64 px, exact cells, no AO) glass = alpha
  above 0.84 (glass 0.86, paint at most 0.82), no damping. Chrome and lamps count as glass. Mixed with `lerp`, not
  added (no HDR).
- **Cubemap:** `Assets/Materials/Site/Generated/VehicleEnvironment.png`, 6 x 1 strip, 128 px faces, glossy mips, ASTC
  6x6 on Quest. Captured once from the plank street (0, -7.7, 3) with vehicles hidden and the empty background replaced
  by an overcast gradient (fog colour at the horizon to sRGB 0.82/0.85/0.89 at the zenith):
  `-executeMethod VehicleReflection.Capture`. Not re-captured by the pipeline; rerun after a big street or lighting
  change. The plank shows as a thin line in the zenith.
- **Switch (one place):** `VehicleKit.EnvironmentReflection` (default true). False: the next scene build puts the 7
  vehicle materials back on the plain shader and drops the cube entry. Checked: `Pipeline.Scene -vehicleReflection off`
  left all 7 vehicle `.mat` files byte-identical to HEAD. Batch override `-vehicleReflection off|on`;
  `-executeMethod VehicleReflection.ApplyToMaterials` re-applies the switch without rebuilding the scene.
- **Found on the way (not changed):** VehicleKit and PaletteModels set `_SpecularHighlights = 1`, which URP's SimpleLit
  validation reads as "no specular" (`SimpleLitGUI.SpecularSource.NoSpecular`) and strips `_SPECULAR_COLOR` and
  `_GLOSSINESS_FROM_BASE_ALPHA`: the saved vehicle materials have no keywords (HEAD too), so cars have had no
  Blinn-Phong highlight and `surfaceData.smoothness` is 1 everywhere. The reflection reads the base-map alpha itself.
  The keywords come and go between runs on other palette materials too (`ScenePropsWind`, `GlovesPalette`): that is
  the known keyword churn. Fixing it (value 0) changes every palette material's look: the lead's call.
- **Evidence:** `-executeMethod SceneSnapshots.RunReflectionCompare` renders each view with the vehicle materials on
  the plain shader, then on the vehicle shader, then a mask, in one process: `Logs/snapshots/reflect_before_*.png`,
  `reflect_after_*.png`, `reflect_sheet.png` (all views, before left). Traffic prewarm is not repeatable between runs
  despite the fixed seed (a different car was nearest every run, sometimes none under the plank), so four cars are also
  staged in the plank street (x 4, z 3): v7 silver, black and white sedans and the v6 red hatchback, seen from the plank
  and from the street (`reflect_*_19_stage_*`; crops in `reflect_stage_sheet.png`, plank views zoomed in
  `reflect_plank_zoom.png`); the plank-down views `02_`, `03_`, `04_` and the vertigo pair have the silver sedan staged
  (`*_staged`). Mean vehicle luma from the plank (0-255): silver 62 -> 74, black 19 -> 29, white 90 -> 100, red
  hatchback 21 -> 40; the raked rear windows and windscreens (v7 and palette) now show the sky, white does not clip.
  Changed pixels outside the vehicle mask: 0 in the plank-down views; 4 to 34 in the plank-to-car views, 69 of all 73
  within 2 px of a vehicle pixel (silhouette edges), the other 4 not examined. The pair at `_VertigoScale` 1.6 changed
  only vehicle pixels (the stretch is in the shared vertex code). The run ends with the known harmless "Timeout after
  300 seconds while waiting async operations" after its last log line.
- **Cost (editor numbers, nothing measured on a headset):** ForwardLit program for the vehicles' keyword set (Vulkan,
  Android, `FOG_LINEAR`): 5,311 bytes plain, 7,256 vehicle (with `STEREO_MULTIVIEW_ON`: 5,812 and 7,540, both
  compile); texture bindings 1 -> 2; per vehicle pixel one trilinear
  cube sample plus about 20 ALU (by reading the code; Unity's packed program gave no instruction count). Cubemap
  61.6 KB on Quest (computed for ASTC 6x6, 8 mips). Vehicles cover 1.1-1.8 % of the frame from the plank (6-9 % in
  the street-level close shots). Player variants not measured (needs an APK): the vehicle shader adds the variants of
  one material keyword set (the plain shader has 8 sets under `Assets/Materials`; it shipped 512 ForwardLit variants on
  2026-12-17), roughly 64 ForwardLit plus the UsePass passes' copies. RenderCost unchanged: 681 renderers, 181 dynamic,
  151 materials, site 246,335 triangles. One more shader for the vehicles: up to a few extra SetPass calls.
- **Tests:** `VehicleReflectionTests` (EditMode, 3: the vehicle shader compiles, its ForwardLit pragmas match the
  plain one and it has every plain pass but Universal2D by light mode; in Site.unity exactly the vehicle materials use it, with the cubemap; the cubemap is a cube, ASTC 6x6,
  at most 128 px, with mips). `Tools/pipeline.sh test none` 2026-12-18 15:04 (and 14:51 before the palette glass
  change): EditMode 399/399, PlayMode 54 of 57 passed, 3 explicit skipped, 0 failed.
- **Reverted after batch runs (unrelated churn):** `ScenePropsWind.mat` (three times), `CarShadow.mat`, `Backdrop.mat`,
  `GlovesPalette.mat`.
- **Not verified:** the look and the frame time in the headset; no player build has compiled the new shader, so the
  player variant count is an estimate; the LOD1 cars use the same materials and get the term too, not looked at
  closely; the taxi, vans and box trucks were not staged.
- **Specular fix (lead, 2026-12-18):** `VehicleReflection.Apply` now sets vehicle materials to `_SpecularHighlights` 0
  (URP SimpleLit: 0 = specular colour, 1 = none), enables `_SPECULAR_COLOR` and `_GLOSSINESS_FROM_BASE_ALPHA`, and sets
  `_Smoothness` 1 with a white `_BaseColor`: with smoothness from the base alpha URP's validation copies `_Smoothness`
  into `_BaseColor.a`; at the default 0.5 that halved the alpha and switched the reflection term off (a first attempt
  without it measured 0 changed pixels in `RunReflectionCompare`). Vehicles only; the other palettes still write 1.
  After: EditMode 399/399, PlayMode 54/57 (3 explicit skipped), reflect compare luma e.g. 03_s0.5_down 61 -> 74; the
  Blinn-Phong highlight is barely visible under the overcast light (`Logs/snapshots/spec_fix_compare2.png`).

## 2026-12-22: traffic test isolation, held harness look and pickup, specular preview
- **`StreetTrafficTests` red now and then (cause):** Site-loading PlayMode fixtures (`Slice3*FilmTests`, the probes) leave
  `Site.unity` loaded for the fixtures after them, and `StreetTraffic` / `TrafficYield` keep static registries whose
  gap and yield rules ignore height. Logged inside the run: the traffic test started in the leftover Site with 10
  `StreetTraffic` and 4 `TrafficYield` live, the Site street 9 m under its road at the origin. That run passed: the
  failure itself was not reproduced; the mechanism is inferred from this and the 2026-12-18 symptom in
  `WheelSpinTrafficTests` (fine 5 km out). Fix: `EmptySceneFixture.Enter` (new, PlayMode) in a `UnitySetUp` of both
  traffic tests: an empty scene, every other scene unloaded; `StreetTrafficTests` asserts no other traffic or people.
  Run after the three Slice3 film fixtures: both pass.
- **Held harness look:** its back now faces the eye (head-to-palm heading; the fingers only without a head or within
  0.12 m of straight under the eye, where it keeps its heading), still turned 35 degrees, and its lower end leans
  `harnessHeldLean` 20 degrees (new, [test]) towards the body's middle. Probe `03c_natural_hold_pitch35`: it hung behind
  the forearm (heading from fingers pointing across); now beside it with both loops readable; side view natural.
  Comparison `Logs/probe/kemer_dogal_tutus.png` (the "before" frame is the 2026-12-17 probe, older arms).
- **Taken up again from lying:** the straps' own motion is capped at 0.9 m/s relative to the chain tops
  (`HarnessStraps.SpeedLimitRelative`, new) until every point is within 8 cm of its hanging place (at most 2 s), then
  freed over 0.6 s; the tip from lying to upright rises at most 1.5 a second (it flipped in about 4 frames). Only after a
  lying pose (a hand-to-hand takeover is not slowed). Test: still hand 0.90 m/s (was up to 3.02, the cap); lift 0.45 m in
  0.4 s then hold, fastest point 1.91 m/s (the harness's own carried motion; was 3.02).
- **`_SpecularHighlights` preview (decision for the lead):** `-executeMethod SceneSnapshots.RunSpecularCompare` renders
  views with the palette materials as now and with in-memory copies set as the vehicles are (value 0, keywords on,
  smoothness from the base alpha at full strength). Materials: PropsPalette, ScenePropsPalette, ScenePropsWind,
  HarnessAtlas, GlovesPalette, BedroomPalette, PeoplePalette, BedroomRug (all saved with no keywords). Visible: a grey
  sheen on the harness webbing and a plastic-like shine on the jacket's shoulders; streets, buildings and the bedroom
  barely change (0-5 % of pixels). Sheets `Logs/snapshots/spec_karsilastirma.png`, `spec_yakin.png`. Many non-palette
  materials (Greybox, CarShadow) also hold 1; not part of the preview.
- **Tests 2026-12-22:** EditMode 419/420 (before the lean; then `HarnessV3Tests` + `Slice3HarnessTests` 28/28 with it),
  PlayMode 65 of 69 (4 explicit skipped), `HarnessV3Probe` passed. The one red is older:
  `Slice3AcceptanceSceneTests.W2_RenderBudget_TheSiteStaysUnder250kTriangles`, site 255,243 triangles (also red in the
  2026-12-20 run, so at HEAD since the vehicle and body work): not fixed here.
- **W2 render budget red (cause and fix):** not the scene. Run alone the test counts 247,251 site triangles (the same as
  `SiteSceneTests.RenderCost`); in its fixture the earlier arm and glove tests pose the body, which builds the skinned
  copies of the gloves (`GloveCuff.Build`) and legs (`LegKnee.Build`) while their source renderers keep their meshes, and
  the test counted both (+7,992, 169 to 173 non-static renderers). Both budget tests now skip those copies
  (`SiteSceneTests.IsBuiltSkinnedCopy`, mesh names ending " skinned)"). Full EditMode 420/420.

## 2026-12-22 early morning: APK for the headset, narration cut audit, inner-voice placement fix

- **Body work of 2026-12-20, not noted here before** (commits 06845ab, bd8221a, 0597434, d5bd217, 5c41cc3): VRArmIK-style
  elbow (swivel from hand position plus a gentle roll term; a hand raised at the face drops the elbow under it and brings
  the shoulder forward); the glove skinned to two wrist bones at run time so its knit cuff bends onto the forearm
  (`GloveCuff`), drawn 1.2 times wider with the watch scaled with it; the elbow kept in a bounded range turning at most
  15 degrees a frame (hand rolls, flicks and tracking loss no longer spin it round the arm); the leg mesh skinned at run
  time to thigh and shin with a soft IK knee (`LegKnee`), steps locked to the head bob after two steady periods with a
  cadence fallback; `BodyProbe` gait metrics and walk, look-down, backward and turn segments.
- **APK** from d47b954 at 04:46 (97.5 MB, 0 errors, no other file touched), then rebuilt with the voice placement fix
  below. None of the 2026-12-18 and 2026-12-20 body, arm and gait work had been on the headset before (last APK
  2026-12-17 11:18).
- **Narration cut audit** (read-only agent, every claim below checked again on the source WAV): the narration is
  `voice_full_leveled.wav`, film time = clip time. Eight of the nine hold points (VoiceWaits with waitForever, the
  default) sit in gaps of the voice: palm 13.75, watch 24.55, alone 30.40, harness 41.10, must_cross 45.35, plank 50.65
  and step_on 56.27 s clean; factory 18.62 s marginal (the only gap between "uzakta" and "Saatine", the stop lands on
  the -44 to -48 dB tail of "uzakta").
  - **`one_more` (98.35 s) splits the sentence** "Bir adım daha | atıyorsun": speech is -22 to -26 dB up to 98.33 s, a
    50 ms dip inside the phrase (98.36-98.41, lowest -47.6 dB), speech again at 98.42. The 2026-12-13 note above calls
    98.35 s "the silence": wrong. There is no silence from 97.60 to past 99.75 s (the line runs straight into
    "durduramıyorsun kendini" at 99.2), so no other lead fixes it inside the line: a design decision for the lead
    (hold or no hold at `one_more`).
  - A hold pauses about a frame late and seeks back to the gate's sample (`CueTimeline.BeginHold`), with no volume
    ramp on pause or resume: fine in silence, an audible split at `one_more`.
  - Also hard, by design or not yet decided: `GoIdle` cuts the bedroom rain, room tone and calm heartbeat with no fade
    (about 135.3 s); during any hold the heartbeat (film-time clocked) and the car passes and gusts stop, only the beds
    go on; after a headset-off pause the sound comes back mid-word at full level while the picture fades in.
  - Checked and correct: the 40 ms mute window ramps; the early fall's silent span to 109.64 s (no tail leaks; the
    loudest frame from 109.68 to 112.26 s is -51 dB); the inner voices and the woman match their places in the track
    and never overlap the narrator.
  - Not verified (needs Unity running or the headset): the Vorbis encode's levels at the hold points, whether Unity
    declicks Pause/UnPause, how exact a seek on the streamed clip is, the real overrun on Quest.
- **Inner-voice placement bug (fixed):** `SiteGreyboxBuilder` wrote `where` with `enumValueIndex`. `FilmAudio.Placement`
  has aliases (Behind, CloseInFront), so its name list has five entries for three values and index 1 / 2 landed on
  RightOfHead / LeftOfHead. The scene had all seven inner voices at RightOfHead (B played from A's place, without his
  +3 dB and doubles) and the woman at LeftOfHead (head-locked with B's gain and doubles, never by the bed). This has
  been in every headset run so far. Fix: the builder writes `intValue`; `Site.unity` and `SiteDesktopPreview.unity`
  set to B = LeftOfHead, the woman = LeftOfBed (five values in each, no rebuild or re-bake). New tests:
  `SiteSceneTests.InnerVoices_PlayFromTheirOwnPlaces_...` (reads the saved scene) and
  `VoicePlacement_WrittenAsTheBuilderWritesIt_KeepsItsValue`. EditMode 422/422, PlayMode 65 of 69 (4 explicit skipped). APK rebuilt 05:17 (97.5 MB, 0 errors) with the fix.
- **`one_more` no longer waits (user decision, PLAN D-010):** `GuidedActions.Begin` gates, under waitForever, only the
  actions that open before `one_more`; a lead places a hold point only for a gated action, so `one_more`'s window runs
  to `cant_stop` - 0.15 s (99.05 s) as in slice 1. In walk mode nothing carries a trainee who does not step: they
  fall from where they stand. `WalkControls.UpdateBackLatch` now also latches the 0.6 backward limit from the
  `one_more` cue (head past 0.6), so nobody walks back onto the slab before the fall. No hint shows for `one_more`.
  The window is short (1.45 s): a trainee standing at s = 1.0 (the wall before the line) reaches 1.2 with one real
  step, one further back may not; a missed window only loses the creak (state Closed). Tests: the slice 2 hold, arrow
  and hint cases for `one_more` replaced by `WaitForever_OneMoreDoesNotHold_...` and
  `NoStepAtOneMore_TheTraineeStaysWhereTheyAre_...`; the whole-run PlayMode test walks on during the line. EditMode
  420/420, PlayMode 65 of 69 (4 explicit skipped). APK rebuilt 15:38 (97.5 MB, 0 errors) with both changes. The
  VR platform compiles `Assets/Scripts/Prototype`: send its session the commit hash once this is committed.

## 2026-12-23: pink (magenta) cars in the player, vehicle shader without UsePass
- **Symptom:** the user saw the cars pink on the Quest (cddef6d, installed through the VR platform). The platform's
  editor full-run test of the same content bundle shows them magenta too
  (`vr-egitim-platform/_work/logs/cddef6d-full-run-evidence/.../09_rt103.1_t088.0_periodic_Running.png`).
- **Cause:** `SimpleLitVertigoVehicle.shader` (e18d10b) took seven passes from the plain shader with `UsePass`. The
  import ran before the plain shader's and logged `Shader Unsupported: 'WorkingAtHeight/Simple Lit Vertigo Vehicle' -
  All subshaders removed` (platform content logs: Android 8 times, Win64 6 times; this repo's `Logs/ReflectCompare.log`
  on 2026-12-18). Both Android builds held the vehicle shader's ForwardLit pass only, and the player drew the cars with
  `FallbackError`. The editor drew them right, so no test or snapshot caught it.
- **Fix:** the seven passes (ShadowCaster, GBuffer, DepthOnly, DepthNormals, Meta, MotionVectors, XRMotionVectors) are
  copied into the vehicle shader; ForwardLit, the look, the GUID and the materials are unchanged. Reimport logged no
  warning. `VehicleReflectionTests`: `ProjectShaders_DoNotUseUsePass` (no `.shader` under Assets may contain
  UsePass; checks the source), the shader test also asserts `isSupported` and compares every pass's pragmas and
  includes with the plain shader's.
- **Verified:** EditMode 2026-12-23 03:29 (`Logs/editmode-pinkfix-results.xml`) 419/421, all VehicleReflectionTests
  passed; the 2 failures were another in-progress change's settings numbers. EditMode 03:36 (`Logs/walls-edit.xml`,
  after the last edit) both vehicle shader tests passed.
- **Not verified:** no player build or content build with the fix yet; the look on the headset. The platform must
  rebuild its content from this commit and check that the content logs no longer carry the warning.

## 2026-12-23: the voice leads (headset report: the hint before its line)
- **Report** (Quest 2, VR platform player, scenario cddef6d): "the arrow 'Sol bileğindeki saate bak' came first, then
  the voice said 'Saatine bakıyorsun'", in some places.
- **Not reproduced in the editor.** Probe `VoiceLeadsSiteProbe` (Explicit, about 2 min: real Site, VoiceWaits, real
  narration at 1x, nobody acts, each action done 1 s after its hint) on the code before and after the fix: all eight
  holds (palm 13.75, factory 18.62, watch 24.55, alone 30.40, harness 41.10, must_cross 45.35, plank 50.65, step_on
  56.27 s) begin with the voice at the hold point, every hint 5.98-6.03 s after the voice got there, the clock never
  ahead of the voice (worst 0.000 s). Table, leads, hint delay and scene are right; no listener shows anything at a cue.
- **Mechanism that gives the report (device, not verified):** `CueTimeline.Tick` ran on game time whenever the
  narration was not playing (`isPlaying` false), and `BeginHold` parked the voice only if it was playing. The voice is
  a Streaming Vorbis clip (no preload) read from the encrypted bundle through the platform's decrypting stream; if
  after a pause or a hold's pause/seek/unpause it did not play for a while, the clock ran on to the next hold, the
  hold's 6 s counted and the hint showed, and the voice then went on from where it had stopped: the line after the
  hint. Device autopilot logs (platform `_work/logs/robustness/device/autopilot-1220.txt`) show the clock at real rate
  between holds (within 0.04 s of the film distances) but cannot tell the audio from game time.
- **Fix (`CueTimeline`, `HintDisplay` log only):** while the narration should be playing and is not, the clock waits
  for it (and nudges it with UnPause) instead of running on game time; only after `NarrationStallGrace` (2 s real time)
  does it go on without it, with one warning. A hold no longer seeks: the voice pauses where it reached the gate (4-21
  ms past it in the probe, in the silence) and `HeldFor` counts only once the voice is there, so the hint does not show
  before its line has been heard as long as the narration plays again within the grace (it is nudged every tick; the
  old code unpaused it only once, at the end of a hold). A voice dead past the grace counts as there, so the hint
  cannot be lost: then the old symptom comes back about 2 s later, with a warning and the log lines below. Also
  inferred, not verified: one UnPause after a hold's pause and seek that did not take would match "I have to do it
  first", since the old code called it again only when the trainee acted. The removed seek means the voice resumes a
  frame (plus an audio block on the Quest) past the hold point; `factory` (18.62 s, "Saatine" at about 18.70 s) is the
  tight one: one `ParkNarration(Time)` in the parked branch restores the seek if the lead prefers. New
  additive reads: `NarrationTime`, `VoiceAtHold`, `NarrationStallGrace`. Logs for the next headset run:
  `[CueTimeline] hold begins/ends at clock ... voice at ...` and `[HintDisplay] ... shows at clock ... voice at ...`.
- **Platform:** names and meanings kept; `HeldFor` now counts from the voice reaching the hold point (the same in a
  normal run), and the clock can stand still up to 2 s if the narration does not play (its `FullRunTests` logs a stall
  after 10 s). Rebuild the player from the commit that carries this.
- **Tests:** `VoiceLeadsTests` (permanent, PlayMode, generated clip, about 15 s): a 1.5 s stall keeps the clock with the
  voice (failed on the old code: clock 1.103 s vs voice 1.003 s); a stall past a 0.3 s grace lets the clock reach the
  hold but the hint waits for the voice. EditMode 425/425, PlayMode 67 of 72 (5 explicit skipped), probe passed.

## 2026-12-23 evening: model pass in the game (gulls, helmet, street trees)
- **What changed:** the user approved the overnight Blender previews (`Logs/blender/model_pass/renders/`,
  `contact_sheet.png`) for the gulls, the helmet and the trees. The staged FBX from `Logs/blender/model_pass/staging/`
  were copied over `Assets/Models/Props/Seagull_Standing.fbx`, `Seagull_Flying.fbx`, `WorkHelmet_OnSide.fbx` and
  `Assets/Models/Trees/StreetTree_A.fbx`, `StreetTree_B.fbx`, `Poplar.fbx`; every `.meta` kept byte for byte (GUIDs and
  import settings). `ScenePropsPalette.png` and `TreesAtlas.png` were byte-identical to the live ones and were not
  copied. `RubberBucket.fbx` was not part of the approval and is unchanged. The old FBX are in
  `Logs/models-integration/before/`.
- **Checked before copying** (Blender import of live and staged): the same object names, hierarchy, axes and palette
  or atlas UV cells; the flying gull still has `Wing_L`/`Wing_R` under `Seagull_Flying` at the same shoulder pivots
  (`Seagull.cs` finds them by name); neither gull has clips (the wings are posed by code); single-mesh trees and helmet
  (`TreeKit.Mesh` and `ScenePropKit.Mesh` take the first mesh); no vertex colours, as before.
- **Triangles (before to after):** Seagull_Standing 312 to 788; Seagull_Flying 328 to 852 (body 232 to 568, each wing
  48 to 142); WorkHelmet_OnSide 388 to 588; StreetTree_A 428 to 317; StreetTree_B 428 to 318 (trunk 260 to 150 tris);
  Poplar 186 to 186 (smooth trunk normals only). In the scene: `Trees_TreesAtlas` 11,628 to 9,970, site triangles
  247,251 to 246,793 (budget 250,000).
- **Scene:** `Pipeline.Scene` (BuildSite, Bake, snapshots) run twice, `Logs/models-pipeline.log` and
  `models-pipeline2.log`: no `error CS`, the bake succeeded, the six FBX reimported under their old GUIDs.
  `SceneSnapshots` has three new views: `22_helmet_close`, `22_street_trees_from_start` and
  `22_street_trees_street_level`.
- **Verified:** EditMode 425/425 passed, 0 failed, 0 skipped (`Logs/models-edit.xml`). Camera shots checked by eye in
  `Logs/models-integration/`: the gull on the slab edge (`18_seagull_close`, `18_seagull_from_start`), the gull in
  flight with its wings on the shoulders (`18_seagull_midflight_close`), the helmet on its side with the brim on the
  slab (`22_helmet_close`, `20_site_props_left`), and the street trees on the curb with their trunks on the sidewalk
  (`22_street_trees_from_start`, `22_street_trees_street_level`). No magenta and no missing textures.
- **Player build:** `StripUnusedMeshComponents` is 0, so the glove meshes keep their blend shape in the player
  although only the run-time skinned copy uses it.
- **Not verified:** the headset (look, frame rate). PlayMode tests were not run. The helmet has no contact shadow (the
  project has no shadows), so "on the slab" comes from the model's bounds (lowest point at 0) and the close view.
  The smoother trunk shading does not show at these distances (the street-level trunk still reads faceted), and only
  one street tree is seen up close, so StreetTree_A and _B are not both checked near. Site triangles have about 3.2k
  headroom under the 250,000 assert.

## 2026-12-23 evening: the partner in the bedroom (user decision: she is seen and stays seated)
- **What changed:** the approved v4 partner from `Tools/Blender/partner_mpfb.py` (`Logs/blender/wife/v4/staging/`) is in
  the game. New assets: `Assets/Models/Partner/Partner_SittingOnBed.fbx` (8,600 triangles), `PartnerAtlas.png` (2048,
  alpha = smoothness), `Partner.json` (her mouth for the voice), `Assets/Models/Bedroom/Bed_Double_Partner.fbx` (4,576
  triangles; Bed_Double is 4,050) and the material `Assets/Materials/Site/PartnerAtlas.mat`. `PartnerKit`
  (`VehicleKit.cs`) imports her like the people (atlas: mipmaps, trilinear, Android 2048 ASTC 6x6; no lightmap UVs).
  `BuildBedroom` puts `Bed_Double_Partner` where `Bed_Double` was (same transform, BedroomPalette, still named `Bed`),
  `Bed/Partner` at local 0, rotation 0 (static, contributes to the bake, lit by the light probes; five extra probes
  around her), `Bed/PartnerMouth` from `Partner.json`, and `Slippers` (the kit's Slippers_Pair) on the floor by her side,
  level with her hips, hidden from the trainee's eye by the mattress edge. The bed has no collider; nothing else looks
  the bed's mesh up.
- **Audio and light:** the slippers cue is gone (`SoundCues.Sound.SlippersAway`, `FilmAudio.slippers`, `doorAjar` and
  `door` removed; `sfx_slippers_walk_away.wav` and `sfx_door_left_ajar.wav` kept in `Assets/Audio/Sfx/`). The hallway
  light is at full from the bedroom's first frame (`BedroomEffects.hallwayStart = 1`, no fade). In the bedroom the
  woman's voice (`Placement.LeftOfBed`) plays from `PartnerMouth`, 0.69 m from the trainee's eye; the first faint line in
  the black still follows the head. `PrototypeSettings.slippersDelay` and `hallwayLightFadeTime` are now unused.
- **Choices:** light probes over the lightmap (both baked and rendered from the eye; `Logs/wife-integration/lightmap/`
  is the lightmap run, before the slippers moved 4 cm out): the lightmap broke her knit into flat blotches, the probes match the room's warm light without
  them. Atlas 2048 over 1024 on the Quest, a judgment call: the 1024 frames (`*_atlas1024.png`) look nearly the same
  here (about 30k pixels on her change, by up to 16/255, at 14 px per degree), the Quest 2 shows more pixels per degree,
  and 2048 costs about 2 MB more texture memory. Decide on the headset.
- **Scene:** `Pipeline.Scene -shots none -partnerShots` (`Logs/wife-pipeline.log`): no `error CS`, the bake
  succeeded. Bedroom triangles 14,703 to 24,986 (budget 40,000); site 246,793, unchanged. `SceneSnapshots.RunPartner`
  writes the eye views to `Logs/wife-integration/` (`wife_01_eyes_opening` to `wife_07_face_close`).
- **Tests:** new EditMode `Bedroom_ThePartnerSitsUpInHerHalf_HerSlippersByTheBed_HerVoiceFromHerMouth` and
  `Wake_NoSlippersWalkAway_ThePartnerStaysSeated`; the hallway, slippers and "never seen" checks changed to the new
  decision (the scene's `hallwayStart` is 1). `FilmDirectorTests` now places a `PartnerMouth` and checks the woman's line
  1 m left of the head in the black and at her mouth in the bedroom. EditMode 427/427 passed (`Logs/wife-edit.xml`);
  PlayMode 72 total, 67 passed, 0 failed, 5 skipped (the probes), `Logs/wife-play.xml`.
- **Not verified:** the headset (look, frame rate, the voice from her mouth). The `PartnerMouth` anchor from
  `Partner.json` sits a few cm above her drawn mouth (about nose height in `wife_07_face_close`); harmless for the voice. Seen from behind her (not a trainee view)
  the bed's duvet shows light patches in the lightmap at the foot hem; the v4 notes still stand (a small rim kink near
  the trainee's pillow, a dark square on her back from behind, square shoulders, hands overlapping in depth from the eye).

## 2026-12-24: open controller gloves (user request: "the fingers open while the hand holds nothing")
- **Model:** `Tools/Blender/gloves_v8.py --open-key` adds a shape key "Open" to both v8 gloves (basis: the fist closed
  round the grip, unchanged to 0.0000 mm; the open fingers move up to 123.5 mm, 1738 vertices, 3472 triangles per
  glove). Plain `--tag v8` builds the same gloves as before. `Assets/Models/Hands/Glove_Right.fbx` and `Glove_Left.fbx`
  replaced, `.meta` unchanged (blend shapes on, blend-shape normals calculated: shading looks right from the eye).
  Blender 5.3 reads the key back wrong under `bake_space_transform` (vertices converted, shape deltas not); the file
  is right (Unity imports it correctly); the script's checks and previews correct for it (`fix_imported_key`).
- **Game:** Unity imports the gloves as MeshFilter and MeshRenderer, which draw no blend shapes, so `ControllerHands`
  builds `GloveCuff`'s skinned copy as soon as a glove shows (it keeps the blend shape; its bounds cover the open
  fingers). Each side eases its "Open" weight over `handCloseTime` (0.1 s): open by default, closing with the grip
  button's analog value (`OVRInput.RawAxis1D` hand trigger, Touch controllers) and fully closed while that hand holds
  the harness (`HarnessGrab.Held` and `HeldInRight`; the builder wires `ControllerHands.harness`). Test and preview
  hooks: `GripOverride`, `HoldingOverride`. Tracked hands are untouched. `GloveCuff` also accepts an unskinned
  SkinnedMeshRenderer source.
- **Scene:** `Tools/pipeline.sh quick 22_eye` (scene rebuilt and baked). `SceneSnapshots.BodyViews` now draws skinned
  meshes from a CPU bake (`ShootSkinned`; batch mode runs no player loop, so the open and closed hands looked the same)
  and adds `22_eye_body_pitch45_fist` (both grips squeezed). Frames: `Logs/gloves-open/unity/` (open:
  `22_eye_body_pitch45.png`, closed: `22_eye_body_pitch45_fist.png`, crops `*_hands_zoom.png`, watch glance).
- **Tests:** EditMode `OpenHandTests` (the FBX shape, the shape kept through GloveCuff with bounds over the open
  fingers, open by default, the grip closes that glove in about 0.1 s and halfway for a half squeeze, the harness closes
  its side only, open and closed hands drawn through the cuff's skin with the cuff still turning); the scene and FBX
  glove checks in `Slice3BodyTests` read the blend shape and the harness wiring. PlayMode `OpenHandPlayTests` (the real
  LateUpdate easing; no `EmptySceneFixture`: with it the run hung, both alone and in the full suite, and passed once it
  was removed, as `VoiceLeadsTests` notes). EditMode 434/434 (`Logs/gloves-open/EditMode_results.xml`);
  PlayMode 73 total, 68 passed, 0 failed, 5 skipped (the explicit probes) (`Logs/gloves-open/PlayMode_results.xml`).
- **Not verified:** the headset (the grip's feel, the open hand round the unseen controller). The open fingers are
  where the controller's ring would be; the controller is not drawn, so nothing shows through. Half way the fingers
  shorten a little (a straight blend, no in-between key).

## 2026-12-24: waking in pyjamas, bare hands, whole cars (user feedback after the headset run)
- **Waking:** in the bedroom the trainee wears pyjamas and has bare hands (`FeetStandIn.SitInBed`, `ControllerHands.Bare`),
  shown on held controllers like the gloves: open, closing with the grip. Boots and hips are hidden, the legs lie along the
  bed under the duvet. The next run starts in the work clothes again. `Tools/Blender/wake_outfit.py` makes the hands
  (MPFB, CC0; 3,436 triangles each, blend shape "Open"), the skin texture and the pyjama palette (the jacket's own meshes,
  recoloured). `prop_pillow.py` stands the trainee's pillow behind his back (he sat in the middle of it): run it again
  whenever `partner_mpfb.py` rewrites the bed. Six more bedroom light probes, or the sleeves took the site's blue daylight.
- **Cars:** the three old palette vans are out of the pool (`VehicleKit.Cars`; files kept). The far cars were torn (600
  triangles), so `vehicle_lods.py` rebuilds all three levels from the original near meshes (before this change, in git):
  near 2,700 triangles (was 4,072 to 4,801, wheels untouched), LOD1 1,100, and a new LOD2 of 350 for parked cars past 40 m
  and the cross streets, a closed shell coloured from the near mesh. `Wheeled/` split again.
- **Budget:** site 248,653 triangles of 250,000, bedroom 30,618 of 40,000.
- **Tests:** new EditMode `WakeOutfitTests`; EditMode 449/449, PlayMode 77 total, 72 passed, 0 failed, 5 skipped (the
  explicit probes).
- **Not verified:** the headset (hands, pyjamas and cars were checked in snapshots only).
- **Walking, measured, not changed (waiting for the user's choice):** the head moved over 0.6 s and stayed there. Sideways
  the boots do not move up to 25 cm and the hips stay 21 cm behind for good; forward the same up to 20 cm (17 cm behind);
  from 30 cm (sideways) and 25 cm (forward) they step under the head. Backward they step from 10 cm. This is the "half
  step not noticed" and the "long neck". Lowering `walkLeanStand` and `walkStepThreshold` to 0.08 alone helps sideways from
  15 cm but still leaves a 15 cm forward step unanswered.
