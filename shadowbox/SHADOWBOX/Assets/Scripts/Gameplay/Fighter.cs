using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.InputSystem;
using UnityEngine.Playables;

// New controllers are added at the END so values you already set in the Inspector do not change.
public enum Controller { Human, BotRandom, BotAdvance, BotRetreat, External, BotTurtle, BotFlurry }

[RequireComponent(typeof(Animator))]
public class Fighter : MonoBehaviour
{
    public const int ObsSize = 24;
    public static event System.Action<Fighter, Fighter, bool> HitLanded;   // attacker, victim, knockedOut
    [HideInInspector] public bool frozen;
    [HideInInspector] public bool offRing;              // true during the walk-out: no ring clamp
    public bool Ready { get { return !calibrating; } }               // Match freezes both fighters between rounds
    [HideInInspector] public bool hasFaceTarget; [HideInInspector] public Vector3 faceTarget;
    public Fighter opponent;
    public Controller controller = Controller.BotAdvance;
    public AnimationClip[] clips = new AnimationClip[Moves.Count];   // same order as the Move enum
    public float walkSpeed = 1.6f, ringHalf = 2.8f, hitRadius = 0.45f;

    [Header("Training / Pi mode (leave OFF during Part 3)")]
    public bool analyticHits = false;     // hit = distance between the fighters, not the glove bone (needed for fast, stable training)
    public float analyticReach = 1.45f;   // how close the fighters must be for a punch to land when analyticHits is ON
    public bool fixedStep = false;        // run the fight in FixedUpdate (50 steps per game second) instead of every frame

    [Header("Look")]
    public bool buildGloves = true;
    public Color gloveColor = new Color(0.8f, 0.05f, 0.08f);
    public Color robeColor = new Color(0.35f, 0.02f, 0.04f);   // entrance cape and hood
    public bool hood = false;             // a hood with the entrance cape (off by default)
    public AnimationClip entranceClip;    // optional Mixamo clip played once when this fighter appears at the top of the walk-in (no skin needed)
    public AnimationClip sitClip;         // optional Mixamo sitting clip, used in the corner break (no clip = he stands by the stool)

    [Header("Punch direction (automatic)")]
    public bool autoAim = true;           // at Play, measures every punch clip and turns the body so the glove travels straight at the opponent
    public float[] aimYaw = new float[Moves.Count];   // filled in automatically (degrees per move). Look at them in the Console when you press Play.

    [Header("Spacing")]
    public float minGap = 1.1f;           // fighters can never stand closer than this (metres)
    public float maxPunchRange = 1.6f;    // a glove-bone punch cannot land from further away than this

    [Header("Punch feel")]
    public float punchSpeed = 1f;         // 1 = play each Mixamo punch at its natural speed. Below 1 = slower, above 1 = faster.
    public float yawOffset = 0f;          // extra turn added to every move on top of the automatic aim. Leave at 0.
    public float recoveryLock = 0.3f;     // after a punch you can act again once this fraction of its recovery has passed (0 = instantly, 1 = wait the full animation)
    public float hitAngle = 35f;          // (no longer used: a punch now lands by distance, see Resolve)
    public bool aimAssist = true;         // while a straight punch is extending, turns the body so the glove really ends up pointing at the opponent
    public bool gloveCheck = false;       // OFF = a punch lands when the opponent is in range (reliable). ON = also needs the glove bone to touch him.

    [Header("Bot defence (BotAdvance)")]
    public float botBlock = 0.35f;        // chance the bot blocks a punch the moment it starts
    public float botDodge = 0.2f;         // chance the bot slips a head punch instead (body punches can only be blocked)

    [Header("Hit reactions (clips are optional)")]
    public AnimationClip hitHeadClip, hitBodyClip, knockoutClip;
    public float stunHead = 0.45f, stunBody = 0.40f;   // seconds the victim cannot act after being hit
    public float knockback = 0.15f;       // metres the victim is pushed back
    public bool hitInterrupts = true;     // true: a hit cancels the victim's own punch, false: only reacts when the victim is not mid-punch

    [Header("Debugging")]
    public bool debugStamina = false;     // prints every move that costs stamina to the Console

    [HideInInspector] public float damageMul = 1f;   // combo bonus, set by ComboSystem; 1 = normal
    public float health = 100f, stamina = 100f;
    public int landed;
    public Move current = Move.Idle;
    public float moveTime;

