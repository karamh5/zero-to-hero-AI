# Asset licences and sources

Every asset in `SHADOWBOX\Assets\` that did not come with the Unity URP template. One row per asset: where it came from, who made it, under what licence.

**Rule for this file: nothing goes in a row unless it is known.** A blank marked `NEEDS CONFIRMATION` is correct; an invented licence name is not. I have filled in only what the files themselves prove, and marked the rest for Karam.

---

## Already in the project (imported before this session)

These were imported by Karam before I started, so I know the files but not their provenance first-hand. The naming (`Ch24_1001_Diffuse`, `Ch43_Body`, `SpacePirate_diffuse`) is Mixamo's convention, and the brief says the fighters are Mixamo — but *inference from a filename is not a licence*, so these stay flagged until Karam confirms.

| Asset | File | Size | Source | Author | Licence |
|---|---|---|---|---|---|
| Player fighter | `Characters\Fighter.fbx` | 53.4 MB | Mixamo (per Karam) — **NEEDS CONFIRMATION of exact character name** | Adobe / Mixamo | Mixamo Terms of Use — **NEEDS CONFIRMATION** |
| Duplicate of the above | `Models\Fighter.fbx` | 53.4 MB | **confirmed identical** — both files md5 `175495c9a7011de50ecb22c5fed9cc3d` | — | — |
| Opponent fighter | `Characters\Opponent.fbx` | 43.2 MB | Mixamo (per Karam) — **NEEDS CONFIRMATION** | Adobe / Mixamo | **NEEDS CONFIRMATION** |
| Referee | `Characters\ref.fbx` | 54.9 MB | Mixamo (per Karam) — **NEEDS CONFIRMATION** | Adobe / Mixamo | **NEEDS CONFIRMATION** |
| Judge | `Characters\judge.fbx` | 54.6 MB | Mixamo (per Karam) — **NEEDS CONFIRMATION** | Adobe / Mixamo | **NEEDS CONFIRMATION** |
| Ring girl 1 | `Characters\ring_girl1.fbx` | 15.3 MB | Mixamo (per Karam) — **NEEDS CONFIRMATION** | Adobe / Mixamo | **NEEDS CONFIRMATION** |
| Ring girl 2 | `Characters\ring_girl 2.fbx` | 6.9 MB | Mixamo (per Karam) — **NEEDS CONFIRMATION** | Adobe / Mixamo | **NEEDS CONFIRMATION** |
| Space Pirate textures | `Characters\SpacePirate_{diffuse,normal,specular}.png` | 14.1 MB | **NEEDS CONFIRMATION** — "Space Pirate" ships both as a Mixamo character and in Unity sample content | **NEEDS CONFIRMATION** | **NEEDS CONFIRMATION** |
| Animations | `Assets\Animations\` | — | Mixamo clips (per Karam) | Adobe / Mixamo | **NEEDS CONFIRMATION** |
| Fight music / all SFX | **no file — synthesised in `GameAudio.cs`** | 0 B | generated at runtime from code | this project | **n/a — nothing copyrighted** ✅ |

### ✅ RESOLVED 2026-12-02 — the music question had no question in it

I checked before asking again, and there is nothing to resolve:

- **Zero audio files exist in the project.** No `.wav`, `.mp3`, `.ogg` or `.aiff` anywhere under `SHADOWBOX\Assets\`.
- `ShowBuilder`'s `songYou` and `songOpponent` fields are **unassigned** (`fileID: 0`) in the Show scene.
- `GameAudio.cs` **synthesises every sound procedurally**: noise-burst impacts with envelope shaping, a formant-stack bell, and a crowd built from many synthetic voices (glottal buzz driven through vowel formants — O, U, A, E — each with its own band-pass filter).

So the "rock fight song" is generated code, not a recording. **There is no copyrighted audio in this project and nothing to replace.** Nothing was downloaded to replace it either.

One thing to be aware of rather than fix: `GameAudio.cs` can fetch text-to-speech commentary over the network for the announcer. `Match.commentary` is `false`, so it is off and no request is made. If you ever switch it on, that is a network call to a third-party TTS service and it belongs in this file.

### 🔴 One thing Karam still needs to answer

**The Mixamo terms.** I am not going to write down a licence I have not read, and I am not going to log into your Adobe account to check. Mixamo content is generally usable in projects by the account holder, but the exact terms are Adobe's to state, not mine. For a course submission, the honest and sufficient line in the report is: *"Characters and animations from Adobe Mixamo, retrieved under the author's personal Adobe account; used per Mixamo's Terms of Use."* Confirm that is accurate for your account and I will put it in the report verbatim.


## Added during this session

All CC0 (public domain). No attribution is legally required, but it is recorded here because the
report should say where every asset came from. Downloaded 2026-12-03, verified by file signature
before import (the HDRI's `#?RADIANCE` header, and each archive's map list).

| Asset | Source URL | Author / Site | Licence | Size | Used for |
|---|---|---|---|---|---|
| `studio_small_09` HDRI 2K | https://polyhaven.com/a/studio_small_09 | Poly Haven | **CC0** | 6.3 MB | Image-based lighting + reflection probe source for the arena |
| `Concrete034` 1K PBR | https://ambientcg.com/view?id=Concrete034 | ambientCG | **CC0** | 3.7 MB | Arena floor, bleacher steps |
| `Metal032` 1K PBR | https://ambientcg.com/view?id=Metal032 | ambientCG | **CC0** | 3.7 MB | Corner posts, truss, turnbuckle hardware |
| `Fabric064` 1K PBR | https://ambientcg.com/view?id=Fabric064 | ambientCG | **CC0** | 9.0 MB | Ring canvas |
| `Leather011` 1K PBR | https://ambientcg.com/view?id=Leather011 | ambientCG | **CC0** | 5.6 MB | Corner pads, apron, gloves |

Each set contains Color, NormalGL, NormalDX, Roughness, AmbientOcclusion and Displacement maps.
Extracted into `SHADOWBOX\Assets\ThirdParty\<source>\<asset>\`, which is **gitignored**, so none of
this reaches GitHub. Nothing was executed; only image and HDR files were written.

### Mixamo — blocked, and why

Karam gave permission to download Mixamo characters and animations. **I could not.**
`https://www.mixamo.com/api/v1/products` returns **HTTP 403** without an authenticated Adobe
session, and I will not use his Adobe credentials to create one. Characters and animations
therefore remain a manual step; the exact download list is in `START_HERE.md`.

---

## Rules I will follow when I do download anything (Phase E)

- **Preferred sources, in order:** CC0 — [Poly Haven](https://polyhaven.com), [ambientCG](https://ambientcg.com), [Kenney](https://kenney.nl), [Quaternius](https://quaternius.com); then CC-BY; then Unity Asset Store free assets.
- Every download gets a row here **before** it is imported: asset name, the exact source URL, author, licence, file size.
- Nothing ripped from a commercial game. No real brands, logos, or recognisable characters — including on the ring canvas, the banners and the overhead screen, which is exactly where the temptation lives.
- Downloads are extracted into a **new empty folder** `SHADOWBOX\Assets\ThirdParty\<name>\`, never on top of existing assets. Archives are treated as untrusted. No downloaded installer or executable is run.
- Karam sees the file size and the source URL before anything large is imported.
- `SHADOWBOX\Assets\ThirdParty\` is in `.gitignore`, so third-party art does not bloat the repo.

## Attribution block for the report and the demo build

Assembled from the rows above once the flags are resolved. CC-BY assets require visible attribution in the build, so if any CC-BY asset gets used, a credits screen or a credits line in the README is **required**, not optional.
