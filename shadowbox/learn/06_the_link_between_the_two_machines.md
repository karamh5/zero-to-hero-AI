# 06 — The link between the two machines

~8 minute read. Covers Part 6: how the Pi and the laptop actually talk, and why the delay you feel is where it is.

---

## 1. The shape of it

Two computers, two messages, ten times a second:

```
        RASPBERRY PI                              LAPTOP (Unity)
   ┌──────────────────────┐                  ┌──────────────────────┐
   │ camera → MediaPipe   │                  │                      │
   │   → punch classifier │ ──── port 5005 ──▶ your fighter moves   │
   │                      │     {"type":"p",  │                      │
   │                      │      "punch":5}   │                      │
   │                      │                  │                      │
   │ opponent policy      │ ──── port 5005 ──▶ his fighter moves    │
   │   + OOD monitor      │     {"type":"o",  │                      │
   │   + scripted guard   │      "opp":8}     │                      │
   │                      │                  │                      │
   │ 24 numbers ◀──────────── port 5006 ─────── the game state      │
   └──────────────────────┘                  └──────────────────────┘
```

`pi_main.py` runs on the Pi. `PiLink.cs` runs inside Unity. Two ports because traffic flows both ways and it keeps each direction simple.

---

## 2. Why UDP and not TCP

**TCP** guarantees delivery: lose a packet and everything stops until it is resent, in order. **UDP** just fires the packet and forgets. Lost packets are gone.

For this, UDP is clearly right, and the reason is worth internalising:

> **A late punch is worse than a lost punch.**

If packet #40 goes missing, TCP would hold up #41, #42 and #43 until #40 arrives. You would see your boxer freeze and then replay four stale moves at once. With UDP, #40 is simply gone — and 0.1 s later #41 arrives with a fresher picture of what you are doing.

This is why games, voice and video all use UDP while file downloads use TCP. The question is never "which is more reliable" — it is **"is stale data worth more than no data?"** For a punch, it isn't.

`PiLink` leans into this. If the Pi stops talking for 0.5 s the player returns to Idle; for the opponent it is 1.0 s. Silence means "stop", not "keep doing the last thing forever".

---

## 3. Measuring round-trip time without guessing

Each state packet the laptop sends carries a sequence number `seq`. The Pi echoes that `seq` back in its reply. `PiLink` remembers when it sent each one:

```
sentAt[seq] = now            →  ... over the network ... →  reply arrives with the same seq
round-trip = now − sentAt[seq]
```

Because both timestamps come from **the same clock on the same machine**, there is no clock-synchronisation problem. Trying to measure one-way latency between two computers requires their clocks to agree to within a millisecond, which they do not. Measuring a round trip on one clock sidesteps the whole issue.

Every measurement is written to `SHADOWBOX\rtt_log.csv`, so the demo produces its own evidence.

---

## 4. Where the delay actually comes from

Measured on the real hardware (`docs\PI_RESULTS.md`):

| stage | time | share |
|---|---|---|
| **MediaPipe pose on the Pi** | **~147 ms** | **~99 %** |
| punch classifier (INT8) | 0.4 ms | 0.3 % |
| network round trip | ~1 ms on a LAN | <1 % |
| game decision tick | 100 ms (10 Hz) | — |

So when the game feels laggy, **it is the pose model, not the network and not the classifier**.

This is worth sitting with, because the intuition is usually the opposite. "Two computers talking over Wi-Fi" sounds like the slow part. It is about **one hundred and fifty times faster** than the thing reading your body.

It also means the obvious optimisations are the wrong ones. Compressing the messages, switching to binary instead of JSON, tuning the socket — all of that is competing for a 1 ms slice. Making the pose stage 20 % faster would beat every network optimisation combined, several times over.

---

## 5. Testing the link before testing the system

Before asking anyone to stand in front of a camera, the link itself was verified in isolation: a 20-line Python script bound to port 5005 on the laptop, `pi_main.py` started on the Pi, and the packets counted.

```
packets received on UDP 5005: 95
  by type: {'p': 95}
```

That single result rules out, in one shot: the Pi not reaching the laptop, the wrong IP address, Windows Firewall silently dropping UDP, the port being occupied, and `pi_main.py` crashing on startup. **None of those can now be the explanation if the game does not respond.**

This is worth copying as a habit. The camera test has at least six things that can fail — camera, pose, classifier, network, Unity wiring, game logic. Testing them together means a failure tells you almost nothing. Testing the network alone, first, removes a third of the search space for twenty seconds of effort.

One detail from that test worth noting: with **nobody in front of the camera** it still reported 18 "SlipRight" detections. Empty-room noise occasionally trips the slip thresholds in `pi_main.py`. Harmless for a demo, but it is the kind of thing that would look like a mysterious bug if you first saw it mid-match.

---

## 6. The safety layer

The opponent on the Pi is three things stacked:

1. **The distilled INT8 policy** — the normal driver.
2. **The OOD monitor** (`ood_runtime.py`) — watches the 24-number game state and scores how unlike the training data it looks.
3. **The scripted guard** (`fallback.py`) — takes over when the monitor fires.

`--fallback auto` lets the monitor decide; `off` never falls back; `always` uses only the scripted guard. For the first camera test, **`always`** is the right choice: it removes the policy from the equation entirely, so if something misbehaves you know it is the camera path and not the AI.

Why the layer exists at all: the policy trained against three scripted bots. A human is a distribution it has never seen. A neural network does not know when it is out of its depth — it outputs a confident action for any input. The monitor is the part that knows.

And the honest limit, repeated from note 05: the monitor was tuned on **held-out bots**, scoring AUROC 0.998 there. That is not proof it fires on a human. A human is a third distribution, measured by neither set. The live test is the one that would settle it.

---

## 7. Check yourself

**Q1.** You switch the link from UDP to TCP "to stop losing punches". What happens?

<details><summary>Answer</summary>

It gets worse, not better.

TCP guarantees in-order delivery, so a single lost packet stalls every packet behind it until the lost one is resent. Your fighter freezes, then performs a burst of stale moves that no longer match what you are doing.

UDP drops the packet and the next one — 0.1 s newer and more accurate — arrives on time. For real-time control, fresh data beats complete data. That is exactly why `PiLink` also treats silence as "go idle" rather than "repeat the last command".
</details>

**Q2.** The game feels sluggish. Someone suggests switching the JSON messages to a compact binary format. Is that a good use of time?

<details><summary>Answer</summary>

No. The network round trip is about **1 ms** of a budget dominated by **147 ms** of MediaPipe pose on the Pi — roughly 99 % of the delay.

Even making the network instantaneous would remove under 1 % of the lag. Nobody would feel it.

If you want the game to feel better, attack the pose stage: a lighter landmark model, a smaller input resolution, or running pose every other frame and interpolating. Check *where the time actually is* before optimising — the same lesson as note 04, where the classifier turned out to be 0.3 % of the frame.
</details>

**Q3.** Your fighter does not move when you punch. What do you check first, and why that?

<details><summary>Answer</summary>

Check whether packets are arriving at all — which has already been done: 95 packets on UDP 5005, so the network, IP, firewall and `pi_main.py` startup are all ruled out.

With those eliminated, the remaining suspects are: MediaPipe not finding your body (framing — are your hips *and* wrists in shot?), punches not crossing the speed threshold (`--speed-thr 0.782`), or the `PiLink` object not being switched on in the Unity scene.

The principle is to test the layers separately and in order, cheapest first. Testing everything at once means a failure tells you almost nothing about where to look.
</details>
