using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Two full-screen effects that sit on top of everything else:
//
//   1. BLOOD  - taking a punch throws blood across the lens. It builds up the more you are hit
//               and is completely gone five seconds after the last one lands.
//   2. RESULT - when the match ends, the arena blurs and pushes in behind a scaled-up
//               YOU WIN / YOU LOSE.
//
// Both are self-contained. The blur is its own Volume at a higher priority than ShowGraphics',
// so neither script has to know about the other - ShowGraphics keeps full control of the normal
// look, and this one only ever adds on top at the end of a match.
//
// Attach to the same object as ShowGraphics. Show scene only.
public class ScreenFx : MonoBehaviour
{
    [Header("blood")]
    public bool blood = true;
    public float bloodSeconds = 5f;        // from the last hit to a completely clear screen
    public float bloodPerHit = 0.16f;      // how much one average punch adds
    public float bloodMax = 1f;

    [Header("result")]
    public bool resultScreen = true;
    public float blurAmount = 1f;          // 0 = no blur behind the banner
    public float pushIn = 9f;              // degrees of FOV the camera closes in by

    // ---------------------------------------------------------------- state
    float level, until;                    // blood strength, and the moment it is fully clear
    Texture2D[] splats;
    Rect[] splatRect;
    float[] splatRot, splatIn;             // placement, and the level at which each one appears
    Volume blurVol; VolumeProfile blurProf; DepthOfField blurDof;
    Camera cam; float baseFov = -1f;
    float resultT;                         // 0..1 ease-in of the end card
    GUIStyle bigSt;
    static Texture2D _px;

    void OnEnable() { Fighter.HitLanded += OnHit; }
    void OnDisable()
    {
        Fighter.HitLanded -= OnHit;
        if (cam != null && baseFov > 0f) cam.fieldOfView = baseFov;
        if (blurVol != null) blurVol.weight = 0f;
    }

    void Start()
    {
        Match.externalEndScreen = resultScreen;    // stops Match.cs drawing its own plain banner
        cam = Camera.main;
        if (cam != null) baseFov = cam.fieldOfView;
        if (blood) BuildSplats();
        BuildBlur();
    }

    // ---------------------------------------------------------------- blood
    void OnHit(Fighter att, Fighter vic, bool ko)
    {
        if (!blood || Match.I == null) return;
        if (vic != Match.I.a) return;                       // only your own blood is on your lens
        level = Mathf.Min(bloodMax, level + bloodPerHit * (ko ? 1.8f : 1f));
        until = Time.unscaledTime + bloodSeconds;
    }

    // One splatter. Each droplet is drawn as its own soft-edged disc and the discs are combined
    // with max(), NOT by summing a density field. Summing was the bug in the first version: the
    // contributions never fell to zero, so the whole 192x192 square ended up above the threshold
    // and the "splatter" rendered as a solid rectangle. max() keeps every droplet a separate
    // shape, which is what actually reads as spatter.
    //
    // The sample point is warped by Perlin noise first, so no droplet has a clean circular edge,
    // and everything is multiplied by a radial window that is hard zero before the texture border.
    Texture2D MakeSplat(int seed)
    {
        var rnd = new System.Random(seed);
        float R() { return (float)rnd.NextDouble(); }
        int S = 160;
        var tx = new Texture2D(S, S, TextureFormat.RGBA32, false);
        tx.wrapMode = TextureWrapMode.Clamp;

        // a small main mass, then a lot of thrown-off droplets - that ratio is what makes it
        // look flung rather than poured
        int n = 26 + (int)(R() * 16);
        var bx = new float[n]; var by = new float[n]; var br = new float[n]; var bs = new float[n];
        for (int i = 0; i < n; i++)
        {
            float ang = R() * 6.2832f;
            bool core = i < 3;
            float rad = core ? R() * 0.05f : 0.04f + R() * 0.30f;
            bx[i] = 0.5f + Mathf.Cos(ang) * rad;
            by[i] = 0.5f + Mathf.Sin(ang) * rad * 0.92f;
            br[i] = core ? 0.055f + R() * 0.045f : 0.004f + R() * 0.020f;
            bs[i] = 0.55f + R() * 0.45f;                      // per-droplet opacity
        }

        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float u = (x + 0.5f) / S, v = (y + 0.5f) / S;

            // warp the lookup so edges are ragged instead of perfectly round
            float wu = u + (Mathf.PerlinNoise(u * 9f + seed, v * 9f - seed) - 0.5f) * 0.045f;
            float wv = v + (Mathf.PerlinNoise(u * 9f - seed, v * 9f + seed) - 0.5f) * 0.045f;

            float a = 0f;
            for (int i = 0; i < n; i++)
            {
                float dx = wu - bx[i], dy = wv - by[i];
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > br[i]) continue;                       // outside this droplet entirely
                float k = 1f - Mathf.SmoothStep(br[i] * 0.55f, br[i], d);
                a = Mathf.Max(a, k * bs[i]);
            }
            if (a <= 0.004f) { px[y * S + x] = new Color32(0, 0, 0, 0); continue; }

