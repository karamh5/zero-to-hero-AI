using UnityEngine;
using UnityEngine.InputSystem;

public enum MatchState { Loading, Entrance, Sign, Countdown, Fight, Break, Ended }

public class Match : MonoBehaviour
{
    public static Match I;
    public Fighter a, b;                 // A = you / the agent, B = the opponent

    [Header("Show mode (turn OFF for training)")]
    public static bool externalHud;        // set by ShowGraphics when it takes over the health bars
    public static bool externalEndScreen;  // set by ScreenFx when it draws the YOU WIN / YOU LOSE card
    public bool showMode = true;         // rounds, entrances, ring girl, corners, countdown, sounds. OFF = one plain round, silent, fast.
    public bool entrances = true;        // the walk-outs before the first match (skipped on rematches)
    public string nameA = "JOHN CENA", nameB = "UNDERTAKER";
    [Header("Announcer (what he shouts at the weigh-in; these replace the two names above)")]
    public string announceA = "JOHN CENA";
    public string announceB = "UNDERTAKER";
    public bool commentary = false;      // spoken commentary. OFF = no voices; the music and the crowd get the stage
    public string weighInA = "one hundred and ninety pounds";
    public string weighInB = "ONE THOUSAND POUNDS";
    public int rounds = 3;
    public float roundSeconds = 20f;
    public float breakSeconds = 13f;     // whole break between rounds
    public float walkInSeconds = 3f;     // walk to the stool
    public float seatedSeconds = 5f;     // sitting on the stool with the team
    public float standSeconds = 1.5f;    // stand up, then walk back for the rest of the break
    public float signSeconds = 5f;       // the ring girl walks round with the round number
    // 12 s, not 10: the walk-out is walk + entrance clip, and the clip is now played at its natural
    // speed (7.30 s for the current Mixamo clip). At 10 s the walk was squeezed to 1.5 s, which is
    // 2.5 m/s down the carpet - a skate. At 12 s the walk gets 2.9 s, about 1.3 m/s, which matches
    // the walk animation (Fighter.walkSpeed 1.6).
    public float entranceSeconds = 12f;  // each fighter's walk-out
    public float breakHeal = 12f;        // health the corner gives back between rounds (stamina is refilled fully)

    [Header("Training")]
    public bool autoReset = true;        // turn OFF while an ML-Agents agent is training (the agent resets the round)
    public bool fixedStep = false;       // match the Fighters' setting
    public string tag = "";              // written into match_log.csv, e.g. "human_fallback_on"
    public bool showDebug = false;       // press F1 in Play mode to show the 24 observation numbers

    public MatchState State { get; private set; }
    public int Round { get; private set; }
    public float StateTime { get; private set; }
    public float TimeLeft { get; private set; }
    public bool IsOver { get { return over; } }
    public int Result { get; private set; }     // +1 A wins, -1 B wins, 0 draw
    public string Advice { get; private set; }
    public int EntranceSlot { get { return StateTime < entranceSeconds ? 0 : 1; } }          // 0 = opponent walks out first, 1 = you
    public float EntranceTime { get { return StateTime - EntranceSlot * entranceSeconds; } }

    public static readonly Vector3 StartA = new Vector3(0, 0, -1.2f), StartB = new Vector3(0, 0, 1.2f);
    public static Vector3 CornerDir(bool isA) { return isA ? new Vector3(-1, 0, -1) : new Vector3(1, 0, 1); }
    // These were all the same point, so the fighter stood and sat INSIDE the stool and his legs
    // came through the seat. Three distinct spots along the corner diagonal now: the stool is
    // furthest into the corner, he sits just in front of it, and he stands clear of it entirely.
    // CornerDir is not normalised (length 1.414), so a 0.1 change in the multiplier is 0.14 m.
    public static Vector3 StoolSpot(bool isA) { return CornerDir(isA) * 2.78f; }   // deepest in the corner
    public static Vector3 SeatSpot(bool isA) { return CornerDir(isA) * 2.56f; }    // hips over the seat
    public static Vector3 FighterSpot(bool isA) { return CornerDir(isA) * 2.30f; } // standing, 0.68 m clear of the stool

