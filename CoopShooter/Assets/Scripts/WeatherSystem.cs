using UnityEngine;

// Af en toe onweer: het gaat een tijdje regenen, de mist wordt dikker, en er slaat bliksem in
// (fel licht + donder). Daarna klaart het weer op. Het regent dus niet de hele tijd.
// Wordt automatisch gemaakt door de GameManager; de getallen kun je hier aanpassen.
public class WeatherSystem : MonoBehaviour
{
    public bool storms = true;
    public float firstStormAfter = 150f;                 // eerste onweer niet meteen
    public Vector2 timeBetweenStorms = new Vector2(180f, 360f);
    public Vector2 stormLength = new Vector2(60f, 110f);
    public Vector2 timeBetweenLightning = new Vector2(6f, 18f);
    [Range(0f, 1f)] public float rainVolume = 0.35f;

    public static bool Storming { get; private set; }

    private float nextStormAt;
    private float stormEndsAt;
    private float nextLightningAt;
    private float intensity;          // 0 = droog, 1 = volle regen (schuift langzaam)
    private float flashUntil;
    private float flashStrength;

    private ParticleSystem rain;
    private AudioSource rainSource;
    private AudioSource thunderSource;
    private AudioClip thunderClip;
    private float pendingThunderAt = -1f;
    private float pendingThunderVolume;

    private float baseFogEnd = -1f;
    private Light sun;
    private float baseSunIntensity;

    void Start()
    {
        nextStormAt = firstStormAfter;
        CreateRain();
        CreateAudio();
    }

    void Update()
    {
        bool playing = GameManager.Instance != null && GameManager.Instance.State == GameState.Playing;
        float dt = Time.deltaTime;   // staat stil in het menu en tijdens pauze

        if (storms && playing)
        {
            float t = Time.timeSinceLevelLoad;
            if (!Storming && t >= nextStormAt) BeginStorm(t);
            else if (Storming && t >= stormEndsAt) EndStorm(t);
        }

        // Regen langzaam aan en uit laten gaan
        intensity = Mathf.MoveTowards(intensity, Storming ? 1f : 0f, dt / 8f);
        UpdateRain();
        UpdateFog();

        // Bliksem
        if (Storming && playing && intensity > 0.5f && Time.timeSinceLevelLoad >= nextLightningAt)
        {
            Lightning();
            nextLightningAt = Time.timeSinceLevelLoad + Random.Range(timeBetweenLightning.x, timeBetweenLightning.y);
        }
        if (pendingThunderAt > 0f && Time.timeSinceLevelLoad >= pendingThunderAt)
        {
            pendingThunderAt = -1f;
            thunderSource.pitch = Random.Range(0.8f, 1.1f);
            thunderSource.PlayOneShot(thunderClip, pendingThunderVolume * Volume());
        }

        // Zon kort fel bij een flits
        if (sun != null)
        {
            bool flashing = Time.time < flashUntil;
            sun.intensity = flashing ? baseSunIntensity + flashStrength * 4f : baseSunIntensity;
        }
    }

    // ---------- Onweer ----------

    void BeginStorm(float now)
    {
        Storming = true;
        stormEndsAt = now + Random.Range(stormLength.x, stormLength.y);
        nextLightningAt = now + 8f;

        sun = FindSun();
        if (sun != null) baseSunIntensity = sun.intensity;
        if (RenderSettings.fog && RenderSettings.fogMode == FogMode.Linear) baseFogEnd = RenderSettings.fogEndDistance;

        foreach (PlayerMovement p in PlayerMovement.All) p.ShowMessage("Er komt onweer aan...", 3f);
    }

    void EndStorm(float now)
    {
        Storming = false;
        nextStormAt = now + Random.Range(timeBetweenStorms.x, timeBetweenStorms.y);
    }

    void Lightning()
    {
        // Twee snelle flitsen, daarna (een stukje later) de donder
        flashStrength = Random.Range(0.6f, 1f);
        flashUntil = Time.time + Random.Range(0.08f, 0.16f);
        Invoke(nameof(SecondFlash), 0.18f);
        LastFlashTime = Time.time;
        LastFlashStrength = flashStrength;

        pendingThunderAt = Time.timeSinceLevelLoad + Random.Range(0.4f, 2f);
        pendingThunderVolume = Mathf.Lerp(0.6f, 1f, flashStrength);
    }

    void SecondFlash()
    {
        flashUntil = Time.time + 0.07f;
        LastFlashTime = Time.time;
    }

    public static float LastFlashTime { get; private set; } = -99f;
    public static float LastFlashStrength { get; private set; }

    static Light FindSun()
    {
        if (RenderSettings.sun != null) return RenderSettings.sun;   // VisualSettings zet deze
        GameObject dl = GameObject.Find("Directional Light");
        return dl != null ? dl.GetComponent<Light>() : null;
    }

