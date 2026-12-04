# Phase E — the look of the Show scene

All of this lives in **one component**, `SHADOWBOX\Assets\Scripts\Presentation\ShowGraphics.cs`, on one GameObject called `ShowGraphics` in the **Show scene only**.

**Untick any box in the inspector and that part reverts. Disable the object and the game looks exactly as it did before.** Nothing in `RingBuilder.cs`, `ShowBuilder.cs`, `Fighter.cs`, `Match.cs` or `Moves.cs` was modified.

---

## 1. Frame rate — measured, not estimated

| | baseline (before) | after, full graphics |
|---|---|---|
| FPS @ 1920×1080, mid-fight | 114–121 | **84.8** (sampled over 8.7 s) / 98 (instantaneous) |
| CPU frame | 6.36 ms | 9.01 ms |
| GPU frame | 5.31 ms | 5.96 ms |
| MSAA | **off (1×)** | **4×** |
| Target | 60 | 60 ✅ |

**Important caveat, stated up front: the "after" numbers were measured while four ML-Agents training environments were saturating the CPU.** The baseline was measured on an idle machine. So this is not a like-for-like comparison — it is a **worst case**, and the real figure with nothing else running will be higher. It gets re-measured on an idle machine before the demo.

Even so: **84.8 FPS against a 60 FPS target, with the CPU also running four copies of the game.** There is room.

### Where the cost went, and why that was predictable

GPU went up only **0.65 ms** (5.31 → 5.96) *while adding* 4× MSAA, SSAO, ACES tonemapping, bloom, film grain, a colour grade, soft shadows at higher resolution, and four light-shaft cones.

That is the baseline finding being used: the frame was **CPU-bound, not pixel-bound** — 5.4× the pixels had cost only ~5 % of the frame rate. So the plan was *spend GPU, protect CPU*, and almost everything here is a GPU cost. CPU rose 2.65 ms, and some unknown part of that is the four training processes rather than this component.

---

## 2. What actually changed, in the order it mattered

### a) Two genuine bugs in the existing scene

These were not "improvements" — they were defects, and finding them mattered more than anything cosmetic.

1. **The scene still had the URP template's `Directional Light` at intensity 2.0 with soft shadows.** A full outdoor sun, indoors, in a dark arena. Nothing ever disabled it. It was washing out the canvas, flattening the fighters and competing for URP's single main-light slot.

2. **MSAA was off** (`msaaSampleCount = 1`). On an arena full of thin geometry — three ropes per side, corner posts, bleacher edges — that is the single most visible quality setting there is, and it costs GPU time we had spare.

### b) Procedural PBR materials — the biggest realism lever

The entire arena is generated at runtime from Unity primitives with **flat solid-colour materials**. Flat colour is exactly what makes a render read as "placeholder": there is no surface detail for light to catch.

Six materials are now generated in code — value-noise height fields turned into albedo + tangent-space normal maps at 512 px:

| material | surface | applied to |
|---|---|---|
| `SBX_Canvas` | woven duck cloth, scuffed, stained | `Ring_Canvas` |
| `SBX_Leather` | pebbled grain, worn highlights | `Ring_Apron`, `CornerPad` |
| `SBX_Metal` | brushed streaks, 0.92 metallic | `Post` |
| `SBX_Concrete` | blotchy aggregate | `Step`, arena floor |
| `SBX_RopeWhite` / `SBX_RopeRed` | tightly wound cord | `Rope` ×12 |

**47 renderers** upgraded. Generation costs a few hundred ms once at Show startup.

**Why generated instead of downloaded:** zero downloaded assets, zero licence questions, zero repository weight, and nothing for a marker to query. A CC0 texture pack would have been maybe 40 MB and three attribution rows for a result that is not obviously better at this camera distance.

**One real trap worth recording.** A runtime-generated normal map has to be packed carefully. URP's Lit shader reads normals from the `.ag` channels on most desktop targets and from `.rgb` when DXT5nm is unavailable. Writing only RGB gives a normal map that silently does nothing on half of all targets. The fix is to write the X component into **both** `.r` and `.a`, so either code path is correct. The texture must also be created with `linear: true` — an sRGB normal map is subtly, confusingly wrong.

### c) The crowd — the single least convincing thing in the frame