    Animator anim; PlayableGraph graph; AnimationPlayableOutput output;
    Transform rHand, lHand, head, chest;
    Move wanted = Move.Idle, botMove = Move.Idle;
    float botTimer; bool hitThisMove;
    float cStart, cActive, cRec;          // this move's phase lengths in seconds, scaled to the real clip length
    float stun;                           // seconds of hit-stun left
    bool calibrating, glovesBuilt; int calIdx = -1; float calElapsed, calBestD, calBestA; const float CalSpeed = 4f;
    AnimationClipPlayable calCp; System.Text.StringBuilder calLog;
    GameObject hoodGo, capeGo; Mesh capeMesh; Vector3[] capeV; Vector3 capeLast; float capeSpeed; const int CapeCols = 10, CapeRows = 14;
    bool swingPending;                    // true while a punch has not yet reported hit or miss
    bool botSawPunch; float liveYaw;                        // extra turn applied by the aim assist during the current punch

    void Start()
    {
        anim = GetComponent<Animator>();
        anim.applyRootMotion = false;
        if (aimYaw == null || aimYaw.Length != Moves.Count) aimYaw = new float[Moves.Count];
        if (clips == null || clips.Length != Moves.Count) System.Array.Resize(ref clips, Moves.Count);
        rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        head = anim.GetBoneTransform(HumanBodyBones.Head);
        chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        if (chest == null) chest = anim.GetBoneTransform(HumanBodyBones.Spine);
        graph = PlayableGraph.Create("Fighter_" + name);
        output = AnimationPlayableOutput.Create(graph, "Anim", anim);
        graph.Play();
        Play(Move.Idle);
        if (autoAim) { calibrating = true; calIdx = -1; calLog = new System.Text.StringBuilder(name + " auto-aim (turn in degrees, glove reach in metres): "); NextCal(); }
    }
    void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

    void Play(Move m)
    {
        current = m; moveTime = 0f; hitThisMove = false; swingPending = Moves.Info[(int)m].punch; liveYaw = 0f;
        var info = Moves.Info[(int)m];
        var clip = clips[(int)m];
        bool committed = Moves.IsCommitted(m);
        if (committed)
        {
            // The numbers in Moves.cs are used as RATIOS (startup : active : recovery). The real length comes from the clip,
            // so the whole animation always plays from first frame to last.
            float tableTotal = info.startup + info.active + info.recovery;
            float total = (clip != null && clip.length > 0.05f) ? clip.length / Mathf.Max(0.1f, punchSpeed) : tableTotal;
            float f = tableTotal > 0.0001f ? total / tableTotal : 1f;
            cStart = info.startup * f; cActive = info.active * f; cRec = info.recovery * f;
        }
        if (committed) SnapFace();
        PlayClip(clip, committed ? punchSpeed : 1f);
    }

    AnimationClipPlayable PlayClip(AnimationClip clip, float speed)
    {
        if (!graph.IsValid() || clip == null) return default(AnimationClipPlayable);
        var old = output.GetSourcePlayable();
        var cp = AnimationClipPlayable.Create(graph, clip);
        cp.SetSpeed(speed);
        output.SetSourcePlayable(cp);
        if (old.IsValid()) graph.DestroyPlayable(old);
        return cp;
    }

