using UnityEngine;

// Builds a boxing ring (canvas, apron, corner posts, three ropes per side), four bleachers with a bobbing crowd,
// and arena lighting when you press Play. Everything goes under one object called "Arena",
// so you can switch the whole thing off to train the AI faster.
public class RingBuilder : MonoBehaviour
{
    [Header("Ring")]
    public float ringHalf = 3.2f;            // the ring floor is 2 x this wide. Fighters stop at 2.8, so the ropes sit just outside.
    public bool removeOldRing = true;        // hides the plain cube called "Ring"
    [Header("Crowd")]
    public bool buildCrowd = true;
    public int rowsPerSide = 6, seatsPerRow = 18;
    public float crowdStart = 5.5f, rowSpacing = 1.1f, rowRise = 0.55f;
    [Header("Lights")]
    public bool buildLights = true;
    public float spotIntensity = 80f;        // if the ring is too dark or washed out, change this number
    public float glowIntensity = 25f;

    Transform arena;
    Transform[] bodies, heads; Vector3[] bodyBase, headBase; float[] phase;
    float excitement; int lastLanded;

    Material Mat(Color c, float smooth = 0.3f, float metal = 0f)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        var m = new Material(sh); m.color = c;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        return m;
    }

    GameObject Prim(Transform parent, PrimitiveType t, string n, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null)
    {
        var go = GameObject.CreatePrimitive(t); go.name = n; go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localScale = scale;
        if (rot.HasValue) go.transform.localRotation = rot.Value;
        var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }

    void Start()
    {
        arena = new GameObject("Arena").transform;
        if (removeOldRing) { var old = GameObject.Find("Ring"); if (old != null) old.SetActive(false); }
        BuildRing();
        if (buildCrowd) BuildCrowd();
        if (buildLights) BuildLights();
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.07f, 0.07f, 0.09f);
        var cam = Camera.main;
        if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.015f, 0.015f, 0.02f); cam.nearClipPlane = 0.1f; }
    }

    void BuildRing()
    {
        float h = ringHalf, size = h * 2f;
        var canvas = Mat(new Color(0.80f, 0.78f, 0.72f), 0.15f);
        var apron = Mat(new Color(0.50f, 0.04f, 0.06f), 0.25f);
        var postM = Mat(new Color(0.10f, 0.10f, 0.12f), 0.7f, 0.7f);
        var padM = Mat(new Color(0.75f, 0.05f, 0.08f), 0.35f);
        Prim(arena, PrimitiveType.Cube, "Ring_Canvas", new Vector3(0f, -0.1f, 0f), new Vector3(size, 0.2f, size), canvas);
        Prim(arena, PrimitiveType.Cube, "Ring_Apron", new Vector3(0f, -0.35f, 0f), new Vector3(size + 1.0f, 0.3f, size + 1.0f), apron);
        float[] ry = { 0.55f, 0.95f, 1.35f };
        Color[] rc = { new Color(0.9f, 0.9f, 0.9f), new Color(0.85f, 0.05f, 0.08f), new Color(0.9f, 0.9f, 0.9f) };
        for (int i = 0; i < 3; i++)
        {
            var rm = Mat(rc[i], 0.5f);
            for (int s = -1; s <= 1; s += 2)
            {
                Prim(arena, PrimitiveType.Cylinder, "Rope", new Vector3(0f, ry[i], s * h), new Vector3(0.05f, h, 0.05f), rm, Quaternion.Euler(0f, 0f, 90f));
                Prim(arena, PrimitiveType.Cylinder, "Rope", new Vector3(s * h, ry[i], 0f), new Vector3(0.05f, h, 0.05f), rm, Quaternion.Euler(90f, 0f, 0f));
            }
        }
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Prim(arena, PrimitiveType.Cylinder, "Post", new Vector3(sx * h, 0.8f, sz * h), new Vector3(0.14f, 0.8f, 0.14f), postM);
                Prim(arena, PrimitiveType.Cube, "CornerPad", new Vector3(sx * (h - 0.05f), 0.95f, sz * (h - 0.05f)), new Vector3(0.3f, 0.95f, 0.3f), padM);
            }
    }

    void BuildCrowd()
    {
        Color[] shirts = { new Color(0.8f, 0.1f, 0.1f), new Color(0.1f, 0.2f, 0.7f), new Color(0.9f, 0.9f, 0.9f), new Color(0.1f, 0.1f, 0.1f),
                           new Color(0.9f, 0.7f, 0.1f), new Color(0.1f, 0.5f, 0.2f), new Color(0.5f, 0.2f, 0.6f), new Color(0.9f, 0.4f, 0.1f) };
        Color[] skins = { new Color(0.96f, 0.80f, 0.69f), new Color(0.80f, 0.60f, 0.45f), new Color(0.55f, 0.38f, 0.26f), new Color(0.36f, 0.23f, 0.15f) };
        var shirtM = new Material[shirts.Length]; for (int i = 0; i < shirts.Length; i++) shirtM[i] = Mat(shirts[i], 0.2f);
        var skinM = new Material[skins.Length]; for (int i = 0; i < skins.Length; i++) skinM[i] = Mat(skins[i], 0.3f);
        var stepM = Mat(new Color(0.12f, 0.12f, 0.15f), 0.2f);
        int total = 4 * rowsPerSide * seatsPerRow, n = 0;
        bodies = new Transform[total]; heads = new Transform[total]; bodyBase = new Vector3[total]; headBase = new Vector3[total]; phase = new float[total];
        for (int side = 0; side < 4; side++)
        {
            var g = new GameObject("Crowd_" + side).transform; g.SetParent(arena, false); g.localRotation = Quaternion.Euler(0f, side * 90f, 0f);
            for (int r = 0; r < rowsPerSide; r++)
            {
                float d = crowdStart + r * rowSpacing, y = r * rowRise;
                Prim(g, PrimitiveType.Cube, "Step", new Vector3(0f, y - 0.5f, d), new Vector3(seatsPerRow * 0.95f, 1.0f, rowSpacing), stepM);
                for (int i = 0; i < seatsPerRow; i++)
                {
                    float x = (i - (seatsPerRow - 1) * 0.5f) * 0.9f + Random.Range(-0.1f, 0.1f);
                    var b = Prim(g, PrimitiveType.Capsule, "Fan", new Vector3(x, y + 0.5f, d), new Vector3(0.5f, 0.45f, 0.5f), shirtM[Random.Range(0, shirtM.Length)]);
                    var hd = Prim(g, PrimitiveType.Sphere, "Head", new Vector3(x, y + 1.1f, d), new Vector3(0.3f, 0.3f, 0.3f), skinM[Random.Range(0, skinM.Length)]);
                    bodies[n] = b.transform; heads[n] = hd.transform; bodyBase[n] = b.transform.localPosition; headBase[n] = hd.transform.localPosition; phase[n] = Random.Range(0f, 6.28f); n++;
                }
            }
        }
    }

    void BuildLights()
    {
        float h = ringHalf * 0.9f;
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                var go = new GameObject("Spot"); go.transform.SetParent(arena, false);
                go.transform.localPosition = new Vector3(sx * h, 7f, sz * h);
                go.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 0.5f, 0f) - go.transform.position);
                var l = go.AddComponent<Light>(); l.type = LightType.Spot; l.spotAngle = 60f; l.innerSpotAngle = 35f; l.range = 22f;
                l.intensity = spotIntensity; l.color = new Color(1f, 0.95f, 0.85f); l.shadows = (sx == sz) ? LightShadows.Soft : LightShadows.None;
                var gl = new GameObject("Glow"); gl.transform.SetParent(arena, false);
                gl.transform.localPosition = new Vector3(sx * 8f, 4f, sz * 8f);
                var p = gl.AddComponent<Light>(); p.type = LightType.Point; p.range = 16f; p.intensity = glowIntensity; p.color = new Color(0.35f, 0.4f, 0.8f);
            }
    }

    void Update()
    {
        if (bodies == null) return;
        if (Match.I != null)
        {
            int landed = Match.I.a.landed + Match.I.b.landed;
            if (landed > lastLanded) excitement = 1f;           // the crowd jumps when a punch lands
            lastLanded = landed;
        }
        excitement = Mathf.MoveTowards(excitement, 0f, Time.deltaTime * 0.6f);
        float amp = 0.03f + 0.18f * excitement, t = Time.time;
        for (int i = 0; i < bodies.Length; i++)
        {
            float bob = Mathf.Abs(Mathf.Sin(t * (2f + 3f * excitement) + phase[i])) * amp;
            bodies[i].localPosition = bodyBase[i] + Vector3.up * bob;
            heads[i].localPosition = headBase[i] + Vector3.up * bob;
        }
    }
}