    const float CountdownSeconds = 3f, GoSeconds = 0.9f;
    float[] obs = new float[Fighter.ObsSize];
    bool over; string banner = ""; int lastResetFrame = -1, lastBeep, matchesPlayed, lastSlot = -1;
    bool seatedA, seatedB; Vector3 breakFromA, breakFromB; float quietTimer, loadTimer;
    bool hasShow, didEntrance;
    [Header("skip the intro")]
    public bool holdToSkip = true;          // hold Space during the walk-ins / round sign / countdown to go straight to the fight
    public float skipHoldSeconds = 3f;
    float skipHold;
    int TotalRounds { get { return showMode ? Mathf.Max(1, rounds) : 1; } }
    static readonly string[] AdviceLines = {
        "Hands up. Chin down.", "Jab, jab, cross. Stay patient.", "Breathe. Reset your feet.",
        "Move your head after every punch.", "Don't stand in front of him. Step off the line.",
        "Body shots. Slow him down.", "Make him miss, then counter.", "You're doing good. Keep the pressure on.",
        "Don't get lazy with the guard.", "Pick your shots. Don't waste stamina." };

    void Awake()
    {
        I = this;
        if (a != null) { a.gloveColor = new Color(0.85f, 0.05f, 0.08f); a.robeColor = new Color(0.45f, 0.02f, 0.05f); }
        if (b != null) { b.gloveColor = new Color(0.1f, 0.25f, 0.9f); b.robeColor = new Color(0.04f, 0.08f, 0.35f); }
        if (!string.IsNullOrEmpty(announceA)) nameA = announceA;
        if (!string.IsNullOrEmpty(announceB)) nameB = announceB;
        GameAudio.nameA = nameA; GameAudio.nameB = nameB; GameAudio.totalRounds = rounds;
        GameAudio.commentary = commentary; GameAudio.weightA = weighInA; GameAudio.weightB = weighInB;
    }
    void Start() { Fighter.HitLanded += OnHit; ResetRound(); }
    void OnDestroy() { Fighter.HitLanded -= OnHit; }

    void OnHit(Fighter att, Fighter vic, bool ko)
    {
        if (!showMode) return;
        bool byA = att == a;
        GameAudio.CrowdReact(byA, ko);
        quietTimer = 0f;
        if (ko) { GameAudio.Say(byA ? "ko_a" : "ko_b", true); return; }
        if (vic.health < 25f) GameAudio.Say(vic == a ? "hurtP" : "hurtO");
        else GameAudio.Say(byA ? "hitP" : "hitO");
    }

    public void ResetRound()
    {
        if (lastResetFrame == Time.frameCount && !over) return;     // two agents may ask on the same frame
        lastResetFrame = Time.frameCount;
        CancelInvoke(nameof(ResetRound));
        Time.timeScale = 1f;
        GameAudio.muted = !showMode; GameAudio.FightMusic(false); didEntrance = false;
        hasShow = FindFirstObjectByType<ShowBuilder>() != null;
        a.ResetState(StartA);
        b.ResetState(StartB);
        a.SetRobe(false); b.SetRobe(false); a.offRing = false; b.offRing = false;
        TimeLeft = roundSeconds; over = false; banner = ""; Result = 0; Round = 1; Advice = ""; loadTimer = 0f;
        if (showMode) { GameAudio.Prepare(); EnterState(MatchState.Loading); }
        else EnterState(MatchState.Fight);
    }

