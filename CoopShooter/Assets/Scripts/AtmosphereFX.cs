using System.Collections.Generic;
using UnityEngine;

// Extra sfeer: mist over de grond, stofjes in de lucht, rookpluimen en flikkerende lampen.
// Wordt automatisch gemaakt door VisualSettings; daar zet je de effecten aan of uit.
public class AtmosphereFX : MonoBehaviour
{
    private Material particleMaterial;
    private Texture2D softTexture;

    public void Setup(VisualSettings settings)
    {
        Bounds area = WalkableArea.PlayAreaBounds(new Bounds(Vector3.zero, new Vector3(50f, 5f, 50f)));
        float ground = area.min.y;
        if (WalkableArea.TryGetReference(out Vector3 refPoint)) ground = refPoint.y;

        particleMaterial = MakeParticleMaterial();
        if (particleMaterial == null)
        {
            Debug.LogWarning("AtmosphereFX: geen deeltjes-shader gevonden, mist/stof/rook worden overgeslagen.");
        }
        else
        {
            Color fog = settings.FogColor;
            if (settings.groundMist) CreateGroundMist(area, ground, fog);
            if (settings.dust) CreateDust(area, ground);
            if (settings.smoke) CreateSmoke(settings.smokeCount);
        }

        if (settings.flickeringLights) AddFlicker();
        if (settings.limitLampShadows) LimitShadows();
    }

    // ---------- Grondmist ----------

    void CreateGroundMist(Bounds area, float ground, Color fogColor)
    {
        ParticleSystem ps = NewSystem("Grondmist", new Vector3(area.center.x, ground + 0.6f, area.center.z));
        float surface = area.size.x * area.size.z;

        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 16f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(6f, 11f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        Color mist = Color.Lerp(fogColor, Color.white, 0.35f);
        mist.a = 0.09f;
        main.startColor = mist;
        main.maxParticles = 400;
        main.prewarm = true;
        main.loop = true;

        var emission = ps.emission;
        emission.rateOverTime = Mathf.Clamp(surface / 60f, 8f, 30f);

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(area.size.x, 0.6f, area.size.z);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0.2f, 0.5f);
        vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);