    // Auto-aim: each punch clip is played quickly while the game is loading, and every frame we record where the glove is
    // relative to the shoulder. The direction at full extension is the way that punch really travels.
    void NextCal()
    {
        if (calIdx >= 0)
        {
            if (calBestD < 0.2f || Mathf.Abs(calBestA) > 75f) { aimYaw[calIdx] = 0f; calLog.Append((Move)calIdx).Append(" REJECTED(angle ").Append(calBestA.ToString("0")).Append(", reach ").Append(calBestD.ToString("0.00")).Append(") | "); }
            else { aimYaw[calIdx] = -calBestA; calLog.Append((Move)calIdx).Append(' ').Append((-calBestA).ToString("0")).Append(" (reach ").Append(calBestD.ToString("0.00")).Append(") | "); }
        }
        do { calIdx++; } while (calIdx < Moves.Count && !(Moves.Info[calIdx].punch && clips[calIdx] != null));
        if (calIdx >= Moves.Count) { calibrating = false; Debug.Log(calLog.ToString()); Play(Move.Idle); return; }
        calCp = PlayClip(clips[calIdx], CalSpeed); calBestD = -1f; calBestA = 0f; calElapsed = 0f;
    }
    void CalSample()
    {
        var info = Moves.Info[calIdx];
        Transform hand = info.rightHand ? rHand : lHand;
        Transform shoulder = anim.GetBoneTransform(info.rightHand ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
        if (hand == null || shoulder == null) { calElapsed = 999f; return; }
        Vector3 v = transform.InverseTransformPoint(hand.position) - transform.InverseTransformPoint(shoulder.position);
        v.y = 0f;
        if (v.magnitude > calBestD) { calBestD = v.magnitude; calBestA = Vector3.SignedAngle(Vector3.forward, v, Vector3.up); }
    }
    void LateUpdate()
    {
        if (!glovesBuilt && buildGloves && rHand != null && lHand != null) BuildGloves();
        if (capeMesh != null && capeGo != null && capeGo.activeSelf) ShapeCape();
        if (!calibrating) { AimAssist(); return; }
        var clip = clips[calIdx];
        if (calElapsed > 0f) CalSample();            // skip the first frame: the graph has not played the new clip yet
        calElapsed += Time.deltaTime;
        if (calElapsed * CalSpeed >= clip.length) NextCal();
    }

    // While a straight punch is out, look at where the glove really is and turn the whole body until it points at the opponent.
    // This does not depend on the auto-aim numbers being right, so punches can never fly off to the side.
    void AimAssist()
    {
        if (!aimAssist || opponent == null || stun > 0f || health <= 0f || !Moves.IsCommitted(current)) return;
        var info = Moves.Info[(int)current];
        if (!info.punch || Phase >= 2) return;
        if (current == Move.LeadHook || current == Move.RearHook) return;     // hooks swing wide on purpose
        Transform hand = info.rightHand ? rHand : lHand; if (hand == null) return;
        Vector3 h = hand.position - transform.position; h.y = 0f;
        Vector3 to = opponent.transform.position - transform.position; to.y = 0f;
        if (h.magnitude < 0.4f || to.sqrMagnitude < 1e-4f) return;
        float err = Vector3.SignedAngle(h, to, Vector3.up);
        float step = Mathf.Clamp(err * Mathf.Min(1f, 15f * Time.deltaTime), -400f * Time.deltaTime, 400f * Time.deltaTime);
        float nl = Mathf.Clamp(liveYaw + step, -80f, 80f); step = nl - liveYaw; liveYaw = nl;
        transform.rotation = Quaternion.Euler(0f, step, 0f) * transform.rotation;
    }

    // ---------- gloves ----------
    Material MakeMat(Color c, float smooth)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit"); if (sh == null) sh = Shader.Find("Standard");
        var mt = new Material(sh); mt.color = c;
        if (mt.HasProperty("_Smoothness")) mt.SetFloat("_Smoothness", smooth);
        return mt;
    }
    Transform Part(PrimitiveType t, Transform parent, Vector3 worldSize, Vector3 localOffsetMetres, Material mt)
    {
        var go = GameObject.CreatePrimitive(t); var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
        go.GetComponent<Renderer>().sharedMaterial = mt;
        go.transform.SetParent(parent, false);
        Vector3 ls = parent.lossyScale; ls = new Vector3(Mathf.Max(ls.x, 1e-4f), Mathf.Max(ls.y, 1e-4f), Mathf.Max(ls.z, 1e-4f));
        go.transform.localPosition = new Vector3(localOffsetMetres.x / ls.x, localOffsetMetres.y / ls.y, localOffsetMetres.z / ls.z);
        go.transform.localScale = new Vector3(worldSize.x / ls.x, worldSize.y / ls.y, worldSize.z / ls.z);
        return go.transform;
    }
    void BuildGloves()
    {
        glovesBuilt = true;
        var red = MakeMat(gloveColor, 0.45f); var white = MakeMat(Color.white, 0.3f);
        for (int s2 = 0; s2 < 2; s2++)
        {
            bool right = s2 == 0;
            Transform hand = right ? rHand : lHand;
            Transform mid = anim.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            Vector3 dir = (mid != null && (mid.position - hand.position).sqrMagnitude > 1e-6f) ? (mid.position - hand.position).normalized : transform.forward;
            var g = new GameObject(name + (right ? "_GloveR" : "_GloveL")).transform;
            g.SetParent(hand, true); g.position = hand.position + dir * 0.09f; g.rotation = Quaternion.LookRotation(dir, transform.up);
            Part(PrimitiveType.Sphere, g, new Vector3(0.20f, 0.18f, 0.25f), Vector3.zero, red);                       // fist
            Part(PrimitiveType.Sphere, g, new Vector3(0.09f, 0.09f, 0.14f), new Vector3(right ? -0.08f : 0.08f, -0.03f, -0.03f), red);   // thumb
            Part(PrimitiveType.Cylinder, g, new Vector3(0.14f, 0.05f, 0.14f), new Vector3(0, 0, -0.14f), white).localRotation = Quaternion.Euler(90, 0, 0);  // cuff
        }
    }

