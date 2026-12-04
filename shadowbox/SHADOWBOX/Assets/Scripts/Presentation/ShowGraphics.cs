using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// ============================================================================
//  SHOWBOX GRAPHICS  -  put this on ONE empty GameObject called "ShowGraphics"
//                       in the SHOW scene only.  NEVER in the Training scene.
// ============================================================================
//
//  WHY THIS IS A SEPARATE COMPONENT instead of edits inside RingBuilder/ShowBuilder:
//   * It is additive. It runs one frame AFTER those builders and upgrades what they
//     made. Switch this object off and the game looks exactly as it did before.
//   * It cannot touch the ML pipeline. It only reads Fighter.HitLanded and writes
//     materials, lights, post-processing and the camera transform. No gameplay
//     value, no timing, no reward, no observation is modified.
//   * The Training scene does not contain it, and training runs with --no-graphics,
//     so the cost here is structurally zero during training.
//
//  WHY TEXTURES ARE GENERATED IN CODE rather than downloaded:
//   The arena is built at runtime out of Unity primitives with flat solid colours.
//   Flat colour is what makes it read as "placeholder" - there is no surface detail
//   for light to catch. Generating albedo + normal + roughness maps procedurally
//   gives real PBR surfaces with zero downloaded assets, zero licence questions and
//   zero repository weight. Generation costs a few hundred ms once, at Show startup.
//
public class ShowGraphics : MonoBehaviour
{
    public enum Tier { Low, Medium, High, Cinematic }

    [Header("Quality")]
    [Tooltip("Low = safest frame rate. Cinematic = everything on. High is the demo default.")]
    public Tier tier = Tier.High;
    [Tooltip("Press F2 in Play mode to cycle quality tiers live.")]
    public bool hotkeys = true;

    [Header("What to upgrade (all reversible - just untick)")]
    public bool pbrMaterials = true;       // procedural canvas / leather / metal / concrete
    public bool lighting = true;           // broadcast key lighting instead of 4 flat spots
    public bool lightShafts = true;        // fake volumetric cones under the ring lights
    public bool postProcessing = true;     // ACES tonemapping, bloom, grade, vignette, grain, DOF
    public bool reflections = true;        // one baked-at-runtime probe so metal reflects the arena
    public bool impactVfx = true;          // hit flash + sweat spray
    public bool cameraShake = true;        // capped, never enough to lose track of the fight
    public bool hud = true;                // clean health / stamina / round readout
    public bool fpsCounter = true;         // bottom-right, so the demo frame rate is always visible

    [Header("Tuning")]
    [Range(0f, 1f)] public float shakeStrength = 0.5f;
    [Range(0f, 2f)] public float grainStrength = 0.35f;
    [Range(0f, 3f)] public float bloomStrength = 0.45f;
    public float keyIntensity = 48f;
    public bool fighterFill = true;        // a soft fill from roughly where the camera is, so the fighters are never flat silhouettes
    public float fillIntensity = 0.42f;

    // ---- runtime state ----
    Volume volume; VolumeProfile profile;
    Tonemapping tonemap; Bloom bloom; Vignette vignette; FilmGrain grain;
    ColorAdjustments grade; ShadowsMidtonesHighlights smh; DepthOfField dof; ChromaticAberration ca;
    Camera cam;
    float shakeAmp, shakeT;
    Vector3 camOffset;
    readonly List<Light> keyLights = new List<Light>();
    Light fill;
    ReflectionProbe probe;
    ParticleSystem sweat, sparks;
    Material canvasMat, leatherMat, metalMat, concreteMat, ropeWhiteMat, ropeRedMat, padMat;
    GUIStyle hudStyle, fpsStyle;
    float fpsSmooth = 60f;
    bool built;

    // ---------------------------------------------------------------- lifecycle

    IEnumerator Start()
    {
        // RingBuilder and ShowBuilder construct the arena in their own Start().
        // Wait one frame so everything we want to upgrade actually exists.
        yield return null;
        yield return null;

        cam = Camera.main;
        Apply();
        built = true;
        Match.externalHud = hud;        // stops Match.cs drawing its own bars in the same corner
    }

    void OnEnable() { Fighter.HitLanded += OnHit; }
    void OnDisable() { Fighter.HitLanded -= OnHit; }

    void Apply()
    {
        if (pbrMaterials) Run("materials", BuildMaterials);
        if (lighting) Run("lighting", BuildLighting);
        if (lightShafts && tier >= Tier.High) Run("light shafts", BuildShafts);
        if (postProcessing) Run("post-processing", BuildPost);
        if (reflections && tier >= Tier.Medium) Run("reflection probe", BuildProbe);
        if (impactVfx) Run("impact vfx", BuildVfx);
        Run("quality tier", ApplyTier);
    }

    // One bad call must not take the whole look down with it.
    void Run(string what, System.Action act)
    {
        try { act(); }
        catch (System.Exception e) { Debug.LogWarning("[ShowGraphics] " + what + " skipped: " + e.Message); }
    }

