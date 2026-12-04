# BASELINE — measured 2026-12-02, before any graphics work

This is the "before" picture. Phase E (graphics) is only allowed to proceed if these numbers hold up afterwards. Every number here I measured myself through the Unity MCP connection; nothing is estimated.

**Machine:** Karam's Windows laptop GPU. **Unity 6000.3.29f1, URP 17.3.0.** Scene: `Assets\Scenes\SampleScene.unity`, unmodified, in its current Show-mode configuration.

---

## 1. Compile status — PASS ✅

| Check | Result |
|---|---|
| Red errors in Console | **0** |
| `Assembly-CSharp.dll` rebuilt | yes — 03:17:46, grew 103,936 → **109,056 bytes** (+5,120 B = the two new scripts) |
| `ShadowAgent.cs` imported by Unity | yes (`.meta` generated) |
| `PiLink.cs` imported by Unity | yes (`.meta` generated) |

All 9 scripts compile: `Fighter`, `Match`, `GameAudio`, `ShowBuilder`, `RingBuilder`, `Moves`, `CameraFollow`, `ShadowAgent`, `PiLink`.

**Warnings: 2, both unrelated to project code.**

1. `MCP-FOR-UNITY: [WebSocket] Unexpected receive error: WebSocket is not initialised` — from the MCP package itself, during the reconnect.
2. `Unable to use UDP port 56062 for VS/Unity messaging` — Visual Studio integration, cosmetic.

The `CS0108` warning I predicted for `Match.cs:33` (`public string tag` hiding `MonoBehaviour.tag`) did **not** appear. Most likely the console had been cleared and the compile was incremental, so it was not re-emitted. It is a warning either way and changes nothing.

---

## 2. Demo frame rate — PASS, with large headroom ✅

Measured as `Time.frameCount` delta ÷ `Time.realtimeSinceStartup` delta, over several windows, in Play mode, with V-Sync off (`vSyncCount = 0`) and no frame cap (`targetFrameRate = -1`) — so these are true uncapped rates.

| Window | Resolution | What was on screen | FPS |
|---|---|---|---|
| 16.2 s | 943 × 404 | Round 1 ring-girl sign | 123.9 |
| 8.8 s | 943 × 404 | **Round 1 fight** | 127.2 |
| 7.9 s | **1920 × 1080** | **Round 2 fight** | **121.4** |
| 24.2 s | **1920 × 1080** | Round 2 fight → KO → Ended | **114.0** |

### The target, and how much room there is

Target is **≥ 60 FPS at 1080p**. Measured **114–121 FPS at 1080p**, so roughly **2× the target**.

Frame timing at 1080p (`FrameTimingManager`), against the 16.67 ms budget that 60 FPS allows:

| | Measured | 60 FPS budget | Used | Spare |
|---|---|---|---|---|
| CPU frame | **6.36 ms** | 16.67 ms | 38 % | **10.3 ms** |
| └ main thread | 4.74 ms | | | |
| └ render thread | 2.92 ms | | | |
| GPU frame | **5.31 ms** | 16.67 ms | 32 % | **11.4 ms** |

**The single most useful finding here:** going from 943 × 404 to 1920 × 1080 is **5.4× the pixels** but cost only ~5 % of the frame rate (127 → 121). The frame is therefore **CPU-bound, not pixel-bound**.

Why that matters for Phase E: post-processing, better shadows, SSAO and reflection probes are mostly *pixel* costs, and pixels are nearly free here. The things that would actually hurt are CPU costs — more animated characters, more lights, more draw calls, cloth. So the plan is "spend the GPU, protect the CPU", and that is the opposite of the usual guess.

### Scene cost at runtime

`ShowBuilder` and `RingBuilder` generate the arena on Play, so the 9 objects in the saved scene become:

| | Count |
|---|---|
| Transforms (GameObjects) | **2,246** |
| Skinned mesh renderers | **34** |
| Lights | **13** |
| Audio sources | **17** |
| Render textures | 48 (**82.5 MB**) |

34 skinned meshes and 13 lights is where the 6.36 ms of CPU is going. Worth remembering before adding a crowd.

---

## 3. Game behaviour — works, verified by watching it ✅

Played through unattended (nobody on the keyboard, so Fighter_A just stood there):

- Full show sequence ran: `Loading → Entrance → Sign → Fight → ... → Ended`.
- `Fighter_B1` (BotAdvance) attacked, landed punches, and **won by KO in round 2** — Fighter_A's health went 100 → 92 → 36 → 0.
- Round transitions, the ring-girl sign state, and the KO/end state all fired correctly.

So Karam's "Part 3 plays well" claim is now **VERIFIED**, not just claimed. The damage model, hit detection and round flow are live.

