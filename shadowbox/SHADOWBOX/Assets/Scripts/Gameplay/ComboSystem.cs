using System.Collections.Generic;
using UnityEngine;

// Punch combos. The cross was removed from the player's move set (it was never reliably recognised
// on camera), so the named combos use only: jab, lead hook, rear hook, lead uppercut, rear uppercut.
//
// WHY THIS EXISTS
// Before this, a punch arriving from the Pi while the previous one was still recovering was
// thrown away (PiLink called Request() and Fighter ignored it because it was busy). You could
// only ever throw one punch, wait, throw the next. That makes a combo physically impossible no
// matter how fast you move. Fighting games solve this with an INPUT BUFFER: a punch that arrives
// too early is remembered for a fraction of a second and fired the instant the fighter is free.
// That single change is what turns "jab ... cross ... hook" into "jab-cross-hook".
//
// On top of the buffer: a chain counter, a table of named combos, escalating damage on later
// links, a short hit-stop on impact, and the on-screen callout.
//
// Attach to the same object as ShowGraphics. Show scene only - it is never in the training scene,
// so none of this touches training determinism.
public class ComboSystem : MonoBehaviour
{
    public static ComboSystem I;

    [Header("input buffer")]
    public bool bufferPlayer = true;          // queue punches that arrive while the player is still recovering
    public bool bufferOpponent = false;       // off: the bot already decides at a fixed 10 Hz and does not need help
    // How long a too-early punch is remembered. The Mixamo punch clips run 1.3-2.2 s (measured:
    // jab 1.50, lead hook 1.30, cross 2.23, rear uppercut 2.20, at punchSpeed 0.90), so a link
    // queued behind an uppercut waits well over a second. Anything under ~2 s silently drops the
    // third punch of a three-punch combo - which is exactly what it did at 0.55.
    public float bufferSeconds = 2.20f;
    public int bufferDepth = 3;               // at most this many punches waiting (a three-punch combo fits)

    [Header("chaining")]
    // A punch continues the chain if it starts within this long of the fighter becoming FREE -
    // not of the last punch starting. Measuring from the start would make chaining impossible,
    // because the punch animation alone is longer than any sensible window.
    public float linkSeconds = 0.90f;
    public float[] linkDamage = { 1.00f, 1.12f, 1.28f, 1.45f };   // multiplier for link 1, 2, 3, 4+

    [Header("feel")]
    public bool hitStop = true;               // a few frames of freeze on a solid hit - the biggest "it connected" trick there is
    public float hitStopHeavy = 0.055f;
    public bool callouts = true;
    public float comboSpeedCap = 1.45f;       // fastest a combo link may play, as a multiple of normal punch speed
    public bool verbose = false;              // prints every link to the Console - use it to tune the combo window

    // ---------------------------------------------------------------- state
    class Track
    {
        public Fighter f;
        public readonly List<Move> queue = new List<Move>();
        public readonly List<float> queueAt = new List<float>();
        public readonly List<Move> chain = new List<Move>();
        public float lastThrow = -99f, holdUntil;
        public float freeSince = -99f;        // when he last had nothing to do; the chain clock runs from here
        public float baseSpeed = -1f;         // his normal punchSpeed, restored when the chain ends
        public Move prevMove = Move.Idle;
        public Move held = Move.Idle;         // what to do when no punch is queued (idle / block / step)
        public bool owned;                    // true once PiLink hands this fighter over to us
        public float prevMoveTime;
        public int landedInChain;
        public int shownTally;                // snapshot of landedInChain, kept after the chain ends
        public float tallyUntil;              // ... until this moment, so the marks fade out instead of popping
        public string comboName;
        public float calloutUntil;
        public int bestChain;
    }
    readonly Dictionary<Fighter, Track> tracks = new Dictionary<Fighter, Track>();
    float stopUntil, stopRestore = 1f;

    // ---------------------------------------------------------------- combo table (trained punches only)
    struct Named { public Move[] seq; public string name; public float bonus; }
    // Boxing numbers every gym uses: 1 jab, 2 cross, 3 lead hook, 4 rear hook,
    // 5 lead uppercut, 6 rear uppercut. The names are what a trainer would actually shout.
    static readonly Named[] Book =
    {
        N("JAB, UPPER, HOOK",   1.35f, Move.Jab,       Move.RearUpper, Move.LeadHook),   // 1-6-3
        N("HOOK, UPPER, HOOK",  1.20f, Move.LeadHook,  Move.RearUpper, Move.RearHook),   // 3-6-4
        N("DOUBLE HOOK",        1.12f, Move.LeadHook,  Move.RearHook),                   // 3-4
        N("DOUBLE UPPERCUT",    1.12f, Move.LeadUpper, Move.RearUpper),                  // 5-6
    };
    static Named N(string name, float bonus, params Move[] seq) { return new Named { seq = seq, name = name, bonus = bonus }; }