    // ---------- entrance robe: cape and hood ----------
    public void SetRobe(bool on)
    {
        if (on && capeGo == null) BuildRobe();
        if (capeGo != null) capeGo.SetActive(on);
        if (hoodGo != null) hoodGo.SetActive(on);
    }
    Mesh DoubleSided(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> tri)
    {
        int n = tri.Count; for (int i = 0; i < n; i += 3) { tri.Add(tri[i]); tri.Add(tri[i + 2]); tri.Add(tri[i + 1]); }
        var me = new Mesh(); me.SetVertices(v); me.SetTriangles(tri, 0); me.RecalculateNormals(); me.RecalculateBounds(); return me;
    }
    void BuildRobe()
    {
        Transform ch = chest != null ? chest : anim.GetBoneTransform(HumanBodyBones.Spine);
        if (ch == null || head == null) return;
        var mt = MakeMat(robeColor, 0.55f); var gold = MakeMat(new Color(1f, 0.78f, 0.22f), 0.8f);
        // cape: a long satin cape with a gold border. It hangs from the shoulders, flutters, and streams back when he walks.
        capeGo = new GameObject(name + "_Cape");
        int n = (CapeCols + 1) * (CapeRows + 1);
        capeV = new Vector3[2 * n];
        var body = new System.Collections.Generic.List<int>(); var trim = new System.Collections.Generic.List<int>();
        for (int j = 0; j < CapeRows; j++) for (int i = 0; i < CapeCols; i++)
        {
            int a0 = j * (CapeCols + 1) + i, b0 = a0 + 1, c0 = a0 + CapeCols + 1, d0 = c0 + 1;
            var list = (i == 0 || i == CapeCols - 1 || j >= CapeRows - 2) ? trim : body;
            list.Add(a0); list.Add(c0); list.Add(b0); list.Add(b0); list.Add(c0); list.Add(d0);                                        // front face
            list.Add(a0 + n); list.Add(b0 + n); list.Add(c0 + n); list.Add(b0 + n); list.Add(d0 + n); list.Add(c0 + n);              // back face (own vertices, so lighting works on both sides)
        }
        capeMesh = new Mesh(); capeMesh.MarkDynamic();
        ShapeCape();
        capeMesh.vertices = capeV; capeMesh.subMeshCount = 2; capeMesh.SetTriangles(body, 0); capeMesh.SetTriangles(trim, 1);
        capeMesh.RecalculateNormals(); capeMesh.RecalculateBounds();
        capeGo.AddComponent<MeshFilter>().sharedMesh = capeMesh;
        var cr = capeGo.AddComponent<MeshRenderer>(); cr.sharedMaterials = new Material[] { mt, gold };
        capeGo.transform.position = ch.position + transform.up * 0.14f - transform.forward * 0.03f; capeGo.transform.rotation = transform.rotation;
        capeGo.transform.SetParent(ch, true);
        capeLast = transform.position;
        if (hood)
        {
        // hood: the back and top of a sphere, open at the front so the face shows
        hoodGo = new GameObject(name + "_Hood");
        var hv = new System.Collections.Generic.List<Vector3>(); var ht = new System.Collections.Generic.List<int>(); var map = new int[13 * 17];
        float R = 0.20f;
        for (int j = 0; j <= 12; j++) for (int i = 0; i <= 16; i++)
        {
            float th = j / 12f * Mathf.PI, ph = i / 16f * Mathf.PI * 2f;
            Vector3 d = new Vector3(Mathf.Sin(th) * Mathf.Sin(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Cos(ph));
            bool keep = d.z < 0.2f && d.y > -0.3f;
            map[j * 17 + i] = keep ? hv.Count : -1; if (keep) hv.Add(d * R);
        }
        for (int j = 0; j < 12; j++) for (int i = 0; i < 16; i++)
        {
            int a0 = map[j * 17 + i], b0 = map[j * 17 + i + 1], c0 = map[(j + 1) * 17 + i], d0 = map[(j + 1) * 17 + i + 1];
            if (a0 >= 0 && c0 >= 0 && b0 >= 0) { ht.Add(a0); ht.Add(c0); ht.Add(b0); }
            if (b0 >= 0 && c0 >= 0 && d0 >= 0) { ht.Add(b0); ht.Add(c0); ht.Add(d0); }
        }
        hoodGo.AddComponent<MeshFilter>().sharedMesh = DoubleSided(hv, ht); hoodGo.AddComponent<MeshRenderer>().sharedMaterial = mt;
        hoodGo.transform.position = head.position + transform.up * 0.10f - transform.forward * 0.02f; hoodGo.transform.rotation = transform.rotation;
        hoodGo.transform.SetParent(head, true);
        }
    }

    void ShapeCape()
    {
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        float sp = Mathf.Clamp((transform.position - capeLast).magnitude / dt, 0f, 3f) / 1.6f; capeLast = transform.position;
        capeSpeed = Mathf.MoveTowards(capeSpeed, Mathf.Clamp01(sp), 3f * dt);
        int n = (CapeCols + 1) * (CapeRows + 1); float t = Time.time;
        for (int j = 0; j <= CapeRows; j++)
        {
            float v = j / (float)CapeRows;
            for (int i = 0; i <= CapeCols; i++)
            {
                float u = i / (float)CapeCols - 0.5f;
                float x = u * (0.52f + 0.5f * v);
                float y = -v * 1.2f;
                float z = -0.06f - 0.09f * Mathf.Cos(u * Mathf.PI) - 0.10f * v * v - capeSpeed * 0.34f * v * v
                          + Mathf.Sin(t * 4.5f + v * 5f + u * 4f) * 0.022f * v * (0.5f + capeSpeed);
                var p = new Vector3(x, y, z);
                capeV[j * (CapeCols + 1) + i] = p; capeV[n + j * (CapeCols + 1) + i] = p;
            }
        }
        capeMesh.vertices = capeV; capeMesh.RecalculateNormals(); capeMesh.RecalculateBounds();
    }

    // ---------- used by Match between rounds ----------
    // speed lets the caller fit a clip to a fixed window. A clip that is longer than the time it
    // is given used to just get cut off part-way, so the motion never lined up with the movement.
    public void PlayOverride(AnimationClip c, float speed = 1f) { if (c == null) return; current = Move.Idle; moveTime = 0f; PlayClip(c, Mathf.Max(0.05f, speed)); }
    public void EndOverride() { Play(Move.Idle); }

    float YawFor(Move m) { return aimYaw[(int)m] + yawOffset; }
    Quaternion WantRotation()
    {
        Vector3 to = (hasFaceTarget ? faceTarget : opponent.transform.position) - transform.position; to.y = 0f;
        if (to.sqrMagnitude < 1e-4f) return transform.rotation;
        return Quaternion.LookRotation(to) * Quaternion.Euler(0f, YawFor(current) + (Moves.IsCommitted(current) ? liveYaw : 0f), 0f);
    }
    void SnapFace() { if (opponent != null) transform.rotation = WantRotation(); }

    // ---- used by Match / ShowBuilder between rounds ----
    public void SetPose(Move m) { if (current != m) Play(m); }
    public void Recover(float heal) { health = Mathf.Min(100f, health + heal); stamina = 100f; stun = 0f; hasFaceTarget = false; Play(Move.Idle); }

    public void ResetState(Vector3 pos)
    {
        health = 100f; stamina = 100f; landed = 0; stun = 0f; hasFaceTarget = false; frozen = false;
        transform.position = pos; wanted = Move.Idle; botMove = Move.Idle; botTimer = 0f;
        Play(Move.Idle);
    }

    public void Request(Move m) { wanted = m; }          // used when controller = External

    public int Phase    // 0 startup, 1 active, 2 recovery (or stunned), 3 free
    {
        get
        {
            if (stun > 0f) return 2;
            if (!Moves.IsCommitted(current)) return 3;
            if (moveTime < cStart) return 0;
            if (moveTime < cStart + cActive) return 1;
            if (moveTime < cStart + cActive + cRec) return 2;
            return 3;
        }
    }
    float Progress()
    {
        float total = cStart + cActive + cRec;
        return (Moves.IsCommitted(current) && total > 0f) ? Mathf.Clamp01(moveTime / total) : 0f;
    }

    void Update() { if (!fixedStep) Tick(Time.deltaTime); }
    void FixedUpdate() { if (fixedStep) Tick(Time.fixedDeltaTime); }

    void Tick(float dt)
    {
        if (opponent == null || calibrating) return;
        moveTime += dt;
        if (health > 0f && !frozen)
        {
            if (stun > 0f)
            {
                stun -= dt;
                if (stun <= 0f) { stun = 0f; Play(Move.Idle); }
            }
            else
            {
                if (Moves.IsCommitted(current) && Phase == 3) Play(Move.Idle);
                switch (controller)
                {
                    case Controller.Human: wanted = ReadHuman(); break;
                    case Controller.External: break;
                    default: wanted = ReadBot(dt); break;
                }
                Act(wanted, dt);
                Resolve();
                if (swingPending && Phase >= 2)          // the active window just closed
                {
                    swingPending = false;
                    if (!hitThisMove) GameAudio.Whoosh(Moves.Info[(int)current].damage / 13f);   // missed: windy swish
                }
            }
        }
        stamina = Mathf.Min(100f, stamina + (current == Move.Block ? 4f : 10f) * dt);
        Face(dt); Clamp(frozen);
    }

    void Act(Move m, float dt)
    {
        if (Moves.IsCommitted(current) && Phase != 3)               // locked into a punch or slip ...
        {
            bool cancel = Phase == 2 && stun <= 0f && m != Move.Idle && m != current && moveTime >= cStart + cActive + cRec * recoveryLock;
            if (!cancel) return;                                    // ... except late in the recovery, when you may move, block, slip or punch again
        }
        var info = Moves.Info[(int)m];
        if (info.stamina > 0f && stamina < info.stamina) m = Move.Idle;
        if (m != current)
        {
            if (debugStamina && Moves.Info[(int)m].stamina > 0f) Debug.Log(name + " spends " + Moves.Info[(int)m].stamina + " stamina on " + m + " (controller " + controller + ")");
            stamina -= Moves.Info[(int)m].stamina; Play(m);
        }
        Vector3 to = opponent.transform.position - transform.position; to.y = 0f;
        Vector3 fwd = to.sqrMagnitude > 1e-4f ? to.normalized : transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd), v = Vector3.zero;
        if (m == Move.Forward && to.magnitude > minGap + 0.05f) v = fwd;
        else if (m == Move.Back) v = -fwd;
        else if (m == Move.StepLeft) v = -right;
        else if (m == Move.StepRight) v = right;
        transform.position += v * walkSpeed * dt;
    }