    void EnterState(MatchState s)
    {
        State = s; StateTime = 0f; lastBeep = 0; lastSlot = -1;
        bool fighting = s == MatchState.Fight;
        a.frozen = !fighting; b.frozen = !fighting;
        switch (s)
        {
            case MatchState.Loading:
                break;
            case MatchState.Entrance:
                a.offRing = true; b.offRing = true; didEntrance = true;
                a.SetPose(Move.Idle); b.SetPose(Move.Idle);
                GameAudio.Say("welcome", true);
                break;
            case MatchState.Sign:
                a.offRing = false; b.offRing = false;
                a.hasFaceTarget = false; b.hasFaceTarget = false;
                a.transform.position = StartA; b.transform.position = StartB;
                a.SetRobe(false); b.SetRobe(false);
                a.SetPose(Move.Idle); b.SetPose(Move.Idle);
                TimeLeft = roundSeconds;
                if (Round == 1 && !didEntrance) GameAudio.Say("welcome", true);
                GameAudio.Say("round_" + Mathf.Min(Round, 9), true);
                break;
            case MatchState.Fight:
                TimeLeft = roundSeconds; banner = ""; quietTimer = 0f;
                a.hasFaceTarget = false; b.hasFaceTarget = false;
                a.SetPose(Move.Idle); b.SetPose(Move.Idle);
                if (showMode) { GameAudio.Bell(1); GameAudio.Say("go", true); GameAudio.FightMusic(true); }
                break;
            case MatchState.Break:
                breakFromA = a.transform.position; breakFromB = b.transform.position; seatedA = false; seatedB = false;
                a.Recover(breakHeal); b.Recover(breakHeal); a.frozen = true; b.frozen = true;
                Advice = AdviceLines[Random.Range(0, AdviceLines.Length)];
                GameAudio.Say("endround", true); GameAudio.Say("corner");   // music keeps playing through the corner
                break;
        }
    }

    void Update()
    {
        if (Keyboard.current != null)
        {
            if (Keyboard.current.rKey.wasPressedThisFrame) ResetRound();
            if (Keyboard.current.f1Key.wasPressedThisFrame) showDebug = !showDebug;
        }
        UpdateSkip(Time.unscaledDeltaTime);
        if (!fixedStep) Step(Time.deltaTime);
    }
    void FixedUpdate() { if (fixedStep) Step(Time.fixedDeltaTime); }

    // ---------------- skip the intro ----------------
    // Only the first round's build-up (walk-ins, round sign, 3-2-1) can be skipped. Later rounds are
    // already short, and nobody should be able to skip a fight by leaning on the space bar.
    bool CanSkip { get { return holdToSkip && showMode && Round == 1 && !over &&
                                (State == MatchState.Entrance || State == MatchState.Sign || State == MatchState.Countdown); } }

    void UpdateSkip(float dt)
    {
        if (!CanSkip) { skipHold = 0f; return; }
        bool down = Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
        skipHold = down ? skipHold + dt : Mathf.Max(0f, skipHold - dt * 2f);      // let go and the ring drains rather than snapping to empty
        if (skipHold >= skipHoldSeconds) { skipHold = 0f; SkipIntro(); }
    }

    void SkipIntro()
    {
        GameAudio.StopSong();
        a.EndOverride(); b.EndOverride();                                          // cut off an entry clip mid-play
        a.offRing = false; b.offRing = false;                                      // same placement the round sign does
        a.hasFaceTarget = false; b.hasFaceTarget = false;
        a.transform.position = StartA; b.transform.position = StartB;
        a.SetRobe(false); b.SetRobe(false);
        EnterState(MatchState.Fight);                                              // bell, "go", fight music, fighters unfrozen
    }

