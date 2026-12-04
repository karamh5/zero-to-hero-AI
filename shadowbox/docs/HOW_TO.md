# SHADOWBOX — how to change things, in plain steps

Everything here is done in the Unity Editor with the **Show** scene open
(`Assets\Scenes\Show.unity`). Nothing here needs code.

---

## 1. Switch between camera control and a controller

This is **one checkbox**.

1. In the **Hierarchy** panel, click the object called **`PiLink`**.
2. In the **Inspector** on the right, find **`Pilot Player From Pi`**.

| You want | Set `Pilot Player From Pi` to | What happens |
|---|---|---|
| **Camera** — punch in real life, the Pi reads it | **ticked** ✅ | Your fighter is driven by the Raspberry Pi over the network |
| **Controller / keyboard** — play it like a normal game | **unticked** ☐ | Your fighter is driven by whatever `Player When Not Pi` says |

3. If you unticked it, look just below at **`Player When Not Pi`** and choose:
   - **`Human`** ← Xbox controller or keyboard. **This is the one you want.**
   - `BotAdvance`, `BotRandom`, `BotTurtle`, `BotFlurry`, `BotRetreat` — the computer plays *your*
     fighter instead. Only useful for testing the opponent against something consistent.

4. Press **Play**.

**Remember:** when the box is ticked, the Pi must actually be running, or your fighter just stands
there. The Pi side is started with `pi_main.py` and the bridge with `ssh_bridge.py` — see
`START_HERE.md`.

> The opponent is *always* driven by the trained policy. This setting only changes **your** fighter.

### Important: ticking the box does NOT start the camera

Unity cannot turn the Pi's camera on. `PiLink` only *listens* on a UDP port — the Pi has to be
running `pi_main.py` itself, and that is the thing that opens the camera. Tick the box with nothing
running on the Pi and you get a dead link.

You will now see this in the bottom-left corner while playing:

- **`PI LIVE | n packets | RTT ... ms`** — green. The camera is feeding.
- **`PI NOT SENDING - run pi_main.py on the Pi ...`** — orange. Nothing is arriving.

**To actually start it,** two terminals on your PC:

```
# terminal 1 - the Pi (opens the camera)
ssh karamh5@karamh5.local
source ~/shadowbox/.venv311/bin/activate
cd ~/shadowbox/pi
python pi_main.py --laptop 127.0.0.1 --port-out 5105 --clf models/student_ptq_int8.onnx --policy models/policy_ptq_int8.onnx --ood models/ood.json --speed-thr 0.693 --fallback auto
```

```
# terminal 2 - the bridge, on your PC, from the shadowbox folder
python pi\ssh_bridge.py --host karamh5@karamh5.local
```

The bridge exists because Windows Firewall blocks inbound UDP and changing that needs admin. SSH is
an *outbound* connection from your PC, which is always allowed.

**To see what the camera sees**, a third terminal: `python pi\view_pi.py`

### Use the laptop camera (or any camera on the PC) instead of the Pi

On `PiLink` set **Vision Source = ThisPC** (default is RaspberryPi) and **Laptop Camera Index** (0 = built-in webcam, 1+ = USB/virtual cameras). Then, in an **Anaconda Prompt** from the `shadowbox` folder:

```
pi\run_laptop_cam.bat        <- camera 0
pi\run_laptop_cam.bat 1      <- camera 1
```

It runs the same `pi_main.py` with the same models, locally, so there is **no SSH bridge and no Pi**. A window shows the camera with the detected move and punch; press `q` in it to stop. If the corner of the game says `NO CAMERA DATA`, the script is not running (or crashed - read its window). If the wrong camera opens, change the number and the matching field in Unity.

A faster camera and CPU than the Pi usually means better detection, but you lose the "runs on the edge device" part of the demo. The classifier window is resampled by timestamp to the 6.6 FPS it was trained on, so a faster camera does not break it.

### What the game does for you on camera control

Punching at a camera gives no steering and no movement, so the game fills both in:

| | behaviour | field on `PiLink` |
|---|---|---|
| Walking | automatically closes the distance when you are not punching | `Auto Advance`, `Advance Range` (stops inside punch range, never further out than Max Punch Range - 0.12 m) |
| Guarding | blocks automatically once in range and not punching | same |
| Opponent speed | his punches play at 0.70 speed (~43% longer) and he must wait 0.85 s between them | `Easier Opponent On Camera`, `Opponent Punch Speed`, `Opponent Min Gap` |
| Pi dies mid-fight | the opponent switches to a local bot so the match continues | `Bot Fallback When No Pi`, `Opponent Fallback` |

The handicap applies **only** when `Pilot Player From Pi` is ticked. On pad or keyboard the
opponent fights at full speed.

---

## 2. Use your own MP3 for the entrance and the in-game music

### Step 1 — get the file in

1. Make a folder: `SHADOWBOX\Assets\Audio\` (right-click in the Project panel → **Create → Folder**).
2. Drag your `.mp3` files into it from Windows Explorer. Unity imports them automatically.

> **Use music you are allowed to use.** Anything you did not make or license cannot go in a repo you
> push publicly, and the project rule in `ASSET_LICENSES.md` is that every asset gets a source and a
> licence written down. Free options that are safe: **Incompetech** (Kevin MacLeod, CC-BY — credit
> required), **Free Music Archive** (filter to CC), **Pixabay Music** (no attribution needed),
> **YouTube Audio Library**. Add a row to `docs\ASSET_LICENSES.md` for each track you use.

### Step 2 — set the import settings (do this or long tracks eat RAM)

Click the mp3 in the Project panel, then in the Inspector:

- **Load Type** → `Streaming` (for anything over ~15 seconds)
- **Compression Format** → `Vorbis`
- Click **Apply**

### Step 3 — plug them in

1. Click the **`Show`** object in the Hierarchy (it has the `ShowBuilder` component).
2. In the Inspector find these three slots and drag an mp3 onto each one you want:

| Slot | When it plays |
|---|---|
| **`Song You`** | Your entrance — plays during *your* walk-out |
| **`Song Opponent`** | The opponent's entrance walk-out |
| **`Music In Game`** | Loops in the background during the rounds |

Leave a slot empty to keep the built-in synthesised music for that one. You can fill just one.

3. Press **Play**.

**Volume:** `GameAudio.volume` is `0.9` by default. Entrance songs play at 0.9 of that and the
in-game loop at 0.7, and both automatically duck to about half when the commentator talks.

---

## 3. Other things you might want to change

| What | Where | Field |
|---|---|---|
| Fighter names | `Match` object | `Announce A` (you), `Announce B` (opponent) |
| Number of rounds | `Match` object | `Rounds` |
| Round length | `Match` object | `Round Seconds` |
| Length of each walk-out | `Match` object | `Entrance Seconds` (12 s — see note below) |
| Turn the walk-outs off entirely | `Match` object | untick `Entrances` |
| Capes on the walk-in | `Show` object | `Entrance Capes` (off) |
| Graphics quality | press **F2** while playing | cycles Low → Medium → High → Cinematic |
| Combo difficulty | `ShowGraphics` object → `ComboSystem` | `Link Seconds` — bigger = more forgiving |
| Turn combos off | `ShowGraphics` object → `ComboSystem` | untick `Buffer Player` |
| Blood on screen | `ShowGraphics` object → `ScreenFx` | `Blood`, `Blood Per Hit`, `Blood Seconds` (5 s to fully clear) |
| Win/lose card blur and zoom | `ShowGraphics` object → `ScreenFx` | `Blur Amount`, `Push In` |

**About `Entrance Seconds`:** the walk-out is *walk down the carpet* + *entrance animation*, and the
animation now plays at its natural speed (7.30 s for the current Mixamo clip). The walk gets
whatever is left. At 12 s the walk is 2.9 s ≈ 1.3 m/s, which matches the walking animation. If you
lower this below about 9 s the walk gets squeezed and he will look like he is skating.