    void Resolve()      // decides whether a punch lands
    {
        var i = Moves.Info[(int)current];
        if (!i.punch || Phase != 1 || hitThisMove || opponent.health <= 0f) return;
        Vector3 toOpp = opponent.transform.position - transform.position; toOpp.y = 0f;
        if (analyticHits || !gloveCheck)
        {
            if (toOpp.magnitude > (analyticHits ? analyticReach : maxPunchRange)) return;      // in range = it lands
        }
        else
        {
            if (toOpp.magnitude > maxPunchRange) return;
            Transform hand = i.rightHand ? rHand : lHand;
            Transform target = i.body ? opponent.chest : opponent.head;
            if (hand == null || target == null) return;
            Vector3 hp = hand.position, op = opponent.transform.position;
            float horiz = new Vector2(hp.x - op.x, hp.z - op.z).magnitude;
            float lo = target.position.y - (i.body ? 0.40f : 0.35f), hi = target.position.y + (i.body ? 0.30f : 0.25f);
            if (horiz > hitRadius || hp.y < lo || hp.y > hi) return;
        }
        hitThisMove = true;
        opponent.TakeHit(i, this);
    }

    public void TakeHit(MoveInfo i, Fighter from)
    {
        if ((current == Move.SlipLeft || current == Move.SlipRight) && !i.body) return;   // slipped a head punch
        bool blocking = current == Move.Block;
        float dmg = i.damage * (blocking ? 0.2f : 1f) * Mathf.Max(0.1f, from.damageMul);
        health = Mathf.Max(0f, health - dmg);
        from.landed++;
        Vector3 away = transform.position - from.transform.position; away.y = 0f;
        if (away.sqrMagnitude > 1e-4f) transform.position += away.normalized * (blocking ? knockback * 0.3f : knockback);
        bool ko = health <= 0f;
        GameAudio.Hit(i.body, i.damage, blocking);
        bool byPlayer = from.controller == Controller.Human || from.controller == Controller.External;
        if (ko) GameAudio.Roar(1f);
        else if (!blocking) GameAudio.Roar(Mathf.Clamp01(0.35f + i.damage / 20f) * (byPlayer ? 1f : 0.75f));
        if (HitLanded != null) HitLanded(from, this, ko);
        if (ko) { current = Move.Idle; stun = 0f; swingPending = false; PlayClip(knockoutClip, 1f); return; }
        if (!blocking && (hitInterrupts || !Moves.IsCommitted(current))) React(i.body);
    }