    void UpdateFog()
    {
        if (baseFogEnd <= 0f || !RenderSettings.fog || RenderSettings.fogMode != FogMode.Linear) return;
        RenderSettings.fogEndDistance = Mathf.Lerp(baseFogEnd, baseFogEnd * 0.6f, intensity);
        if (!Storming && intensity <= 0f) baseFogEnd = -1f;   // weer helemaal normaal
    }

    // ---------- Regen ----------

    void CreateRain()
    {
        GameObject go = new GameObject("Regen");
        go.transform.SetParent(transform, false);
        rain = go.AddComponent<ParticleSystem>();
        rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = rain.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = 1.2f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.035f);
        main.startColor = new Color(0.75f, 0.8f, 0.9f, 0.45f);
        main.maxParticles = 4000;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var shape = rain.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(40f, 1f, 40f);

        var vel = rain.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);   // een beetje schuin door de wind
        vel.y = new ParticleSystem.MinMaxCurve(-22f, -18f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0.5f);

        var emission = rain.emission;
        emission.rateOverTime = 0f;

        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f;
        r.lengthScale = 1f;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        Material template = Resources.Load<Material>("CoopShooter/ParticleSoft");
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (template != null)
        {
            r.sharedMaterial = new Material(template);   // doorzichtig, ook in de .exe
        }
        else if (shader != null)
        {
            Material m = new Material(shader);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            r.sharedMaterial = m;
        }
        rain.Play();
    }

    void UpdateRain()
    {
        if (rain == null) return;

        // Boven het midden van de spelers (regen valt alleen waar je kijkt, dat scheelt veel)
        Vector3 center = Vector3.zero;
        int n = 0;
        foreach (PlayerMovement p in PlayerMovement.All) { center += p.transform.position; n++; }
        if (n > 0) rain.transform.position = center / n + Vector3.up * 14f;

        var emission = rain.emission;
        emission.rateOverTime = 2600f * intensity;

        if (rainSource != null)
        {
            rainSource.volume = rainVolume * intensity * Volume();
            if (intensity > 0.01f && !rainSource.isPlaying) rainSource.Play();
            else if (intensity <= 0.01f && rainSource.isPlaying) rainSource.Stop();
        }
    }

    // ---------- Geluid (zelf gemaakt, geen bestanden nodig) ----------

    void CreateAudio()
    {
        rainSource = gameObject.AddComponent<AudioSource>();
        rainSource.clip = MakeRainClip();
        rainSource.loop = true;
        rainSource.spatialBlend = 0f;
        rainSource.volume = 0f;

        thunderSource = gameObject.AddComponent<AudioSource>();
        thunderSource.spatialBlend = 0f;
        thunderClip = MakeThunderClip();
    }

    static float Volume()
    {
        return SoundManager.Instance != null ? SoundManager.Instance.masterVolume : 0.8f;
    }

    static AudioClip MakeRainClip()
    {
        const int rate = 44100;
        int samples = rate * 3;
        float[] data = new float[samples];
        System.Random rnd = new System.Random(7);
        float low = 0f;
        for (int i = 0; i < samples; i++)
        {
            float white = (float)(rnd.NextDouble() * 2.0 - 1.0);
            low += (white - low) * 0.35f;                   // zacht ruisen
            float drop = rnd.NextDouble() < 0.0006 ? (float)rnd.NextDouble() * 0.6f : 0f;   // losse druppels
            data[i] = (low * 0.5f + drop) * 0.6f;
        }
        // Begin en eind in elkaar laten overlopen (geen tikje bij het herhalen)
        int fade = rate / 10;
        for (int i = 0; i < fade; i++)
        {
            float k = i / (float)fade;
            data[i] = data[i] * k + data[samples - fade + i] * (1f - k);
        }
        AudioClip clip = AudioClip.Create("Regen", samples - fade, 1, rate, false);
        float[] trimmed = new float[samples - fade];
        System.Array.Copy(data, trimmed, trimmed.Length);
        clip.SetData(trimmed, 0);
        return clip;
    }

    static AudioClip MakeThunderClip()
    {
        const int rate = 44100;
        int samples = (int)(rate * 3.5f);
        float[] data = new float[samples];
        System.Random rnd = new System.Random(11);
        float low = 0f, lower = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)rate;
            float white = (float)(rnd.NextDouble() * 2.0 - 1.0);
            low += (white - low) * 0.05f;
            lower += (low - lower) * 0.08f;                  // diep gerommel
            float crack = t < 0.15f ? white * (1f - t / 0.15f) * 0.5f : 0f;   // eerste knal
            float env = Mathf.Exp(-t * 0.9f) * (0.7f + 0.3f * Mathf.Sin(t * 7f));
            data[i] = Mathf.Clamp((lower * 6f + crack) * env, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create("Donder", samples, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