    // ---------------------------------------------------------------- api
    // Returns true when the punch was taken over by the buffer. PiLink falls back to the plain
    // Request() path when this returns false, so the game still works without this component.
    public static bool Submit(Fighter f, Move m)
    {
        if (I == null || f == null) return false;
        if (!Moves.Info[(int)m].punch) return false;
        bool player = f.controller == Controller.External || f.controller == Controller.Human;
        if (!(player ? I.bufferPlayer : I.bufferOpponent)) return false;

        // Everything goes through the queue, even a punch thrown while he is already free. Calling
        // Request() directly here looks faster but loses punches: two arriving before Fighter next
        // ticks would both write `wanted` and only the second would ever be thrown. Watch() releases
        // the queue in Update, so the cost is at most one frame (~7 ms) and nothing is dropped.
        var t = I.Get(f);
        if (t.queue.Count >= I.bufferDepth) { t.queue.RemoveAt(0); t.queueAt.RemoveAt(0); }
        t.queue.Add(m); t.queueAt.Add(Time.time);
        return true;
    }

    // PiLink calls this every frame instead of Request() for the non-punch move it is holding
    // (idle, block, step). Returning true means ComboSystem now owns this fighter's intent and
    // will write it in LateUpdate - after every other Update has run, so nothing can overwrite a
    // released punch with "block" before Fighter ever sees it.
    public static bool SetHeld(Fighter f, Move m)
    {
        if (I == null || f == null) return false;
        bool player = f.controller == Controller.External || f.controller == Controller.Human;
        if (!(player ? I.bufferPlayer : I.bufferOpponent)) return false;
        var t = I.Get(f);
        t.held = m; t.owned = true;
        return true;
    }

    public int ChainOf(Fighter f) { Track t; return tracks.TryGetValue(f, out t) ? t.chain.Count : 0; }

    // ---------------------------------------------------------------- lifecycle
    void Awake() { I = this; }
    void OnEnable() { Fighter.HitLanded += OnHit; }
    void OnDisable()
    {
        Fighter.HitLanded -= OnHit;
        if (I == this) I = null;
        foreach (var kv in tracks) if (kv.Key != null) EndChain(kv.Value);   // also restores punchSpeed
        if (stopUntil > 0f) { Time.timeScale = stopRestore; stopUntil = 0f; }
    }

    Track Get(Fighter f)
    {
        Track t;
        if (!tracks.TryGetValue(f, out t)) { t = new Track { f = f }; tracks[f] = t; }
        return t;
    }

    // LateUpdate, not Update: every other component has had its say by now, so the move we write
    // here is the one Fighter acts on next tick. Ordering stops being a guess.
    void LateUpdate()
    {
        if (stopUntil > 0f && Time.unscaledTime >= stopUntil) { Time.timeScale = stopRestore; stopUntil = 0f; }

        if (Match.I != null)
        {
            Watch(Match.I.a);
            Watch(Match.I.b);
        }
    }