    void React(bool body)
    {
        stun = body ? stunBody : stunHead; swingPending = false;
        current = Move.Idle; moveTime = 0f; hitThisMove = false;
        PlayClip(body ? hitBodyClip : hitHeadClip, 1f);       // no clip assigned = still stunned, just no animation
    }

    void Face(float dt)
    {
        Vector3 to = (hasFaceTarget ? faceTarget : opponent.transform.position) - transform.position; to.y = 0f;
        if (to.sqrMagnitude < 1e-4f) return;
        bool thrown = Moves.IsCommitted(current) && Phase != 0 && Phase != 3;
        if (thrown) return;                                                  // once a punch is thrown, the body stays pointed where it started
        float rate = (Moves.IsCommitted(current) && Phase == 0) ? 30f : 10f;
        transform.rotation = Quaternion.Slerp(transform.rotation, WantRotation(), Mathf.Min(1f, rate * dt));
    }
    void Clamp(bool skipGap)
    {
        if (offRing) return;
        var p = transform.position;
        if (!skipGap && opponent != null)
        {
            Vector3 d = p - opponent.transform.position; d.y = 0f;
            float dist = d.magnitude;
            if (dist < minGap && dist > 1e-3f) p += d / dist * ((minGap - dist) * 0.5f);   // never overlap the opponent
        }
        p.x = Mathf.Clamp(p.x, -ringHalf, ringHalf); p.z = Mathf.Clamp(p.z, -ringHalf, ringHalf); p.y = 0f;
        transform.position = p;
    }

