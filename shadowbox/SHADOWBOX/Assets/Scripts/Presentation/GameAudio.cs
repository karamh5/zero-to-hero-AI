using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

// Every sound is made by code when you press Play (no audio files to import):
//  - punch whoosh (misses), impact thumps, bell, countdown beeps
//  - a faint crowd: silent most of the time, a soft cheer or boo when a hit lands and when a fighter walks in
//  - a rock fight song that plays under the rounds
//  - two entrance songs
//  - spoken commentary: Windows' built-in text-to-speech voices read the lines (saved in a cache folder, so only the first run is slow)
public class GameAudio : MonoBehaviour
{
    public static bool muted = false;       // Match turns this on in training mode
    public static bool commentary = false;  // spoken commentary (Match > Commentary). OFF = no voices, nothing is generated
    public static float volume = 0.9f;
    public static AudioClip customSongA, customSongB;      // entrance songs, set from ShowBuilder if you drop your own in
    public static AudioClip customFight;                   // looping music during the rounds; null = the built-in synthesised loop
    public static string nameA = "JOHN CENA", nameB = "UNDERTAKER"; public static int totalRounds = 3;

    static GameAudio inst;
    const int SR = 22050;
    System.Random rng = new System.Random(11);

    // ---------------------------------------------------------------- public API
    static bool Ensure()
    {
        if (muted) return false;
        if (inst == null) { var go = new GameObject("GameAudio"); inst = go.AddComponent<GameAudio>(); inst.Build(); }
        return true;
    }
    public static void Prepare() { Ensure(); }                       // start loading (crowd, songs, commentary)
    public static bool IntroReady
    {
        get
        {
            if (muted || inst == null) return true;
            if (Time.unscaledTime - inst.startedAt > 40f) return true;
            if (inst.fightClip == null) return false;                       // wait for the songs to be made
            return !commentary || inst.ttsFailed || inst.AllLoaded("welcome", "intro_a", "intro_b", "round_1");
        }
    }
    public static void Whoosh(float power) { if (Ensure()) inst.Shot(inst.whoosh, Mathf.Lerp(0.3f, 0.6f, Mathf.Clamp01(power)), Random.Range(0.9f, 1.2f)); }
    public static void Hit(bool body, float damage, bool blocked)
    {
        if (!Ensure()) return;
        float v = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(damage / 13f));
        if (blocked) inst.Shot(inst.block, 0.6f, Random.Range(0.9f, 1.1f));
        else inst.Shot(body ? inst.hitBody : inst.hitHead, v, Random.Range(0.92f, 1.08f));
    }
    public static void Roar(float strength)
    {
        if (!Ensure()) return;
        if (Time.unscaledTime - inst.lastRoar < 0.7f && strength < 0.99f) return;
        inst.lastRoar = Time.unscaledTime;
        inst.Shot(strength > 0.95f ? inst.roarBig : inst.roar, Mathf.Lerp(0.35f, 0.8f, strength), 1f);
    }
    public static void CrowdReact(bool byPlayer, bool ko)
    {
        if (!Ensure()) return;
        inst.cheerBoost = 1f;                                  // the fans cheer every hit
        if (ko) inst.booBoost = 1f; else if (!byPlayer) inst.booBoost = 0.6f;
    }
    public static void Bell(int dings) { if (Ensure()) inst.StartCoroutine(inst.Dings(dings)); }
    public static void Beep(bool go) { if (Ensure()) inst.Shot(go ? inst.beepGo : inst.beepLow, 1f, 1f); }
    public static void Click() { if (Ensure() && Time.unscaledTime - inst.lastClick > 0.12f) { inst.lastClick = Time.unscaledTime; inst.Shot(inst.click, 0.12f, Random.Range(0.8f, 1.3f)); } }
    public static void Song(bool forA) { if (Ensure()) inst.PlaySong(forA); }
    public static void StopSong() { if (inst != null) inst.songFade = true; }
    public static void FightMusic(bool on) { if (on) { if (Ensure()) inst.fightOn = true; } else if (inst != null) inst.fightOn = false; }
    public static void Say(string category, bool priority = false) { if (commentary && Ensure()) inst.SayLine(category, priority); }

    // ---------------------------------------------------------------- state
    AudioClip whoosh, hitHead, hitBody, block, roar, roarBig, bell, beepLow, beepGo, click, songA, songB, fightClip, booClip, cheerClip;
    AudioSource[] pool; int next; AudioSource comSrc, songSrc, fightSrc; bool fightOn;
    float lastRoar = -10f, lastClick = -10f, startedAt, cheerBoost, booBoost, lastLine = -10f;
    bool songFade, ttsFailed;

    class Section { public AudioSource src; public int kind; public float level, pitch; }
    List<Section> sections = new List<Section>();

    class Line { public string cat, text, path; public bool male; public int rate; public AudioClip clip; public bool loading; public int fails; }
    List<Line> lines = new List<Line>(); Dictionary<string, List<Line>> byCat = new Dictionary<string, List<Line>>();
    Queue<AudioClip> queue = new Queue<AudioClip>(); Line lastPicked;

    void Build()
    {
        startedAt = Time.unscaledTime;
        DontDestroyOnLoad(gameObject);
        pool = new AudioSource[10];
        for (int i = 0; i < pool.Length; i++) { pool[i] = gameObject.AddComponent<AudioSource>(); pool[i].spatialBlend = 0f; pool[i].playOnAwake = false; }
        comSrc = gameObject.AddComponent<AudioSource>(); comSrc.spatialBlend = 0f; comSrc.playOnAwake = false; comSrc.pitch = 1.04f;
        songSrc = gameObject.AddComponent<AudioSource>(); songSrc.spatialBlend = 0f; songSrc.playOnAwake = false; songSrc.loop = true;
        fightSrc = gameObject.AddComponent<AudioSource>(); fightSrc.spatialBlend = 0f; fightSrc.playOnAwake = false; fightSrc.loop = true;
        whoosh = MakeWhoosh(); hitHead = MakeHit(false); hitBody = MakeHit(true); block = MakeBlock(); click = MakeClick();
        roar = MakeRoar(2.2f); roarBig = MakeRoar(4.2f); bell = MakeBell(); beepLow = MakeBeep(700f, 0.16f); beepGo = MakeBeep(1050f, 0.5f);
        Vector3[] p = { new Vector3(0, 2.5f, -9f), new Vector3(0, 2.5f, 9f), new Vector3(9f, 2.5f, 0), new Vector3(-9f, 2.5f, 0) };
        int[] kinds = { 2, 1, 2, 2 }; float[] pitches = { 1f, 1f, 0.97f, 1.05f };       // -z cheers, +z boos, the two sides cheer softly (no chanting)
        for (int i = 0; i < 4; i++)
        {
            var g = new GameObject("CrowdSection" + i); g.transform.SetParent(transform, false); g.transform.position = p[i];
            var s = g.AddComponent<AudioSource>(); s.loop = true; s.spatialBlend = 0.75f; s.minDistance = 8f; s.maxDistance = 45f; s.volume = 0f; s.playOnAwake = false;
            sections.Add(new Section { src = s, kind = kinds[i], pitch = pitches[i] });
        }
        StartCoroutine(GenerateAll());
        if (commentary) { DefineLines(); StartTts(); StartCoroutine(LoadLoop()); }
    }

    void Update()
    {
        if (pool == null) return;
        float dt = Time.unscaledDeltaTime;
        cheerBoost = Mathf.MoveTowards(cheerBoost, 0f, dt * 0.45f); booBoost = Mathf.MoveTowards(booBoost, 0f, dt * 0.45f);
        bool talking = comSrc.isPlaying;
        float duck = talking ? 0.5f : 1f;
        foreach (var s in sections)
        {
            if (s.src.clip == null) continue;
            float target = s.kind == 1 ? 0.3f * booBoost : 0.5f * cheerBoost;     // silent until something happens, then they cheer
            s.level = Mathf.MoveTowards(s.level, target * duck, dt * 1.2f);
            s.src.volume = s.level * volume;
        }
        float fv = (fightOn ? 0.7f : 0f) * (talking ? 0.5f : 1f);
        var fightNow = customFight != null ? customFight : fightClip;
        if (fightNow != null)
        {
            if (fv > 0.001f && !fightSrc.isPlaying) { fightSrc.clip = fightNow; fightSrc.volume = 0f; fightSrc.Play(); }
            if (fightSrc.isPlaying)
            {
                fightSrc.volume = Mathf.MoveTowards(fightSrc.volume, fv * volume, dt * (fightOn ? 0.7f : 1.1f));
                if (!fightOn && fightSrc.volume <= 0.005f) fightSrc.Stop();
            }
        }
        if (songSrc.isPlaying)
        {
            float tv = songFade ? 0f : 0.9f * (talking ? 0.6f : 1f);
            songSrc.volume = Mathf.MoveTowards(songSrc.volume, tv * volume, dt * (songFade ? 0.35f : 1f));
            if (songFade && songSrc.volume <= 0.01f) { songSrc.Stop(); songFade = false; }
        }
        if (!talking && queue.Count > 0) { comSrc.clip = queue.Dequeue(); comSrc.volume = 1f; comSrc.Play(); lastLine = Time.unscaledTime; }
    }

    void Shot(AudioClip c, float vol, float pitch)
    {
        if (c == null) return;
        var s = pool[next]; next = (next + 1) % pool.Length;
        s.pitch = pitch; s.PlayOneShot(c, vol * volume);
    }
    IEnumerator Dings(int n) { for (int i = 0; i < n; i++) { Shot(bell, 1f, 1f); yield return new WaitForSecondsRealtime(0.38f); } }
    void PlaySong(bool a)
    {
        var c = a ? (customSongA != null ? customSongA : songA) : (customSongB != null ? customSongB : songB); if (c == null) return;
        songSrc.clip = c; songSrc.volume = 0f; songFade = false; songSrc.Play();
    }

    // ---------------------------------------------------------------- commentary (Windows text-to-speech)
    void Add(string cat, string text, bool male = true, int rate = 1)
    {
        var l = new Line { cat = cat, text = text, male = male, rate = rate };
        lines.Add(l); List<Line> list; if (!byCat.TryGetValue(cat, out list)) { list = new List<Line>(); byCat[cat] = list; } list.Add(l);
    }
    public static string weightA = "one hundred and ninety pounds", weightB = "ONE THOUSAND POUNDS";
    void DefineLines()
    {
        string A = nameA, B = nameB;
        // the intro lines come first so they are the first to be generated
        Add("welcome", "LAAADIES AND GENTLEMEN!!! WELCOME TO THE SHADOW BOX ARENA!!! TONIGHT... IT IS MAN... VERSUS... MACHINE!!!", true, 3);
        Add("intro_b", "IN THE BLUE CORNER!!! WEIGHING IN AT... " + weightB + "!!! HE IS UNBEATABLE!!! HE IS UNSTOPPABLE!!! HE IS... " + B + "!!!", true, 3);
        Add("intro_a", "AND IN THE RED CORNER!!! WEIGHING IN AT... " + weightA + "!!! THE PRIDE OF THE SHADOW BOXING WORLD!!! LADIES AND GENTLEMEN... " + A + "!!!", true, 3);
        for (int r = 1; r <= Mathf.Max(3, totalRounds); r++)
            Add("round_" + r, r == totalRounds && r > 1 ? "THE FINAL ROUND!!! THIS IS IT!!! SECONDS OUT!!!" : "ROUND " + r + "!!! SECONDS OUT!!! HERE WE GO!!!", true, 3);
        Add("go", "LET'S GET IT ON!!!", true, 4); Add("go", "FIGHT!!!", true, 4); Add("go", "HERE WE GO!!!", false, 4);
        Add("hitP", "OHHH!!! WHAT A SHOT BY " + A + "!!!", true, 4); Add("hitP", "OH!!! CLEAN CONNECTION!!!", false, 4); Add("hitP", A + " LANDS IT!!! BOOM!!!", true, 4);
        Add("hitP", "BEAUTIFUL!!! ABSOLUTELY BEAUTIFUL PUNCH!!!", false, 4); Add("hitP", "THAT ONE HURT!!! THAT ONE REALLY HURT!!!", true, 4); Add("hitP", "RIGHT ON THE CHIN!!! OH MY GOODNESS!!!", true, 4);
        Add("hitP", "HE FELT THAT ONE!!! THE WHOLE ARENA FELT THAT ONE!!!", true, 4);
        Add("hitO", B + " FINDS THE TARGET!!! BANG!!!", true, 4); Add("hitO", "OHHH!!! " + A + " FELT THAT ONE!!!", false, 4); Add("hitO", B + " IS READING HIM LIKE A BOOK!!!", true, 4);
        Add("hitO", "THAT IS GOING TO LEAVE A MARK!!!", true, 4); Add("hitO", "HE WALKED RIGHT INTO THAT!!! OH NO!!!", false, 4); Add("hitO", "WHAT A COUNTER!!! UNBELIEVABLE!!!", true, 4);
        Add("miss", "SWING AND A MISS!!!", true, 3); Add("miss", "NOTHING BUT AIR!!!", false, 3); Add("miss", "HE MISSED HIM BY A MILE!!!", true, 3);
        Add("quiet", "THEY ARE CIRCLING!!! WHO IS GOING TO BREAK FIRST?!", false, 3); Add("quiet", "WHAT A FIGHT!!! WHAT A FIGHT THIS IS!!!", true, 3);
        Add("quiet", "THE CROWD IS GOING CRAZY!!! LISTEN TO THIS PLACE!!!", false, 3); Add("quiet", "HANDS UP!!! CHIN DOWN!!! THIS IS INTENSE!!!", true, 3);
        Add("quiet", "THIS IS WHAT BOXING IS ALL ABOUT!!!", true, 3);
        Add("hurtP", "HE IS IN TROUBLE!!! " + A + " IS HURT!!! HE IS HURT!!!", true, 4); Add("hurtO", B + " IS WOBBLING!!! HE IS ROCKED!!!", true, 4);
        Add("endround", "AND THAT'S THE BELL!!! WHAT A ROUND!!!", true, 3);
        Add("corner", "THE CORNERS GO TO WORK!!! WATER!!! TOWELS!!! ADVICE!!!", false, 3);
        Add("corner", "A QUICK BREAK!!! LET'S SEE WHO COMES OUT HUNGRIER!!!", true, 3);
        Add("ko_a", "DOWN HE GOES!!! DOWN HE GOES!!! THAT'S THE KNOCKOUT!!! " + A + " WINS!!! UNBELIEVABLE!!! UNBELIEVABLE!!!", true, 4);
        Add("ko_b", "AND THAT'S IT!!! IT'S OVER!!! " + B + " WITH THE KNOCKOUT!!!", true, 4);
        Add("dec_a", "WE GO TO THE SCORECARDS!!! AND THE WINNER... BY DECISION... " + A + "!!!", true, 3);
        Add("dec_b", "WE GO TO THE SCORECARDS!!! AND THE WINNER... BY DECISION... " + B + "!!!", true, 3);
        Add("draw", "IT'S A DRAW!!! NOBODY COULD SEPARATE THEM TONIGHT!!!", true, 3);
    }
    string LineFile(Line l, string dir)
    {
        uint h = 2166136261; foreach (char ch in "v2" + l.text + (l.male ? "M" : "F") + l.rate) { h ^= ch; h *= 16777619; }
        return System.IO.Path.Combine(dir, "c_" + h.ToString("x8") + ".wav");
    }
    void StartTts()
    {
        if (Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer)
        { ttsFailed = true; Debug.Log("GameAudio: spoken commentary needs Windows. Skipping it."); return; }
        try
        {
            string dir = System.IO.Path.Combine(Application.persistentDataPath, "shadowbox_commentary"); System.IO.Directory.CreateDirectory(dir);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Add-Type -AssemblyName System.Speech");
            sb.AppendLine("$s = New-Object System.Speech.Synthesis.SpeechSynthesizer");
            sb.AppendLine("function Say($file,$male,$rate,$ssml,$plain){ if (Test-Path $file) { return }; try { if ($male) { $s.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]::Male) } else { $s.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]::Female) } } catch {}; $s.Rate = $rate; $s.Volume = 100; $tmp = $file + '.tmp'; $s.SetOutputToWaveFile($tmp); try { $s.SpeakSsml($ssml) } catch { $s.Speak($plain) }; $s.SetOutputToNull(); Move-Item $tmp $file }");
            bool any = false;
            foreach (var l in lines)
            {
                l.path = LineFile(l, dir);
                if (System.IO.File.Exists(l.path)) continue;
                any = true;
                string esc = System.Security.SecurityElement.Escape(l.text);
                string ssml = "<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xml:lang=\"en-US\"><voice gender=\"" + (l.male ? "male" : "female") + "\"><prosody pitch=\"high\" rate=\"fast\" volume=\"x-loud\">" + esc + "</prosody></voice></speak>";
                sb.AppendLine("Say '" + l.path.Replace("'", "''") + "' " + (l.male ? "$true" : "$false") + " " + l.rate + " '" + ssml.Replace("'", "''") + "' '" + l.text.Replace("'", "''") + "'");
            }
            if (!any) return;
            string ps1 = System.IO.Path.Combine(dir, "make_commentary.ps1"); System.IO.File.WriteAllText(ps1, sb.ToString());
            var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + ps1 + "\"");
            psi.CreateNoWindow = true; psi.UseShellExecute = false;
            System.Diagnostics.Process.Start(psi);
            Debug.Log("GameAudio: generating spoken commentary with Windows voices (first run only, about a minute).");
        }
        catch (System.Exception e) { ttsFailed = true; Debug.LogWarning("GameAudio: commentary could not start: " + e.Message); }
    }
    IEnumerator LoadLoop()
    {
        string dir = System.IO.Path.Combine(Application.persistentDataPath, "shadowbox_commentary");
        foreach (var l in lines) if (l.path == null) l.path = LineFile(l, dir);
        while (true)
        {
            foreach (var l in lines)
                if (l.clip == null && !l.loading && l.fails < 3 && System.IO.File.Exists(l.path)) { l.loading = true; StartCoroutine(LoadClip(l)); }
            yield return new WaitForSecondsRealtime(0.5f);
        }
    }
    IEnumerator LoadClip(Line l)
    {
        using (var req = UnityWebRequestMultimedia.GetAudioClip("file:///" + l.path.Replace("\\", "/"), AudioType.WAV))
        {
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                var c = DownloadHandlerAudioClip.GetContent(req);
                try   // make it sound shouted: normalise, then push it into soft clipping
                {
                    var d = new float[c.samples * c.channels]; c.GetData(d, 0);
                    float m = 0f; for (int i = 0; i < d.Length; i++) m = Mathf.Max(m, Mathf.Abs(d[i]));
                    float g = m > 1e-4f ? 1f / m : 1f;
                    for (int i = 0; i < d.Length; i++) d[i] = (float)System.Math.Tanh(d[i] * g * 2.4f) * 0.95f;
                    c.SetData(d, 0);
                }
                catch (System.Exception) { }
                l.clip = c;
            }
            else { l.fails++; l.loading = false; }
        }
    }
    bool AllLoaded(params string[] cats)
    {
        foreach (var c in cats) { List<Line> li; if (!byCat.TryGetValue(c, out li)) continue; bool ok = false; foreach (var l in li) if (l.clip != null) ok = true; if (!ok) return false; }
        return true;
    }
    void SayLine(string cat, bool priority)
    {
        List<Line> li; if (!byCat.TryGetValue(cat, out li)) return;
        var ready = new List<Line>(); foreach (var l in li) if (l.clip != null && l != lastPicked) ready.Add(l);
        if (ready.Count == 0) { foreach (var l in li) if (l.clip != null) ready.Add(l); if (ready.Count == 0) return; }
        if (!priority && (comSrc.isPlaying || queue.Count > 0 || Time.unscaledTime - lastLine < 1.6f)) return;     // never talk over a line
        var pick = ready[Random.Range(0, ready.Count)]; lastPicked = pick;
        if (priority) { if (queue.Count < 3) queue.Enqueue(pick.clip); } else queue.Enqueue(pick.clip);
    }

    // ---------------------------------------------------------------- generated clips
    float Noise() { return (float)(rng.NextDouble() * 2.0 - 1.0); }
    AudioClip Finish(string name, float[] d, float peak)
    {
        float m = 0f; for (int i = 0; i < d.Length; i++) m = Mathf.Max(m, Mathf.Abs(d[i]));
        float g = m > 1e-5f ? peak / m : 1f;
        for (int i = 0; i < d.Length; i++) d[i] *= g;
        var c = AudioClip.Create(name, d.Length, 1, SR, false); c.SetData(d, 0); return c;
    }
    // quick, dry swish (a miss)
    AudioClip MakeWhoosh()
    {
        int n = (int)(0.2f * SR); var d = new float[n]; float slow = 0f, fast = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n, env = Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.6f)); env *= env;
            float x = Noise(); slow += (x - slow) * 0.05f; float hp = x - slow; fast += (hp - fast) * 0.35f;
            d[i] = fast * env;
        }
        return Finish("whoosh", d, 0.7f);
    }
    AudioClip MakeClick()
    {
        int n = (int)(0.03f * SR); var d = new float[n];
        for (int i = 0; i < n; i++) d[i] = Noise() * Mathf.Exp(-i / (float)SR * 180f);
        return Finish("click", d, 0.6f);
    }
    AudioClip MakeHit(bool body)
    {
        int n = (int)(0.38f * SR); var d = new float[n]; float ph = 0f, lp = 0f;
        float f0 = body ? 95f : 150f, slap = body ? 0.10f : 0.32f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            ph += 2f * Mathf.PI * (f0 * Mathf.Exp(-t * 11f) + 42f) / SR;
            lp += (Noise() - lp) * slap;
            d[i] = Mathf.Sin(ph) * Mathf.Exp(-t * 13f) + lp * Mathf.Exp(-t * 38f) * 0.9f;
        }
        return Finish(body ? "hitBody" : "hitHead", d, 0.95f);
    }
    AudioClip MakeBlock()
    {
        int n = (int)(0.22f * SR); var d = new float[n]; float ph = 0f, lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR; ph += 2f * Mathf.PI * (70f + 40f * Mathf.Exp(-t * 20f)) / SR; lp += (Noise() - lp) * 0.06f;
            d[i] = Mathf.Sin(ph) * Mathf.Exp(-t * 22f) + lp * Mathf.Exp(-t * 40f) * 0.6f;
        }
        return Finish("block", d, 0.7f);
    }
    AudioClip MakeRoar(float seconds)
    {
        int n = (int)(seconds * SR); var d = new float[n]; float lo = 0f, hi = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n, ts = i / (float)SR;
            float env = Mathf.Clamp01(ts / 0.22f) * Mathf.Pow(1f - Mathf.Clamp01((t - 0.35f) / 0.65f), 1.6f);
            float wob = 0.8f + 0.2f * Mathf.Sin(ts * 2f * Mathf.PI * 5.3f) + 0.1f * Mathf.Sin(ts * 2f * Mathf.PI * 11f);
            float x = Noise(); lo += (x - lo) * 0.28f; hi += (x - hi) * 0.015f;
            d[i] = (lo - hi) * wob * env;
        }
        return Finish("roar", d, 0.85f);
    }
    AudioClip MakeBell()
    {
        int n = (int)(1.8f * SR); var d = new float[n];
        float[] f = { 640f, 1280f * 1.01f, 1760f, 2370f, 3100f }, a = { 1f, 0.7f, 0.5f, 0.35f, 0.2f }, k = { 1.6f, 2.2f, 3.2f, 4.5f, 6f };
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR, s = 0f;
            for (int j = 0; j < f.Length; j++) s += a[j] * Mathf.Sin(2f * Mathf.PI * f[j] * t) * Mathf.Exp(-t * k[j]);
            d[i] = s * Mathf.Clamp01(t / 0.003f);
        }
        return Finish("bell", d, 0.8f);
    }
    AudioClip MakeBeep(float freq, float len)
    {
        int n = (int)(len * SR); var d = new float[n];
        for (int i = 0; i < n; i++) { float t = i / (float)SR; d[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * Mathf.Clamp01(t / 0.005f) * Mathf.Clamp01((len - t) / 0.06f); }
        return Finish("beep", d, 0.95f);
    }

    // ---- a crowd made of many synthetic voices (glottal buzz through vowel formants) ----
    class Bq
    {
        float b0, b1, b2, a1, a2, z1, z2;
        public void Band(float f, float q) { float w = 2f * Mathf.PI * f / SR, al = Mathf.Sin(w) / (2f * q), cs = Mathf.Cos(w), a0 = 1f + al; b0 = al / a0; b1 = 0f; b2 = -al / a0; a1 = -2f * cs / a0; a2 = (1f - al) / a0; }
        public float P(float x) { float y = b0 * x + z1; z1 = b1 * x - a1 * y + z2; z2 = b2 * x - a2 * y; return y; }
    }
    struct Syl { public float t0, dur, p0, p1; public int v0, v1; public float amp; }
    static readonly float[][] Vowels = { new float[] { 400, 800, 2600 }, new float[] { 300, 870, 2240 }, new float[] { 730, 1090, 2440 }, new float[] { 530, 1840, 2480 } };   // O, U, A, E
    static readonly float[] FGain = { 1f, 0.7f, 0.35f }, FQ = { 9f, 10f, 12f };

    float[] Choir(float seconds, int voices, System.Func<int, List<Syl>> make)
    {
        int n = (int)(seconds * SR); var d = new float[n]; var bq = new Bq[3]; for (int i = 0; i < 3; i++) bq[i] = new Bq();
        for (int v = 0; v < voices; v++)
        {
            float basef = (v % 3 == 0 ? 215f : 125f + (float)rng.NextDouble() * 25f) * (1f + ((float)rng.NextDouble() - 0.5f) * 0.08f);
            float fs = 1f + ((float)rng.NextDouble() - 0.5f) * 0.16f, ph = 0f;
            foreach (var s in make(v))
            {
                int i0 = Mathf.Max(0, (int)(s.t0 * SR)), i1 = Mathf.Min(n, (int)((s.t0 + s.dur) * SR));
                for (int i = i0; i < i1; i++)
                {
                    float u = (i - i0) / (float)Mathf.Max(1, i1 - i0), t = i / (float)SR;
                    if ((i & 31) == 0)
                        for (int k = 0; k < 3; k++) bq[k].Band(Mathf.Lerp(Vowels[s.v0][k], Vowels[s.v1][k], u) * fs, FQ[k]);
                    float f0 = basef * Mathf.Lerp(s.p0, s.p1, u) * (1f + 0.012f * Mathf.Sin(2f * Mathf.PI * 5.5f * t + v));
                    ph += f0 / SR; ph -= Mathf.Floor(ph);
                    float src = (2f * ph - 1f) + Noise() * 0.12f, y = 0f;
                    for (int k = 0; k < 3; k++) y += bq[k].P(src) * FGain[k];
                    float env = Mathf.Clamp01(u / 0.08f) * Mathf.Clamp01((1f - u) / 0.25f);
                    d[i] += y * env * s.amp * 0.12f;
                }
            }
        }
        return d;
    }
    void Fade(float[] d, float sec) { int m = (int)(sec * SR); for (int i = 0; i < m && i < d.Length; i++) { float w = i / (float)m; d[i] *= w; d[d.Length - 1 - i] *= w; } }
    void Clap(float[] d, float t0, float amp)
    {
        int i0 = (int)(t0 * SR), len = (int)(0.05f * SR); float lp = 0f;
        for (int i = 0; i < len && i0 + i < d.Length; i++) { float x = Noise(); lp += (x - lp) * 0.5f; d[i0 + i] += (x - lp) * Mathf.Exp(-i / (float)SR * 70f) * amp; }
    }
    AudioClip MakeBoo()
    {
        float len = 5f;
        var d = Choir(len, 10, v =>
        {
            var list = new List<Syl>(); float t = (float)rng.NextDouble() * 0.8f;
            while (t < len - 1f) { float du = 1.0f + (float)rng.NextDouble() * 1.2f; list.Add(new Syl { t0 = t, dur = du, p0 = 1.15f, p1 = 0.82f, v0 = 1, v1 = 0, amp = 1f }); t += du + (float)rng.NextDouble() * 0.5f; }
            return list;
        });
        Fade(d, 0.15f); return Finish("boo", d, 0.8f);
    }
    AudioClip MakeCheer()
    {
        float len = 5f;
        var d = Choir(len, 11, v =>
        {
            var list = new List<Syl>(); float t = (float)rng.NextDouble() * 0.6f;
            while (t < len - 0.8f) { float du = 0.7f + (float)rng.NextDouble() * 1.3f; list.Add(new Syl { t0 = t, dur = du, p0 = 0.95f, p1 = 1.35f, v0 = 2, v1 = 2, amp = 1f }); t += du * 0.8f + (float)rng.NextDouble() * 0.4f; }
            return list;
        });
        for (int k = 0; k < 12; k++) Clap(d, (float)rng.NextDouble() * (len - 0.2f), 0.25f);
        Fade(d, 0.15f); return Finish("cheer", d, 0.8f);
    }

    // ---- two original entrance songs (drums + bass + lead) ----
    void Tone(float[] d, float t0, float len, float f, int wave, float amp, float decay)
    {
        int i0 = (int)(t0 * SR), n = (int)(len * SR); float ph = 0f;
        for (int i = 0; i < n && i0 + i < d.Length; i++)
        {
            float t = i / (float)SR; ph += f / SR; ph -= Mathf.Floor(ph);
            float w = wave == 0 ? Mathf.Sin(2f * Mathf.PI * ph) : wave == 1 ? (2f * ph - 1f) : (ph < 0.5f ? 1f : -1f);
            d[i0 + i] += w * amp * Mathf.Exp(-t * decay) * Mathf.Clamp01(t / 0.004f);
        }
    }
    void Kick(float[] d, float t0, float amp)
    {
        int i0 = (int)(t0 * SR), n = (int)(0.3f * SR); float ph = 0f;
        for (int i = 0; i < n && i0 + i < d.Length; i++) { float t = i / (float)SR; ph += 2f * Mathf.PI * (45f + 90f * Mathf.Exp(-t * 28f)) / SR; d[i0 + i] += Mathf.Sin(ph) * Mathf.Exp(-t * 13f) * amp; }
    }
    void Snare(float[] d, float t0, float amp)
    {
        int i0 = (int)(t0 * SR), n = (int)(0.22f * SR); float lp = 0f;
        for (int i = 0; i < n && i0 + i < d.Length; i++) { float t = i / (float)SR; float x = Noise(); lp += (x - lp) * 0.6f; d[i0 + i] += (lp * Mathf.Exp(-t * 20f) + Mathf.Sin(2f * Mathf.PI * 190f * t) * Mathf.Exp(-t * 30f) * 0.5f) * amp; }
    }
    void Hat(float[] d, float t0, float amp)
    {
        int i0 = (int)(t0 * SR), n = (int)(0.06f * SR); float lp = 0f;
        for (int i = 0; i < n && i0 + i < d.Length; i++) { float x = Noise(); lp += (x - lp) * 0.3f; d[i0 + i] += (x - lp) * Mathf.Exp(-i / (float)SR * 70f) * amp; }
    }
    static float Hz(float root, int semis) { return root * Mathf.Pow(2f, semis / 12f); }
    const int R = -99;
    AudioClip MakeSong(bool rock)
    {
        float bpm = rock ? 100f : 140f, step = 60f / bpm / 4f; int bars = rock ? 8 : 8, steps = bars * 16;
        var d = new float[(int)(steps * step * SR) + SR / 2];
        string[] kickA = { "x.......x.x.....", "x.......x.......", "x.......x.x.....", "x.......x.xx...." };
        string[] kickB = { "x.....x...x.....", "x.....x....x....", "x.....x...x.....", "x.....x....x.xx.." };
        int[][] bassA = {
            new int[] { 0, R, R, 0, R, R, 0, R, 3, R, R, 3, 5, R, 3, R }, new int[] { -2, R, R, -2, R, R, -2, R, 0, R, R, 0, 3, R, 0, R } };
        int[][] leadA = { new int[] { 12, R, R, 15, R, R, 17, R, 15, R, 12, R, 10, R, R, R }, new int[] { 12, R, R, 15, R, R, 19, R, 17, R, 15, R, 12, R, R, R } };
        int[][] bassB = { new int[] { 0, R, R, R, R, R, R, R, R, R, 3, R, R, R, R, R }, new int[] { -2, R, R, R, R, R, R, R, R, R, 0, R, R, R, 3, R } };
        int[][] leadB = { new int[] { 0, R, 3, R, 7, R, 3, R, 0, R, 3, R, 10, R, 7, R }, new int[] { 0, R, 3, R, 7, R, 12, R, 10, R, 7, R, 3, R, 0, R } };
        for (int bar = 0; bar < bars; bar++)
        {
            string kp = rock ? kickA[bar % 4] : kickB[bar % 4];
            for (int s = 0; s < 16; s++)
            {
                float t = (bar * 16 + s) * step;
                if (kp[s] == 'x') Kick(d, t, rock ? 0.9f : 1f);
                if (rock) { if (s == 4 || s == 12) Snare(d, t, 0.6f); if (s % 2 == 0) Hat(d, t, 0.12f); }
                else { if (s == 8) { Snare(d, t, 0.55f); Snare(d, t + 0.012f, 0.3f); } if (s % 2 == 0 || bar % 2 == 1 && s > 11) Hat(d, t, 0.10f); }
                int bn = (rock ? bassA : bassB)[bar % 2][s];
                if (bn != R) { if (rock) Tone(d, t, step * 2.2f, Hz(55f, bn), 1, 0.30f, 5f); else Tone(d, t, 0.6f, Hz(36.7f, bn), 0, 0.55f, 3.5f); }
                int ln = (rock ? leadA : leadB)[bar % 2][s];
                if (ln != R && bar >= 2) { if (rock) Tone(d, t, step * 2.5f, Hz(110f, ln), 2, 0.07f, 4f); else Tone(d, t, 0.3f, Hz(293.66f, ln), 2, 0.07f, 9f); }
            }
            if (rock) { float t = bar * 16 * step; float root = bar % 2 == 0 ? 110f : 98f; Tone(d, t, 0.9f, root, 1, 0.10f, 2.5f); Tone(d, t, 0.9f, root * 1.5f, 1, 0.08f, 2.5f); Tone(d, t, 0.9f, root * 2f, 1, 0.06f, 2.5f); }
            else { float t = bar * 16 * step; Tone(d, t, 16 * step, 146.8f, 0, 0.05f, 0.3f); Tone(d, t, 16 * step, 174.6f, 0, 0.04f, 0.3f); }
        }
        return Finish(rock ? "songRock" : "songTrap", d, 0.85f);
    }


    // the song that plays under the rounds: driving rock, 16 bars, an original riff
    AudioClip MakeFightSong()
    {
        float bpm = 132f, step = 60f / bpm / 4f; int bars = 16, steps = bars * 16;
        var d = new float[(int)(steps * step * SR) + SR / 2];
        int[] roots = { 0, 0, -4, -2, 0, 0, -4, -2, 3, 3, -2, -2, 0, 0, -4, -2 };      // E E C D | E E C D | G G D D | E E C D  (semitones above E)
        int[] riff = { 12, R, 15, R, 17, 18, 17, R, 15, R, 12, R, 10, R, R, R };       // minor-pentatonic hook
        for (int bar = 0; bar < bars; bar++)
        {
            int root = roots[bar]; bool big = bar >= 8;
            for (int s2 = 0; s2 < 16; s2++)
            {
                float t = (bar * 16 + s2) * step;
                if (s2 == 0 || s2 == 6 || s2 == 8 || (s2 == 10 && bar % 2 == 1) || (big && s2 == 14)) Kick(d, t, 0.95f);
                if (s2 == 4 || s2 == 12) { Snare(d, t, 0.7f); if (big) Snare(d, t + 0.01f, 0.35f); }
                if (s2 % 2 == 0 || big) Hat(d, t, s2 % 4 == 2 ? 0.16f : 0.10f);
                if (s2 % 2 == 0) Tone(d, t, step * 1.9f, Hz(82.41f, root), 1, 0.30f, 7f);                                    // pumping bass
                if (s2 == 0 || s2 == 3 || s2 == 6 || s2 == 8 || s2 == 11 || s2 == 14)                                          // power chords
                {
                    float f = Hz(164.81f, root);
                    Tone(d, t, 0.26f, f, 1, 0.075f, 7f); Tone(d, t, 0.26f, f * 1.498f, 1, 0.065f, 7f); Tone(d, t, 0.26f, f * 2f, 1, 0.05f, 7f);
                }
                if (bar >= 4 && riff[s2] != R && bar % 4 < 2) Tone(d, t, step * 2.3f, Hz(329.63f, riff[s2] - 12 + root), 2, 0.06f, 5f);   // lead
            }
            if (bar % 4 == 3) { float t = (bar * 16 + 12) * step; for (int k = 0; k < 4; k++) Snare(d, t + k * step, 0.4f + 0.1f * k); }   // fill
        }
        for (int i = 0; i < d.Length; i++) d[i] = (float)System.Math.Tanh(d[i] * 1.5f);        // a little grit
        return Finish("fightSong", d, 0.85f);
    }

    IEnumerator GenerateAll()
    {
        booClip = MakeBoo(); yield return null;
        cheerClip = MakeCheer(); yield return null;
        songA = MakeSong(true); yield return null;
        songB = MakeSong(false); yield return null;
        fightClip = MakeFightSong(); yield return null;
        foreach (var s in sections)
        {
            s.src.clip = s.kind == 1 ? booClip : cheerClip;
            s.src.pitch = s.pitch; s.src.time = Random.value * 2f; s.src.Play();
        }
    }
}
