# How others convey fear of heights in VR (research, 2026-12-10)

Question: after the deforming vertigo variants (Stretch, Drop, DollyZoom) were rejected by the user (seams visible,
worse when looking around), what do other VR height experiences and studies do instead?

## Findings

1. **No one deforms the world.** The well-known height experiences (Richie's Plank Experience, The Climb) and the
   acrophobia research setups get their effect from scale and realism: true eye height, a long clean drop, open space,
   wind audio, birds or traffic moving *below* the user. No source describes a vertigo shader or a world stretch.
   - Richie's Plank studies: height illusion from audio and visual open space, wind noise, birds flying below.
   - The Climb (Crytek): "presence and scale"; eye height is what the brain uses to scale heights and distances.
2. **Physical cues add the most.** A real plank on the floor (slightly warped, creaks) and haptics are used widely;
   one study found more stress when users were also physically raised (0.65 m). Our floor tape / optional plank prop
   (DESIGN) is in line with this.
3. **Visual-vestibular conflict does raise anxiety and dizziness** in people with fear of heights (visual flow
   stimuli made them sway and feel dizzy), but it is the same mechanism as cybersickness. Sway, tilt, roll and wave
   motion are on every comfort guideline's avoid list. This supports dropping BlurSway and the deforming variants.
4. **Field-of-view restriction (tunnelling, vignettes)** is studied as a comfort aid, not as a fear effect; no
   controlled study of it raising anxiety was found. Practitioners use "reducing the visible area" to *lower* anxiety
   in therapy. A poorly made, head-locked vignette can itself cause discomfort. Our DarkFog is world-locked (fog by
   distance from the eye), so it is closer to "the world fades" than to a vignette.
5. **Subjective fear drives presence** (not physiological arousal alone), and anxiety-inducing scenes raise presence.
   Narrative and cause-and-effect matter for safety training (construction fall-safety VR studies).
6. Heart-rate-driven effects exist in horror (Bring to Light adapts scares to a heart-rate monitor); our heartbeat is
   scripted, which fits a fixed training timeline.

## What this means for Working at Height

- Keep the world undeformed. DarkFog (world-locked, per-pixel radial fog, gentle heartbeat pulse) fits the evidence
  better than any deformation; keep it subtle and test it on Quest 2.
- The strongest proven levers are already in or planned: true eye height and a long drop, wind and rain audio,
  traffic and a truck moving below, a plank that dips and creaks, the optional floor plank.
- Cheap additions in the same spirit: something moving *below* while on the plank (birds or pigeons crossing the gap
  under the plank), plank creak tied to steps, wind gusts that sway loose objects (not the view).

## Sources

- JMIR XR 2025, sensation seeking and fear in a VR heights simulation (Richie's Plank): https://xr.jmir.org/2025/1/e73785
- Walk the plank! mobile EEG and immersive fear in VR: https://pmc.ncbi.nlm.nih.gov/articles/PMC10230188/
- UTS, stressful physical environment during VR height exposure: https://opus.lib.uts.edu.au/bitstream/10453/158154/3/The%20effects%20a%20stressful%20physical%20environment%20during%20virtual%20reality%20height%20exposure.pdf
- Gromer, ExpoVR dissertation (Würzburg): https://opus.bibliothek.uni-wuerzburg.de/files/20733/Gromer_Daniel_Dissertation_ExpoVR.pdf
- GameSpot, how Crytek triggered fear of heights (The Climb): https://www.gamespot.com/articles/how-crytek-triggered-my-fear-of-heights-in-virtual/1100-6433115
- Height and stance in XR climbing (2026): https://arxiv.org/html/2602.23500v1
- Visual techniques to reduce cybersickness: https://www.researchgate.net/publication/351380580_Visual_Techniques_to_Reduce_Cybersickness_in_Virtual_Reality
- Dynamic FOV restriction (UMN dissertation): https://conservancy.umn.edu/items/f0022589-b561-45da-8495-3943f2df02c8
- Google VR tunnelling demo: https://developers.google.com/vr/elements/tunneling
- Less anxiety in VR (Mixed News): https://mixed-news.com/en/less-anxiety-in-vr-pioneering-work-to-reduce-anxiety-triggers-in-immersive-media/
- Bring to Light, heart-rate horror (WEF): https://weforum.org/stories/2018/08/this-vr-horror-game-is-exactly-as-scary-as-your-body-can-handle
- Frontiers 2024, immersive VR fall-hazard training: https://www.frontiersin.org/journals/built-environment/articles/10.3389/fbuil.2024.1320175/epub
- VR simulator to detect acrophobia in work-at-height situations: https://www.researchgate.net/publication/327332486_A_Virtual_Reality_Simulator_to_Detect_Acrophobia_in_Work-at-Height_Situations
