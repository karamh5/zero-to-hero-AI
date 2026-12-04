# 07 — Why combos needed an input buffer (and three timing lessons)

You asked for combos: lead jab → rear uppercut → lead hook. That turned out to be four separate
problems, none of them "write a combo table". The combo table was the easy half.

---

## 1. The game was throwing your punches away

`PiLink` did this:

```csharp
player.Request((Move)pendingPunch);
```

`Fighter.Request()` just sets a variable called `wanted`. `Fighter` reads `wanted` only when it is
free — if it is mid-punch, the request is ignored and then overwritten by whatever arrives next.

So: throw a jab, throw a cross 0.4 s later while the jab is still playing, and **the cross never
existed**. Not "the cross came out late" — it was never queued anywhere. One punch, wait, one punch.

Every fighting game solves this the same way, and it has a name: an **input buffer**. A button
press that arrives too early is remembered for a fraction of a second and fired the moment the
character can act. Street Fighter has had one since the 90s. It is the reason combos feel like
combos instead of a typing test.

That is all `ComboSystem` fundamentally is. Everything else — names, damage, the HUD — is decoration
on top of "stop discarding input".

---

## 2. Lesson: "it's free right now" is a lie within a single frame

My first version had a shortcut:

```csharp
if (f.Phase == 3 && t.queue.Count == 0) { f.Request(m); return true; }   // free: no need to queue
```

Looks harmless. It cost me an hour.

Submit three punches in quick succession and `Fighter` has not *ticked* in between. So all three see
`Phase == 3` ("free"), all three call `Request()`, and each one overwrites the last. I ran exactly
that and got:

```
[combo] Fighter_A link 1: LeadHook   <- the jab and the uppercut simply vanished
```

**The lesson:** a state check is only valid relative to the last time the thing you are checking
actually ran. "Is he free?" means "was he free as of his last update", not "will this be the only
request before his next one". The fix was to delete the shortcut — everything queues, and the queue
drains one item per frame. The "optimisation" was a correctness bug.

---

## 3. Lesson: when two scripts write the same variable, whoever runs last wins — and you did not choose the order

`PiLink.Update` writes `wanted` **every frame** with the held move (idle, or block when you are not
punching). `ComboSystem.Update` wanted to write `wanted` with a released punch.

Unity does not define which `Update` runs first. If `PiLink` ran second, it quietly replaced my
punch with "block" before `Fighter` ever saw it. The punch would disappear *sometimes*, depending on
script execution order — the worst kind of bug, because it looks like flaky hardware.

Two fixes exist. The bad one is to set a script execution order in Project Settings — invisible
state in a menu that nobody reads. The one I used: **make one script the single owner of that
variable.**

- `PiLink` no longer calls `Request()` at all for the player. It calls `ComboSystem.SetHeld()`.
- `ComboSystem` writes exactly one move per frame — the next punch if he can throw it, otherwise the
  held move — from **`LateUpdate`**, which Unity guarantees runs after every `Update`.

Now there is no ordering question to get wrong. If you ever find yourself reasoning about which
`Update` runs first, that is the signal to collapse the two writers into one.

---

## 4. Lesson: the numbers in the config were not the numbers in the game

`Moves.cs` says a jab is `startup 0.10 + active 0.10 + recovery 0.20` = 0.40 s. I sized the combo
window around that. Combos still broke.

So I measured the actual clips instead of trusting the table:

| punch | `Moves.Info` total | real clip length |
|---|---|---|
| jab | 0.40 s | **1.50 s** |
| lead hook | 0.67 s | **1.30 s** |
| rear hook | 0.75 s | **2.00 s** |
| lead uppercut | 0.75 s | **2.20 s** |
| rear uppercut | 0.83 s | **2.20 s** |
| cross | 0.58 s | **2.23 s** |

(at `punchSpeed` 0.90)

The Mixamo animations are **2–4× longer** than the hit-timing table. The table drives *when damage
lands*; the clip drives *how long he is busy*. They were never the same number and nothing forced
them to agree.

This broke the design in two places:

- **The chain window.** I was measuring "did the next punch start within 1.1 s of the last one
  starting?" But the animation alone is 1.3–2.2 s, so the answer is always no. The window can never
  be satisfied. Rewritten to measure from **when the fighter becomes free** — a quantity that does
  not care how long the clip is. Now `linkSeconds = 0.90` means "you have 0.9 s of standing still
  before the chain drops", which is what I actually meant all along.
- **The buffer lifetime.** At `bufferSeconds = 0.55`, the third punch of a combo expired while the
  uppercut was *still playing*. Raised to 2.20 s — it must exceed the longest punch.

**The lesson:** when a timing constant does not work, measure the thing it is supposed to describe
before you tune it. I tuned 0.55 → 1.00 first and it still failed, because I was adjusting the wrong
quantity. Measuring took two minutes and gave the right *shape* of fix, not just a bigger number.

---

## 5. How it is verified

Not "it looks right". Submitting jab → rear uppercut → lead hook 0.5 s apart:

```
[combo] Fighter_A link 1: Jab        x1.00
[combo] Fighter_A link 2: RearUpper  x1.12
[combo] Fighter_A link 3: LeadHook   x1.35  <SHOWSTOPPER>
bHP=67.9  landed=3  punchSpeed=0.90
```

The health check is the real test: 100 − 67.9 = **32.1** damage, and
`4×1.00 + 13×1.12 + 10×1.35 = 32.06`. If the multipliers were not reaching `TakeHit` the number
would have been 27. A log line proves the code ran; an arithmetic identity proves it did the right
thing.

`punchSpeed` back at 0.90 proves the flurry speed-up was unwound — a temporary modification that is
not restored is a leak that shows up three rounds later as "why is he punching so fast".

---

## 6. What this has to do with the rest of the project

The same mistake pattern as the FPS bug in Part 2. There, I assumed the camera gave 30 FPS and it
gave 24.8, so every training window was 0.96 s instead of 0.80 s. Here, I assumed a jab took 0.40 s
and it took 1.50 s.

Both times the constant was written down somewhere plausible, and both times nobody had checked it
against the hardware or the asset. **Assumed constants are the most expensive kind of bug**, because
everything downstream is built to match them and nothing crashes — it just quietly works worse than
it should.

See also: [`04_what_the_pi_actually_told_us.md`](04_what_the_pi_actually_told_us.md), which is the
same lesson about the 80.2 ms figure I got backwards.
