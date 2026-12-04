using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Show-time set pieces. Put this on ONE empty GameObject called "Show". When you press Play it builds:
// camera men in the front row, a jumbotron (4 hanging faces + 2 wall screens) with a second camera, camera flashes in the crowd,
// two corners with a stool, towel, water and two cornermen, and the ring girl with the round sign.
// Turn Match > Show Mode OFF (or disable this object) for fast AI training.
public class ShowBuilder : MonoBehaviour
{
    [Header("Switch pieces on/off")]
    public bool cameraMen = true;
    public bool jumbotron = true;
    public bool flashes = true;
    public bool corners = true;
    public bool ringGirl = true;
    public bool koSlowMo = true;
    public bool buildFloor = true;

    [Header("Tuning")]
    public int cameraManCount = 8;
    public float standY = -0.5f;          // floor height outside the ring
    public float jumboCut = 3.5f;         // seconds between jumbotron camera angles
    public float flashRate = 3f;          // average camera flashes per second
    public float textScale = 1f;          // if the round sign / jumbotron text looks too big or small, change this

    [Header("Real people (optional): drag Mixamo characters and clips here")]
    public GameObject[] crowdModels;        // a few different characters; they sit in the front rows
    public AnimationClip[] crowdClips;      // cheering / clapping / idle clips, each person gets a random one
    public int realCrowdRows = 1;           // how many front rows use the real characters (every second seat)
    public GameObject ringGirlModel; public AnimationClip ringGirlWalkClip;
    public bool entranceCapes = false;       // the satin cape and hood on the walk-in. Off: he walks out as he fights.
    public GameObject refereeModel; public AnimationClip refereeIdleClip, refereeWalkClip;
    public GameObject judgeModel; public AnimationClip judgeSitClip;
    [Header("Entrance: bodyguards in tuxedos (optional model) and the entry clip")]
    public int bodyguards = 8;               // per fighter, 0 to 8
    public GameObject bodyguardModel; public AnimationClip bodyguardIdleClip, bodyguardWalkClip;   // leave empty to use built-in tuxedo men
    // Longest window the entrance clip may have. The clip is time-scaled to fit this exactly, so
    // raising it towards the real clip length (7.30 s for the current Mixamo clip) keeps the
    // playback nearer natural speed. The walk down the carpet gets whatever time is left.
    public float entryClipMax = 7.5f;
    [Header("Entrance songs (optional): leave empty to use the built-in songs")]
    public AudioClip songYou, songOpponent;
    public AudioClip musicInGame;            // looping background music for the rounds themselves (optional)

    Transform root; Match m; Fighter A, B; Camera mainCam; CameraFollow follow; Font font;
    float apronY = -0.2f;