            // hard radial window: guarantees zero alpha well before the texture border, so there
            // is no square edge to see no matter what the droplets do
            float rr = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) / 0.5f;
            a *= 1f - Mathf.SmoothStep(0.80f, 1.0f, rr);
            if (a <= 0.004f) { px[y * S + x] = new Color32(0, 0, 0, 0); continue; }

            // wet blood is dark and fairly saturated, but thin at the edge of every droplet
            var c = Color.Lerp(new Color(0.42f, 0.03f, 0.025f), new Color(0.26f, 0.015f, 0.012f), a);
            c *= 0.92f + 0.16f * Mathf.PerlinNoise(u * 30f, v * 30f);
            px[y * S + x] = new Color(c.r, c.g, c.b, a * 0.80f);
        }
        tx.SetPixels32(px); tx.Apply();
        return tx;
    }

    void BuildSplats()
    {
        int n = 7;
        splats = new Texture2D[n]; splatRect = new Rect[n]; splatRot = new float[n]; splatIn = new float[n];
        var rnd = new System.Random(20261203);
        for (int i = 0; i < n; i++)
        {
            splats[i] = MakeSplat(i * 977 + 13);
            // small, and pushed out to the edges: on a real lens that is where it lands, and it
            // keeps the centre of the screen clear while you are still fighting
            float sz = 0.13f + (float)rnd.NextDouble() * 0.15f;
            float ang = (i / (float)n) * 6.2832f + (float)rnd.NextDouble() * 0.7f;
            float rad = 0.30f + (float)rnd.NextDouble() * 0.16f;
            splatRect[i] = new Rect(0.5f + Mathf.Cos(ang) * rad - sz * 0.5f,
                                    0.5f + Mathf.Sin(ang) * rad * 0.78f - sz * 0.5f,
                                    sz, sz);
            splatRot[i] = (float)rnd.NextDouble() * 360f;
            splatIn[i] = i * (bloodMax / n);        // one more splatter per hit, roughly
        }
    }

    // ---------------------------------------------------------------- blur
    void BuildBlur()
    {
        blurProf = ScriptableObject.CreateInstance<VolumeProfile>();
        blurDof = blurProf.Add<DepthOfField>(true);
        blurDof.mode.overrideState = true;
        blurDof.mode.value = DepthOfFieldMode.Gaussian;        // Gaussian blurs by distance, no bokeh cost
        blurDof.gaussianStart.overrideState = true; blurDof.gaussianStart.value = 0.3f;
        blurDof.gaussianEnd.overrideState = true; blurDof.gaussianEnd.value = 3.5f;
        blurDof.gaussianMaxRadius.overrideState = true; blurDof.gaussianMaxRadius.value = 1.5f;

        var go = new GameObject("SBX_ResultBlur");
        go.transform.SetParent(transform, false);
        blurVol = go.AddComponent<Volume>();
        blurVol.isGlobal = true;
        blurVol.priority = 300f;            // above ShowGraphics' stack, which sits at 100
        blurVol.sharedProfile = blurProf;
        blurVol.weight = 0f;
    }

    void OnDestroy()
    {
        if (blurProf != null) Destroy(blurProf);
        if (splats != null) foreach (var t in splats) if (t != null) Destroy(t);
        if (cam != null && baseFov > 0f) cam.fieldOfView = baseFov;
    }

    // ---------------------------------------------------------------- per frame
    void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;

        // blood decays to exactly zero at `until`, so it always clears completely
        if (level > 0f)
        {
            float left = until - Time.unscaledTime;
            if (left <= 0f) level = 0f;
            else level = Mathf.Min(level, bloodMax * Mathf.Clamp01(left / bloodSeconds) + 0.0001f);
        }

        bool ended = resultScreen && Match.I != null && Match.I.State == MatchState.Ended;
        resultT = Mathf.MoveTowards(resultT, ended ? 1f : 0f, dt / (ended ? 0.9f : 0.3f));
        float e = Mathf.SmoothStep(0f, 1f, resultT);

        if (blurVol != null) blurVol.weight = e * Mathf.Clamp01(blurAmount);
        if (cam == null) cam = Camera.main;
        if (cam != null)
        {
            if (baseFov <= 0f) baseFov = cam.fieldOfView;
            if (resultT > 0.001f) cam.fieldOfView = baseFov - pushIn * e;   // the push-in
            else if (baseFov > 0f && Mathf.Abs(cam.fieldOfView - baseFov) > 0.01f) cam.fieldOfView = baseFov;
        }
    }

    // ---------------------------------------------------------------- draw
    static Texture2D Px()
    {
        if (_px == null) { _px = new Texture2D(1, 1); _px.SetPixel(0, 0, Color.white); _px.Apply(); }
        return _px;
    }
    static void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Px()); GUI.color = o; }

    void OnGUI()
    {
        float W = Screen.width, H = Screen.height;

        // ---- blood on the lens ----
        if (blood && level > 0.002f && splats != null)
        {
            float g = Mathf.Clamp01(level / Mathf.Max(0.0001f, bloodMax));
            for (int i = 0; i < splats.Length; i++)
            {
                if (level < splatIn[i]) continue;
                float a = Mathf.Clamp01((level - splatIn[i]) / 0.12f) * Mathf.Lerp(0.40f, 0.72f, g);
                var r = new Rect(splatRect[i].x * W, splatRect[i].y * H, splatRect[i].width * W, splatRect[i].width * W);
                var old = GUI.matrix;
                GUIUtility.RotateAroundPivot(splatRot[i], r.center);
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.DrawTexture(r, splats[i], ScaleMode.StretchToFill, true);
                GUI.matrix = old;
            }
            GUI.color = Color.white;
            // only the faintest tint when it is really bad; a heavier wash just greys the screen out
            if (g > 0.7f) Fill(new Rect(0, 0, W, H), new Color(0.45f, 0.02f, 0.02f, (g - 0.7f) * 0.05f));
        }

        // ---- the end card ----
        if (resultT > 0.001f && Match.I != null)
        {
            float e = Mathf.SmoothStep(0f, 1f, resultT);
            if (bigSt == null)
            {
                bigSt = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            }
            bigSt.fontSize = Mathf.RoundToInt(H * 0.16f);

            Fill(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, 0.55f * e));

            bool won = Match.I.Result > 0;
            bool draw = Match.I.Result == 0;
            string head = draw ? "DRAW" : (won ? "YOU WIN" : "YOU LOSE");
            Color col = draw ? new Color(0.88f, 0.88f, 0.9f)
                      : (won ? new Color(1f, 0.86f, 0.3f) : new Color(0.95f, 0.33f, 0.28f));

            // band behind the wordmark
            float bandH = H * 0.20f, bandY = H * 0.36f;
            Fill(new Rect(0, bandY, W, bandH), new Color(0f, 0f, 0f, 0.5f * e));
            Fill(new Rect(0, bandY, W, 2f), new Color(col.r, col.g, col.b, 0.75f * e));
            Fill(new Rect(0, bandY + bandH - 2f, W, 2f), new Color(col.r, col.g, col.b, 0.75f * e));

            // scale in past 1 and settle, so it lands rather than just appearing
            float k = Mathf.Lerp(1.45f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(resultT * 1.15f)));
            var rc = new Rect(0, bandY, W, bandH);
            var old = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(k, k), rc.center);
            GUI.color = new Color(0f, 0f, 0f, 0.8f * e);
            GUI.Label(new Rect(rc.x + 5f, rc.y + 5f, rc.width, rc.height), head, bigSt);
            GUI.color = new Color(col.r, col.g, col.b, e);
            GUI.Label(rc, head, bigSt);
            GUI.matrix = old;
            GUI.color = Color.white;

        }
    }
}