    Move ReadHuman()
    {
        var g = Gamepad.current; var k = Keyboard.current;
        if (g != null)
        {
            bool lt = g.leftTrigger.ReadValue() > 0.5f;
            if (g.buttonSouth.wasPressedThisFrame) return lt ? Move.BodyJab : Move.Jab;
            if (g.buttonWest.wasPressedThisFrame) return Move.LeadHook;
            if (g.buttonNorth.wasPressedThisFrame) return Move.RearHook;
            if (g.leftShoulder.wasPressedThisFrame) return Move.LeadUpper;
            if (g.rightShoulder.wasPressedThisFrame) return Move.RearUpper;
            if (g.dpad.left.wasPressedThisFrame) return Move.SlipLeft;
            if (g.dpad.right.wasPressedThisFrame) return Move.SlipRight;
            if (g.rightTrigger.ReadValue() > 0.5f) return Move.Block;
            Vector2 s = g.leftStick.ReadValue();
            if (s.magnitude > 0.4f)
            {
                if (Mathf.Abs(s.y) > Mathf.Abs(s.x)) return s.y > 0f ? Move.Forward : Move.Back;
                return s.x > 0f ? Move.StepRight : Move.StepLeft;
            }
        }
        if (k != null)   // keyboard fallback, hold Shift for body shots
        {
            bool body = k.leftShiftKey.isPressed;
            if (k.jKey.wasPressedThisFrame) return body ? Move.BodyJab : Move.Jab;
            if (k.uKey.wasPressedThisFrame) return Move.LeadHook;
            if (k.iKey.wasPressedThisFrame) return Move.RearHook;
            if (k.oKey.wasPressedThisFrame) return Move.LeadUpper;
            if (k.pKey.wasPressedThisFrame) return Move.RearUpper;
            if (k.qKey.wasPressedThisFrame) return Move.SlipLeft;
            if (k.eKey.wasPressedThisFrame) return Move.SlipRight;
            if (k.bKey.isPressed) return Move.Block;
            if (k.wKey.isPressed) return Move.Forward;
            if (k.sKey.isPressed) return Move.Back;
            if (k.aKey.isPressed) return Move.StepLeft;
            if (k.dKey.isPressed) return Move.StepRight;
        }
        return Move.Idle;
    }

