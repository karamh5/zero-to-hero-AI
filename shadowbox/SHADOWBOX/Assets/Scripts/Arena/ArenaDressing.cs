using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================================
//  ARENA DRESSING - real CC0 photo-scanned materials + a broadcast arena build
//  Put this on the SAME object as ShowGraphics, in the SHOW scene only.
// ============================================================================
//
//  Runs AFTER ShowGraphics and replaces its procedurally generated materials with real
//  photo-scanned PBR textures from ambientCG, plus a Poly Haven HDRI for image-based lighting.
//  Everything here is CC0 - see docs/ASSET_LICENSES.md.
//
//  WHY THIS IS A SEPARATE COMPONENT (again):
//    * ShowGraphics' procedural materials remain the fallback. If the ThirdParty folder is
//      missing - and it IS gitignored, so a fresh clone will not have it - this component
//      quietly does nothing and the game still looks like it did. Nothing breaks.
//    * Switch this object off and you are back to the procedural look.
//
//  WHY TEXTURES ARE LOADED AT RUNTIME rather than imported as Unity assets:
//    The ThirdParty folder is gitignored to keep the repo small. Runtime loading means the
//    scene holds no asset references into it, so the project opens cleanly without it.
//
public class ArenaDressing : MonoBehaviour
{
    [Header("Source folders (relative to Assets/)")]
    public string ambientCgDir = "ThirdParty/ambientCG";
    public string polyHavenDir = "ThirdParty/PolyHaven";
    public string hdriFile = "studio_small_09_2k.hdr";

    [Header("What to build")]
    public bool photoMaterials = true;   // swap in the scanned PBR sets
    public bool hdriLighting = true;     // image-based ambient + reflections
    public bool truss = true;            // overhead lighting rig
    public bool barricades = true;       // ringside barricades
    public bool entranceRamp = true;     // WWE-style ramp and stage
    public bool ringSkirt = true;        // apron skirt around the ring

    [Header("Tuning")]
    [Range(0f, 2f)] public float ambientFromHdri = 0.35f;
    public float canvasTiling = 4f;
    public float floorTiling = 14f;

    string Root { get { return Application.dataPath.Replace('\\', '/'); } }

    readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

    IEnumerator Start()
    {
        // wait for RingBuilder, ShowBuilder and ShowGraphics to finish
        yield return null; yield return null; yield return null;
        Run("photo materials", () => { if (photoMaterials) BuildPhotoMaterials(); });
        Run("HDRI lighting", () => { if (hdriLighting) BuildHdri(); });
        Run("truss", () => { if (truss) BuildTruss(); });
        Run("barricades", () => { if (barricades) BuildBarricades(); });
        Run("entrance ramp", () => { if (entranceRamp) BuildRamp(); });
        Run("ring skirt", () => { if (ringSkirt) BuildSkirt(); });
    }

    void Run(string what, System.Action act)
    {
        try { act(); }
        catch (System.Exception e) { Debug.LogWarning("[ArenaDressing] " + what + " skipped: " + e.Message); }
    }

    // ---------------------------------------------------------------- textures

    Texture2D Load(string path, bool linear)
    {
        string key = path + (linear ? "|lin" : "|srgb");
        if (cache.ContainsKey(key)) return cache[key];
        if (!File.Exists(path)) { cache[key] = null; return null; }
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
        if (!t.LoadImage(File.ReadAllBytes(path))) { cache[key] = null; return null; }
        t.wrapMode = TextureWrapMode.Repeat;
        t.anisoLevel = 8;
        t.Apply(true, false);
        cache[key] = t;
        return t;
    }