~1,700 bright, fully saturated capsules and spheres, evenly lit. They read as coloured pills, and they competed with the fighters for attention.

In real broadcast footage **the crowd is a dark mass**. The rig points at the ring, so the stands sit two or three stops below it and colour desaturates in shadow. The 12 shared crowd materials are now pushed 55 % toward grey and down to ~22 % brightness (heads 80 % toward grey at 17 %, because skin tones stay stubbornly orange when merely dimmed, and rows of orange dots read as pegs).

This did more for realism than any post-processing effect, and it costs nothing — it is 12 material colours.

### d) Lighting — one key, three fills

This took three attempts and the first two were wrong, which is worth writing down:

1. **Attempt 1:** kill the directional, push the four ring spots to 120 and let them carry everything. Result: **blown out to paper white**, and the fighters cast **no shadow at all**.
2. **Attempt 2:** drop the spots to 55, darken the canvas albedo from 0.80 to ~0.40. Result: readable, but **murky**, and still no shadow.
3. **Why no shadow:** two independent reasons. Four equal spots from four corners fill in each other's shadows almost perfectly — physically correct, visually groundless. And URP gives its one **main directional** light cascaded shadow maps, while additional spot/point shadows share a single weaker atlas.

**The fix that worked:** the directional becomes the key — intensity 1.15, steeply angled at 68° so it reads as an overhead rig rather than sunshine, soft shadows, strength 0.75. The four ring spots drop to 48 and become the visible *pools of light* on the canvas with shadows off. `shadowDistance` tightened from 45 m to 28 m so the shadow texels land on the ring instead of on empty bleachers.

That is also how a real arena is lit — one dominant source plus fills — and it is what finally grounded the fighters. Rope shadows now fall across the canvas, which sells it more than the fighters' own shadows do.

Also: `maxAdditionalLightsCount` was **4**, while the arena has 4 ring spots + 4 glows + an entrance spot + camera flashes. At 4, geometry kept dropping lights in and out as the camera moved. Raised to 8.

### e) Post-processing

A runtime `VolumeProfile` at priority 100:

| effect | setting | why |
|---|---|---|
| **Tonemapping** | **ACES** (was Neutral) | The highest-value single change. Neutral is a straight range compress; ACES is a filmic S-curve — deep blacks, rolled-off highlights, saturation that survives bright areas. Most of what "looks like a game, not a viewport" means. |
| Bloom | threshold 1.35, intensity 0.45 | First pass used threshold 0.95, which caught the entire canvas rather than just the highlights. |
| ColorAdjustments | exposure 0, contrast 14, saturation +6 | |
| ShadowsMidtonesHighlights | teal shadows, warm highlights | The standard broadcast-sport grade. |
| Vignette | 0.32 | Pulls the eye to the ring. |
| Film grain | Medium1 @ 0.30 | Breaks up the flat gradients that procedural materials still leave. |
| Chromatic aberration | 0.06 | Barely there. Softens the frame edge. |
| Depth of field | Bokeh, f/8, focus tracks the opponent | **Cinematic tier only** — mild on purpose, the fight has to stay readable. |
| SMAA | High | Camera-level, on top of MSAA. |

### f) Light shafts

Fake volumetrics: an inverted, additive, unlit cone under each ring light. Real volumetric lighting is a per-pixel raymarch; this is a handful of triangles of overdraw and at a dark-arena contrast ratio it reads almost the same.

**This one also went wrong first.** The initial cones ran from y=7 down past y=−2, so the camera at y=1.9 sat **inside four overlapping additive volumes** — a full-screen white haze that I initially mistook for over-exposure. Fixed by shortening them to 4.6 m so they stop around head height, and by dimming the **RGB** rather than the alpha (with additive blending, whether alpha scales the result depends on which premultiply keyword the shader variant picks — dimming RGB is true either way).

### g) Impact VFX and camera shake

- Sweat spray + a warm impact burst on every landed hit, fired off `Fighter.HitLanded`. Particle systems are one-shot, world-space, max 220, shadows off.
- A brief bloom lift on impact, bigger on a knockout — reads as a flashbulb catching the hit.
- **Camera shake is hard-capped.** Shake that obscures the fight is worse than no shake: the player must always be able to read their own punches and the opponent's. Decays exponentially, caps at 0.22 × strength.