    Move ReadBot(float dt)
    {
        botTimer -= dt;
        float dist = Vector3.Distance(transform.position, opponent.transform.position);
        if (controller == Controller.BotAdvance)                  // the bot watches your punches and reacts the moment one starts
        {
            var oi = Moves.Info[(int)opponent.current];
            bool incoming = oi.punch && opponent.Phase <= 1 && dist < maxPunchRange + 0.4f;
            if (!incoming) botSawPunch = false;
            else if (!botSawPunch)
            {
                botSawPunch = true; float r = Random.value;
                if (r < botBlock) { botMove = Move.Block; botTimer = 0.45f; return botMove; }
                if (!oi.body && r < botBlock + botDodge && stamina >= Moves.Info[(int)Move.SlipLeft].stamina)
                { botMove = Random.value < 0.5f ? Move.SlipLeft : Move.SlipRight; botTimer = 0.45f; return botMove; }
            }
        }
        if (botTimer > 0f) return botMove;
        bool cornered = Mathf.Abs(transform.position.x) > ringHalf - 0.15f || Mathf.Abs(transform.position.z) > ringHalf - 0.15f;
        switch (controller)
        {
            case Controller.BotRandom: botTimer = Random.Range(0.15f, 0.5f); botMove = (Move)Random.Range(0, Moves.Count); break;
            case Controller.BotAdvance: botTimer = 0.4f; botMove = dist > 1.25f ? Move.Forward : (Random.value < 0.5f ? Move.Jab : Move.Cross); break;
            case Controller.BotRetreat: botTimer = 0.4f; botMove = dist < 1.6f ? (cornered ? Move.Jab : Move.Back) : Move.Idle; break;
            // held-out bots, used ONLY to tune the out-of-distribution monitor (never train against them)
            case Controller.BotTurtle:
                botTimer = 0.3f;
                botMove = dist < 1.2f ? (Random.value < 0.35f ? Move.BodyJab : Move.Block) : (dist > 2.2f ? Move.Forward : Move.Block);
                break;
            case Controller.BotFlurry:
                botTimer = 0.2f;
                botMove = dist > 1.2f ? Move.Forward : (Move)Random.Range((int)Move.LeadHook, (int)Move.RearUpper + 1);
                break;
        }
        return botMove;
    }

    public void Observe(float[] o)    // 24 numbers, all roughly in 0..1
    {
        Vector3 d = opponent.transform.position - transform.position; d.y = 0f;
        Vector3 local = Quaternion.Inverse(transform.rotation) * d;
        var oi = Moves.Info[(int)opponent.current];
        Vector3 p = transform.position; float R = 2f * ringHalf; int k = 0;
        o[k++] = health / 100f;            o[k++] = stamina / 100f;
        o[k++] = opponent.health / 100f;   o[k++] = opponent.stamina / 100f;
        o[k++] = local.x / R;              o[k++] = local.z / R;
        o[k++] = d.magnitude / (R * 1.414f);
        o[k++] = (p.x + ringHalf) / R;     o[k++] = (ringHalf - p.x) / R;
        o[k++] = (p.z + ringHalf) / R;     o[k++] = (ringHalf - p.z) / R;
        o[k++] = (int)current / 15f;       o[k++] = Phase / 3f;
        o[k++] = (int)opponent.current / 15f; o[k++] = opponent.Phase / 3f;
        o[k++] = Progress();               o[k++] = opponent.Progress();
        o[k++] = current == Move.Block ? 1f : 0f;
        o[k++] = opponent.current == Move.Block ? 1f : 0f;
        o[k++] = oi.punch ? 1f : 0f;       o[k++] = oi.body ? 1f : 0f;     o[k++] = oi.rightHand ? 1f : 0f;
        o[k++] = Match.I.TimeLeft / Match.I.roundSeconds;
        o[k++] = Mathf.Clamp((landed - opponent.landed) / 20f, -1f, 1f);
    }
}