    // ambientCG ships NormalGL (OpenGL, +Y up) and NormalDX. Unity wants OpenGL convention,
    // so NormalGL is the correct one - using NormalDX inverts every bump and lights look wrong
    // in a way that is easy to miss and hard to diagnose.
    Material PbrSet(string setName, float smoothMul, bool metal)
    {
        string dir = Root + "/" + ambientCgDir + "/" + setName;
        string pre = dir + "/" + setName + "_1K-JPG_";
        var col = Load(pre + "Color.jpg", false);
        if (col == null) return null;                       // folder absent -> keep the procedural material
        var nrm = Load(pre + "NormalGL.jpg", true);
        var rgh = Load(pre + "Roughness.jpg", true);
        var ao = Load(pre + "AmbientOcclusion.jpg", true);
        var mtl = Load(pre + "Metalness.jpg", true);

        var sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(sh) { name = "SBX_" + setName };
        m.SetTexture("_BaseMap", col);
        if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
        if (ao != null) { m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", 1f); m.EnableKeyword("_OCCLUSIONMAP"); }
        // URP packs smoothness in the metallic map's alpha. With only a roughness JPG available,
        // drive the scalar instead and let the normal map carry the fine detail.
        if (mtl != null && metal) { m.SetTexture("_MetallicGlossMap", mtl); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
        m.SetFloat("_Metallic", metal ? 1f : 0f);
        m.SetFloat("_Smoothness", smoothMul);
        return m;
    }

    void SetTiling(Material m, float t)
    {
        if (m == null) return;
        m.SetTextureScale("_BaseMap", new Vector2(t, t));
        if (m.HasProperty("_BumpMap")) m.SetTextureScale("_BumpMap", new Vector2(t, t));
        if (m.HasProperty("_OcclusionMap")) m.SetTextureScale("_OcclusionMap", new Vector2(t, t));
        if (m.HasProperty("_MetallicGlossMap")) m.SetTextureScale("_MetallicGlossMap", new Vector2(t, t));
    }

    Material canvasM, metalM, leatherM, concreteM;

    void BuildPhotoMaterials()
    {
        canvasM = PbrSet("Fabric064", 0.22f, false);
        metalM = PbrSet("Metal032", 0.78f, true);
        leatherM = PbrSet("Leather011", 0.42f, false);
        concreteM = PbrSet("Concrete034", 0.18f, false);

        if (canvasM == null && metalM == null && leatherM == null && concreteM == null)
        {
            Debug.Log("[ArenaDressing] no ThirdParty textures found - keeping ShowGraphics' procedural look.");
            return;
        }
        SetTiling(canvasM, canvasTiling);
        SetTiling(concreteM, floorTiling);
        SetTiling(metalM, 2f);
        SetTiling(leatherM, 2f);

        // The canvas is white fabric in the scan; tint it to a broadcast blue-grey so the
        // fighters read against it instead of disappearing into a bright floor.
        if (canvasM != null) canvasM.SetColor("_BaseColor", new Color(0.62f, 0.66f, 0.74f));
        if (leatherM != null) leatherM.SetColor("_BaseColor", new Color(0.72f, 0.10f, 0.12f));
        if (metalM != null) metalM.SetColor("_BaseColor", new Color(0.80f, 0.82f, 0.86f));

        int n = 0;
        var arena = GameObject.Find("Arena");
        if (arena != null)
            foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
            {
                Material m = null;
                switch (r.gameObject.name)
                {
                    case "Ring_Canvas": m = canvasM; break;
                    case "Ring_Apron": m = leatherM; break;
                    case "CornerPad": m = leatherM; break;
                    case "Post": m = metalM; break;
                    case "Step": m = concreteM; break;
                }
                if (m != null) { r.sharedMaterial = m; n++; }
            }
        var floor = GameObject.Find("ShowFloor") ?? GameObject.Find("Floor");
        if (floor != null && concreteM != null) { var fr = floor.GetComponent<Renderer>(); if (fr != null) { fr.sharedMaterial = concreteM; n++; } }
        Debug.Log("[ArenaDressing] photo-scanned PBR applied to " + n + " renderers (ambientCG CC0).");
    }

    // ---------------------------------------------------------------- HDRI

    void BuildHdri()
    {
        string path = Root + "/" + polyHavenDir + "/" + hdriFile;
        if (!File.Exists(path)) { Debug.Log("[ArenaDressing] no HDRI at " + path); return; }

        var tex = LoadRadiance(path);
        if (tex == null) { Debug.LogWarning("[ArenaDressing] HDRI failed to parse"); return; }

        var sh = Shader.Find("Skybox/Panoramic");
        if (sh == null) { Debug.LogWarning("[ArenaDressing] Skybox/Panoramic shader not in build"); return; }
        var sky = new Material(sh) { name = "SBX_HDRI" };
        sky.SetTexture("_MainTex", tex);
        sky.SetFloat("_Mapping", 1f);           // latitude-longitude
        sky.SetFloat("_Exposure", 0.28f);       // dim: this lights the room, it is not the view
        sky.SetFloat("_Rotation", 30f);
        RenderSettings.skybox = sky;

        // The camera still clears to near-black, so the HDRI is used for LIGHT and REFLECTIONS
        // rather than being visible behind the crowd - an arena has no sky.
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.ambientIntensity = ambientFromHdri;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.defaultReflectionResolution = 256;
        RenderSettings.reflectionIntensity = 0.65f;
        DynamicGI.UpdateEnvironment();
        Debug.Log("[ArenaDressing] HDRI lighting from Poly Haven studio_small_09 (CC0).");
    }

    // Minimal Radiance (.hdr) reader: RLE-encoded RGBE scanlines. Unity cannot LoadImage() a .hdr,
    // and the file is gitignored so it cannot be a pre-imported asset either.
    Texture2D LoadRadiance(string path)
    {
        byte[] d = File.ReadAllBytes(path);
        int i = 0;
        string line = "";
        int w = 0, h = 0;
        // header: text lines until a blank line, then the resolution line
        while (i < d.Length)
        {
            char c = (char)d[i++];
            if (c == '\n')
            {
                if (line.Length == 0) break;
                line = "";
            }
            else line += c;
        }
        line = "";
        while (i < d.Length)
        {
            char c = (char)d[i++];
            if (c == '\n') break;
            line += c;
        }
        var parts = line.Trim().Split(' ');
        for (int k = 0; k < parts.Length - 1; k++)
        {
            if (parts[k] == "-Y") int.TryParse(parts[k + 1], out h);
            if (parts[k] == "+X") int.TryParse(parts[k + 1], out w);
        }
        if (w <= 0 || h <= 0) return null;

        var px = new Color[w * h];
        var scan = new byte[w * 4];
        for (int y = 0; y < h; y++)
        {
            if (i + 4 > d.Length) break;
            if (d[i] == 2 && d[i + 1] == 2 && ((d[i + 2] << 8) | d[i + 3]) == w && w >= 8 && w < 32768)
            {
                i += 4;
                for (int ch = 0; ch < 4; ch++)
                {
                    int x = 0;
                    while (x < w && i < d.Length)
                    {
                        int cnt = d[i++];
                        if (cnt > 128) { byte v = d[i++]; cnt -= 128; for (int k = 0; k < cnt && x < w; k++) scan[(x++) * 4 + ch] = v; }
                        else { for (int k = 0; k < cnt && x < w; k++) scan[(x++) * 4 + ch] = d[i++]; }
                    }
                }
            }
            else
            {
                for (int x = 0; x < w && i + 4 <= d.Length; x++)
                { scan[x * 4] = d[i]; scan[x * 4 + 1] = d[i + 1]; scan[x * 4 + 2] = d[i + 2]; scan[x * 4 + 3] = d[i + 3]; i += 4; }
            }
            for (int x = 0; x < w; x++)
            {
                int e = scan[x * 4 + 3];
                float f = e == 0 ? 0f : Mathf.Pow(2f, e - 136);     // 128 bias + 8 bit mantissa
                px[y * w + x] = new Color(scan[x * 4] * f, scan[x * 4 + 1] * f, scan[x * 4 + 2] * f, 1f);
            }
        }
        var t = new Texture2D(w, h, TextureFormat.RGBAHalf, false, true);
        t.SetPixels(px); t.Apply(false, false);
        t.wrapMode = TextureWrapMode.Repeat;
        return t;
    }

    // ---------------------------------------------------------------- set pieces

    Transform Dress()
    {
        var g = GameObject.Find("SBX_Dressing");
        if (g == null) g = new GameObject("SBX_Dressing");
        return g.transform;
    }

    GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material m = null, Quaternion? rot = null)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name; go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localScale = scale;
        if (rot.HasValue) go.transform.localRotation = rot.Value;
        var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
        if (m != null) go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }

    Material Flat(Color c, float smooth, float metal)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
        return m;
    }

    // Overhead lighting truss: the single most recognisable thing about an arena shot, and it
    // gives the ring lights something to be attached to instead of floating in the dark.
    void BuildTruss()
    {
        var p = Dress();
        var mat = metalM ?? Flat(new Color(0.18f, 0.19f, 0.22f), 0.7f, 0.9f);
        float y = 8.4f, span = 9f, bar = 0.12f;
        for (int s = -1; s <= 1; s += 2)
        {
            Box(p, "Truss", new Vector3(0f, y, s * span * 0.5f), new Vector3(span, bar, bar));
            Box(p, "Truss", new Vector3(s * span * 0.5f, y, 0f), new Vector3(bar, bar, span));
            Box(p, "Truss", new Vector3(0f, y + 0.6f, s * span * 0.5f), new Vector3(span, bar, bar));
            Box(p, "Truss", new Vector3(s * span * 0.5f, y + 0.6f, 0f), new Vector3(bar, bar, span));
        }
        foreach (Transform t in p) if (t.name == "Truss") t.GetComponent<Renderer>().sharedMaterial = mat;
        // diagonal bracing, the detail that makes a truss read as a truss
        for (int s = -1; s <= 1; s += 2)
            for (int k = -3; k <= 3; k++)
                Box(p, "TrussX", new Vector3(k * 1.4f, y + 0.3f, s * span * 0.5f), new Vector3(0.06f, 0.85f, 0.06f), mat,
                    Quaternion.Euler(0f, 0f, (k % 2 == 0) ? 32f : -32f));
        Debug.Log("[ArenaDressing] overhead truss built.");
    }

    void BuildBarricades()
    {
        var p = Dress();
        var steel = metalM ?? Flat(new Color(0.55f, 0.57f, 0.60f), 0.6f, 0.8f);
        var skirtM = Flat(new Color(0.05f, 0.05f, 0.07f), 0.15f, 0f);
        float r = 5.0f;
        for (int side = 0; side < 4; side++)
        {
            float ang = side * 90f * Mathf.Deg2Rad;
            Vector3 n = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
            Vector3 t = new Vector3(n.z, 0f, -n.x);
            for (int k = -4; k <= 4; k++)
            {
                Vector3 at = n * r + t * (k * 1.05f);
                if (at.magnitude < 3.6f) continue;
                var rot = Quaternion.LookRotation(n);
                Box(p, "Barricade", at + Vector3.up * 0.55f, new Vector3(1.0f, 0.09f, 0.05f), steel, rot);
                Box(p, "Barricade", at + Vector3.up * 0.95f, new Vector3(1.0f, 0.09f, 0.05f), steel, rot);
                Box(p, "BarricadeSkirt", at + Vector3.up * 0.75f, new Vector3(1.0f, 0.42f, 0.03f), skirtM, rot);
                Box(p, "BarricadePost", at + t * 0.5f + Vector3.up * 0.75f, new Vector3(0.07f, 1.5f, 0.07f), steel, rot);
            }
        }
        Debug.Log("[ArenaDressing] ringside barricades built.");
    }

    // Entrance stage and ramp - the WWE silhouette.
    void BuildRamp()
    {
        var p = Dress();
        var rampM = Flat(new Color(0.07f, 0.07f, 0.09f), 0.35f, 0f);
        var edgeM = Flat(new Color(0.75f, 0.12f, 0.10f), 0.5f, 0.2f);
        var stageM = metalM ?? Flat(new Color(0.12f, 0.12f, 0.15f), 0.5f, 0.6f);

        float zStart = 5.2f, zEnd = 15f, w = 3.0f;
        float len = zEnd - zStart, midZ = (zStart + zEnd) * 0.5f;
        Box(p, "Ramp", new Vector3(0f, -0.42f, midZ), new Vector3(w, 0.12f, len), rampM);
        Box(p, "RampEdge", new Vector3(-w * 0.5f, -0.36f, midZ), new Vector3(0.1f, 0.1f, len), edgeM);
        Box(p, "RampEdge", new Vector3(w * 0.5f, -0.36f, midZ), new Vector3(0.1f, 0.1f, len), edgeM);

        // stage head with a big screen and two tron pillars
        Box(p, "Stage", new Vector3(0f, 0.3f, zEnd + 1.6f), new Vector3(9f, 1.6f, 3.0f), stageM);
        Box(p, "StageScreen", new Vector3(0f, 3.4f, zEnd + 2.9f), new Vector3(7.6f, 4.2f, 0.25f),
            Flat(new Color(0.02f, 0.02f, 0.03f), 0.85f, 0.1f));
        for (int s = -1; s <= 1; s += 2)
            Box(p, "TronPillar", new Vector3(s * 4.6f, 3.0f, zEnd + 2.6f), new Vector3(0.7f, 5.4f, 0.7f), stageM);

        // emissive strips either side of the ramp - cheap, and reads as stage lighting
        var glow = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        glow.SetColor("_BaseColor", Color.black);
        glow.EnableKeyword("_EMISSION");
        glow.SetColor("_EmissionColor", new Color(1.1f, 0.18f, 0.12f) * 2.4f);
        glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        for (int s = -1; s <= 1; s += 2)
            Box(p, "RampGlow", new Vector3(s * (w * 0.5f + 0.09f), -0.44f, midZ), new Vector3(0.05f, 0.05f, len), glow);
        Debug.Log("[ArenaDressing] entrance ramp and stage built.");
    }

    // The skirt that hangs from the ring apron to the floor. Without it the ring floats.
    void BuildSkirt()
    {
        var p = Dress();
        var m = Flat(new Color(0.07f, 0.08f, 0.12f), 0.2f, 0f);
        float h = 3.2f + 0.5f;
        for (int s = -1; s <= 1; s += 2)
        {
            Box(p, "Skirt", new Vector3(0f, -0.62f, s * h), new Vector3(h * 2f + 1.0f, 0.55f, 0.04f), m);
            Box(p, "Skirt", new Vector3(s * h, -0.62f, 0f), new Vector3(0.04f, 0.55f, h * 2f + 1.0f), m);
        }
        Debug.Log("[ArenaDressing] ring skirt built.");
    }
}
