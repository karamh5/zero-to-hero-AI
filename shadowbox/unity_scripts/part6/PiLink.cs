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

    UdpClient rx, tx; Thread th; volatile bool run;
    readonly ConcurrentQueue<Msg> inbox = new ConcurrentQueue<Msg>();
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    readonly System.Collections.Generic.Dictionary<int, double> sentAt = new System.Collections.Generic.Dictionary<int, double>();
    System.IO.StreamWriter rttLog;
    int seq; float nextSend, lastPlayerMsg, lastOppMsg;
    int pendingPunch = -1; Move heldMove = Move.Idle;
    public float lastRttMs; public int lastFallback; public float lastScore;
    float[] obs = new float[Fighter.ObsSize];

    void Start()
    {
        if (pilotPlayerFromPi) player.controller = Controller.External; else player.controller = playerWhenNotPi;
        opponent.controller = Controller.External;
        rx = new UdpClient(listenPort); tx = new UdpClient();
        run = true; th = new Thread(Listen) { IsBackground = true }; th.Start();
        rttLog = new System.IO.StreamWriter(System.IO.Path.Combine(Application.dataPath, "..", "rtt_log.csv"), false);
        rttLog.WriteLine("time_s,seq,rtt_ms,fallback,score");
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
            if (m.type == "p") { lastPlayerMsg = Time.time; if (m.punch >= 0) pendingPunch = m.punch; heldMove = (Move)Mathf.Clamp(m.move, 0, 15); }
            else if (m.type == "o")
            {
                lastOppMsg = Time.time; opponent.Request((Move)Mathf.Clamp(m.opp, 0, 15)); lastFallback = m.fb; lastScore = m.score;
                double t0;
                if (sentAt.TryGetValue(m.seq, out t0)) { lastRttMs = (float)(now - t0); sentAt.Remove(m.seq); rttLog.WriteLine(string.Format("{0:F2},{1},{2:F2},{3},{4:F2}", Time.time, m.seq, lastRttMs, m.fb, m.score)); }
            }
        }
        if (pilotPlayerFromPi)
        {
            if (Time.time - lastPlayerMsg > 0.5f) { heldMove = Move.Idle; pendingPunch = -1; }     // Pi went quiet
            if (pendingPunch >= 0) { player.Request((Move)pendingPunch); pendingPunch = -1; }
            else player.Request(heldMove);
        }
        if (Time.time - lastOppMsg > 1.0f) opponent.Request(Move.Idle);                              // Pi went quiet

        if (Time.time >= nextSend)
        {
            nextSend = Time.time + sendInterval;
            opponent.Observe(obs);                                                                   // the OPPONENT's view of the game
            var sb = new StringBuilder("{\"seq\":" + (++seq) + ",\"s\":[");
            for (int i = 0; i < obs.Length; i++) { if (i > 0) sb.Append(','); sb.Append(obs[i].ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)); }
            sb.Append("]}");
            var bytes = Encoding.UTF8.GetBytes(sb.ToString());
            sentAt[seq] = now; if (sentAt.Count > 200) sentAt.Clear();
            tx.Send(bytes, bytes.Length, piIp, piPort);
        }
    }

    void OnGUI() { GUI.Label(new Rect(20, 80, 500, 24), string.Format("Pi RTT {0:F1} ms | fallback {1} | OOD score {2:F1}", lastRttMs, lastFallback == 1 ? "ON" : "off", lastScore)); }

    void OnDestroy() { run = false; try { rx.Close(); tx.Close(); } catch (System.Exception) { } if (rttLog != null) rttLog.Close(); }
}