    // ---------------------------------------------------------------- textures
    //
    // Everything below is value-noise based. Nothing is downloaded.

    static float Hash(int x, int y, int seed)
    {
        int h = x * 374761393 + y * 668265263 + seed * 362437;
        h = (h ^ (h >> 13)) * 1274126177;
        return ((h ^ (h >> 16)) & 0x7fffffff) / (float)0x7fffffff;
    }

    // Smooth value noise, tiling on `period` so the texture wraps without a seam.
    static float Noise(float x, float y, int period, int seed)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
        float xf = x - xi, yf = y - yi;
        float u = xf * xf * (3f - 2f * xf), v = yf * yf * (3f - 2f * yf);
        int x0 = ((xi % period) + period) % period, x1 = (x0 + 1) % period;
        int y0 = ((yi % period) + period) % period, y1 = (y0 + 1) % period;
        float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed);
        float c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
    }

    static float Fbm(float x, float y, int period, int seed, int octaves)
    {
        float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * Noise(x * freq, y * freq, Mathf.Max(1, (int)(period * freq)), seed + o * 17);
            norm += amp; amp *= 0.5f; freq *= 2f;
        }
        return sum / norm;
    }

    int TexSize { get { return tier >= Tier.High ? 512 : 256; } }

    // Builds a height field, turns it into albedo + normal, and returns a URP/Lit material.
    // `height` returns 0..1 surface height, `tint` returns the colour at that point.
    Material Pbr(string name, System.Func<float, float, float> height, System.Func<float, float, float, Color> tint,
                 float smoothness, float metallic, float normalStrength)
    {
        int n = TexSize;
        float[] h = new float[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                h[y * n + x] = Mathf.Clamp01(height(x / (float)n, y / (float)n));

        var albedo = new Texture2D(n, n, TextureFormat.RGBA32, true, false);
        var normal = new Texture2D(n, n, TextureFormat.RGBA32, true, true);   // linear, not sRGB
        var ac = new Color[n * n]; var nc = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * n + x;
                ac[i] = tint(x / (float)n, y / (float)n, h[i]);
                // central differences -> tangent-space normal
                float hl = h[y * n + ((x - 1 + n) % n)], hr = h[y * n + ((x + 1) % n)];
                float hd = h[((y - 1 + n) % n) * n + x], hu = h[((y + 1) % n) * n + x];
                Vector3 nv = new Vector3((hl - hr) * normalStrength * n / 64f,
                                         (hd - hu) * normalStrength * n / 64f, 1f).normalized;
                // Pack into RGB *and* A. URP's Lit shader reads (a, g) on most desktop targets
                // and (r, g, b) when DXT5nm is unavailable; filling both makes this correct either way.
                nc[i] = new Color(nv.x * 0.5f + 0.5f, nv.y * 0.5f + 0.5f, nv.z * 0.5f + 0.5f, nv.x * 0.5f + 0.5f);
            }
        albedo.SetPixels(ac); albedo.Apply(true, false); albedo.wrapMode = TextureWrapMode.Repeat;
        normal.SetPixels(nc); normal.Apply(true, false); normal.wrapMode = TextureWrapMode.Repeat;
        albedo.name = name + "_albedo"; normal.name = name + "_normal";

        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        var m = new Material(sh); m.name = name;
        m.SetTexture("_BaseMap", albedo);
        if (m.HasProperty("_BumpMap")) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 1f);
        return m;
    }

    void BuildMaterials()
    {
        // --- ring canvas: woven duck cloth, scuffed, slightly stained ---
        canvasMat = Pbr("SBX_Canvas",
            (u, v) =>
            {
                float weave = 0.5f + 0.25f * Mathf.Sin(u * 512f * Mathf.PI) * Mathf.Sin(v * 512f * Mathf.PI);
                return weave * 0.55f + Fbm(u * 24f, v * 24f, 24, 11, 4) * 0.45f;
            },
            (u, v, h) =>
            {
                // A real ring canvas photographs as a mid tone, not white. The original 0.80 albedo
                // under four spots clipped straight to paper-white and lost all the weave detail.
                float dirt = Fbm(u * 5f, v * 5f, 5, 31, 4);
                var baseC = Color.Lerp(new Color(0.30f, 0.30f, 0.33f), new Color(0.46f, 0.46f, 0.48f), h);
                return Color.Lerp(baseC, new Color(0.17f, 0.16f, 0.17f), Mathf.SmoothStep(0.62f, 0.95f, dirt) * 0.55f);
            },
            0.16f, 0f, 1.5f);
        if (canvasMat.HasProperty("_BaseMap")) canvasMat.SetTextureScale("_BaseMap", new Vector2(3f, 3f));

        // --- leather: corner pads and apron. Pebbled grain, worn highlights. ---
        leatherMat = Pbr("SBX_Leather",
            (u, v) =>
            {
                float cell = Fbm(u * 60f, v * 60f, 60, 77, 3);
                return Mathf.Pow(cell, 1.4f) * 0.7f + Fbm(u * 8f, v * 8f, 8, 5, 3) * 0.3f;
            },
            (u, v, h) =>
            {
                var deep = new Color(0.33f, 0.022f, 0.035f);
                var worn = new Color(0.70f, 0.09f, 0.11f);
                return Color.Lerp(deep, worn, Mathf.SmoothStep(0.3f, 0.9f, h));
            },
            0.40f, 0f, 2.2f);

        // --- brushed metal: posts, turnbuckle hardware ---
        metalMat = Pbr("SBX_Metal",
            (u, v) =>
            {
                float streak = Fbm(u * 2f, v * 180f, 180, 99, 3);
                return streak * 0.8f + Fbm(u * 14f, v * 14f, 14, 3, 2) * 0.2f;
            },
            (u, v, h) => Color.Lerp(new Color(0.16f, 0.17f, 0.19f), new Color(0.46f, 0.48f, 0.52f), h),
            0.74f, 0.92f, 0.7f);

        // --- concrete: arena floor and bleacher steps ---
        concreteMat = Pbr("SBX_Concrete",
            (u, v) => Fbm(u * 18f, v * 18f, 18, 41, 5),
            (u, v, h) =>
            {
                float blotch = Fbm(u * 3f, v * 3f, 3, 61, 3);
                var c = Color.Lerp(new Color(0.085f, 0.085f, 0.098f), new Color(0.20f, 0.20f, 0.22f), h);
                return Color.Lerp(c, new Color(0.05f, 0.05f, 0.06f), blotch * 0.5f);
            },
            0.22f, 0f, 1.2f);
        if (concreteMat.HasProperty("_BaseMap")) concreteMat.SetTextureScale("_BaseMap", new Vector2(8f, 8f));

        // --- ropes: tightly wound cord sleeve ---
        System.Func<float, float, float> cord = (u, v) =>
            0.5f + 0.5f * Mathf.Sin((v * 90f + u * 6f) * Mathf.PI) * 0.8f + Fbm(u * 20f, v * 20f, 20, 7, 2) * 0.2f;
        ropeWhiteMat = Pbr("SBX_RopeWhite", cord,
            (u, v, h) => Color.Lerp(new Color(0.62f, 0.61f, 0.58f), new Color(0.95f, 0.95f, 0.93f), h), 0.34f, 0f, 2.6f);
        ropeRedMat = Pbr("SBX_RopeRed", cord,
            (u, v, h) => Color.Lerp(new Color(0.42f, 0.03f, 0.05f), new Color(0.88f, 0.10f, 0.13f), h), 0.34f, 0f, 2.6f);
        padMat = leatherMat;

        // --- now swap them onto what the builders made, by object name ---
        int swapped = 0;
        var arena = GameObject.Find("Arena");
        if (arena != null)
        {
            foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.gameObject.name;
                Material m = null;
                if (n == "Ring_Canvas") m = canvasMat;
                else if (n == "Ring_Apron") m = leatherMat;
                else if (n == "CornerPad") m = padMat;
                else if (n == "Post") m = metalMat;
                else if (n == "Step") m = concreteMat;
                else if (n == "Rope")
                {
                    // middle rope is red in RingBuilder; pick by the colour already assigned
                    var c = r.sharedMaterial != null ? r.sharedMaterial.color : Color.white;
                    m = (c.r > 0.6f && c.g < 0.3f) ? ropeRedMat : ropeWhiteMat;
                }
                if (m != null) { r.sharedMaterial = m; swapped++; }
            }
        }
        // arena floor built by ShowBuilder
        var floor = GameObject.Find("ShowFloor") ?? GameObject.Find("Floor");
        if (floor != null) { var fr = floor.GetComponent<Renderer>(); if (fr != null) { fr.sharedMaterial = concreteMat; swapped++; } }

        int crowd = DarkenCrowd();
        Debug.Log("[ShowGraphics] PBR materials applied to " + swapped + " renderers (" + TexSize
                  + "px procedural maps); " + crowd + " crowd materials darkened.");
    }

    // The crowd was the single least convincing thing in the frame: bright, fully saturated
    // capsules and spheres, evenly lit, reading as coloured pills rather than people.
    //
    // In real broadcast footage the crowd is a DARK MASS. The lighting rig points at the ring, so
    // the stands fall two or three stops below it and colour desaturates in the shadow. Darkening
    // the crowd does two things at once: it stops them competing with the fighters for attention,
    // and it creates the bright-ring / dark-room contrast that makes an arena feel like an arena.
    //
    // RingBuilder already shares 8 shirt materials and 4 skin materials across ~1700 fans, so
    // editing those shared materials in place costs nothing and touches every fan at once.
    int DarkenCrowd()
    {
        var arena = GameObject.Find("Arena");
        if (arena == null) return 0;
        var seen = new HashSet<Material>();
        foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
        {
            string n = r.gameObject.name;
            if (n != "Fan" && n != "Head") continue;
            var m = r.sharedMaterial;
            if (m == null || seen.Contains(m)) continue;
            seen.Add(m);

            Color c = m.color;
            float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
            // 55% toward grey, then down to ~22% brightness
            // Heads need more desaturation than shirts: skin tones stay stubbornly orange when
            // simply dimmed, and rows of orange dots at the back of a dark arena read as pegs.
            bool head = (n == "Head");
            Color flat = Color.Lerp(c, new Color(lum, lum, lum), head ? 0.80f : 0.55f);
            float k = head ? 0.17f : 0.22f;
            Color dark = new Color(flat.r * k, flat.g * (k + 0.005f), flat.b * (k + 0.04f), 1f);  // a touch cool
            m.color = dark;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", dark);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", n == "Head" ? 0.25f : 0.10f);
        }
        return seen.Count;
    }

    // ---------------------------------------------------------------- lighting

    void BuildLighting()
    {
        var arena = GameObject.Find("Arena");
        if (arena == null) return;
        keyLights.Clear();

        // (1) THE BIG ONE. The scene still carried the URP template's "Directional Light" at
        // intensity 2.0 with soft shadows - a full-strength sun, indoors, in a dark arena.
        // Nothing disabled it, so it was washing out the canvas, flattening the fighters and
        // fighting the ring spots for the main-light slot. An arena is lit from a rig above the
        // ring and nothing else; demote it to a very faint cold fill so the crowd is not pure void.
        // ...but it should not simply be switched off either, and this took measuring to settle.
        //
        // First attempt: kill the directional, let the four ring spots carry everything. Result:
        // the fighters cast NO visible shadow at all. Two reasons. (a) Four equal spots from four
        // corners fill in each other's shadows almost perfectly - physically correct, visually
        // groundless. (b) URP gives its ONE main directional light cascaded shadow maps, while
        // additional (spot/point) light shadows share a single atlas and are much weaker.
        //
        // So: the directional becomes the KEY, steeply angled so it reads like an overhead rig
        // rather than sunshine, and it owns the shadows. The four spots become the visible pools
        // of light on the canvas with shadows off. That is also how a real arena is lit - one
        // dominant source plus fills - and it is what finally grounded the fighters.
        var sun = GameObject.Find("Directional Light");
        if (sun != null)
        {
            var sl = sun.GetComponent<Light>();
            if (sl != null)
            {
                sl.intensity = 1.15f;                       // was 2.0: a full outdoor sun, indoors
                sl.color = new Color(1f, 0.97f, 0.92f);
                sl.shadows = LightShadows.Soft;
                sl.shadowStrength = 0.75f;
                sl.shadowBias = 0.05f; sl.shadowNormalBias = 0.30f;
                sun.transform.rotation = Quaternion.Euler(68f, 24f, 0f);   // steep = overhead rig
            }
        }

        // (2) URP only lights an object with its N nearest "additional" lights. The default was 4,
        // but the arena has 4 ring spots + 4 cold glows + the entrance spot + camera flashes.
        // At 4, geometry kept dropping lights in and out as the camera moved.
        var urp = UniversalRenderPipeline.asset;
        if (urp != null)
        {
            urp.maxAdditionalLightsCount = 8;
            // additionalLightsRenderingMode is read-only at runtime; it is already PerPixel here.
            urp.supportsHDR = true;
        }

        // RingBuilder makes 4 identical spots plus 4 blue point "Glow" lights.
        // Blue fill from below is the single biggest reason the old look read as "engine default":
        // it flattens the fighters and tints skin. Demote it to a cold rim from above instead.
        foreach (var l in arena.GetComponentsInChildren<Light>(true))
        {
            if (l.gameObject.name == "Spot")
            {
                // Pools of light, not shadow casters - the directional above owns the shadows.
                l.intensity = keyIntensity;
                l.color = new Color(1f, 0.96f, 0.90f);          // slightly warm broadcast key
                l.spotAngle = 64f; l.innerSpotAngle = 30f;
                l.range = 26f;
                l.shadows = LightShadows.None;
                var ud = l.GetComponent<UniversalAdditionalLightData>();
                if (ud == null) ud = l.gameObject.AddComponent<UniversalAdditionalLightData>();
                ud.usePipelineSettings = true;
                ud.customShadowLayers = false;
                keyLights.Add(l);
            }
            else if (l.gameObject.name == "Glow")
            {
                l.color = new Color(0.30f, 0.45f, 0.95f);
                l.intensity = 10f;                              // was 25 and warm-fighting; now a cold edge
                l.range = 20f;
                l.transform.localPosition = new Vector3(l.transform.localPosition.x, 8.5f, l.transform.localPosition.z);
                l.shadows = LightShadows.None;
            }
        }

        // A dim top-down bounce so the crowd is not pure black, without lifting the ring.
        var amb = new GameObject("SBX_Bounce");
        amb.transform.SetParent(arena.transform, false);
        amb.transform.position = new Vector3(0f, 11f, 0f);
        amb.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var al = amb.AddComponent<Light>();
        al.type = LightType.Directional; al.intensity = 0.22f;
        al.color = new Color(0.55f, 0.60f, 0.78f); al.shadows = LightShadows.None;

        // (3) FILL. The key is steeply overhead and slightly behind, which is right for the room
        // but leaves whichever fighter has his back to us as a black cut-out. A broadcast rig
        // answers that with a fill at about a third of the key, from near the camera. Because our
        // camera moves, the fill is aimed from the camera each frame (see AimFill), kicked ~22 deg
        // off-axis so faces keep some shaping instead of going flat.
        if (fighterFill)
        {
            var fo = new GameObject("SBX_Fill");
            fo.transform.SetParent(arena.transform, false);
            fill = fo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = fillIntensity;
            fill.color = new Color(0.82f, 0.86f, 1f);
            fill.shadows = LightShadows.None;
        }

        // Dark, slightly blue room. Fog hides the bleacher edges and sells the scale.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.100f, 0.105f, 0.130f);
        RenderSettings.ambientEquatorColor = new Color(0.065f, 0.068f, 0.085f);
        RenderSettings.ambientGroundColor = new Color(0.025f, 0.025f, 0.032f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.016f, 0.017f, 0.025f);
        RenderSettings.fogDensity = 0.013f;

        Debug.Log("[ShowGraphics] lighting reworked: " + keyLights.Count + " key spots, soft shadows, exp fog.");
    }

    // Fake volumetrics: an additive, inverted, unlit cone under each ring light.
    // Real volumetric lighting is a per-pixel raymarch; this is two triangles' worth of
    // overdraw and at a dark-arena contrast ratio it reads almost the same.
    void BuildShafts()
    {
        var arena = GameObject.Find("Arena");
        if (arena == null || keyLights.Count == 0) return;

        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) return;
        var m = new Material(sh); m.name = "SBX_Shaft";
        // Additive blending adds _BaseColor.rgb, and whether alpha scales it depends on which
        // premultiply keyword the shader variant picks. So dim the RGB itself - that is true
        // regardless. At first attempt this was bright enough to read as white geometry, not light.
        m.SetColor("_BaseColor", new Color(0.055f, 0.052f, 0.045f, 1f));
        // additive, no depth write, no shadows
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 1f);
        m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", (float)CullMode.Front);
        m.renderQueue = 3100;
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.EnableKeyword("_ALPHAPREMULTIPLY_ON");

        int i = 0;
        foreach (var l in keyLights)
        {
            var go = new GameObject("SBX_Shaft_" + (i++));
            go.transform.SetParent(l.transform, false);
            go.transform.localPosition = Vector3.zero;
            // Unity's cone-less primitive set: a cylinder squashed into a taper reads fine at this alpha
            var cone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cone.name = "Cone";
            cone.transform.SetParent(go.transform, false);
            var col = cone.GetComponent<Collider>(); if (col != null) Destroy(col);
            // Stop the cone at about head height so the camera is never inside it.
            float len = 4.6f, rad = len * Mathf.Tan(l.spotAngle * 0.5f * Mathf.Deg2Rad);
            cone.transform.localScale = new Vector3(rad * 1.6f, len * 0.5f, rad * 1.6f);
            cone.transform.localPosition = new Vector3(0f, 0f, len * 0.5f);
            cone.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var rr = cone.GetComponent<Renderer>();
            rr.sharedMaterial = m;
            rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rr.receiveShadows = false;
        }
        Debug.Log("[ShowGraphics] " + i + " light shafts.");
    }

    // ---------------------------------------------------------------- post FX

    void BuildPost()
    {
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "SBX_ShowProfile";

        // Tonemapping is the single highest-value change here. The project was on Neutral,
        // which is a straight range compress. ACES applies a filmic S-curve: deep blacks,
        // rolled-off highlights, saturation that holds in bright areas. It is most of what
        // people mean by "looks like a game, not a viewport".
        tonemap = profile.Add<Tonemapping>(true);
        tonemap.mode.overrideState = true; tonemap.mode.value = TonemappingMode.ACES;

        bloom = profile.Add<Bloom>(true);
        bloom.threshold.overrideState = true; bloom.threshold.value = 1.35f;
        bloom.intensity.overrideState = true; bloom.intensity.value = 0.45f * bloomStrength;
        bloom.scatter.overrideState = true; bloom.scatter.value = 0.62f;
        bloom.tint.overrideState = true; bloom.tint.value = new Color(1f, 0.96f, 0.90f);
        bloom.highQualityFiltering.overrideState = true;

        grade = profile.Add<ColorAdjustments>(true);
        grade.postExposure.overrideState = true; grade.postExposure.value = 0.0f;
        grade.contrast.overrideState = true; grade.contrast.value = 14f;
        grade.saturation.overrideState = true; grade.saturation.value = 6f;
        grade.colorFilter.overrideState = true; grade.colorFilter.value = new Color(1f, 0.985f, 0.96f);

        // Teal shadows / warm highlights - the standard broadcast-sport grade.
        smh = profile.Add<ShadowsMidtonesHighlights>(true);
        smh.shadows.overrideState = true; smh.shadows.value = new Vector4(0.86f, 0.95f, 1.12f, 0f);
        smh.midtones.overrideState = true; smh.midtones.value = new Vector4(1f, 1f, 1f, 0f);
        smh.highlights.overrideState = true; smh.highlights.value = new Vector4(1.10f, 1.02f, 0.92f, 0f);

        vignette = profile.Add<Vignette>(true);
        vignette.intensity.overrideState = true; vignette.intensity.value = 0.32f;
        vignette.smoothness.overrideState = true; vignette.smoothness.value = 0.45f;

        grain = profile.Add<FilmGrain>(true);
        grain.type.overrideState = true; grain.type.value = FilmGrainLookup.Medium1;
        grain.intensity.overrideState = true; grain.intensity.value = grainStrength;
        grain.response.overrideState = true; grain.response.value = 0.75f;

        ca = profile.Add<ChromaticAberration>(true);
        ca.intensity.overrideState = true; ca.intensity.value = 0.06f;   // barely there; just softens the edges

        dof = profile.Add<DepthOfField>(true);
        dof.mode.overrideState = true; dof.mode.value = DepthOfFieldMode.Bokeh;
        dof.focusDistance.overrideState = true; dof.focusDistance.value = 4.0f;
        dof.aperture.overrideState = true; dof.aperture.value = 8f;       // mild - the fight must stay readable
        dof.focalLength.overrideState = true; dof.focalLength.value = 42f;
        dof.active = tier == Tier.Cinematic;

        var go = new GameObject("SBX_Volume");
        go.transform.SetParent(transform, false);
        volume = go.AddComponent<Volume>();
        volume.isGlobal = true; volume.priority = 100f; volume.sharedProfile = profile;

        // The camera must be told to run post-processing, and MSAA/HDR live on the URP asset.
        if (cam != null)
        {
            var cd = cam.GetComponent<UniversalAdditionalCameraData>();
            if (cd == null) cd = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            cd.renderPostProcessing = true;
            cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cd.antialiasingQuality = AntialiasingQuality.High;
            cd.renderShadows = true;
        }
        Debug.Log("[ShowGraphics] post stack: ACES + bloom + grade + SMH + vignette + grain" + (dof.active ? " + DOF" : ""));
    }

    void BuildProbe()
    {
        var go = new GameObject("SBX_ReflectionProbe");
        go.transform.position = new Vector3(0f, 1.6f, 0f);
        probe = go.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;   // bake once, then never again
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.resolution = tier >= Tier.High ? 256 : 128;
        probe.hdr = true;
        probe.size = new Vector3(40f, 24f, 40f);
        probe.boxProjection = true;
        probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
        probe.backgroundColor = new Color(0.012f, 0.012f, 0.018f);
        probe.cullingMask = ~0;
        probe.RenderProbe();
        Debug.Log("[ShowGraphics] reflection probe baked at " + probe.resolution + "px (one-shot, no per-frame cost).");
    }

    // ---------------------------------------------------------------- VFX

    ParticleSystem MakeParticles(string name, Color a, Color b, float size, int burst, float speed, float life, float gravity)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = false; main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
        main.gravityModifier = gravity;
        main.maxParticles = 220;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);

        var em = ps.emission; em.enabled = true; em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burst) });
        var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.06f;

        var col = ps.colorOverLifetime; col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.3f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.25f));

        var r = ps.GetComponent<ParticleSystemRenderer>();
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
        var m = new Material(sh); m.name = name + "_mat";
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 1f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0f);
        m.renderQueue = 3200;
        r.sharedMaterial = m;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    void BuildVfx()
    {
        sweat = MakeParticles("SBX_Sweat", new Color(0.85f, 0.90f, 1f, 0.9f), new Color(1f, 1f, 1f, 0.7f),
                              0.035f, tier >= Tier.High ? 26 : 12, 3.2f, 0.55f, 1.6f);
        sparks = MakeParticles("SBX_Impact", new Color(1f, 0.92f, 0.70f, 1f), new Color(1f, 0.70f, 0.35f, 1f),
                               0.10f, tier >= Tier.High ? 14 : 7, 1.4f, 0.22f, 0f);
    }

    void OnHit(Fighter attacker, Fighter victim, bool knockedOut)
    {
        if (!built) return;
        Vector3 at = victim.transform.position + Vector3.up * 1.45f + (attacker.transform.position - victim.transform.position).normalized * 0.25f;
        if (impactVfx)
        {
            if (sweat != null) { sweat.transform.position = at; sweat.Play(); }
            if (sparks != null) { sparks.transform.position = at; sparks.Play(); }
        }
        if (cameraShake)
        {
            // Capped on purpose. Shake that obscures the fight is worse than no shake:
            // the player must always be able to read their own punches and the opponent's.
            float add = (knockedOut ? 0.26f : 0.11f) * shakeStrength;
            shakeAmp = Mathf.Min(shakeAmp + add, 0.22f * shakeStrength + 0.02f);
        }
        if (bloom != null) bloomPunch = knockedOut ? 1.0f : 0.45f;
    }

    float bloomPunch;

    // ---------------------------------------------------------------- per frame

    void LateUpdate()
    {
        if (!built) return;

        // --- camera shake, applied AFTER CameraFollow has placed the camera ---
        if (cam != null)
        {
            if (shakeAmp > 0.0005f)
            {
                shakeT += Time.unscaledDeltaTime * 28f;
                Vector3 off = new Vector3(Mathf.Sin(shakeT * 1.7f) + Mathf.Sin(shakeT * 3.9f) * 0.4f,
                                          Mathf.Cos(shakeT * 2.3f) + Mathf.Sin(shakeT * 5.1f) * 0.3f,
                                          0f) * shakeAmp * 0.5f;
                cam.transform.position += cam.transform.rotation * off;
                cam.transform.rotation = cam.transform.rotation * Quaternion.Euler(off.y * 18f, off.x * 18f, off.x * 10f);
                shakeAmp *= Mathf.Exp(-9f * Time.unscaledDeltaTime);
            }
            else shakeAmp = 0f;

            // keep depth of field on whatever the camera is actually looking at
            if (dof != null && dof.active && Match.I != null && Match.I.b != null)
            {
                float d = Vector3.Distance(cam.transform.position, Match.I.b.transform.position + Vector3.up * 1.3f);
                dof.focusDistance.value = Mathf.Lerp(dof.focusDistance.value, d, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
            }
        }

        // --- a brief bloom lift on impact reads as a flashbulb catching the hit ---
        if (bloom != null)
        {
            float target = bloomStrength * (1f + bloomPunch * 0.9f);
            bloom.intensity.value = Mathf.Lerp(bloom.intensity.value, target, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
            bloomPunch *= Mathf.Exp(-6f * Time.unscaledDeltaTime);
        }

        AimFill();

        fpsSmooth = Mathf.Lerp(fpsSmooth, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-5f), 0.06f);

        // This project has Active Input Handling set to the Input System package, so the legacy
        // UnityEngine.Input class throws on every call. Match.cs already uses Keyboard.current;
        // do the same here rather than changing a project-wide setting for one hotkey.
        if (hotkeys && UnityEngine.InputSystem.Keyboard.current != null
                    && UnityEngine.InputSystem.Keyboard.current.f2Key.wasPressedThisFrame)
        {
            tier = (Tier)(((int)tier + 1) % 4);
            ApplyTier();
            Debug.Log("[ShowGraphics] quality tier -> " + tier);
        }
    }

    // ---------------------------------------------------------------- tiers

    void ApplyTier()
    {
        var urp = UniversalRenderPipeline.asset;
        if (urp != null)
        {
            // MSAA was OFF (1x) in the project. On a CPU-bound frame with ~11 ms of GPU
            // headroom, MSAA is close to free and it is the biggest single win on an arena
            // full of thin geometry - ropes, posts, bleacher edges.
            urp.msaaSampleCount = tier == Tier.Low ? 1 : (tier == Tier.Medium ? 2 : 4);
            // Tight on purpose: the ring is ~6 m across, so a short distance puts almost every
            // shadow texel where the fight is instead of on empty bleachers.
            urp.shadowDistance = tier == Tier.Low ? 18f : (tier == Tier.Medium ? 24f : 28f);
            urp.supportsHDR = true;
        }
        // Fully qualified: both UnityEngine and UnityEngine.Rendering.Universal define these names.
        QualitySettings.shadowResolution = tier >= Tier.High
            ? UnityEngine.ShadowResolution.VeryHigh : UnityEngine.ShadowResolution.High;
        QualitySettings.shadows = UnityEngine.ShadowQuality.All;
        QualitySettings.shadowCascades = tier == Tier.Low ? 1 : (tier >= Tier.High ? 4 : 2);
        QualitySettings.softParticles = tier >= Tier.High;
        QualitySettings.skinWeights = tier >= Tier.High ? SkinWeights.FourBones : SkinWeights.TwoBones;
        QualitySettings.vSyncCount = 0;   // never cap: the demo FPS number has to be honest

        if (grain != null) grain.active = tier >= Tier.Medium;
        if (ca != null) ca.active = tier >= Tier.High;
        if (dof != null) dof.active = tier == Tier.Cinematic;
        if (bloom != null) bloom.highQualityFiltering.value = tier >= Tier.High;
        if (probe != null) { probe.resolution = tier >= Tier.High ? 256 : 128; probe.RenderProbe(); }

        // Ring spots never cast; the main directional does. Scale ITS quality with the tier.
        var sunL = GameObject.Find("Directional Light");
        if (sunL != null)
        {
            var sl2 = sunL.GetComponent<Light>();
            if (sl2 != null) sl2.shadows = tier == Tier.Low ? LightShadows.Hard : LightShadows.Soft;
        }

        if (cam != null)
        {
            var cd = cam.GetComponent<UniversalAdditionalCameraData>();
            if (cd != null)
            {
                cd.antialiasing = tier == Tier.Low ? AntialiasingMode.None : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                cd.antialiasingQuality = tier >= Tier.High ? AntialiasingQuality.High : AntialiasingQuality.Medium;
            }
        }
        var shafts = GameObject.Find("Arena");
        if (shafts != null)
            foreach (var t in shafts.GetComponentsInChildren<Transform>(true))
                if (t.name == "Cone") t.gameObject.SetActive(tier >= Tier.High);
    }

    // Points the fill from near the camera, 22 deg to one side and 18 deg down, so the fighter
    // facing away from us still has a lit edge. Intensity stays low: this is a fill, not a second key.
    void AimFill()
    {
        if (fill == null) return;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        fill.intensity = fillIntensity;
        fill.transform.rotation = cam.transform.rotation * Quaternion.Euler(18f, 22f, 0f);
    }

    // ---------------------------------------------------------------- HUD

    void OnGUI()
    {
        if (!built) return;

        if (fpsCounter)
        {
            if (fpsStyle == null)
            {
                fpsStyle = new GUIStyle(GUI.skin.label);
                fpsStyle.fontSize = 13; fpsStyle.alignment = TextAnchor.LowerRight;
                fpsStyle.normal.textColor = new Color(0.65f, 0.68f, 0.72f, 0.85f);
            }
            GUI.Label(new Rect(Screen.width - 190f, Screen.height - 26f, 180f, 20f),
                      string.Format("{0:F0} FPS   {1}   [F2]", fpsSmooth, tier), fpsStyle);
        }

        if (!hud || Match.I == null || Match.I.a == null || Match.I.b == null) return;
        if (hudStyle == null)
        {
            hudStyle = new GUIStyle(GUI.skin.label);
            hudStyle.fontSize = 15; hudStyle.fontStyle = FontStyle.Bold;
            hudStyle.normal.textColor = new Color(0.93f, 0.94f, 0.96f, 0.95f);
        }

        float w = Screen.width, pad = 26f, barW = w * 0.32f, barH = 15f, y = 22f;
        DrawFighterBar(new Rect(pad, y, barW, barH), Match.I.a, Match.I.nameA, false, new Color(0.26f, 0.52f, 1f));
        DrawFighterBar(new Rect(w - pad - barW, y, barW, barH), Match.I.b, Match.I.nameB, true, new Color(1f, 0.26f, 0.30f));

        // No centre clock here on purpose - Match.cs already draws round and time in the middle
        // of the screen. Drawing it twice is duplicate information competing for the same space.
    }

    string FormatClock()
    {
        float t = Mathf.Max(0f, Match.I.TimeLeft);
        return string.Format("{0}:{1:00}", Mathf.FloorToInt(t / 60f), Mathf.FloorToInt(t % 60f));
    }

    static Texture2D _px;
    static Texture2D Px()
    {
        if (_px == null) { _px = new Texture2D(1, 1); _px.SetPixel(0, 0, Color.white); _px.Apply(); }
        return _px;
    }
    static void Box(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Px()); GUI.color = o; }

    void DrawFighterBar(Rect r, Fighter f, string label, bool rightToLeft, Color accent)
    {
        float hp = Mathf.Clamp01(f.health / 100f), st = Mathf.Clamp01(f.stamina / 100f);

        Box(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), new Color(0f, 0f, 0f, 0.55f));
        Box(r, new Color(0.10f, 0.11f, 0.13f, 0.9f));
        float hw = r.width * hp;
        var hr = rightToLeft ? new Rect(r.xMax - hw, r.y, hw, r.height) : new Rect(r.x, r.y, hw, r.height);
        // colour carries the information: healthy -> accent, hurt -> red. Readable at a glance.
        Box(hr, Color.Lerp(new Color(0.85f, 0.12f, 0.10f), accent, Mathf.SmoothStep(0.15f, 0.6f, hp)));

        // stamina: a thinner bar underneath, deliberately desaturated so it never competes with health
        var sBg = new Rect(r.x, r.yMax + 3f, r.width, 5f);
        Box(sBg, new Color(0.10f, 0.11f, 0.13f, 0.85f));
        float sw = r.width * st;
        Box(rightToLeft ? new Rect(sBg.xMax - sw, sBg.y, sw, sBg.height) : new Rect(sBg.x, sBg.y, sw, sBg.height),
            new Color(0.78f, 0.74f, 0.42f, 0.9f));

        var ls = new GUIStyle(hudStyle);
        ls.alignment = rightToLeft ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
        GUI.Label(new Rect(r.x, r.yMax + 11f, r.width, 22f), label, ls);
    }
}