    GUIStyle skipSt, skipSubSt;
    void DrawSkip(float W, float H)
    {
        if (!CanSkip) return;
        float r = H * 0.034f, cx = W - H * 0.075f, cy = H - H * 0.085f;
        float p = Mathf.Clamp01(skipHold / Mathf.Max(0.1f, skipHoldSeconds));
        float fade = Mathf.Clamp01(StateTime / 0.6f);                              // do not pop in the instant the intro starts

        // The ring: 72 short bars laid round a circle, starting at 12 o'clock and filling clockwise.
        // IMGUI has no arc primitive, and a bar per step is cheap and stays crisp at any resolution.
        const int N = 72;
        float th = Mathf.Max(2f, H * 0.0055f);
        float seg = 2f * Mathf.PI * r / N * 1.3f;
        var old = GUI.matrix;
        for (int i = 0; i < N; i++)
        {
            float ang = i * 360f / N;
            bool lit = (i + 0.5f) / N <= p;
            var c = lit ? new Color(1f, 1f, 1f, 0.95f * fade) : new Color(1f, 1f, 1f, 0.22f * fade);
            float rad = (ang - 90f) * Mathf.Deg2Rad;
            var pos = new Vector2(cx + Mathf.Cos(rad) * r, cy + Mathf.Sin(rad) * r);
            GUI.matrix = old; GUIUtility.RotateAroundPivot(ang, pos);
            Fill(new Rect(pos.x - seg * 0.5f, pos.y - th * 0.5f, seg, th), c);
        }
        GUI.matrix = old;

        if (skipSt == null)
        {
            skipSt = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold };
            skipSubSt = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight };
        }
        skipSt.fontSize = Mathf.RoundToInt(H * 0.028f);
        skipSubSt.fontSize = Mathf.RoundToInt(H * 0.016f);
        float lw = H * 0.30f, lx = cx - r - H * 0.02f - lw;
        var rt1 = new Rect(lx, cy - H * 0.032f, lw, H * 0.032f);
        var rt2 = new Rect(lx, cy + H * 0.001f, lw, H * 0.026f);
        var oc = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.7f * fade);
        GUI.Label(new Rect(rt1.x + 2f, rt1.y + 2f, rt1.width, rt1.height), "SKIP", skipSt);
        GUI.Label(new Rect(rt2.x + 1f, rt2.y + 1f, rt2.width, rt2.height), "hold SPACE", skipSubSt);
        GUI.color = new Color(1f, 1f, 1f, (p > 0f ? 1f : 0.85f) * fade);
        GUI.Label(rt1, "SKIP", skipSt);
        GUI.Label(rt2, "hold SPACE", skipSubSt);
        GUI.color = oc;
    }

    void Step(float dt)
    {
        if (over) return;
        if (!(a.Ready && b.Ready)) return;                  // wait for the punch auto-aim to finish
        StateTime += dt;
        switch (State)
        {
            case MatchState.Loading:
                loadTimer += dt;
                if (StateTime > 1.0f && GameAudio.IntroReady)
                {
                    bool doEntrance = entrances && hasShow && matchesPlayed == 0;
                    matchesPlayed++;
                    if (!doEntrance) Debug.Log("Match: no walk-in this time (Entrances=" + entrances + ", Show object found=" + hasShow + ", match number " + matchesPlayed + ")");
                    EnterState(doEntrance ? MatchState.Entrance : MatchState.Sign);
                }
                break;
            case MatchState.Entrance:
                if (EntranceSlot != lastSlot)
                {
                    lastSlot = EntranceSlot;
                    GameAudio.Song(lastSlot == 1); GameAudio.Say(lastSlot == 1 ? "intro_a" : "intro_b", true);
                }
                if (StateTime >= entranceSeconds * 2f) { GameAudio.StopSong(); EnterState(MatchState.Sign); }
                break;
            case MatchState.Sign:
                if (StateTime >= signSeconds) EnterState(MatchState.Countdown);
                break;
            case MatchState.Countdown:
            {
                float cd = Round == 1 ? CountdownSeconds : 0f;
                int n = Mathf.CeilToInt(cd - StateTime);          // 3, 2, 1, then 0 = GO
                if (StateTime < cd && n != lastBeep) { lastBeep = n; GameAudio.Beep(false); }
                if (StateTime >= cd && lastBeep != -1) { lastBeep = -1; GameAudio.Beep(true); }
                if (StateTime >= cd + GoSeconds) EnterState(MatchState.Fight);
                break;
            }
            case MatchState.Fight:
                TimeLeft -= dt;
                quietTimer += dt; if (quietTimer > 4.5f && showMode) { quietTimer = 0f; GameAudio.Say("quiet"); }
                if (a.health <= 0f || b.health <= 0f || TimeLeft <= 0f) EndRound();
                break;
            case MatchState.Break:
                RunBreakFighter(a, true, breakFromA, ref seatedA); RunBreakFighter(b, false, breakFromB, ref seatedB);
                if (StateTime >= breakSeconds) { Round++; EnterState(MatchState.Sign); }
                break;
        }
    }

    // walk to the stool, sit for a few seconds, stand, walk back
    void RunBreakFighter(Fighter f, bool isA, Vector3 from, ref bool seated)
    {
        float t = StateTime, tSit = walkInSeconds, tStand = tSit + seatedSeconds, tOut = tStand + standSeconds;
        Vector3 stand = FighterSpot(isA); stand.y = 0f;
        Vector3 seat = SeatSpot(isA); seat.y = 0f;
        Vector3 home = isA ? StartA : StartB, center = Vector3.zero;
        const float settle = 0.35f;        // the small step back onto the stool, and off it again
        f.hasFaceTarget = true;
        if (t < tSit)
        {
            f.transform.position = Vector3.Lerp(from, stand, Mathf.SmoothStep(0f, 1f, t / tSit));
            f.SetPose(Move.Forward); f.faceTarget = stand;
        }
        else if (t < tStand)
        {
            // ease onto the stool rather than teleporting into it
            f.transform.position = Vector3.Lerp(stand, seat, Mathf.SmoothStep(0f, 1f, (t - tSit) / settle));
            f.faceTarget = center;
            if (!seated) { seated = true; f.PlayOverride(f.sitClip); }
        }
        else if (t < tOut)
        {
            f.transform.position = Vector3.Lerp(seat, stand, Mathf.SmoothStep(0f, 1f, (t - tStand) / settle));
            f.faceTarget = center;
            if (seated) { seated = false; f.EndOverride(); }
        }
        else
        {
            f.transform.position = Vector3.Lerp(stand, home, Mathf.SmoothStep(0f, 1f, (t - tOut) / Mathf.Max(0.1f, breakSeconds - tOut)));
            f.SetPose(Move.Forward); f.faceTarget = home;
        }
    }

    void EndRound()
    {
        bool ko = a.health <= 0f || b.health <= 0f;
        bool matchOver = ko || Round >= TotalRounds;
        // The music used to be cut at every bell, which left the corner break silent. It now runs
        // straight through the break and only stops when the match itself is finished.
        if (showMode) { GameAudio.Bell(ko ? 3 : 2); if (matchOver) GameAudio.FightMusic(false); }
        if (matchOver) EndMatch(ko);
        else EnterState(MatchState.Break);
    }

    void EndMatch(bool ko)
    {
        over = true; State = MatchState.Ended; a.frozen = true; b.frozen = true;
        Result = a.health == b.health ? 0 : (a.health > b.health ? 1 : -1);
        banner = Result == 0 ? "DRAW" : (ko ? "K.O.!  " : "") + (Result > 0 ? nameA + " WINS" : nameB + " WINS");
        if (showMode && !ko) GameAudio.Say(Result == 0 ? "draw" : (Result > 0 ? "dec_a" : "dec_b"), true);
        try
        {
            string path = System.IO.Path.Combine(Application.dataPath, "..", "match_log.csv");
            System.IO.File.AppendAllText(path, string.Format("{0},{1},{2:F1},{3:F1},{4},{5},{6}\n",
                System.DateTime.Now.ToString("s"), tag, a.health, b.health, a.landed, b.landed, Result));
        }
        catch (System.Exception) { }
        if (autoReset) Invoke(nameof(ResetRound), showMode ? 12f : 3f);
    }

    // ---------------- on-screen display ----------------
    GUIStyle big, mid, small; int styleH = -1;
    void Styles()
    {
        if (styleH == Screen.height && big != null) return;
        styleH = Screen.height;
        big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(Screen.height * 0.22f) };
        mid = new GUIStyle(big) { fontSize = Mathf.RoundToInt(Screen.height * 0.07f) };
        small = new GUIStyle(big) { fontSize = Mathf.RoundToInt(Screen.height * 0.032f), fontStyle = FontStyle.Normal };
    }
    void Shadowed(Rect r, string t, GUIStyle st, Color c, float alpha)
    {
        GUI.color = new Color(0, 0, 0, 0.7f * alpha);
        GUI.Label(new Rect(r.x + 3, r.y + 3, r.width, r.height), t, st);
        GUI.color = new Color(c.r, c.g, c.b, alpha);
        GUI.Label(r, t, st);
        GUI.color = Color.white;
    }
    void Bar(float x, float y, float w, float frac, Color c)
    {
        GUI.color = new Color(0, 0, 0, 0.75f); GUI.DrawTexture(new Rect(x - 3, y - 3, w + 6, 20), Texture2D.whiteTexture);
        GUI.color = c; GUI.DrawTexture(new Rect(x, y, w * Mathf.Clamp01(frac), 14), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }
    // ---------------- loading screen ----------------
    // Just the name and a bar. The old version narrated what it was doing ("measuring the
    // punches"), which is interesting to me and noise to everyone else.
    static Texture2D _white;
    static Texture2D White()
    {
        if (_white == null) { _white = new Texture2D(1, 1); _white.SetPixel(0, 0, Color.white); _white.Apply(); }
        return _white;
    }
    static void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, White()); GUI.color = o; }

    GUIStyle titleSt, tinySt;
    void DrawLoading(float W, float H)
    {
        Fill(new Rect(0, 0, W, H), Color.black);
        float u = Mathf.Clamp01(loadTimer / 2.2f);                       // how far along we think we are
        if (a.Ready && b.Ready) u = 1f;
        float t = Time.unscaledTime;

        if (titleSt == null)
        {
            titleSt = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            tinySt = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
        }
        titleSt.fontSize = Mathf.RoundToInt(H * 0.115f);
        tinySt.fontSize = Mathf.RoundToInt(H * 0.022f);

        // a slow sweep of light behind the wordmark, so the screen is not dead while it waits
        float sweep = Mathf.Repeat(t * 0.25f, 1f);
        for (int i = 0; i < 26; i++)
        {
            float f = i / 25f;
            float d = Mathf.Abs(f - sweep); d = Mathf.Min(d, 1f - d);
            float g = Mathf.Exp(-d * d * 90f) * 0.07f;
            Fill(new Rect(W * f, H * 0.30f, W / 25f + 1f, H * 0.16f), new Color(0.55f, 0.62f, 0.95f, g));
        }

        // wordmark, with a faint double behind it for weight
        var rT = new Rect(0, H * 0.30f, W, H * 0.16f);
        GUI.color = new Color(0.10f, 0.12f, 0.20f, 1f);
        GUI.Label(new Rect(rT.x + 4f, rT.y + 4f, rT.width, rT.height), "SHADOWBOX", titleSt);
        GUI.color = Color.white;
        GUI.Label(rT, "SHADOWBOX", titleSt);

        // hairlines either side of the bar
        float barW = W * 0.34f, barH = Mathf.Max(3f, H * 0.006f);
        float bx = (W - barW) * 0.5f, by = H * 0.56f;
        Fill(new Rect(bx - W * 0.12f, by + barH * 0.5f - 1f, W * 0.10f, 1f), new Color(1f, 1f, 1f, 0.18f));
        Fill(new Rect(bx + barW + W * 0.02f, by + barH * 0.5f - 1f, W * 0.10f, 1f), new Color(1f, 1f, 1f, 0.18f));

        // the bar: track, fill, a brighter head, and a soft glow under it
        Fill(new Rect(bx - 1f, by - 1f, barW + 2f, barH + 2f), new Color(1f, 1f, 1f, 0.10f));
        Fill(new Rect(bx, by, barW, barH), new Color(0.10f, 0.11f, 0.14f, 1f));
        float fw = barW * u;
        Fill(new Rect(bx, by, fw, barH), new Color(0.92f, 0.86f, 0.42f, 0.95f));
        if (fw > 2f)
        {
            Fill(new Rect(bx + fw - 2f, by - barH * 0.6f, 2f, barH * 2.2f), new Color(1f, 0.98f, 0.85f, 0.9f));
            Fill(new Rect(bx, by + barH, fw, barH * 0.6f), new Color(0.92f, 0.86f, 0.42f, 0.12f));
        }

        // ticks along the track
        for (int i = 1; i < 8; i++)
            Fill(new Rect(bx + barW * i / 8f, by + barH + 3f, 1f, barH * 0.8f), new Color(1f, 1f, 1f, 0.16f));

        GUI.color = new Color(0.62f, 0.65f, 0.72f, 0.9f);
        GUI.Label(new Rect(0, by + H * 0.035f, W, H * 0.03f), Mathf.RoundToInt(u * 100f) + "%", tinySt);
        GUI.color = Color.white;
    }

    void OnGUI()
    {
        Styles();
        float W = Screen.width, H = Screen.height;
        if (State == MatchState.Loading || !(a.Ready && b.Ready))
        {
            DrawLoading(W, H);
            return;
        }
        if (!externalHud)                       // ShowGraphics draws richer bars in the same place; drawing both stacks them
        {
            Bar(20, 20, 300, a.health / 100f, new Color(0.25f, 0.85f, 0.3f));
            Bar(20, 44, 300, a.stamina / 100f, new Color(0.95f, 0.8f, 0.2f));
            Bar(W - 320, 20, 300, b.health / 100f, new Color(0.9f, 0.2f, 0.2f));
            Bar(W - 320, 44, 300, b.stamina / 100f, new Color(0.95f, 0.8f, 0.2f));
        }
        int secs = Mathf.Max(0, Mathf.CeilToInt(TimeLeft));
        if (showMode) Shadowed(new Rect(W / 2 - 150, 8, 300, 30), "ROUND " + Round + " / " + TotalRounds, small, Color.white, 1f);
        Shadowed(new Rect(W / 2 - 150, showMode ? 34 : 14, 300, 50), secs.ToString(), mid, secs <= 5 && State == MatchState.Fight ? new Color(1, 0.35f, 0.3f) : Color.white, 1f);

        switch (State)
        {
            case MatchState.Entrance:
            {
                bool isA = EntranceSlot == 1; float u = EntranceTime;
                float al = Mathf.Clamp01(u / 0.8f) * Mathf.Clamp01((entranceSeconds - u) / 1.2f);
                Shadowed(new Rect(0, H * 0.72f, W, H * 0.06f), isA ? "IN THE RED CORNER" : "IN THE BLUE CORNER", small, isA ? new Color(1f, 0.4f, 0.4f) : new Color(0.5f, 0.65f, 1f), al);
                Shadowed(new Rect(0, H * 0.77f, W, H * 0.12f), isA ? nameA : nameB, mid, Color.white, al);
                break;
            }
            case MatchState.Sign:
                Shadowed(new Rect(0, H * 0.18f, W, H * 0.2f), "ROUND " + Round, mid, Color.white, Mathf.Clamp01(StateTime * 2f));
                break;
            case MatchState.Countdown:
            {
                float cd = Round == 1 ? CountdownSeconds : 0f;
                Rect full = new Rect(0, H * 0.12f, W, H * 0.5f);
                if (StateTime < cd)
                {
                    int n = Mathf.CeilToInt(cd - StateTime);
                    float frac = (cd - StateTime) - (n - 1);                 // 1 -> 0 inside each second
                    float k = Mathf.Lerp(0.6f, 1.25f, 1f - frac);
                    var old = GUI.matrix; GUIUtility.ScaleAroundPivot(new Vector2(k, k), full.center);
                    Shadowed(full, n.ToString(), big, new Color(1f, 0.85f, 0.25f), Mathf.Clamp01(frac * 2.2f));
                    GUI.matrix = old;
                }
                else
                {
                    float u = Mathf.Clamp01((StateTime - cd) / GoSeconds);
                    var old = GUI.matrix; GUIUtility.ScaleAroundPivot(new Vector2(1f + u * 0.5f, 1f + u * 0.5f), full.center);
                    Shadowed(full, "FIGHT!", big, new Color(1f, 0.3f, 0.25f), 1f - u * u);
                    GUI.matrix = old;
                }
                break;
            }
            case MatchState.Break:
            {
                Shadowed(new Rect(0, H * 0.12f, W, H * 0.1f), "CORNER", mid, Color.white, 1f);
                break;
            }
            case MatchState.Ended:
                if (!externalEndScreen)        // ScreenFx draws a full result card instead
                    Shadowed(new Rect(0, H * 0.2f, W, H * 0.3f), banner, mid, new Color(1f, 0.85f, 0.25f), 1f);
                break;
        }
        DrawSkip(W, H);
        if (showDebug)
        {
            a.Observe(obs);
            var sb = new System.Text.StringBuilder("state A (" + Fighter.ObsSize + "): ");
            foreach (var v in obs) sb.Append(v.ToString("0.00")).Append(' ');
            GUI.Label(new Rect(20, H - 50, W - 40, 40), sb.ToString());
        }
    }
}