        FadeInOut(ps);
        ps.Play();
    }

    // ---------- Stofjes ----------

    void CreateDust(Bounds area, float ground)
    {
        ParticleSystem ps = NewSystem("Stof", new Vector3(area.center.x, ground + 3f, area.center.z));

        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
        main.startColor = new Color(1f, 0.9f, 0.75f, 0.55f);
        main.maxParticles = 600;
        main.prewarm = true;

        var emission = ps.emission;
        emission.rateOverTime = 60f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(area.size.x, 6f, area.size.z);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.3f;
        noise.frequency = 0.2f;

        FadeInOut(ps);
        ps.Play();
    }

    // ---------- Rook ----------

    void CreateSmoke(int count)
    {
        ArenaBuilder arena = ArenaBuilder.Instance;
        Transform root = arena == null ? null : (arena.buildArena ? arena.transform : arena.mapRoot);
        if (root == null || count <= 0) return;

        // Rook boven een paar willekeurige vaten (of kratten in de automatische arena)
        List<Renderer> candidates = new List<Renderer>();
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
        {
            string n = r.name.ToLower();
            if (n.Contains("barrel") || n.Contains("crate")) candidates.Add(r);
        }

        for (int i = 0; i < count && candidates.Count > 0; i++)
        {
            int pick = Random.Range(0, candidates.Count);
            Renderer r = candidates[pick];
            candidates.RemoveAt(pick);

            Vector3 top = new Vector3(r.bounds.center.x, r.bounds.max.y, r.bounds.center.z);
            ParticleSystem ps = NewSystem("Rook", top);

            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.12f, 0.12f, 0.13f, 0.35f);
            main.maxParticles = 80;
            main.prewarm = true;

            var emission = ps.emission;
            emission.rateOverTime = 7f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 8f;
            shape.radius = 0.25f;
            shape.rotation = new Vector3(-90f, 0f, 0f); // omhoog

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 3f));

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.3f, 0.7f); // waait een beetje opzij
            vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            FadeInOut(ps);
            ps.Play();

            // Een gloed van vuur onderin
            GameObject glow = new GameObject("Vuurgloed");
            glow.transform.SetParent(ps.transform, false);
            glow.transform.localPosition = Vector3.up * 0.3f;
            Light l = glow.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.5f, 0.2f);
            l.range = 5f;
            l.intensity = 2f;
            l.shadows = LightShadows.None;
            glow.AddComponent<FlickerLight>().strength = 0.5f;
        }
    }

    // ---------- Flikkerende lampen ----------

    void AddFlicker()
    {
        ArenaBuilder arena = ArenaBuilder.Instance;
        Transform root = arena == null ? null : (arena.buildArena ? arena.transform : arena.mapRoot);
        if (root == null) return;

        foreach (Light l in root.GetComponentsInChildren<Light>())
        {
            if (l.type == LightType.Directional) continue;
            if (Random.value < 0.2f) l.gameObject.AddComponent<FlickerLight>();
        }
    }

    // ---------- Prestaties ----------

    // Lampen in de map gooien geen (dure) schaduwen meer; alleen de zon wel.
    void LimitShadows()
    {
        ArenaBuilder arena = ArenaBuilder.Instance;
        Transform root = arena == null ? null : (arena.buildArena ? arena.transform : arena.mapRoot);
        if (root == null) return;

        foreach (Light l in root.GetComponentsInChildren<Light>(true))
        {
            if (l.type != LightType.Directional) l.shadows = LightShadows.None;
        }
    }

    // ---------- Hulpfuncties ----------

    ParticleSystem NewSystem(string systemName, Vector3 position)
    {
        GameObject go = new GameObject(systemName);
        go.transform.SetParent(transform, true);
        go.transform.position = position;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.playOnAwake = false;

        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = particleMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    static void FadeInOut(ParticleSystem ps)
    {
        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
    }

    Material MakeParticleMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) return null;

        // Zacht rondje als plaatje voor elk deeltje
        const int n = 64;
        softTexture = new Texture2D(n, n, TextureFormat.RGBA32, false);
        Color[] px = new Color[n * n];
        float c = (n - 1) / 2f;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                float a = Mathf.Clamp01(1f - d);
                px[y * n + x] = new Color(1f, 1f, 1f, a * a);
            }
        }
        softTexture.SetPixels(px);
        softTexture.Apply();

        // Kant-en-klaar doorzichtig materiaal uit Resources (gemaakt door de bouwknop).
        // Zelf instellen werkt in de editor, maar in de .exe worden de deeltjes dan dichte blokken.
        Material template = Resources.Load<Material>("CoopShooter/ParticleSoft");
        Material m = template != null ? new Material(template) : new Material(shader);
        m.SetTexture("_BaseMap", softTexture);
        if (template != null) return m;
        m.SetColor("_BaseColor", Color.white);

        // Doorzichtig maken
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return m;
    }
}

// Laat een lamp af en toe flikkeren
public class FlickerLight : MonoBehaviour
{
    [Range(0f, 1f)] public float strength = 0.85f;   // hoe diep het licht wegvalt
    private Light lamp;
    private float baseIntensity;
    private float seed;
    private float dipUntil;

    void Start()
    {
        lamp = GetComponent<Light>();
        if (lamp != null) baseIntensity = lamp.intensity;
        seed = Random.Range(0f, 100f);
    }

    void Update()
    {
        if (lamp == null) return;

        // Rustig trillen, met af en toe een korte uitval
        float wobble = Mathf.PerlinNoise(seed, Time.time * 3f);
        if (Time.time > dipUntil && Random.value < 0.004f) dipUntil = Time.time + Random.Range(0.05f, 0.25f);
        float dip = Time.time < dipUntil ? 1f - strength : 1f;

        lamp.intensity = baseIntensity * dip * Mathf.Lerp(1f - strength * 0.3f, 1f, wobble);
    }
}