    // ------------------------------------------------------------ helpers
    Material Mat(Color c, float smooth = 0.3f, float metal = 0f)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit"); if (sh == null) sh = Shader.Find("Standard");
        var mt = new Material(sh); mt.color = c;
        if (mt.HasProperty("_Smoothness")) mt.SetFloat("_Smoothness", smooth);
        if (mt.HasProperty("_Metallic")) mt.SetFloat("_Metallic", metal);
        return mt;
    }
    Material TexMat(Texture t)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit"); if (sh == null) sh = Shader.Find("Unlit/Texture");
        var mt = new Material(sh); mt.mainTexture = t;
        if (mt.HasProperty("_BaseMap")) mt.SetTexture("_BaseMap", t);
        return mt;
    }
    GameObject Prim(Transform parent, PrimitiveType t, string n, Vector3 pos, Vector3 scale, Material mt, Quaternion? rot = null, int layer = 0)
    {
        var go = GameObject.CreatePrimitive(t); go.name = n; go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localScale = scale; go.layer = layer;
        if (rot.HasValue) go.transform.localRotation = rot.Value;
        var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
        var r = go.GetComponent<Renderer>(); r.sharedMaterial = mt; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }
    TextMesh MakeText(Transform parent, string s, float em, Color c, Vector3 pos, Quaternion rot, int layer = 0)
    {
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var go = new GameObject("Text"); go.transform.SetParent(parent, false); go.layer = layer;
        go.transform.localPosition = pos; go.transform.localRotation = rot;
        var tm = go.AddComponent<TextMesh>();
        tm.font = font; tm.text = s; tm.fontSize = 100; tm.characterSize = em * textScale * 0.1f;
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = c;
        go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        return tm;
    }
    Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void Safe(string what, System.Action build)
    {
        try { build(); }
        catch (System.Exception e) { Debug.LogError("ShowBuilder: could not build " + what + ": " + e.Message + "\n" + e.StackTrace); }
    }
    // ------------------------------------------------------------ lifecycle
    IEnumerator Start()
    {
        m = Match.I;
        if (m == null || !m.showMode) { Debug.Log("ShowBuilder: Match.showMode is off, so the show is not built."); enabled = false; yield break; }
        A = m.a; B = m.b;
        GameAudio.customSongA = songYou; GameAudio.customSongB = songOpponent; GameAudio.customFight = musicInGame;
        mainCam = Camera.main; if (mainCam != null) follow = mainCam.GetComponent<CameraFollow>();
        root = new GameObject("Show").transform;
        if (buildFloor) Prim(root, PrimitiveType.Cube, "Floor", new Vector3(0, standY - 0.1f, 0), new Vector3(18, 0.2f, 18), Mat(new Color(0.07f, 0.07f, 0.09f), 0.5f));
        // each piece is built on its own, so one problem can never stop the rest of the show
        if (cameraMen) Safe("camera men", BuildCameraMen);
        if (jumbotron) Safe("jumbotron", BuildJumbo);
        if (flashes) Safe("flashes", BuildFlashes);
        if (corners) Safe("corners", BuildCorners);
        if (ringGirl) Safe("ring girl", BuildRingGirl);
        Safe("judges", BuildJudges); Safe("referee", BuildReferee); Safe("entrance light", BuildEntranceLight);
        Safe("carpets", BuildCarpets); Safe("bodyguards", BuildGuards);
        Fighter.HitLanded += OnHit;
        yield return null; yield return null;              // let RingBuilder finish, then dress the crowd
        DressCrowd();
    }
    void OnDestroy()
    {
        Fighter.HitLanded -= OnHit;
        if (jumboRT != null) jumboRT.Release();
        foreach (var ac in actors) if (ac.g.IsValid()) ac.g.Destroy();
        if (Time.timeScale < 1f) Time.timeScale = 1f;
    }

    string lastError;
    void Run(string what, System.Action act)       // one broken piece can never freeze the others, and the error is shown on screen
    {
        try { act(); }
        catch (System.Exception e) { if (lastError == null) { lastError = what + ": " + e.Message; Debug.LogError("ShowBuilder." + what + ": " + e.Message + "\n" + e.StackTrace); } }
    }
    void OnGUI()
    {
        if (lastError == null) return;
        var st = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true }; st.normal.textColor = new Color(1f, 0.4f, 0.35f);
        GUI.Label(new Rect(10, 70, Screen.width * 0.6f, 120), "SHOW ERROR (send me this): " + lastError, st);
    }
    void Update()
    {
        if (m == null) return;
        if (m.State != MatchState.Fight && m.State != MatchState.Ended) hitUntil = 0f;
        if (m.State != MatchState.Entrance) { if (A != null) A.SetRobe(false); if (B != null) B.SetRobe(false); }     // capes only exist during the walk-in
        if (cameraMen) Run("camera men", UpdateCameraMen);
        if (jumbotron) Run("jumbotron", UpdateJumbo);
        if (flashes) Run("flashes", UpdateFlashes);
        if (corners) Run("corners", UpdateCorners);
        if (ringGirl) Run("ring girl", UpdateRingGirl);
        Run("entrance", UpdateEntrance); Run("referee", UpdateReferee); Run("sections", UpdateSections);
        Run("camera", UpdateCameraOverride);
        if (slowUntil > 0f && Time.unscaledTime > slowUntil) { Time.timeScale = 1f; slowUntil = 0f; }
    }

    // ------------------------------------------------------------ hits
    Fighter hitAttacker, hitVictim; float hitUntil, slowUntil; int burst;
    void OnHit(Fighter att, Fighter vic, bool ko)
    {
        hitAttacker = att; hitVictim = vic; hitUntil = Time.unscaledTime + (ko ? 999f : 1.5f);
        burst += ko ? 12 : 4;
        if (ko && koSlowMo) { Time.timeScale = 0.25f; slowUntil = Time.unscaledTime + 1.4f; }
    }

    // ------------------------------------------------------------ camera men
    class CamMan { public Transform root, flash; }
    List<CamMan> men = new List<CamMan>();
    void BuildCameraMen()
    {
        var jacket = Mat(new Color(0.08f, 0.09f, 0.13f), 0.2f); var cam = Mat(new Color(0.04f, 0.04f, 0.05f), 0.6f);
        var lens = Mat(new Color(0.15f, 0.17f, 0.2f), 0.9f, 0.8f); var white = Mat(Color.white, 0.9f);
        Color[] skins = { new Color(0.96f, 0.80f, 0.69f), new Color(0.80f, 0.60f, 0.45f), new Color(0.55f, 0.38f, 0.26f), new Color(0.36f, 0.23f, 0.15f) };
        for (int i = 0; i < cameraManCount; i++)
        {
            float ang = (i + 0.5f) / cameraManCount * Mathf.PI * 2f, r = 4.55f;
            if (Mathf.Cos(ang) * r > 3.9f && Mathf.Abs(Mathf.Sin(ang) * r) < 2.3f) continue;     // keep the judges' table clear
            var g = new GameObject("CameraMan").transform; g.SetParent(root, false);
            g.position = new Vector3(Mathf.Cos(ang) * r, standY, Mathf.Sin(ang) * r);
            g.rotation = Quaternion.LookRotation(-Flat(g.position));
            Prim(g, PrimitiveType.Cube, "Knees", new Vector3(0, 0.15f, 0.1f), new Vector3(0.34f, 0.3f, 0.42f), jacket);
            Prim(g, PrimitiveType.Capsule, "Body", new Vector3(0, 0.66f, 0), new Vector3(0.42f, 0.4f, 0.36f), jacket);
            Prim(g, PrimitiveType.Sphere, "Head", new Vector3(0, 1.2f, 0.05f), new Vector3(0.24f, 0.26f, 0.24f), Mat(skins[i % skins.Length], 0.3f));
            Prim(g, PrimitiveType.Cube, "Camera", new Vector3(0.04f, 1.13f, 0.36f), new Vector3(0.3f, 0.24f, 0.34f), cam);
            Prim(g, PrimitiveType.Cylinder, "Lens", new Vector3(0.04f, 1.13f, 0.64f), new Vector3(0.17f, 0.12f, 0.17f), lens, Quaternion.Euler(90, 0, 0));
            var fl = Prim(g, PrimitiveType.Cube, "Flash", new Vector3(0.04f, 1.31f, 0.36f), new Vector3(0.12f, 0.06f, 0.09f), white);
            Prim(g, PrimitiveType.Capsule, "ArmL", new Vector3(-0.22f, 0.98f, 0.24f), new Vector3(0.09f, 0.2f, 0.09f), jacket, Quaternion.Euler(70, 0, 0));
            Prim(g, PrimitiveType.Capsule, "ArmR", new Vector3(0.24f, 0.98f, 0.24f), new Vector3(0.09f, 0.2f, 0.09f), jacket, Quaternion.Euler(70, 0, 0));
            men.Add(new CamMan { root = g, flash = fl.transform });
        }
    }
    void UpdateCameraMen()
    {
        Vector3 mid = (A.transform.position + B.transform.position) * 0.5f;
        float k = 1f - Mathf.Exp(-3f * Time.deltaTime);
        foreach (var c in men)
        {
            Vector3 to = Flat(mid - c.root.position);
            if (to.sqrMagnitude > 0.01f) c.root.rotation = Quaternion.Slerp(c.root.rotation, Quaternion.LookRotation(to), k);
        }
    }

    // ------------------------------------------------------------ jumbotron
    RenderTexture jumboRT; Camera jumboCam; List<TextMesh> captions = new List<TextMesh>();
    int jumboAngle; float nextCut, nextCaption; bool lastHitMode; string jumboLabel = "";
    void BuildJumbo()
    {
        jumboRT = new RenderTexture(768, 432, 16); jumboRT.Create();
        var cg = new GameObject("JumboCam"); cg.transform.SetParent(root, false);
        jumboCam = cg.AddComponent<Camera>();
        jumboCam.targetTexture = jumboRT; jumboCam.clearFlags = CameraClearFlags.SolidColor; jumboCam.backgroundColor = new Color(0.015f, 0.015f, 0.02f);
        jumboCam.cullingMask = ~(1 << 2); jumboCam.nearClipPlane = 0.1f; jumboCam.fieldOfView = 45f;
        var screenMat = TexMat(jumboRT); var dark = Mat(new Color(0.03f, 0.03f, 0.04f), 0.4f, 0.5f);
        // hanging four-sided board
        var hang = new GameObject("JumboHanging").transform; hang.SetParent(root, false); hang.position = new Vector3(0, 3.8f, 0);
        Prim(hang, PrimitiveType.Cube, "Box", Vector3.zero, new Vector3(2.3f, 1.5f, 2.3f), dark, null, 2);
        for (int k = 0; k < 4; k++)
        {
            var rot = Quaternion.Euler(0, k * 90f, 0);
            AddScreen(hang, rot * new Vector3(0, 0, -1.16f), rot, 2.2f, 1.24f, 0.09f, screenMat, null);
            var cable = Prim(hang, PrimitiveType.Cylinder, "Cable", new Vector3(k < 2 ? -1f : 1f, 2.4f, (k % 2 == 0) ? -1f : 1f), new Vector3(0.03f, 1.6f, 0.03f), dark, null, 2);
        }
        // two big wall screens at the far ends
        AddScreen(root, new Vector3(0, 6.4f, 9.6f), Quaternion.identity, 7.2f, 4.05f, 0.24f, screenMat, dark);
        AddScreen(root, new Vector3(0, 6.4f, -9.6f), Quaternion.Euler(0, 180, 0), 7.2f, 4.05f, 0.24f, screenMat, dark);
    }
    void AddScreen(Transform parent, Vector3 pos, Quaternion rot, float w, float h, float em, Material screenMat, Material frameMat)
    {
        if (frameMat != null) Prim(parent, PrimitiveType.Cube, "Frame", pos + rot * new Vector3(0, 0, 0.12f), new Vector3(w + 0.3f, h + 0.3f, 0.15f), frameMat, rot, 2);
        var q = Prim(parent, PrimitiveType.Quad, "Screen", pos, new Vector3(w, h, 1f), screenMat, rot, 2);
        var tm = MakeText(parent, "", em, new Color(1f, 0.95f, 0.7f), pos + rot * new Vector3(0, -h * 0.5f + em * 2.2f, -0.03f), rot, 2);
        captions.Add(tm);
    }
    void JumboPose(int idx, out Vector3 pos, out Vector3 look, out float fov, out string label)
    {
        Vector3 pa = A.transform.position, pb = B.transform.position, mid = (pa + pb) * 0.5f; mid.y = 0f;
        Vector3 dir = Flat(pb - pa); dir = dir.sqrMagnitude < 1e-4f ? Vector3.forward : dir.normalized;
        Vector3 perp = new Vector3(-dir.z, 0f, dir.x), up = Vector3.up;
        switch (((idx % 4) + 4) % 4)
        {
            case 0: pos = mid + perp * 3.6f + up * 1.5f; look = mid + up * 1.3f; fov = 42f; label = "SIDE CAM"; break;
            case 1: pos = pb + dir * 1.9f + up * 1.9f + perp * 0.5f; look = pa + up * 1.5f; fov = 38f; label = "OVER THE SHOULDER"; break;
            case 2: pos = mid - perp * 2.6f + up * 0.55f; look = mid + up * 1.5f; fov = 50f; label = "LOW ANGLE"; break;
            default: pos = mid + up * 5.8f + perp * 1.2f; look = mid; fov = 50f; label = "OVERHEAD"; break;
        }
    }
    void UpdateJumbo()
    {
        bool hitMode = Time.unscaledTime < hitUntil && hitVictim != null;
        Vector3 pos, look; float fov; bool snap = false;
        if (hitMode)
        {
            Vector3 head = hitVictim.transform.position + Vector3.up * 1.55f;
            Vector3 d = Flat(hitVictim.transform.position - hitAttacker.transform.position); d = d.sqrMagnitude < 1e-4f ? Vector3.forward : d.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, d);
            pos = head + side * 1.25f + Vector3.up * 0.1f - d * 0.2f; look = head - d * 0.25f; fov = 32f;
            jumboLabel = hitVictim.health <= 0f ? "K.O. CAM" : "HIT CAM";
        }
        else
        {
            if (Time.time >= nextCut) { jumboAngle++; nextCut = Time.time + jumboCut; snap = true; }
            JumboPose(jumboAngle, out pos, out look, out fov, out jumboLabel);
        }
        if (hitMode != lastHitMode) snap = true;
        lastHitMode = hitMode;
        var t = jumboCam.transform;
        if (snap) { t.position = pos; t.rotation = Quaternion.LookRotation(look - pos); }
        else
        {
            float k = 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime);
            t.position = Vector3.Lerp(t.position, pos, k); t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(look - t.position), k);
        }
        jumboCam.fieldOfView = Mathf.Lerp(jumboCam.fieldOfView, fov, 0.2f);
        if (Time.unscaledTime >= nextCaption)
        {
            nextCaption = Time.unscaledTime + 0.25f;
            string s = "LIVE  -  " + jumboLabel + "\nROUND " + m.Round + "   YOU " + Mathf.CeilToInt(A.health) + "  -  " + Mathf.CeilToInt(B.health) + " OPP";
            foreach (var c in captions) c.text = s;
        }
        // The hanging board has a screen on all four sides. Unity's text shader draws both faces,
        // so the captions on the far sides showed through the board as mirrored writing. Only the
        // ones actually turned towards the camera are worth drawing.
        var mainCam = Camera.main;
        if (mainCam != null)
        {
            Vector3 eye = mainCam.transform.position;
            foreach (var c in captions)
            {
                if (c == null) continue;
                bool faces = Vector3.Dot(c.transform.forward, eye - c.transform.position) < 0f;
                if (c.gameObject.activeSelf != faces) c.gameObject.SetActive(faces);
            }
        }
    }

    // ------------------------------------------------------------ flashes
    class Spark { public Transform t; public float age, life, size, roll; public bool on; }
    Spark[] sparks; Light[] flashLights; float[] lightAge; float spawnTimer, burstTimer; Material sparkMat;
    float crowdStart = 5.5f, rowSpacing = 1.1f, rowRise = 0.55f; int rowsPerSide = 6;
    Texture2D StarTexture()
    {
        int n = 64; var tx = new Texture2D(n, n, TextureFormat.RGBA32, false); tx.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float nx = (x - 31.5f) / 32f, ny = (y - 31.5f) / 32f, r2 = nx * nx + ny * ny;
            float core = Mathf.Exp(-r2 * 45f);
            float cross = Mathf.Max(Mathf.Exp(-Mathf.Abs(ny) * 30f) * Mathf.Max(0f, 1f - Mathf.Abs(nx)), Mathf.Exp(-Mathf.Abs(nx) * 30f) * Mathf.Max(0f, 1f - Mathf.Abs(ny)));
            float v = Mathf.Clamp01(core + cross * 0.9f);
            tx.SetPixel(x, y, new Color(1f, 1f, 1f, v));
        }
        tx.Apply(); return tx;
    }
    void BuildFlashes()
    {
        var rb = FindFirstObjectByType<RingBuilder>();
        if (rb != null) { crowdStart = rb.crowdStart; rowSpacing = rb.rowSpacing; rowRise = rb.rowRise; rowsPerSide = rb.rowsPerSide; }
        Shader sh = Shader.Find("Sprites/Default"); if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
        sparkMat = new Material(sh); sparkMat.mainTexture = StarTexture();
        sparks = new Spark[28];
        for (int i = 0; i < sparks.Length; i++)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Spark"; q.transform.SetParent(root, false);
            Destroy(q.GetComponent<Collider>()); var r = q.GetComponent<Renderer>(); r.sharedMaterial = sparkMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            q.SetActive(false); sparks[i] = new Spark { t = q.transform };
        }
        flashLights = new Light[3]; lightAge = new float[3];
        for (int i = 0; i < 3; i++)
        {
            var g = new GameObject("FlashLight"); g.transform.SetParent(root, false);
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = 8f; l.intensity = 0f; l.shadows = LightShadows.None; l.enabled = false;
            flashLights[i] = l; lightAge[i] = 99f;
        }
    }
    Vector3 CrowdPoint()
    {
        int side = Random.Range(0, 4), row = Random.Range(0, rowsPerSide);
        return Quaternion.Euler(0, side * 90f, 0) * new Vector3(Random.Range(-7f, 7f), row * rowRise + Random.Range(1.2f, 1.9f), crowdStart + row * rowSpacing);
    }
    void Flash(bool fromCameraMan)
    {
        Vector3 p; float size;
        if (fromCameraMan && men.Count > 0)
        {
            var c = men[Random.Range(0, men.Count)]; p = c.flash.position + c.root.forward * 0.1f; size = 0.55f;
            for (int i = 0; i < flashLights.Length; i++)
                if (lightAge[i] > 0.2f) { flashLights[i].transform.position = p + Vector3.up * 0.3f; flashLights[i].enabled = true; flashLights[i].intensity = 60f; lightAge[i] = 0f; break; }
        }
        else { p = phones.Count > 0 ? phones[Random.Range(0, phones.Count)].position : CrowdPoint(); size = Random.Range(0.5f, 1.0f); }
        foreach (var s in sparks)
            if (!s.on) { s.on = true; s.age = 0f; s.life = Random.Range(0.1f, 0.18f); s.size = size; s.roll = Random.Range(0f, 90f); s.t.position = p; s.t.gameObject.SetActive(true); break; }
    }
    void UpdateFlashes()
    {
        float dt = Time.deltaTime;
        spawnTimer -= dt;
        if (spawnTimer <= 0f && m.State != MatchState.Break) { spawnTimer = Random.Range(0.5f, 1.5f) / Mathf.Max(0.1f, flashRate); Flash(Random.value < 0.4f); }
        if (burst > 0) { burstTimer -= dt; if (burstTimer <= 0f) { burstTimer = Random.Range(0.04f, 0.1f); burst--; Flash(Random.value < 0.5f); } }
        Quaternion face = mainCam != null ? mainCam.transform.rotation : Quaternion.identity;
        foreach (var s in sparks)
        {
            if (!s.on) continue;
            s.age += dt;
            if (s.age >= s.life) { s.on = false; s.t.gameObject.SetActive(false); continue; }
            float k = Mathf.Sin(Mathf.PI * s.age / s.life);
            s.t.localScale = Vector3.one * s.size * (0.4f + k);
            s.t.rotation = face * Quaternion.Euler(0, 0, s.roll);
        }
        for (int i = 0; i < flashLights.Length; i++)
        {
            if (!flashLights[i].enabled) continue;
            lightAge[i] += dt; float f = 1f - lightAge[i] / 0.12f;
            if (f <= 0f) flashLights[i].enabled = false; else flashLights[i].intensity = 60f * f;
        }
    }

    // ------------------------------------------------------------ corners
    class Corner
    {
        public bool isA; public GameObject go; public Transform man1, man2, arm1, arm2, head1, head2, stool;
        public Vector3 far1, far2, spot1, spot2;
    }
    List<Corner> cornerList = new List<Corner>();
    Transform MakeMan(Transform parent, Color shirt, Color skin, out Transform armR, out Transform head)
    {
        var g = new GameObject("Cornerman").transform; g.SetParent(parent, false);
        var pants = Mat(new Color(0.08f, 0.08f, 0.1f), 0.2f); var sh = Mat(shirt, 0.2f); var sk = Mat(skin, 0.3f);
        Prim(g, PrimitiveType.Cylinder, "LegL", new Vector3(-0.12f, 0.45f, 0), new Vector3(0.2f, 0.45f, 0.2f), pants);
        Prim(g, PrimitiveType.Cylinder, "LegR", new Vector3(0.12f, 0.45f, 0), new Vector3(0.2f, 0.45f, 0.2f), pants);
        Prim(g, PrimitiveType.Capsule, "Body", new Vector3(0, 1.2f, 0), new Vector3(0.5f, 0.38f, 0.34f), sh);
        head = Prim(g, PrimitiveType.Sphere, "Head", new Vector3(0, 1.8f, 0), new Vector3(0.27f, 0.3f, 0.27f), sk).transform;
        var pL = new GameObject("ArmLPivot").transform; pL.SetParent(g, false); pL.localPosition = new Vector3(-0.3f, 1.5f, 0);
        Prim(pL, PrimitiveType.Capsule, "ArmL", new Vector3(0, -0.3f, 0), new Vector3(0.12f, 0.3f, 0.12f), sh);
        pL.localRotation = Quaternion.Euler(-25, 0, 0);
        armR = new GameObject("ArmRPivot").transform; armR.SetParent(g, false); armR.localPosition = new Vector3(0.3f, 1.5f, 0);
        Prim(armR, PrimitiveType.Capsule, "ArmR", new Vector3(0, -0.3f, 0), new Vector3(0.12f, 0.3f, 0.12f), sh);
        return g;
    }
    void BuildCorners()
    {
        for (int w = 0; w < 2; w++)
        {
            bool isA = w == 0; Vector3 c = Match.CornerDir(isA);
            Color team = isA ? new Color(0.8f, 0.08f, 0.1f) : new Color(0.1f, 0.25f, 0.8f);
            var cr = new Corner { isA = isA };
            cr.go = new GameObject(isA ? "Corner_Red" : "Corner_Blue"); cr.go.transform.SetParent(root, false);
            cr.man1 = MakeMan(cr.go.transform, team, new Color(0.8f, 0.6f, 0.45f), out cr.arm1, out cr.head1);
            cr.man2 = MakeMan(cr.go.transform, team, new Color(0.55f, 0.38f, 0.26f), out cr.arm2, out cr.head2);
            Prim(cr.arm1, PrimitiveType.Cube, "Towel", new Vector3(0, -0.62f, 0.06f), new Vector3(0.5f, 0.05f, 0.28f), Mat(Color.white, 0.1f));
            Prim(cr.arm2, PrimitiveType.Cylinder, "Bottle", new Vector3(0, -0.62f, 0.04f), new Vector3(0.07f, 0.13f, 0.07f), Mat(new Color(0.2f, 0.6f, 0.95f), 0.8f));
            var st = new GameObject("Stool").transform; st.SetParent(cr.go.transform, false); cr.stool = st;
            var sm = Mat(team, 0.4f);
            Prim(st, PrimitiveType.Cylinder, "Seat", new Vector3(0, 0.55f, 0), new Vector3(0.42f, 0.03f, 0.42f), sm);
            Prim(st, PrimitiveType.Cylinder, "Post", new Vector3(0, 0.28f, 0), new Vector3(0.05f, 0.27f, 0.05f), Mat(new Color(0.1f, 0.1f, 0.12f), 0.6f, 0.6f));
            Prim(st, PrimitiveType.Cylinder, "Base", new Vector3(0, 0.02f, 0), new Vector3(0.36f, 0.02f, 0.36f), Mat(new Color(0.1f, 0.1f, 0.12f), 0.6f, 0.6f));
            cr.spot1 = new Vector3(c.x * 3.5f, apronY, c.z * 2.3f); cr.spot2 = new Vector3(c.x * 2.3f, apronY, c.z * 3.5f);
            cr.far1 = new Vector3(c.x * 5.2f, standY, c.z * 3.6f); cr.far2 = new Vector3(c.x * 3.6f, standY, c.z * 5.2f);
            cr.go.SetActive(false); cornerList.Add(cr);
        }
    }
    static float Sm(float x) { return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x)); }
    void UpdateCorners()
    {
        bool on = m.State == MatchState.Break;
        float t = m.StateTime, vis = Mathf.Min(Sm(t / 1.2f), Sm((m.breakSeconds - t) / 1.0f));
        foreach (var cr in cornerList)
        {
            if (cr.go.activeSelf != on) cr.go.SetActive(on);
            if (!on) continue;
            Vector3 look = Match.FighterSpot(cr.isA);
            PlaceMan(cr.man1, Vector3.Lerp(cr.far1, cr.spot1, vis), look, vis, 0f);
            PlaceMan(cr.man2, Vector3.Lerp(cr.far2, cr.spot2, vis), look, vis, 1.7f);
            cr.arm1.localRotation = Quaternion.Euler(-75f + Mathf.Sin(t * 6f) * 18f, 0, 0);       // towel waving
            cr.arm2.localRotation = Quaternion.Euler(-80f + Mathf.Sin(t * 2.2f) * 12f, 0, 0);     // water bottle held out
            cr.head1.localPosition = new Vector3(0, 1.8f + Mathf.Sin(t * 3.1f) * 0.02f, 0);
            cr.head2.localPosition = new Vector3(0, 1.8f + Mathf.Sin(t * 2.6f + 1f) * 0.02f, 0);
            Vector3 stoolSpot = Match.StoolSpot(cr.isA); stoolSpot.y = 0f;
            Vector3 stoolFar = cr.far1 + Vector3.up * 0.6f;
            cr.stool.position = Vector3.Lerp(stoolFar, stoolSpot, vis) + Vector3.up * Mathf.Sin(vis * Mathf.PI) * 0.35f * (1f - vis);
        }
    }
    void PlaceMan(Transform man, Vector3 pos, Vector3 look, float vis, float phase)
    {
        if (vis < 0.97f) pos.y += Mathf.Abs(Mathf.Sin(Time.time * 9f + phase)) * 0.06f;       // walking bounce
        man.position = pos;
        Vector3 to = Flat(look - pos); if (to.sqrMagnitude > 0.01f) man.rotation = Quaternion.LookRotation(to);
    }
    void UpdateCameraOverride()
    {
        if (follow == null) return;
        if (m.State == MatchState.Entrance && entranceCamOn) { follow.overridePos = entranceCamPos; follow.overrideLook = entranceCamLook; follow.useOverride = true; }
        else if (m.State == MatchState.Break)
        {
            bool isA = m.StateTime < m.breakSeconds * 0.5f;
            Vector3 c = Match.CornerDir(isA), perp = new Vector3(-c.z, 0f, c.x).normalized;
            follow.overridePos = c * 0.9f + perp * 1.0f + Vector3.up * 1.65f;
            follow.overrideLook = c * 2.5f + Vector3.up * 1.35f;
            follow.useOverride = true;
        }
        else follow.useOverride = false;
    }

    // ------------------------------------------------------------ ring girl
    Transform girl, legL, legR; TextMesh signFront, signBack; MatchState prevState = MatchState.Ended; int prevRound = -1;
    Actor girlActor;
    void BuildBoard(Transform parent, float y)
    {
        var white = Mat(Color.white, 0.2f); var red = Mat(new Color(0.75f, 0.05f, 0.08f), 0.3f);
        var board = new GameObject("Board").transform; board.SetParent(parent, false); board.localPosition = new Vector3(0, y, 0); board.localRotation = Quaternion.Euler(0, 90, 0);
        Prim(board, PrimitiveType.Cube, "Border", Vector3.zero, new Vector3(1.3f, 0.7f, 0.04f), red);
        Prim(board, PrimitiveType.Cube, "Face", Vector3.zero, new Vector3(1.2f, 0.6f, 0.06f), white);
        // 0.18, not 0.3: the board face is 1.2 x 0.6 and "ROUND 1" at 0.3 ran off both ends.
        signFront = MakeText(board, "ROUND 1", 0.18f, Color.black, new Vector3(0, 0, -0.045f), Quaternion.identity);
        signBack = MakeText(board, "ROUND 1", 0.18f, Color.black, new Vector3(0, 0, 0.045f), Quaternion.Euler(0, 180, 0));
    }
    void BuildRingGirl()
    {
        if (ringGirlModel != null)
        {
            girlActor = Spawn(ringGirlModel, root, Vector3.zero, Quaternion.identity, ringGirlWalkClip);
            girl = girlActor.t; Prim(girl, PrimitiveType.Cylinder, "Pole", new Vector3(0.25f, 1.9f, 0f), new Vector3(0.03f, 0.45f, 0.03f), Mat(new Color(0.15f, 0.15f, 0.15f), 0.5f));
            BuildBoard(girl, 2.45f); girl.gameObject.SetActive(false); return;
        }
        girl = new GameObject("RingGirl").transform; girl.SetParent(root, false);
        var dress = Mat(new Color(0.9f, 0.15f, 0.5f), 0.4f); var skin = Mat(new Color(0.85f, 0.65f, 0.5f), 0.3f); var hair = Mat(new Color(0.12f, 0.07f, 0.05f), 0.2f);
        Prim(girl, PrimitiveType.Capsule, "Dress", new Vector3(0, 1.05f, 0), new Vector3(0.42f, 0.5f, 0.32f), dress);
        Prim(girl, PrimitiveType.Sphere, "Head", new Vector3(0, 1.68f, 0), new Vector3(0.25f, 0.28f, 0.25f), skin);
        Prim(girl, PrimitiveType.Sphere, "Hair", new Vector3(0, 1.72f, -0.03f), new Vector3(0.29f, 0.3f, 0.29f), hair);
        legL = new GameObject("LegLPivot").transform; legL.SetParent(girl, false); legL.localPosition = new Vector3(-0.1f, 0.6f, 0);
        legR = new GameObject("LegRPivot").transform; legR.SetParent(girl, false); legR.localPosition = new Vector3(0.1f, 0.6f, 0);
        Prim(legL, PrimitiveType.Capsule, "LegL", new Vector3(0, -0.3f, 0), new Vector3(0.1f, 0.3f, 0.1f), skin);
        Prim(legR, PrimitiveType.Capsule, "LegR", new Vector3(0, -0.3f, 0), new Vector3(0.1f, 0.3f, 0.1f), skin);
        for (int sd = -1; sd <= 1; sd += 2)
        {
            var p = new GameObject("ArmPivot").transform; p.SetParent(girl, false); p.localPosition = new Vector3(sd * 0.26f, 1.4f, 0); p.localRotation = Quaternion.Euler(0, 0, -sd * 12f);
            Prim(p, PrimitiveType.Capsule, "Arm", new Vector3(0, 0.3f, 0), new Vector3(0.09f, 0.3f, 0.09f), skin);
        }
        BuildBoard(girl, 2.2f);
        girl.gameObject.SetActive(false);
    }
    void UpdateRingGirl()
    {
        bool on = m.State == MatchState.Sign;
        float u = Mathf.Clamp01(m.StateTime / Mathf.Max(0.1f, m.signSeconds));
        // Set it whenever the board is up, not only on the frame the state changes. The old
        // version depended on catching that single frame, so any round where the board was built
        // or re-enabled a frame later kept whatever text it had before.
        if (on && signFront != null)
        {
            string s = "ROUND " + m.Round;
            if (signFront.text != s) { signFront.text = s; }
            if (signBack != null && signBack.text != s) { signBack.text = s; }
        }
        // Same double-sided text problem as the jumbotron: the board has writing on both faces and
        // Unity's text shader draws both, so the far one reads through as mirrored. Show only the
        // face the camera is actually on.
        var eyeCam = Camera.main;
        if (eyeCam != null && signFront != null && signBack != null)
        {
            Vector3 eye = eyeCam.transform.position;
            bool frontUp = Vector3.Dot(signFront.transform.forward, eye - signFront.transform.position) < 0f;
            if (signFront.gameObject.activeSelf != frontUp) signFront.gameObject.SetActive(frontUp);
            if (signBack.gameObject.activeSelf != !frontUp) signBack.gameObject.SetActive(!frontUp);
        }
        prevState = m.State; prevRound = m.Round;
        bool show = on && u < 0.97f;
        if (girl.gameObject.activeSelf != show) girl.gameObject.SetActive(show);
        if (!show) return;
        float theta = Mathf.Lerp(0f, 250f, u) * Mathf.Deg2Rad;
        float r = 2.25f + Sm((u - 0.8f) / 0.2f) * 1.2f;
        girl.position = new Vector3(Mathf.Cos(theta) * r, 0f, Mathf.Sin(theta) * r);
        Vector3 tangent = new Vector3(-Mathf.Sin(theta), 0f, Mathf.Cos(theta));
        girl.rotation = Quaternion.LookRotation(tangent);
        float sw = Mathf.Sin(Time.time * 8f) * 30f;
        if (legL != null) legL.localRotation = Quaternion.Euler(sw, 0, 0);
        if (legR != null) legR.localRotation = Quaternion.Euler(-sw, 0, 0);
        if (girlActor == null) girl.position += Vector3.up * Mathf.Abs(Mathf.Sin(Time.time * 8f)) * 0.04f; else girlActor.Play(0);
    }

    // ------------------------------------------------------------ animated models
    class Actor
    {
        public Transform t; public PlayableGraph g; public AnimationPlayableOutput o; public AnimationClip[] clips; public int cur = -1;
        public void Play(int i, float t0 = 0f)
        {
            if (!g.IsValid() || clips == null || i < 0 || i >= clips.Length || clips[i] == null || i == cur) return;
            cur = i; var old = o.GetSourcePlayable(); var cp = AnimationClipPlayable.Create(g, clips[i]); cp.SetTime(t0); o.SetSourcePlayable(cp);
            if (old.IsValid()) g.DestroyPlayable(old);
        }
    }
    List<Actor> actors = new List<Actor>();
    Actor Spawn(GameObject prefab, Transform parent, Vector3 pos, Quaternion rot, params AnimationClip[] clips)
    {
        var go = Instantiate(prefab, pos, rot, parent);
        var an = go.GetComponent<Animator>(); if (an == null) an = go.GetComponentInChildren<Animator>();
        var ac = new Actor { t = go.transform, clips = clips };
        if (an != null)
        {
            an.applyRootMotion = false; ac.g = PlayableGraph.Create("Actor_" + go.name);
            ac.o = AnimationPlayableOutput.Create(ac.g, "a", an); ac.g.Play(); actors.Add(ac); ac.Play(0, Random.value * 2f);
        }
        return ac;
    }
    Transform ChildWorld(PrimitiveType t, Transform parent, Vector3 scaleWorld, Vector3 offsetWorld, Material mt)
    {
        var go = GameObject.CreatePrimitive(t); var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
        go.GetComponent<Renderer>().sharedMaterial = mt; go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.transform.SetParent(parent, false);
        Vector3 ls = parent.lossyScale; ls = new Vector3(Mathf.Max(ls.x, 1e-4f), Mathf.Max(ls.y, 1e-4f), Mathf.Max(ls.z, 1e-4f));
        go.transform.localPosition = new Vector3(offsetWorld.x / ls.x, offsetWorld.y / ls.y, offsetWorld.z / ls.z);
        go.transform.localScale = new Vector3(scaleWorld.x / ls.x, scaleWorld.y / ls.y, scaleWorld.z / ls.z);
        return go.transform;
    }

    // ------------------------------------------------------------ crowd sections
    List<Transform> phones = new List<Transform>();
    class Pump { public Transform pivot; public float phase, amp, baseX, baseZ; public bool chant; }
    List<Pump> pumps = new List<Pump>();
    void AddArm(Transform fan, float side, Vector3 euler, Material skin, float pumpAmp, bool chant)
    {
        var pivot = new GameObject("ArmPivot").transform; pivot.SetParent(fan, false);
        Vector3 ls = fan.lossyScale;
        pivot.localPosition = new Vector3(side * 0.27f / ls.x, 0.3f / ls.y, 0f); pivot.localRotation = Quaternion.Euler(euler);
        var arm = ChildWorld(PrimitiveType.Capsule, pivot, new Vector3(0.11f, 0.26f, 0.11f), new Vector3(0, -0.26f, 0), skin);
        pumps.Add(new Pump { pivot = pivot, phase = Random.Range(0f, 6.28f), amp = pumpAmp, baseX = euler.x, baseZ = euler.z, chant = chant });
    }
    void DressCrowd()
    {
        var arena = GameObject.Find("Arena"); if (arena == null) return;
        Material skin = Mat(new Color(0.8f, 0.6f, 0.45f), 0.3f), phoneM = Mat(new Color(0.03f, 0.03f, 0.04f), 0.8f);
        foreach (Transform grp in arena.transform)
        {
            if (!grp.name.StartsWith("Crowd_")) continue;
            int side = grp.name.Length > 6 ? (grp.name[6] - '0') : 0;
            var fans = new List<Transform>(); var headsL = new List<Transform>();
            foreach (Transform ch in grp) { if (ch.name == "Fan") fans.Add(ch); else if (ch.name == "Head") headsL.Add(ch); }
            // an aisle down the middle of the two end stands for the walk-outs
            if (side == 0 || side == 2)
            {
                foreach (var f in fans) if (Mathf.Abs(f.localPosition.x) < 0.9f) f.gameObject.SetActive(false);
                foreach (var h in headsL) if (Mathf.Abs(h.localPosition.x) < 0.9f) h.gameObject.SetActive(false);
            }
            foreach (var f in fans)
            {
                if (!f.gameObject.activeSelf) continue;
                if (side == 2) { AddArm(f, -1f, new Vector3(0, 0, 165f), skin, 0f, false); AddArm(f, 1f, new Vector3(0, 0, -165f), skin, 0f, false); }      // cheering: both arms up
                else if (side == 1) AddArm(f, 1f, new Vector3(0, 0, -160f), skin, 28f, true);                                                             // chanting: fist pumps
                else if (side == 0) AddArm(f, 1f, new Vector3(55f, 0, -10f), skin, 10f, false);                                                           // booing: arm out, thumb down
            }
            if (side == 3)
                foreach (var h in headsL)
                    if (h.gameObject.activeSelf && Random.value < 0.3f) phones.Add(ChildWorld(PrimitiveType.Cube, h, new Vector3(0.07f, 0.14f, 0.012f), new Vector3(0.02f, -0.02f, -0.2f), phoneM));
            // real people in the front rows
            if (crowdModels != null && crowdModels.Length > 0)
            {
                foreach (var f in fans)
                {
                    float d = f.localPosition.z; int row = Mathf.RoundToInt((d - crowdStart) / rowSpacing);
                    if (row < 0 || row >= realCrowdRows || !f.gameObject.activeSelf) continue;
                    int seat = Mathf.RoundToInt(f.localPosition.x / 0.9f); if ((seat & 1) != 0) continue;
                    f.gameObject.SetActive(false);
                    foreach (var h in headsL) if (Mathf.Abs(h.localPosition.x - f.localPosition.x) < 0.05f && Mathf.Abs(h.localPosition.z - d) < 0.05f) h.gameObject.SetActive(false);
                    Vector3 wp = grp.TransformPoint(new Vector3(f.localPosition.x, row * rowRise, d));
                    var mdl = crowdModels[Random.Range(0, crowdModels.Length)]; if (mdl == null) continue;
                    var ac = Spawn(mdl, root, wp, grp.rotation * Quaternion.Euler(0, 180, 0), crowdClips != null && crowdClips.Length > 0 ? new AnimationClip[] { crowdClips[Random.Range(0, crowdClips.Length)] } : new AnimationClip[0]);
                }
            }
        }
    }
    void UpdateSections()
    {
        float t = Time.time;
        foreach (var p in pumps)
        {
            if (p.pivot == null || p.amp <= 0f) continue;
            float w = p.chant ? Mathf.Sin(t * Mathf.PI * 4f + p.phase) : Mathf.Sin(t * 2.2f + p.phase);
            p.pivot.localRotation = Quaternion.Euler(p.baseX + w * p.amp, 0f, p.baseZ);
        }
    }

    // ------------------------------------------------------------ judges' table and referee
    void BuildJudges()
    {
        var wood = Mat(new Color(0.25f, 0.14f, 0.08f), 0.4f); var cloth = Mat(new Color(0.08f, 0.1f, 0.22f), 0.2f);
        var paper = Mat(Color.white, 0.2f); var chair = Mat(new Color(0.1f, 0.1f, 0.12f), 0.3f);
        var tab = new GameObject("JudgesTable").transform; tab.SetParent(root, false);
        Prim(tab, PrimitiveType.Cube, "Front", new Vector3(4.6f, standY + 0.42f, 0), new Vector3(0.15f, 0.84f, 3.6f), cloth);
        Prim(tab, PrimitiveType.Cube, "Top", new Vector3(4.85f, standY + 0.86f, 0), new Vector3(0.8f, 0.05f, 3.6f), wood);
        for (int i = -1; i <= 1; i++)
        {
            float z = i * 1.15f;
            Prim(tab, PrimitiveType.Cube, "Scorecard", new Vector3(4.75f, standY + 0.9f, z), new Vector3(0.3f, 0.01f, 0.42f), paper);
            Prim(tab, PrimitiveType.Cube, "Seat", new Vector3(5.35f, standY + 0.45f, z), new Vector3(0.5f, 0.05f, 0.5f), chair);
            Prim(tab, PrimitiveType.Cube, "ChairBack", new Vector3(5.6f, standY + 0.75f, z), new Vector3(0.05f, 0.6f, 0.5f), chair);
            Quaternion face = Quaternion.LookRotation(Vector3.left);
            if (judgeModel != null) Spawn(judgeModel, root, new Vector3(5.3f, standY + 0.0f, z), face, judgeSitClip);
            else
            {
                Transform arm, hd; var man = MakeMan(root, new Color(0.15f, 0.15f, 0.2f), new Color(0.8f, 0.62f, 0.5f), out arm, out hd);
                man.position = new Vector3(5.3f, standY - 0.3f, z); man.rotation = face; arm.localRotation = Quaternion.Euler(-60, 0, 0);
            }
        }
    }
    Transform refT; Actor refActor; Vector3 refTarget = new Vector3(2.7f, 0f, -2.7f);
    void BuildReferee()
    {
        Vector3 start = refTarget;
        if (refereeModel != null) { refActor = Spawn(refereeModel, root, start, Quaternion.identity, refereeIdleClip, refereeWalkClip); refT = refActor.t; return; }
        Transform arm, hd; refT = MakeMan(root, Color.white, new Color(0.8f, 0.62f, 0.5f), out arm, out hd);
        refT.position = start;
        Prim(refT, PrimitiveType.Cube, "BowTie", new Vector3(0, 1.55f, 0.17f), new Vector3(0.12f, 0.05f, 0.03f), Mat(Color.black, 0.2f));
    }
    void UpdateReferee()
    {
        if (refT == null) return;
        Vector3 pa = A.transform.position, pb = B.transform.position, target = refTarget;
        bool live = m.State == MatchState.Fight || m.State == MatchState.Countdown || m.State == MatchState.Ended;
        if (live)
        {
            Vector3 mid = (pa + pb) * 0.5f, dir = Flat(pb - pa); dir = dir.sqrMagnitude < 1e-4f ? Vector3.forward : dir.normalized;
            Vector3 perp = new Vector3(-dir.z, 0, dir.x);
            Vector3 c1 = mid + perp * 2.4f, c2 = mid - perp * 2.4f;
            Vector3 k1 = new Vector3(Mathf.Clamp(c1.x, -2.9f, 2.9f), 0, Mathf.Clamp(c1.z, -2.9f, 2.9f)), k2 = new Vector3(Mathf.Clamp(c2.x, -2.9f, 2.9f), 0, Mathf.Clamp(c2.z, -2.9f, 2.9f));
            target = (k1 - c1).sqrMagnitude <= (k2 - c2).sqrMagnitude ? k1 : k2;
            // always keep well away from both fighters
            foreach (var p in new[] { pa, pb }) { Vector3 away = Flat(target - p); if (away.magnitude < 1.9f) target = p + (away.sqrMagnitude < 1e-4f ? perp : away.normalized) * 1.9f; }
            target.x = Mathf.Clamp(target.x, -2.95f, 2.95f); target.z = Mathf.Clamp(target.z, -2.95f, 2.95f);
        }
        Vector3 before = refT.position;
        Vector3 np = Vector3.MoveTowards(refT.position, new Vector3(target.x, 0f, target.z), 2.2f * Time.deltaTime);
        foreach (var p in new[] { pa, pb })       // never closer than 2.1 m to either fighter, even on the way there
        {
            Vector3 away = Flat(np - p); float dd = away.magnitude;
            if (dd < 2.1f) np = p + (dd < 1e-3f ? Vector3.right : away / dd) * 2.1f;
        }
        np.x = Mathf.Clamp(np.x, -2.95f, 2.95f); np.z = Mathf.Clamp(np.z, -2.95f, 2.95f); np.y = 0f;
        refT.position = np;
        bool moving = (refT.position - before).sqrMagnitude > 1e-6f;
        Vector3 look = live ? (pa + pb) * 0.5f - refT.position : Vector3.zero - refT.position; look.y = 0f;
        if (look.sqrMagnitude > 1e-3f) refT.rotation = Quaternion.Slerp(refT.rotation, Quaternion.LookRotation(look), 5f * Time.deltaTime);
        if (refActor != null) refActor.Play(moving && refereeWalkClip != null ? 1 : 0);
    }

    // ------------------------------------------------------------ entrances (walk-outs)
    Light entranceSpot; bool entranceCamOn; Vector3 entranceCamPos, entranceCamLook; float entranceY; int entSlot = -1;
    float AisleTop() { return crowdStart + (rowsPerSide - 1) * rowSpacing + 0.3f; }
    float StartD() { return AisleTop() - 3.8f; }         // where the walk begins (leaves room for the bodyguards behind him)
    // One smooth ramp: it runs along the front edge of every bleacher step, so there are no stairs to walk down.
    float RampBottom() { float slope = rowRise / rowSpacing, d0 = crowdStart - rowSpacing * 0.5f; return Mathf.Max(3.4f, d0 + standY / slope); }
    float TerrainY(float d)
    {
        float slope = rowRise / rowSpacing, db = RampBottom();
        if (d >= db) return standY + slope * (d - db);
        if (d <= 3.2f) return 0f;
        return standY * (d - 3.2f) / (db - 3.2f);
    }
    void BuildEntranceLight()
    {
        var g = new GameObject("EntranceSpot"); g.transform.SetParent(root, false);
        entranceSpot = g.AddComponent<Light>(); entranceSpot.type = LightType.Spot; entranceSpot.spotAngle = 32f; entranceSpot.innerSpotAngle = 18f;
        entranceSpot.range = 20f; entranceSpot.intensity = 220f; entranceSpot.color = new Color(1f, 0.97f, 0.9f); entranceSpot.shadows = LightShadows.None; entranceSpot.enabled = false;
    }
    // ---------- red carpet with lights ----------
    GameObject[] carpets = new GameObject[2]; Material[] lampMats;
    Mesh Ribbon(List<Vector2> path, float x0, float x1, float lift)
    {
        var v = new List<Vector3>(); var nrm = new List<Vector3>(); var tri = new List<int>();
        foreach (var q in path) { v.Add(new Vector3(x0, q.y + lift, q.x)); v.Add(new Vector3(x1, q.y + lift, q.x)); nrm.Add(Vector3.up); nrm.Add(Vector3.up); }
        for (int k = 0; k < path.Count - 1; k++)
        {
            int a0 = k * 2, b0 = a0 + 1, c0 = a0 + 2, d0 = a0 + 3;
            tri.Add(a0); tri.Add(c0); tri.Add(b0); tri.Add(b0); tri.Add(c0); tri.Add(d0);
            tri.Add(a0); tri.Add(b0); tri.Add(c0); tri.Add(b0); tri.Add(d0); tri.Add(c0);
        }
        var me = new Mesh(); me.SetVertices(v); me.SetNormals(nrm); me.SetTriangles(tri, 0); me.RecalculateBounds(); return me;
    }
    void BuildCarpets()
    {
        float top = AisleTop();
        var path = new List<Vector2> { new Vector2(top, TerrainY(top)), new Vector2(RampBottom(), standY), new Vector2(3.2f, 0f), new Vector2(2.2f, 0f) };
        var red = Mat(new Color(0.55f, 0.02f, 0.05f), 0.35f); var gold = Mat(new Color(1f, 0.78f, 0.22f), 0.8f, 0.4f);
        var post = Mat(new Color(0.08f, 0.08f, 0.1f), 0.6f, 0.6f);
        int lamps = Mathf.CeilToInt((top - 2.4f) / 0.75f) + 1;
        lampMats = new Material[lamps];
        Shader us = Shader.Find("Universal Render Pipeline/Unlit"); if (us == null) us = Shader.Find("Unlit/Color");
        for (int i = 0; i < lamps; i++) { lampMats[i] = new Material(us); lampMats[i].color = Color.white; }
        for (int k = 0; k < 2; k++)
        {
            var g = new GameObject(k == 0 ? "Carpet_Blue" : "Carpet_Red"); g.transform.SetParent(root, false);
            g.transform.rotation = Quaternion.Euler(0f, k == 0 ? 0f : 180f, 0f);
            var carpet = new GameObject("Carpet"); carpet.transform.SetParent(g.transform, false);
            carpet.AddComponent<MeshFilter>().sharedMesh = Ribbon(path, -0.7f, 0.7f, 0.03f); carpet.AddComponent<MeshRenderer>().sharedMaterial = red;
            foreach (float ex in new[] { -0.74f, 0.66f })
            {
                var e = new GameObject("Border"); e.transform.SetParent(g.transform, false);
                e.AddComponent<MeshFilter>().sharedMesh = Ribbon(path, ex, ex + 0.08f, 0.035f); e.AddComponent<MeshRenderer>().sharedMaterial = gold;
            }
            for (int i = 0; i < lamps; i++)
            {
                float d = top - i * 0.75f; if (d < 2.4f) break; float y = TerrainY(d);
                foreach (float lx in new[] { -0.86f, 0.86f })
                {
                    Prim(g.transform, PrimitiveType.Cylinder, "LampPost", new Vector3(lx, y + 0.22f, d), new Vector3(0.05f, 0.22f, 0.05f), post);
                    Prim(g.transform, PrimitiveType.Sphere, "Lamp", new Vector3(lx, y + 0.5f, d), new Vector3(0.16f, 0.16f, 0.16f), lampMats[i]);
                }
            }
            g.SetActive(false); carpets[k] = g;
        }
    }
    void AnimateLamps()
    {
        if (lampMats == null) return;
        for (int i = 0; i < lampMats.Length; i++)
        {
            float w = 0.5f + 0.5f * Mathf.Sin(Time.time * 7f - i * 0.8f);
            lampMats[i].color = Color.Lerp(new Color(0.35f, 0.25f, 0.08f), new Color(1f, 0.92f, 0.6f), w);
        }
    }

    // ---------- bodyguards in tuxedos ----------
    class Guard { public Transform t, legL, legR, armL, armR; public Actor actor; public float x, b, phase; }
    List<Guard>[] guards = new List<Guard>[2];
    static readonly Vector2[] GuardSlots = { new Vector2(-0.65f, 0.1f), new Vector2(0.65f, 0.1f), new Vector2(-0.5f, 1.3f), new Vector2(0.5f, 1.3f),
                                              new Vector2(-0.65f, 2.4f), new Vector2(0.65f, 2.4f), new Vector2(-0.45f, 3.5f), new Vector2(0.45f, 3.5f) };
    Guard MakeGuard(Material tux, Material shirt, Material pants, Material skin, Material dark)
    {
        var g = new Guard(); var tr = new GameObject("Bodyguard").transform; tr.SetParent(root, false); g.t = tr;
        Transform Pivot(string n, Vector3 pos) { var p = new GameObject(n).transform; p.SetParent(tr, false); p.localPosition = pos; return p; }
        g.legL = Pivot("LegL", new Vector3(-0.13f, 0.92f, 0)); g.legR = Pivot("LegR", new Vector3(0.13f, 0.92f, 0));
        Prim(g.legL, PrimitiveType.Cylinder, "Leg", new Vector3(0, -0.46f, 0), new Vector3(0.2f, 0.46f, 0.2f), pants);
        Prim(g.legR, PrimitiveType.Cylinder, "Leg", new Vector3(0, -0.46f, 0), new Vector3(0.2f, 0.46f, 0.2f), pants);
        Prim(tr, PrimitiveType.Capsule, "Jacket", new Vector3(0, 1.28f, 0), new Vector3(0.58f, 0.42f, 0.36f), tux);
        Prim(tr, PrimitiveType.Cube, "ShirtFront", new Vector3(0, 1.3f, 0.17f), new Vector3(0.16f, 0.4f, 0.03f), shirt);
        Prim(tr, PrimitiveType.Cube, "BowTie", new Vector3(0, 1.5f, 0.19f), new Vector3(0.13f, 0.045f, 0.03f), dark);
        Prim(tr, PrimitiveType.Sphere, "Head", new Vector3(0, 1.88f, 0), new Vector3(0.27f, 0.3f, 0.27f), skin);
        Prim(tr, PrimitiveType.Sphere, "Hair", new Vector3(0, 1.97f, -0.02f), new Vector3(0.28f, 0.2f, 0.28f), dark);
        Prim(tr, PrimitiveType.Cube, "Shades", new Vector3(0, 1.9f, 0.125f), new Vector3(0.24f, 0.05f, 0.04f), dark);
        g.armL = Pivot("ArmL", new Vector3(-0.34f, 1.55f, 0)); g.armR = Pivot("ArmR", new Vector3(0.34f, 1.55f, 0));
        Prim(g.armL, PrimitiveType.Capsule, "Arm", new Vector3(0, -0.32f, 0), new Vector3(0.14f, 0.34f, 0.14f), tux);
        Prim(g.armR, PrimitiveType.Capsule, "Arm", new Vector3(0, -0.32f, 0), new Vector3(0.14f, 0.34f, 0.14f), tux);
        return g;
    }
    void BuildGuards()
    {
        int count = Mathf.Clamp(bodyguards, 0, GuardSlots.Length);
        var tux = Mat(new Color(0.03f, 0.03f, 0.04f), 0.45f); var shirt = Mat(Color.white, 0.3f); var pants = Mat(new Color(0.02f, 0.02f, 0.03f), 0.3f);
        var dark = Mat(Color.black, 0.5f);
        Material[] skins = { Mat(new Color(0.8f, 0.6f, 0.45f), 0.3f), Mat(new Color(0.55f, 0.38f, 0.26f), 0.3f), Mat(new Color(0.35f, 0.24f, 0.17f), 0.3f) };
        for (int k = 0; k < 2; k++)
        {
            guards[k] = new List<Guard>();
            for (int i = 0; i < count; i++)
            {
                Guard g;
                if (bodyguardModel != null) { var ac = Spawn(bodyguardModel, root, new Vector3(0, -60f, 0), Quaternion.identity, bodyguardIdleClip, bodyguardWalkClip); g = new Guard { t = ac.t, actor = ac }; }
                else g = MakeGuard(tux, shirt, pants, skins[(i + k) % skins.Length], dark);
                g.x = GuardSlots[i].x; g.b = GuardSlots[i].y; g.phase = Random.value * 6f; g.t.position = new Vector3(0, -60f, 0);
                guards[k].Add(g);
            }
        }
    }
    void ParkGuards() { for (int k = 0; k < 2; k++) if (guards[k] != null) foreach (var g in guards[k]) { g.t.position = new Vector3(0, -60f, 0); if (g.actor == null) g.t.gameObject.SetActive(false); } }
    void UpdateGuards(int slot, float sign, float d, bool walking)
    {
        if (guards[slot] == null) return;
        foreach (var g in guards[slot])
        {
            if (!g.t.gameObject.activeSelf) g.t.gameObject.SetActive(true);
            float floor = 3.85f + g.b * 0.6f, dg = Mathf.Max(d + g.b, floor);
            bool moving = walking && dg > floor + 0.05f;
            g.t.position = new Vector3(g.x, TerrainY(dg), sign * dg);
            g.t.rotation = Quaternion.LookRotation(new Vector3(0, 0, -sign));
            if (g.actor != null) g.actor.Play(moving && bodyguardWalkClip != null ? 1 : 0);
            else if (g.legL != null)
            {
                float sw = moving ? Mathf.Sin(Time.time * 7f + g.phase) * 28f : 0f;
                g.legL.localRotation = Quaternion.Euler(sw, 0, 0); g.legR.localRotation = Quaternion.Euler(-sw, 0, 0);
                g.armL.localRotation = Quaternion.Euler(-sw * 0.7f, 0, 0); g.armR.localRotation = Quaternion.Euler(sw * 0.7f, 0, 0);
            }
        }
    }

    bool arrived, entryDone;
    void UpdateEntrance()
    {
        bool on = m.State == MatchState.Entrance;
        if (entranceSpot != null) entranceSpot.enabled = on;
        entranceCamOn = on;
        for (int k = 0; k < 2; k++) if (carpets[k] != null) carpets[k].SetActive(on);
        if (!on) { if (entSlot != -1) ParkGuards(); entSlot = -1; return; }
        AnimateLamps();
        int slot = m.EntranceSlot; bool isA = slot == 1; Fighter f = isA ? A : B, other = isA ? B : A;
        float sign = isA ? -1f : 1f, dt = Time.deltaTime;
        float et = m.EntranceTime, T = m.entranceSeconds;
        const float edgeD = 3.7f, ringD = 1.2f;                                              // the ring edge, and where he ends up inside
        bool hasClip = f.entranceClip != null;
        float clipLen = hasClip ? Mathf.Min(f.entranceClip.length, entryClipMax) : 0f;
        float walkEnd = Mathf.Max(1.5f, T * 0.85f - clipLen);                                // walk down the carpet first ...
        float u = Mathf.Clamp01(et / T);
        float d;
        if (hasClip)
        {
            if (et < walkEnd) d = Mathf.Lerp(StartD(), edgeD, et / walkEnd);
            else d = Mathf.Lerp(edgeD, ringD, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((et - walkEnd) / Mathf.Max(0.1f, clipLen))));   // ... then the entry clip carries him into the ring
        }
        else d = Mathf.Lerp(StartD(), ringD, Mathf.Clamp01(et / (T * 0.85f)));
        if (entSlot != slot)
        {
            entSlot = slot; entranceY = TerrainY(StartD()); GameAudio.CrowdReact(isA, false);
            f.SetRobe(entranceCapes); ParkGuards(); arrived = false; entryDone = false;
            Debug.Log("Entrance: " + f.name + " starts at height " + entranceY.ToString("0.00") + ", entry clip: " + (hasClip ? f.entranceClip.name : "none"));
            if (mainCam != null) { mainCam.transform.position = new Vector3(0.7f, entranceY + 1.6f, sign * (StartD() - 3.4f)); }
        }
        bool walking = !hasClip ? et < T * 0.85f : et < walkEnd;
        if (!arrived && !walking)                                                            // he has reached the ring: NOW the show happens
        {
            arrived = true; burst += 16; GameAudio.CrowdReact(isA, false);
            // Play the clip at whatever speed makes it finish exactly when he reaches the ring.
            // Before this it always ran at speed 1 and was simply cut off at clipLen, so with the
            // 7.30 s Mixamo clip in a 3.5 s window the motion never matched where he actually was.
            if (hasClip) f.PlayOverride(f.entranceClip, f.entranceClip.length / Mathf.Max(0.1f, clipLen));
        }
        entranceY = Mathf.MoveTowards(entranceY, TerrainY(d), 3.5f * dt);
        Vector3 pos = new Vector3(0f, entranceY, sign * d);
        f.transform.position = pos; f.hasFaceTarget = true; f.faceTarget = pos + new Vector3(0, 0, -sign * 5f);
        if (walking) f.SetPose(Move.Forward);
        else if (hasClip) { if (!entryDone && et >= walkEnd + clipLen) { entryDone = true; f.EndOverride(); } }
        else f.SetPose(Move.Idle);
        f.SetRobe(entranceCapes && u < 0.9f);
        UpdateGuards(slot, sign, d, walking);
        if (slot == 0) { A.transform.position = Match.StartA; A.hasFaceTarget = false; A.SetPose(Move.Idle); }
        else { B.transform.position = Match.StartB; B.hasFaceTarget = false; B.SetPose(Move.Idle); }
        if (other != null) other.offRing = true;
        float prog = Mathf.Clamp01((StartD() - d) / (StartD() - ringD));
        float camDist = Mathf.Lerp(3.4f, 1.9f, prog * prog);
        entranceCamPos = pos + new Vector3(0.7f, 1.55f, -sign * camDist); entranceCamLook = pos + Vector3.up * 1.25f;
        if (entranceSpot != null)
        {
            Vector3 sp = pos + new Vector3(0.6f, 7.5f, 0.4f); entranceSpot.transform.position = sp;
            entranceSpot.transform.rotation = Quaternion.LookRotation(pos + Vector3.up * 0.6f - sp);
        }
    }
}