---

## 4. Scene configuration as found (the "before" settings)

Recorded so any later change is visible. **This is the Show/demo configuration, not the training one.**

**Match:** `showMode=True`, `entrances=True`, `commentary=False`, `autoReset=True`, `fixedStep=False`, `rounds=3`, `roundSeconds=20`, `breakSeconds=8`, `breakHeal=12`, `showDebug=False`, `tag=""`, `a=Fighter_A`, `b=Fighter_B1`.

**Both fighters** (`Fighter_A`, `Fighter_B1`) are identical except the controller:

| Setting | Value |
|---|---|
| controller | `Human` (A) / `BotAdvance` (B) |
| analyticHits | **False** |
| analyticReach | 1.45 |
| fixedStep | **False** |
| autoAim / aimAssist | True / True |
| gloveCheck | False |
| buildGloves | True |
| ringHalf / minGap / maxPunchRange | 2.8 / 1.1 / **1.3** |
| recoveryLock | 0.3 |
| punchSpeed | 0.9 |
| health / stamina | 100 / 100 |
| animation clips assigned | **16 / 16** on both ✅ |

**Project / quality:** `ColorSpace = Linear` ✅ (already correct for URP — a common thing to get wrong), quality level `PC`, `shadowDistance = 40`, `antiAliasing = 0`, `Time.fixedDeltaTime = 0.02` (= 50 physics steps per second).

That 0.02 is worth noting: ML-Agents `DecisionPeriod 5` × 0.02 s = **0.1 s = 10 decisions per second**, which is exactly `PiLink.sendInterval = 0.1`. Training rate and live rate already agree. Good.

### Things not yet in the scene (Phase D work)

- **No `ShadowAgent` component** on either fighter, and **no `BehaviorParameters`**. The script compiles but is not attached to anything, so ML-Agents has nothing to train.
- **No `PiLink`** object in the scene.
- `GameAudio` has 0 instances in the saved scene — created at runtime by `ShowBuilder` (17 audio sources exist in Play mode).

### Two discrepancies against the training spec — flagged, not changed

1. The spec says training needs **Analytic Hits ON with reach 1.3**. Currently `analyticHits=False` and `analyticReach=1.45`, while `maxPunchRange` is 1.3. So "reach 1.3" may have been meant for `maxPunchRange` rather than `analyticReach`, or `analyticReach` needs changing to 1.3 for training. **This changes hit distance, which is game physics**, so I am not touching it. It gets resolved explicitly when the Training scene is built in Phase D.
2. Training also needs `fixedStep=True` and `autoReset=False`; both are currently off/on respectively. Correct for Show mode, wrong for training — which is exactly why the two configurations must become **two separate scenes** rather than a set of toggles somebody forgets to flip.

---

## 5. Training-mode step rate — NOT MEASURED YET, deliberately

The brief asks for this baseline before graphics work. It cannot be measured yet, and I would rather say so than invent it: the meaningful number is **environment steps per second while `mlagents-learn` runs the game at 20× time scale**, and that requires a `ShadowAgent` component, `BehaviorParameters`, and the Python trainer attached — all of which is Phase D.

Measuring "frame rate with the training toggles flipped" instead would be a different quantity dressed up as the same one, and it would not catch the thing the baseline exists to catch.

**This does not break the ordering rule.** Phase D (training) comes before Phase E (graphics), so the training step rate gets measured on the Training scene *before* any graphics change is made, and re-measured after. Recorded here as a gate:

> ⛔ **Gate:** no Phase E graphics change ships until the training step rate has been measured on the Training scene and confirmed unchanged afterwards.

---

## 6. Summary — what this means

| Question | Answer |
|---|---|
| Does it compile? | Yes. 0 errors, including the two scripts that had never been compiled. |
| Does the game work? | Yes — verified a full match to a KO. |
| Does it hit 60 FPS at 1080p? | Yes, **114–121 FPS**, about 2× the target. |
| Is there room for better graphics? | Yes — ~11 ms of GPU and ~10 ms of CPU per frame spare. GPU is the cheap one. |
| What is the limiting factor? | CPU: 34 skinned meshes + 13 lights. Not pixels. |
| What is still missing? | ML-Agents components, the Pi link object, the Training/Show scene split, and the entire Part 4 dataset. |

### Reversible change I made to the Editor

I added a Game view size preset **"SBX 1080p" (Fixed Resolution 1920 × 1080)** and selected it, so the frame rate was measured at the real target resolution instead of the 943 × 404 the window happened to be. This is an Editor preference, not a project file — it affects nothing in the build and you can pick any other size from the Game view dropdown. I left it selected so later measurements are comparable.
