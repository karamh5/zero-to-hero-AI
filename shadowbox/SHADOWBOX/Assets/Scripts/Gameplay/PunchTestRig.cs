using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Practice ground: your fighter, a dummy that stands still, and a live list of every punch the
// camera link actually delivered to Unity. Built into PunchTest.unity by the menu command
// SHADOWBOX > Punch Test Ground. Not used by the Show or Training scenes.
public class PunchTestRig : MonoBehaviour
{
    PiLink link; Match match; int seen;
    readonly List<string> log = new List<string>();
    GUIStyle head, line;
    Texture2D bg;

    void Awake()
    {
        // these two are static; reset them so a previous Show session cannot hide the plain HUD
        Match.externalHud = false; Match.externalEndScreen = false;
    }

    void Start()
    {
        link = FindFirstObjectByType<PiLink>();
        match = FindFirstObjectByType<Match>();
        if (link != null) link.practiceDummy = true;
        bg = new Texture2D(1, 1); bg.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.62f)); bg.Apply();
    }

    void Update()
    {
        if (link != null && Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame) link.swapHands = !link.swapHands;
        if (match != null)
        {
            // keep the dummy standing: refill him before he can be knocked out, and never let you run dry
            if (match.b != null && match.b.health < 40f) match.b.health = 100f;
            if (match.a != null) { if (match.a.health < 40f) match.a.health = 100f; match.a.stamina = 100f; }
        }
        if (link != null && link.punchCount != seen)
        {
            seen = link.punchCount;
            log.Insert(0, string.Format("{0,6:F1} s   {1}", Time.timeSinceLevelLoad, link.lastPunch));
            if (log.Count > 8) log.RemoveAt(8);
        }
    }

    void OnGUI()
    {
        if (head == null)
        {
            head = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            line = new GUIStyle(GUI.skin.label);
        }
        float H = Screen.height;
        head.fontSize = Mathf.RoundToInt(H * 0.026f); line.fontSize = Mathf.RoundToInt(H * 0.021f);
        float x = 20f, y = H * 0.13f, w = H * 0.46f, lh = H * 0.032f;
        GUI.DrawTexture(new Rect(x - 10f, y - 8f, w + 20f, lh * (5.5f + Mathf.Max(1, log.Count)) + 16f), bg);

        GUI.color = Color.white;
        GUI.Label(new Rect(x, y, w, lh), "PUNCH TEST", head); y += lh * 1.2f;

        bool sending = link != null && link.ScriptSending, live = link != null && link.LinkAlive;
        GUI.color = sending ? new Color(0.55f, 0.95f, 0.6f) : new Color(1f, 0.55f, 0.35f);
        GUI.Label(new Rect(x, y, w, lh), sending ? "camera script: SENDING" : "camera script: NOT SENDING", line); y += lh;
        GUI.color = live ? new Color(0.55f, 0.95f, 0.6f) : new Color(1f, 0.55f, 0.35f);
        GUI.Label(new Rect(x, y, w, lh), live ? "link both ways: OK  (" + link.lastRttMs.ToString("F0") + " ms)" : "link both ways: waiting", line); y += lh;

        GUI.color = Color.white;
        GUI.Label(new Rect(x, y, w, lh), "hands: " + (link != null && link.swapHands ? "SWAPPED" : "normal") + "   (press H to flip)", line); y += lh;
        GUI.Label(new Rect(x, y, w, lh), "punches received: " + (link != null ? link.punchCount : 0), line); y += lh * 1.1f;
        GUI.color = new Color(1f, 0.85f, 0.4f);
        if (log.Count == 0) GUI.Label(new Rect(x, y, w, lh), "(none yet - throw a punch)", line);
        for (int i = 0; i < log.Count; i++) { GUI.Label(new Rect(x, y, w, lh), log[i], line); y += lh; }
        GUI.color = Color.white;
    }
}
