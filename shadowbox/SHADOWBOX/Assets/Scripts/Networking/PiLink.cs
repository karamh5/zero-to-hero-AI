using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

// Talks to pi_main.py. Receives on port 5005: your punches/movement and the opponent's moves. Sends the game state to the Pi on 5006.
public class PiLink : MonoBehaviour
{
    [System.Serializable] public class Msg { public string type; public int punch = -1; public int move; public int seq; public int opp; public int fb; public float score; public int fired; }

    public Fighter player, opponent;                 // A and B
    public string piIp = "192.168.1.83";
    public int listenPort = 5005, piPort = 5006;
    public bool pilotPlayerFromPi = true;            // false: player A is NOT driven by the Pi (human test or bot test)
    public Controller playerWhenNotPi = Controller.Human;   // Human = Xbox/keyboard; or pick a Bot... to test the monitor on bots
    public float sendInterval = 0.1f;                // 10 decisions per second, same as training (DecisionPeriod 5 x 0.02 s)

    [Header("where the camera is")]
    // ThisPC runs the exact same pi_main.py on your laptop instead of the Pi, talking to
    // 127.0.0.1. Same models, same code - usually a faster camera and a faster CPU, so better
    // detection. The Pi is the one that makes it an edge-AI demo.
    public VisionSource visionSource = VisionSource.RaspberryPi;
    public enum VisionSource { RaspberryPi, ThisPC }
    // Only used by ThisPC: which camera pi/run_laptop_cam.bat opens. 0 is the built-in webcam,
    // 1 and up are USB or virtual cameras. The camera itself is opened by Python, not Unity - this
    // number is shown on screen so the command you run and the setting you chose cannot disagree.
    public int laptopCameraIndex = 0;

    [Header("camera control: the game steers, the camera only punches")]
    // ON (default): with camera control the fighter ALWAYS walks towards the opponent (he already
    // turns to face him) and guards once in range. Every movement the camera reports - forward,
    // back, side steps - is ignored, because body drift in front of a webcam made the fighter
    // wander backwards and weave. Pad and keyboard are unaffected and keep free movement.
    // OFF: the camera's own movement moves the fighter.
    public bool autoAdvance = true;
    public float advanceRange = 1.2f;                // he stops walking and guards inside this (never further out than punch range - 0.12 m)
    // Camera left/right can come out opposite to the hand you actually used (a mirrored camera, or
    // the dataset was recorded in the other stance). Tick this to swap every lead punch with its
    // rear partner: Jab<->Cross, LeadHook<->RearHook, LeadUpper<->RearUpper, BodyJab<->BodyCross.
    public bool swapHands = false;
    // The cross was never reliably recognised on camera, so it is removed from the player's moves. This is
    // applied AFTER swapHands on purpose: on a camera that comes out inverted, the classifier's "cross" is
    // really your jab, and dropping it before the swap would throw your real jabs away.
    public bool removeCross = true;

    [Header("camera control: handicap for the opponent")]
    // Punching in front of a camera is far slower than pressing a button: the pose model needs a
    // whole 8-frame window (about 0.32 s at 25 FPS) before it can even name the punch. Without a
    // handicap the opponent lands first every time and the fight is unplayable.
    public bool easierOpponentOnCamera = true;
    public float opponentPunchSpeed = 0.70f;         // scales his animation speed -> every punch takes ~43% longer
    public float opponentMinGap = 0.85f;             // seconds he must wait between punches

    [Header("practice ground (set by PunchTestRig)")]
    // True: the opponent just stands there (no policy, no backup bot), so you can test your
    // punches in peace. The link itself still runs exactly as normal.
    public bool practiceDummy = false;
    // What the link has actually delivered, for the practice ground's on-screen log.
    [HideInInspector] public int punchCount; [HideInInspector] public Move lastPunch;
    public bool ScriptSending { get { return Time.time - lastPlayerMsg <= 0.5f; } }
    public bool LinkAlive { get { return Time.time - lastOppMsg <= piTimeout; } }

    [Header("if the Pi goes quiet")]
    // The opponent used to be hard-wired to External, so with no Pi running he was told Idle every
    // frame and simply stood there. Now he falls back to a local bot and the fight still happens.
    public bool botFallbackWhenNoPi = true;
    public Controller opponentFallback = Controller.BotAdvance;
    public float piTimeout = 1.5f;                   // no message for this long = treat the Pi as gone
    public bool showStatus = true;                   // on-screen line telling you whether the Pi is actually feeding

    UdpClient rx, tx; Thread th; volatile bool run;
    readonly ConcurrentQueue<Msg> inbox = new ConcurrentQueue<Msg>();
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    readonly System.Collections.Generic.Dictionary<int, double> sentAt = new System.Collections.Generic.Dictionary<int, double>();
    System.IO.StreamWriter rttLog;
    int seq; float nextSend, lastPlayerMsg, lastOppMsg;
    int pendingPunch = -1; Move heldMove = Move.Idle;
    float oppNextPunchAt; bool oppOnBot; float savedOppPunchSpeed = -1f;
    int piPackets;
    public float lastRttMs; public int lastFallback; public float lastScore;
    float[] obs = new float[Fighter.ObsSize];