    void Watch(Fighter f)
    {
        if (f == null) return;
        var t = Get(f);

        // --- the chain clock only runs while he is free. Mid-punch is not hesitation.
        if (f.Phase != 3 || t.queue.Count > 0) t.freeSince = Time.time;

        // --- chain times out after he has stood free for too long
        if (t.chain.Count > 0 && Time.time - t.freeSince > linkSeconds) EndChain(t);

        // --- did a new punch start this frame?
        bool isPunch = Moves.Info[(int)f.current].punch;
        bool started = isPunch && (f.current != t.prevMove || f.moveTime < t.prevMoveTime - 1e-4f);
        t.prevMove = f.current; t.prevMoveTime = f.moveTime;

        if (started) OnThrown(t, f.current);

        // --- drop a punch nobody could throw in time
        while (t.queue.Count > 0 && Time.time - t.queueAt[0] > bufferSeconds) { t.queue.RemoveAt(0); t.queueAt.RemoveAt(0); }
        if (f.health <= 0f || f.frozen) { t.queue.Clear(); t.queueAt.Clear(); }

        if (!t.owned) return;              // not handed to us: whoever drives this fighter still does

        // --- never talk over a punch that is already playing.
        // Fighter.Act cancels a committed move late in its recovery when a DIFFERENT move is
        // wanted. Because we write the held move every single frame, and on camera control the
        // held move is always Block or a step, every punch was being cancelled the moment it
        // reached recovery - it barely appeared before the fighter went back to shuffling.
        // While he is committed, say nothing and let the animation finish.
        // Do NOT simply return here. Fighter keeps whatever move was last requested, so the punch
        // itself would stay "wanted", and the instant it finished Fighter would throw it again - an
        // endless repeat of one punch while the player does nothing. Idle is safe: Fighter.Act only
        // allows a cancel for a move that is neither Idle nor the current one, and once the punch is
        // over Idle simply leaves him standing until the next write below.
        if (Moves.IsCommitted(f.current) && f.Phase != 3) { f.Request(Move.Idle); return; }

        // --- one write per frame: the next punch if he can throw it, otherwise what is being held
        Move write = t.held;
        if (t.queue.Count > 0 && Time.time >= t.holdUntil)
        {
            Move m = t.queue[0];
            if (f.stamina >= Moves.Info[(int)m].stamina)                // otherwise hold it; stamina regenerates fast
            {
                t.queue.RemoveAt(0); t.queueAt.RemoveAt(0);
                t.holdUntil = Time.time + 0.06f;                        // let Fighter start it before we look again
                write = m;
            }
        }
        f.Request(write);
    }

    void OnThrown(Track t, Move m)
    {
        t.lastThrow = Time.time;
        t.chain.Add(m);
        if (t.chain.Count > 8) t.chain.RemoveAt(0);
        t.bestChain = Mathf.Max(t.bestChain, t.chain.Count);

        float mul = linkDamage[Mathf.Clamp(t.chain.Count - 1, 0, linkDamage.Length - 1)];

        // Longest match wins: a three-punch name beats the two-punch name hiding inside it.
        string named = null; float namedBonus = 1f; int namedLen = 0;
        foreach (var nb in Book)
            if (nb.seq.Length > namedLen && EndsWith(t.chain, nb.seq))
            { named = nb.name; namedBonus = nb.bonus; namedLen = nb.seq.Length; }

        if (named != null) { mul = Mathf.Max(mul, namedBonus); t.comboName = named; t.calloutUntil = Time.unscaledTime + 1.9f; }
        t.f.damageMul = mul;

        // Each link snaps a little faster, so three punches read as a flurry instead of three
        // separate swings. Restored the moment the chain ends.
        if (t.baseSpeed < 0f) t.baseSpeed = t.f.punchSpeed;
        t.f.punchSpeed = t.baseSpeed * Mathf.Min(1f + 0.18f * (t.chain.Count - 1), comboSpeedCap);
        if (verbose) Debug.Log(string.Format("[combo] {0} link {1}: {2}  x{3:F2}{4}",
                               t.f.name, t.chain.Count, m, mul, named != null ? "  <" + named + ">" : ""));
    }

    static bool EndsWith(List<Move> chain, Move[] seq)
    {
        if (chain.Count < seq.Length) return false;
        int off = chain.Count - seq.Length;
        for (int k = 0; k < seq.Length; k++) if (chain[off + k] != seq[k]) return false;
        return true;
    }

    void EndChain(Track t)
    {
        t.chain.Clear();
        t.landedInChain = 0;
        t.comboName = null;
        if (t.f != null)
        {
            t.f.damageMul = 1f;
            if (t.baseSpeed >= 0f) { t.f.punchSpeed = t.baseSpeed; t.baseSpeed = -1f; }
        }
    }

    void OnHit(Fighter att, Fighter vic, bool ko)
    {
        var t = Get(att);
        t.landedInChain++;
        t.shownTally = t.landedInChain;
        t.tallyUntil = Time.unscaledTime + 2.0f;

        // Taking one ends your run. A tally only grows on punches landed back to back with
        // nothing coming back the other way, so it reads as "I am winning this exchange".
        if (vic != null)
        {
            var vt = Get(vic);
            EndChain(vt);
            vt.shownTally = 0; vt.tallyUntil = 0f;
        }

        if (ko) { EndChain(t); return; }

        // Hit-stop: a handful of frames of freeze sells the impact. Skipped while ShowBuilder owns
        // the clock for its knockout slow motion, so the two never fight over Time.timeScale.
        if (hitStop && stopUntil <= 0f && Time.timeScale >= 0.999f)
        {
            float d = hitStopHeavy * Mathf.Clamp(0.5f + t.chain.Count * 0.25f, 0.5f, 1.4f);
            stopRestore = Time.timeScale;
            Time.timeScale = 0.05f;
            stopUntil = Time.unscaledTime + d;
        }
    }

