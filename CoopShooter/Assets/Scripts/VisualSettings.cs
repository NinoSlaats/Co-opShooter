using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Regelt de sfeer van het spel: tijd van de dag, lucht, licht, mist en "post-processing"
// (gloei-effect/bloom, donkere randen, kleuren), plus extra effecten (grondmist, stof, rook, flikkerende lampen).
// Zet dit script op het Arena-object. Kies een sfeer bij "Preset" en speel met de instellingen!
public enum SkyPreset { Schemering, Maanlicht, Dag, Donker }

public class VisualSettings : MonoBehaviour
{
    public static VisualSettings Instance { get; private set; }

    [Header("Sfeer")]
    public SkyPreset preset = SkyPreset.Schemering;
    public Light sun;                         // leeg = automatisch het "Directional Light" zoeken
    [Range(0f, 2f)] public float brightness = 1f;   // alles lichter of donkerder

    [Header("Mist")]
    public bool fog = true;
    public float fogStart = 25f;
    public float fogEnd = 110f;

    [Header("Post-processing")]
    public bool postProcessing = true;
    public float bloomIntensity = 1.2f;       // hoe sterk gloeiende dingen stralen
    [Range(0f, 1f)] public float vignette = 0.3f;
    public float saturation = 15f;
    public float contrast = 12f;

    [Header("Extra sfeer")]
    public bool groundMist = true;
    public bool dust = true;
    public bool smoke = true;
    public int smokeCount = 3;
    public bool flickeringLights = true;
    public bool limitLampShadows = true;      // lampen zonder schaduw = veel sneller

    // Kleuren van de gekozen sfeer (worden ingevuld bij het starten)
    public Color SkyColor { get; private set; }
    public Color FogColor { get; private set; }

    void Awake()
    {
        Instance = this;
        ApplyPreset();
        if (postProcessing) CreateVolume();
    }

    void Start()
    {
        // Effecten pas na het opbouwen van de map (die gebeurt in Awake/Start van de ArenaBuilder)
        AtmosphereFX fx = gameObject.AddComponent<AtmosphereFX>();
        fx.Setup(this);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ---------- Sfeer instellen ----------

    void ApplyPreset()
    {
        float brightness = this.brightness * GameSettings.Brightness;

        if (sun == null) sun = RenderSettings.sun;
        if (sun == null)
        {
            GameObject dl = GameObject.Find("Directional Light");
            if (dl != null) sun = dl.GetComponent<Light>();
        }

        Color sunColor, ambientSky, ambientEquator, ambientGround, skyTint, groundColor;
        float sunIntensity, sunPitch, sunYaw, exposure, atmosphere;

        switch (preset)
        {
            case SkyPreset.Maanlicht:
                sunColor = new Color(0.55f, 0.65f, 1f); sunIntensity = 0.55f; sunPitch = 35f; sunYaw = 150f;
                ambientSky = new Color(0.16f, 0.2f, 0.34f); ambientEquator = new Color(0.12f, 0.14f, 0.22f); ambientGround = new Color(0.05f, 0.05f, 0.08f);
                FogColor = new Color(0.06f, 0.08f, 0.14f);
                skyTint = new Color(0.25f, 0.3f, 0.5f); groundColor = new Color(0.05f, 0.05f, 0.08f); exposure = 0.18f; atmosphere = 0.6f;
                break;

            case SkyPreset.Dag:
                sunColor = new Color(1f, 0.96f, 0.88f); sunIntensity = 1.3f; sunPitch = 50f; sunYaw = -40f;
                ambientSky = new Color(0.55f, 0.62f, 0.75f); ambientEquator = new Color(0.45f, 0.45f, 0.42f); ambientGround = new Color(0.25f, 0.22f, 0.2f);
                FogColor = new Color(0.68f, 0.72f, 0.78f);
                skyTint = new Color(0.5f, 0.55f, 0.65f); groundColor = new Color(0.4f, 0.36f, 0.32f); exposure = 1.3f; atmosphere = 1f;
                break;

            case SkyPreset.Donker:
                sunColor = new Color(0.7f, 0.75f, 0.9f); sunIntensity = 0.6f; sunPitch = 45f; sunYaw = 30f;
                ambientSky = ambientEquator = ambientGround = new Color(0.35f, 0.38f, 0.5f);
                FogColor = new Color(0.05f, 0.06f, 0.1f);
                skyTint = Color.black; groundColor = Color.black; exposure = 0f; atmosphere = 0f;
                break;

            default: // Schemering
                sunColor = new Color(1f, 0.58f, 0.32f); sunIntensity = 1.15f; sunPitch = 9f; sunYaw = -35f;
                ambientSky = new Color(0.42f, 0.33f, 0.52f); ambientEquator = new Color(0.42f, 0.3f, 0.3f); ambientGround = new Color(0.14f, 0.11f, 0.12f);
                FogColor = new Color(0.42f, 0.3f, 0.34f);
                skyTint = new Color(0.55f, 0.35f, 0.55f); groundColor = new Color(0.3f, 0.2f, 0.2f); exposure = 1.1f; atmosphere = 1.6f;
                break;
        }

        // Zon / maan
        if (sun != null)
        {
            sun.color = sunColor;
            sun.intensity = sunIntensity * brightness;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(sunPitch, sunYaw, 0f);
            RenderSettings.sun = sun;
        }

        // Licht uit de omgeving (lucht boven, horizon, grond)
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ambientSky * brightness;
        RenderSettings.ambientEquatorColor = ambientEquator * brightness;
        RenderSettings.ambientGroundColor = ambientGround * brightness;

        // Lucht
        SkyColor = FogColor;
        if (preset != SkyPreset.Donker)
        {
            Shader skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                Material sky = new Material(skyShader);
                sky.SetFloat("_SunSize", preset == SkyPreset.Maanlicht ? 0.03f : 0.045f);
                sky.SetFloat("_AtmosphereThickness", atmosphere);
                sky.SetColor("_SkyTint", skyTint);
                sky.SetColor("_GroundColor", groundColor);
                sky.SetFloat("_Exposure", exposure * brightness);
                RenderSettings.skybox = sky;
            }
        }

        // Mist (in de kleur van de horizon)
        RenderSettings.fog = fog;
        RenderSettings.fogColor = FogColor;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = fogStart;
        RenderSettings.fogEndDistance = fogEnd;
    }

    // Opnieuw toepassen (bijv. na het aanpassen van de helderheid in het menu)
    public void Refresh()
    {
        ApplyPreset();
    }

    void CreateVolume()
    {
        GameObject go = new GameObject("PostProcessing");
        go.transform.SetParent(transform, false);

        Volume volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10;

        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        volume.sharedProfile = profile;

        Bloom bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(bloomIntensity);
        bloom.threshold.Override(0.9f);

        Vignette vig = profile.Add<Vignette>(true);
        vig.intensity.Override(vignette);

        ColorAdjustments color = profile.Add<ColorAdjustments>(true);
        color.saturation.Override(saturation);
        color.contrast.Override(contrast);

        Tonemapping tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);
    }

    // Wordt door elke speler aangeroepen voor zijn eigen camera
    public static void ApplyToCamera(Camera cam)
    {
        if (Instance == null || cam == null) return;

        if (Instance.preset == SkyPreset.Donker || RenderSettings.skybox == null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Instance.SkyColor;
        }
        else
        {
            cam.clearFlags = CameraClearFlags.Skybox;
        }

        if (Instance.postProcessing)
        {
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.renderPostProcessing = true;
        }
    }
}