    void Start()
    {
        if (visionSource == VisionSource.ThisPC) piIp = "127.0.0.1";
        if (pilotPlayerFromPi) player.controller = Controller.External; else player.controller = playerWhenNotPi;
        opponent.controller = Controller.External;
        // The handicap is a camera-control thing only. On pad or keyboard you can react fast
        // enough and the opponent should fight at full speed.
        if (pilotPlayerFromPi && easierOpponentOnCamera)
        {
            savedOppPunchSpeed = opponent.punchSpeed;
            opponent.punchSpeed = Mathf.Max(0.2f, opponentPunchSpeed);
        }
        rx = new UdpClient(listenPort); tx = new UdpClient();
        run = true; th = new Thread(Listen) { IsBackground = true }; th.Start();
        rttLog = new System.IO.StreamWriter(System.IO.Path.Combine(Application.dataPath, "..", "rtt_log.csv"), false);
        rttLog.WriteLine("time_s,seq,rtt_ms,fallback,score");
    }

    int SwapHand(int p)
    {
        if (!swapHands) return p;
        switch (p)
        {
            case 5: return 6;   case 6: return 5;       // Jab <-> Cross
            case 7: return 8;   case 8: return 7;       // LeadHook <-> RearHook
            case 9: return 10;  case 10: return 9;      // LeadUpper <-> RearUpper
            case 11: return 12; case 12: return 11;     // BodyJab <-> BodyCross
            default: return p;
        }
    }

    void Listen()
    {
        var ep = new IPEndPoint(IPAddress.Any, 0);
        while (run)
        {
            try { var b = rx.Receive(ref ep); inbox.Enqueue(JsonUtility.FromJson<Msg>(Encoding.UTF8.GetString(b))); }
            catch (System.Exception) { if (!run) break; }
        }
    }