    // ---------------------------------------------------------------- callout
    GUIStyle nameSt;
    void OnGUI()
    {
        if (!callouts || Match.I == null) return;
        if (nameSt == null)
        {
            nameSt = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        }
        nameSt.fontSize = Mathf.RoundToInt(Screen.height * 0.045f);

        Draw(Match.I.a, false);
        Draw(Match.I.b, true);
    }

    void Draw(Fighter f, bool right)
    {
        Track t;
        if (f == null || !tracks.TryGetValue(f, out t)) return;
        if (t.shownTally < 2 || Time.unscaledTime >= t.tallyUntil) return;

        float a = Mathf.Clamp01((t.tallyUntil - Time.unscaledTime) / 0.5f);     // fade, do not blink out
        float x = right ? Screen.width * 0.94f : Screen.width * 0.06f;
        float y = Screen.height * 0.30f;
        var col = new Color(1f, 0.82f, 0.22f, a);

        // "x" then the strokes: x III. No words - the marks say it.
        var xs = new GUIStyle(nameSt) { alignment = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft };
        xs.fontSize = Mathf.RoundToInt(Screen.height * 0.055f);
        float xw = Screen.height * 0.045f;
        var xr = right ? new Rect(x - xw, y, xw, Screen.height * 0.052f)
                       : new Rect(x, y, xw, Screen.height * 0.052f);
        Shadow(xr, "x", xs, col);
        DrawTally(right ? xr.x - Screen.height * 0.012f : xr.xMax + Screen.height * 0.012f,
                  y, t.shownTally, col, right);
    }

    // Scratch tally: four uprights and a diagonal struck through them for the fifth, then a new
    // group. Counts landed punches in the current chain, so it keeps climbing while you keep
    // connecting - 5, 10, 15 - instead of resetting at five.
    void DrawTally(float x, float y, int count, Color c, bool rightToLeft)
    {
        if (count <= 0) return;
        float h = Screen.height * 0.052f;              // height of one upright
        float w = Mathf.Max(3f, h * 0.09f);            // stroke thickness
        float gap = w * 2.8f;                          // spacing between uprights
        float groupW = gap * 3f + w;                   // four uprights
        float groupGap = h * 0.5f;

        int groups = (count + 4) / 5;
        for (int g = 0; g < groups; g++)
        {
            int inGroup = Mathf.Min(5, count - g * 5);
            float gx = rightToLeft
                     ? x - (g + 1) * groupW - g * groupGap
                     : x + g * (groupW + groupGap);

            for (int i = 0; i < Mathf.Min(inGroup, 4); i++)
                Box(new Rect(gx + i * gap, y, w, h), c);

            if (inGroup >= 5)
            {
                // the fifth mark: one bar struck diagonally across the other four
                var old = GUI.matrix;
                GUIUtility.RotateAroundPivot(-20f, new Vector2(gx + groupW * 0.5f, y + h * 0.5f));
                Box(new Rect(gx - w * 0.8f, y + h * 0.5f - w * 0.5f, groupW + w * 1.6f, w), c);
                GUI.matrix = old;
            }
        }
    }

    // A 1x1 white texture is the cheapest way to draw a solid rectangle in IMGUI; tint it with
    // GUI.color and stretch it. Used for the tally strokes.
    static Texture2D _px;
    static Texture2D Px()
    {
        if (_px == null) { _px = new Texture2D(1, 1); _px.SetPixel(0, 0, Color.white); _px.Apply(); }
        return _px;
    }
    static void Box(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Px()); GUI.color = o; }

    static void Shadow(Rect r, string s, GUIStyle st, Color c)
    {
        var o = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, c.a * 0.8f);
        GUI.Label(new Rect(r.x + 3f, r.y + 3f, r.width, r.height), s, st);
        GUI.color = c;
        GUI.Label(r, s, st);
        GUI.color = o;
    }
}