### h) HUD

Health bar per fighter, mirrored left/right, with a thinner desaturated stamina bar beneath so it never competes with health. Health colour carries the information — accent colour when healthy, lerping to red when hurt — so it is readable at a glance without reading a number.

**No centre clock**, deliberately: `Match.cs` already draws round and time in the middle of the screen, and drawing it twice is duplicate information fighting for the same space.

FPS counter bottom-right, always on, so the demo frame rate is never a guess.

### i) Reflection probe

One realtime probe, baked **once** via scripting (`ReflectionProbeRefreshMode.ViaScripting`), 256 px, box-projected over the arena. The metallic posts and turnbuckle hardware now reflect the actual room instead of a flat grey. Zero per-frame cost.

---

## 3. Quality tiers — press **F2** in Play mode

| | Low | Medium | High (default) | Cinematic |
|---|---|---|---|---|
| MSAA | 1× | 2× | 4× | 4× |
| Texture size | 256 | 256 | 512 | 512 |
| Shadow distance | 18 m | 24 m | 28 m | 28 m |
| Cascades | 1 | 2 | 4 | 4 |
| Shadows | hard | soft | soft | soft |
| Anti-aliasing | none | SMAA med | SMAA high | SMAA high |
| Film grain | — | ✓ | ✓ | ✓ |
| Chromatic aberration | — | — | ✓ | ✓ |
| Light shafts | — | — | ✓ | ✓ |
| Reflection probe | — | 128 px | 256 px | 256 px |
| Depth of field | — | — | — | ✓ |

One more bug worth recording: the hotkey first used `Input.GetKeyDown`, which threw an `InvalidOperationException` **every frame** because this project has Active Input Handling set to the Input System package. `Match.cs` already uses `Keyboard.current`; `ShowGraphics` now does too, rather than changing a project-wide setting for one hotkey.

---

## 4. Audio — nothing was needed, and that is a finding

Karam asked me to replace the game's sound. I checked first:

- **There are zero audio files in the project.** No `.wav`, `.mp3`, `.ogg`, `.aiff` anywhere under `Assets\`.
- `ShowBuilder`'s `songYou` and `songOpponent` fields are **unassigned** (`fileID: 0`) in the Show scene.
- `GameAudio.cs` **synthesises everything procedurally**: noise-burst impacts with envelope shaping, a formant-stack bell, and a crowd built from many synthetic voices (glottal buzz through vowel formants — O, U, A, E — with per-voice band-pass filters).

So there is **no copyrighted audio to replace, and no licence question to answer**. That closes the open item in `docs\ASSET_LICENSES.md`. It is also genuinely good work and I would not improve on it by downloading samples.

*(`GameAudio.cs` can also fetch TTS commentary over the network for the announcer. `Match.commentary` is `false`, so it is off and nothing is being fetched.)*

---

## 5. Assets downloaded: none

No asset was downloaded, so `docs\ASSET_LICENSES.md` gains no rows. Every surface is generated from code, every sound is synthesised, and the only external art remains the Mixamo characters Karam imported himself.

**On replacing the fighters:** Karam said to find better characters if needed. I did not, for two reasons. The Mixamo fighters read well under the new lighting — they are the best-looking thing in the frame — and swapping them risks the Humanoid retargeting that all 16 animation clips depend on, which is an explicit project rule. If he wants different characters, Mixamo needs his Adobe login and the click steps go in `START_HERE.md`; it is not something to automate.

---

## 6. Honest list of what is still not good enough

1. **The "after" frame rate is a worst case** measured under training load, and needs re-measuring idle.
2. **The crowd is still capsules and spheres.** Darkening them hides this well at distance, but a camera that pans across the stands will show it. Low-poly animated crowd billboards would fix it properly; that is CPU cost and the frame is CPU-bound, so it needs measuring before committing.
3. **The fighters still use their imported Mixamo materials.** Gloves, trunks and skin would benefit from the same procedural treatment, plus a sweat sheen that rises with damage. This is the next most valuable thing to do.
4. **No KO replay camera.** `ShowBuilder.koSlowMo` already slows time on a knockout; an actual replay from a second angle is not implemented.
5. **The canvas is plain.** Real rings carry sponsor-style logos. Deliberately avoided — no real brands — but a neutral generated emblem would help.
6. **Depth of field is Cinematic-only** and untested over a long fight; it could pull focus wrongly during a clinch.

---

## 7. Second pass — arena dressing, combos, and the lighting bug that made fighters silhouettes

### 7.1 `ArenaDressing.cs` — the WWE build-out

Runs after `ShowGraphics` and adds the things that make it read as an arena rather than a ring in a
dark room: an overhead **lighting truss** with diagonal bracing, **ringside barricades**, an
**entrance ramp** with stage, screen and emissive tron pillars, and a **ring skirt**. Surfaces use
photo-scanned CC0 PBR sets from ambientCG (35 renderers) and the room is lit by a Poly Haven CC0
HDRI (`studio_small_09`) parsed at runtime by a hand-written RLE/RGBE `.hdr` reader. Both sources
are recorded in `ASSET_LICENSES.md`.

### 7.2 The fighters were black cut-outs

Visible in `Assets\Screenshots\sbx_caption_fix2.png`: whichever fighter had his back to the camera
rendered as a near-silhouette.

The cause was a *correct* decision taken one step too far. In pass 1 the key became a steep
directional at 68° and the four ring spots were demoted to shadowless pools — that is how a real
arena is lit and it is what finally grounded the fighters. But with a single steep key slightly
behind, the camera-facing side of a fighter is pure shadow, and the ring spots no longer fill it
because they were deliberately flattened.

A broadcast rig answers this with a **fill at about a third of the key, from near the camera**.
Since this camera moves, `ShowGraphics.AimFill()` aims a 0.42-intensity directional from the
camera each frame, kicked 18°/22° off-axis so faces keep some shaping instead of going flat.
Compare `sbx_caption_fix2.png` (before) with `sbx_fill.png` (after) — the crowd also lifts out of
pure black, which fixes item 2 in §6 more cheaply than animated billboards would have.

Toggle: `ShowGraphics.fighterFill`, strength `fillIntensity`.

### 7.3 Mirrored jumbotron captions

The hanging board carries a screen on all four faces and Unity's text shader draws both sides, so
the captions on the far faces showed through the board as mirrored writing (`sbx_arena_v2.png`,
`sbx_combo.png`). `ShowBuilder` now hides any caption the camera is behind.

Worth recording: my **first** fix had the dot-product sign backwards, so it hid the three readable
captions and kept the three mirrored ones. The screenshot caught it immediately. This is the third
time in this project a lighting/orientation change has only been falsifiable by screenshotting —
the compile and the console both said everything was fine.

### 7.4 HUD

`Match.cs` and `ShowGraphics.cs` were both drawing health and stamina bars in the same two corners,
stacked. `Match.externalHud` now suppresses the older pair, and `PiLink`'s RTT/OOD debug line moved
from under the bars to the bottom-left.

New: the **combo callout** — hit counter and combo name per fighter — and **hit-stop**, ~55 ms of
near-freeze on a landed punch scaled by chain length. Hit-stop is skipped whenever
`Time.timeScale < 1` so it never fights `ShowBuilder`'s knockout slow motion over the clock.

### 7.5 Frame rate

**117–145 FPS** at the High tier across all of the above, measured in the Editor game view with the
full arena, truss, barricades, ramp, HDRI and post stack running. The fill light is a directional
with shadows off, which is close to free; the caption culling removes draw calls rather than adding
them.

### 7.6 Updated list of what is still not good enough

Carrying forward from §6, with changes marked:

1. ~~Frame rate was a worst case~~ — **re-measured idle: 117–145 FPS at High.**
2. **The crowd is still capsules and spheres.** Improved by the fill (they read as a crowd now
   rather than a black mass) but still not geometry anyone should look at closely.
3. **The fighters still use their imported Mixamo materials.** Unchanged, and still the next most
   valuable visual job.
4. **No KO replay camera.** Unchanged — `koSlowMo` slows time, but there is no second-angle replay.
5. **The canvas is plain.** Unchanged, and still deliberate.
6. **Depth of field is Cinematic-only** and still untested over a long fight.
7. **New: better characters are blocked on Mixamo.** Karam gave permission to use anything on
   Mixamo, but it needs his Adobe login and the `mixamo-mcp` clone URL he sent was incomplete
   (`https://github.com` with no path). Nothing has been downloaded or run.