    void Update()
    {
        double now = clock.Elapsed.TotalMilliseconds;
        Msg m;
        while (inbox.TryDequeue(out m))
        {
            if (m.type == "p") { lastPlayerMsg = Time.time; int mapped = m.punch >= 0 ? SwapHand(m.punch) : -1;
                if (removeCross && (mapped == (int)Move.Cross || mapped == (int)Move.BodyCross)) mapped = -1;
                if (mapped >= 0) { pendingPunch = mapped; punchCount++; lastPunch = (Move)Mathf.Clamp(mapped, 0, 15); } heldMove = (Move)Mathf.Clamp(m.move, 0, 15); }
            else if (m.type == "o")
            {
                lastOppMsg = Time.time; piPackets++;
                Move om = (Move)Mathf.Clamp(m.opp, 0, 15);
                // Space his punches out. He decides at 10 Hz and will start the next punch the
                // instant the last finishes, which no camera-driven player can answer in time.
                if (pilotPlayerFromPi && easierOpponentOnCamera && Moves.Info[(int)om].punch)
                {
                    if (Time.time < oppNextPunchAt) om = Move.Block;
                    else oppNextPunchAt = Time.time + opponentMinGap;
                }
                if (!oppOnBot && !practiceDummy) opponent.Request(om);
                lastFallback = m.fb; lastScore = m.score;
                double t0;
                if (sentAt.TryGetValue(m.seq, out t0)) { lastRttMs = (float)(now - t0); sentAt.Remove(m.seq); rttLog.WriteLine(string.Format("{0:F2},{1},{2:F2},{3},{4:F2}", Time.time, m.seq, lastRttMs, m.fb, m.score)); }
            }
        }
        if (pilotPlayerFromPi)
        {
            if (Time.time - lastPlayerMsg > 0.5f) { heldMove = Move.Idle; pendingPunch = -1; }     // Pi went quiet

            // Throwing a punch at a camera carries no steering with it, so if the Pi only sends
            // punches the fighter never closes the distance and nothing can ever land. Walk in
            // when he is out of reach, guard when he is not - which is also the "block whenever
            // I am not punching" behaviour Karam asked for.
            Move held = heldMove;
            // The camera's movement is discarded entirely (see autoAdvance above). Its default
            // "guard" and a hands-up block are indistinguishable anyway, and in range we guard.
            if (autoAdvance && opponent != null)
            {
                // Same measure Fighter uses for hits: flat distance between the two bodies.
                Vector3 d = opponent.transform.position - player.transform.position; d.y = 0f;
                // Stop INSIDE the punch range, never outside it. The scene's Max Punch Range is 1.3 m,
                // so the old fixed 1.35 m left the fighter standing just out of reach: every punch
                // missed while a keyboard player, who can walk in to the minimum gap, hit fine.
                float stopAt = Mathf.Min(advanceRange, player.maxPunchRange - 0.12f);
                held = d.magnitude > stopAt ? Move.Forward : Move.Block;
            }

            // A punch thrown while the last one is still recovering used to be dropped here, which made
            // combos impossible. ComboSystem queues it and fires it the moment the fighter is free.
            // It also takes over the held move, so it can write exactly one intent per frame in
            // LateUpdate - otherwise whichever of us ran last would silently win.
            bool punchedDirect = false;
            if (pendingPunch >= 0)
            {
                if (!ComboSystem.Submit(player, (Move)pendingPunch)) { player.Request((Move)pendingPunch); punchedDirect = true; }
                pendingPunch = -1;
            }
            if (!ComboSystem.SetHeld(player, held) && !punchedDirect) player.Request(held);
        }

        // --- is the Pi actually alive? ---
        bool piAlive = Time.time - lastOppMsg <= piTimeout;
        if (practiceDummy) opponent.Request(Move.Idle);
        else if (!piAlive && botFallbackWhenNoPi)
        {
            // Hand the opponent to a local bot so the match is still a match. He used to be
            // hard-wired to External, so with no Pi running he was told Idle every frame and
            // simply stood there - which looked like the game was broken.
            if (!oppOnBot) { oppOnBot = true; opponent.controller = opponentFallback; }
        }
        else if (piAlive && oppOnBot)
        {
            oppOnBot = false; opponent.controller = Controller.External;
        }
        else if (!piAlive)
        {
            opponent.Request(Move.Idle);
        }

        if (Time.time >= nextSend)
        {
            nextSend = Time.time + sendInterval;
            opponent.Observe(obs);                                                                   // the OPPONENT's view of the game
            // "f": 1 only while the match is in the Fight state. During the walk-ins, round sign, countdown and the
            // corner break the fighters are frozen or off the ring, and those states are nothing like the fight the
            // opponent policy and its out-of-distribution monitor were built for. The Pi skips them.
            int fighting = (Match.I == null || Match.I.State == MatchState.Fight) ? 1 : 0;
            var sb = new StringBuilder("{\"seq\":" + (++seq) + ",\"f\":" + fighting + ",\"s\":[");
            for (int i = 0; i < obs.Length; i++) { if (i > 0) sb.Append(','); sb.Append(obs[i].ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)); }
            sb.Append("]}");
            var bytes = Encoding.UTF8.GetBytes(sb.ToString());
            sentAt[seq] = now; if (sentAt.Count > 200) sentAt.Clear();
            tx.Send(bytes, bytes.Length, piIp, piPort);
        }
    }

    GUIStyle stSt;
    void OnGUI()
    {
        if (!showStatus) return;
        if (stSt == null) { stSt = new GUIStyle(GUI.skin.label); stSt.fontSize = 13; }

        float y = Screen.height - 46f;
        if (pilotPlayerFromPi)
        {
            bool alive = Time.time - lastOppMsg <= piTimeout;
            // Ticking the box in Unity does NOT start the camera - the Pi has to be running
            // pi_main.py itself. Say so plainly, because a silent dead link looks identical to
            // a broken game.
            stSt.normal.textColor = alive ? new Color(0.55f, 0.9f, 0.6f) : new Color(1f, 0.55f, 0.35f);
            string msg = alive
                ? string.Format("PI LIVE  |  {0} packets  |  RTT {1:F0} ms  |  guard {2}  |  OOD {3:F1}",
                                piPackets, lastRttMs, lastFallback == 1 ? "ON" : "off", lastScore)
                : (visionSource == VisionSource.ThisPC
                    ? "NO CAMERA DATA - in an Anaconda Prompt run:  pi/run_laptop_cam.bat " + laptopCameraIndex + "   Opponent is on the backup bot."
                    : "PI NOT SENDING - run pi_main.py on the Pi, then ssh_bridge.py here. Opponent is on the backup bot.");
            GUI.Label(new Rect(20, y - 18f, 900, 20), msg, stSt);
        }
        stSt.normal.textColor = new Color(0.75f, 0.77f, 0.8f);
        GUI.Label(new Rect(20, y, 700, 20),
                  pilotPlayerFromPi
                      ? "control: CAMERA (" + (visionSource == VisionSource.ThisPC ? "this PC, camera " + laptopCameraIndex : "Raspberry Pi") + ")"
                      : "control: " + playerWhenNotPi, stSt);
    }

    void OnDestroy()
    {
        if (savedOppPunchSpeed > 0f && opponent != null) opponent.punchSpeed = savedOppPunchSpeed;
        Shutdown();
    }
    void Shutdown() { run = false; try { rx.Close(); tx.Close(); } catch (System.Exception) { } if (rttLog != null) rttLog.Close(); }
}

