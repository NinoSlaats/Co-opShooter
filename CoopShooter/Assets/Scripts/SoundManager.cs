using System.Collections.Generic;
using UnityEngine;

// Speelt alle geluiden af. De geluiden worden standaard met code "gesynthetiseerd"
// (zelf gemaakt uit golven en ruis), dus je hebt geen geluidsbestanden nodig.
//
// Eigen geluiden gebruiken?
// 1. Zet dit script op het GameManager-object (Add Component → SoundManager).
// 2. Sleep een map met geluiden (bijv. van Kenney) naar het vakje "Sound Folder".
//    De geluiden worden dan automatisch gekoppeld op basis van hun naam.
// 3. Of sleep zelf geluiden in de lijstjes. Meerdere geluiden in een lijst = er wordt er willekeurig één gekozen.
// Lege lijstjes gebruiken het automatische geluid.
public enum Sfx { Shoot, EnemyShoot, Hit, Impact, EnemyDeath, PlayerHurt, Reload, Empty, WaveStart, GameOver, Pickup, Revive, MenuSelect, ZombieGroan, Electric }

public class SoundManager : MonoBehaviour
{
    public static SoundManager Instance { get; private set; }

    [Range(0f, 1f)] public float masterVolume = 0.8f;

    [Header("Automatisch koppelen")]
    public Object soundFolder;                 // sleep hier een map met geluiden in

    [Header("Eigen geluiden (optioneel)")]
    public AudioClip[] shoot;
    public AudioClip[] enemyShoot;
    public AudioClip[] hit;
    public AudioClip[] impact;
    public AudioClip[] enemyDeath;
    public AudioClip[] playerHurt;
    public AudioClip[] reload;
    public AudioClip[] empty;
    public AudioClip[] waveStart;
    public AudioClip[] gameOver;
    public AudioClip[] pickup;
    public AudioClip[] revive;
    public AudioClip[] menuSelect;
    public AudioClip[] zombieGroan;
    public AudioClip[] electric;

    private readonly Dictionary<Sfx, AudioClip> generated = new Dictionary<Sfx, AudioClip>();
    private readonly System.Random noise = new System.Random(1234);
    private const int Rate = 44100;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    static SoundManager Get()
    {
        if (Instance == null)
        {
            GameObject go = new GameObject("SoundManager");
            go.AddComponent<SoundManager>();
        }
        return Instance;
    }

    // Geluid op een plek in de wereld (dichtbij = harder)
    public static void Play(Sfx sfx, Vector3 position, float volume = 1f, float pitchVariation = 0.08f, float pitch = 1f)
    {
        Get().PlayInternal(sfx, position, volume, pitchVariation, 0.7f, pitch);
    }

    // Geluid dat overal even hard is (bijv. golf begint, game over)
    public static void Play2D(Sfx sfx, float volume = 1f)
    {
        Get().PlayInternal(sfx, Vector3.zero, volume, 0f, 0f, 1f);
    }

    void PlayInternal(Sfx sfx, Vector3 position, float volume, float pitchVariation, float spatial, float basePitch)
    {
        AudioClip clip = GetClip(sfx);
        if (clip == null) return;

        // In split-screen hoort maar één camera, dus dan minder "3D"
        if (GameManager.Instance != null && GameManager.Instance.PlayerCount > 1) spatial = Mathf.Min(spatial, 0.3f);

        GameObject go = new GameObject("Sfx_" + sfx);
        go.transform.position = position;
        AudioSource src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = volume * masterVolume;
        src.pitch = basePitch * (1f + Random.Range(-pitchVariation, pitchVariation));
        src.spatialBlend = spatial;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 3f;
        src.maxDistance = 60f;
        src.Play();
        Destroy(go, clip.length / Mathf.Max(0.5f, src.pitch) + 0.1f);
    }

    AudioClip GetClip(Sfx sfx)
    {
        AudioClip[] custom = null;
        switch (sfx)
        {
            case Sfx.Shoot: custom = shoot; break;
            case Sfx.EnemyShoot: custom = enemyShoot; break;
            case Sfx.Hit: custom = hit; break;
            case Sfx.Impact: custom = impact; break;
            case Sfx.EnemyDeath: custom = enemyDeath; break;
            case Sfx.PlayerHurt: custom = playerHurt; break;
            case Sfx.Reload: custom = reload; break;
            case Sfx.Empty: custom = empty; break;
            case Sfx.WaveStart: custom = waveStart; break;
            case Sfx.GameOver: custom = gameOver; break;
            case Sfx.Pickup: custom = pickup; break;
            case Sfx.Revive: custom = revive; break;
            case Sfx.MenuSelect: custom = menuSelect; break;
            case Sfx.ZombieGroan: custom = zombieGroan; break;
            case Sfx.Electric: custom = electric; break;
        }
        if (custom != null && custom.Length > 0)
        {
            AudioClip pick = custom[Random.Range(0, custom.Length)];
            if (pick != null) return pick;
        }

        if (!generated.TryGetValue(sfx, out AudioClip clip) || clip == null)
        {
            clip = Generate(sfx);
            generated[sfx] = clip;
        }
        return clip;
    }

    // ---------- Geluiden maken met code ----------

    AudioClip Generate(Sfx sfx)
    {
        switch (sfx)
        {
            case Sfx.Shoot:
                return Make("Shoot", 0.22f, t =>
                    Noise() * Mathf.Exp(-t * 28f) * 0.7f
                    + Sine(110f, t) * Mathf.Exp(-t * 22f) * 0.6f
                    + Sweep(900f, 200f, 0.22f, t) * Mathf.Exp(-t * 40f) * 0.25f);

            case Sfx.EnemyShoot:
                return Make("EnemyShoot", 0.18f, t =>
                    Sweep(1400f, 350f, 0.18f, t) * Mathf.Exp(-t * 14f) * 0.45f);

            case Sfx.Hit:
                return Make("Hit", 0.08f, t =>
                    (Noise() * 0.5f + Sine(1800f, t) * 0.5f) * Mathf.Exp(-t * 60f) * 0.8f);

            case Sfx.Impact:
                return Make("Impact", 0.06f, t => Noise() * Mathf.Exp(-t * 90f) * 0.4f);

            case Sfx.EnemyDeath:
                return Make("EnemyDeath", 0.4f, t =>
                    Mathf.Sign(Sweep(420f, 60f, 0.4f, t)) * 0.25f * Mathf.Exp(-t * 5f)
                    + Noise() * 0.2f * Mathf.Exp(-t * 12f));

            case Sfx.PlayerHurt:
                return Make("PlayerHurt", 0.25f, t =>
                    Sine(85f, t) * 0.8f * Mathf.Exp(-t * 12f) + Noise() * 0.3f * Mathf.Exp(-t * 30f));

            case Sfx.Reload:
                return Make("Reload", 0.5f, t => Click(t, 0f) + Click(t, 0.28f) * 1.2f);

            case Sfx.Empty:
                return Make("Empty", 0.08f, t => Click(t, 0f) * 0.6f);

            case Sfx.WaveStart:
                // Onheilspellende lage klanken met een dreun
                return Make("WaveStart", 1.6f, t =>
                    (Sine(55f, t) * 0.5f * Mathf.Exp(-t * 2.5f)
                     + (Sine(110f, t) + Sine(116.5f, t)) * 0.18f * Mathf.Clamp01(1.6f - t)
                     + Sine(220f + (t > 0.8f ? 13f : 0f), t) * 0.12f * Mathf.Exp(-((t - 0.8f) * (t - 0.8f)) * 6f)
                     + Noise() * 0.3f * Mathf.Exp(-t * 18f)));

            case Sfx.GameOver:
                return Notes("GameOver", new[] { 392f, 330f, 262f, 196f }, 0.28f);

            case Sfx.Pickup:
                return Make("Pickup", 0.25f, t => Sweep(600f, 1400f, 0.25f, t) * 0.35f * (1f - t / 0.25f));

            case Sfx.Revive:
                return Notes("Revive", new[] { 523f, 659f, 784f, 1047f }, 0.09f);

            case Sfx.MenuSelect:
                return Make("MenuSelect", 0.06f, t => Sine(880f, t) * 0.3f * Mathf.Exp(-t * 40f));

            case Sfx.ZombieGroan:
                // Laag gegrom: zakkende toon met ruis en trilling
                return Make("ZombieGroan", 0.9f, t =>
                {
                    float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.9f));
                    float tone = Mathf.Sign(Sweep(150f, 85f, 0.9f, t)) * 0.18f + Sine(70f, t) * 0.25f;
                    float tremolo = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 9f * t);
                    return (tone * tremolo + Noise() * 0.12f) * env * 0.8f;
                });

            case Sfx.Electric:
                // Zoemen en knetteren
                return Make("Electric", 0.6f, t =>
                    (Mathf.Sign(Sine(60f, t)) * 0.15f + Sine(120f, t) * 0.1f
                     + (Noise() > 0.85f ? Noise() * 0.6f : 0f)) * Mathf.Exp(-t * 2f));
        }
        return null;
    }

    AudioClip Make(string clipName, float seconds, System.Func<float, float> wave)
    {
        int n = Mathf.CeilToInt(seconds * Rate);
        float[] data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            data[i] = Mathf.Clamp(wave(t), -1f, 1f);
        }

        // Heel korte fade in/uit tegen klikjes
        int fade = Mathf.Min(64, n / 4);
        for (int i = 0; i < fade; i++)
        {
            float f = i / (float)fade;
            data[i] *= f;
            data[n - 1 - i] *= f;
        }

        AudioClip clip = AudioClip.Create(clipName, n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    AudioClip Notes(string clipName, float[] freqs, float noteLength)
    {
        float total = freqs.Length * noteLength + 0.2f;
        return Make(clipName, total, t =>
        {
            int idx = Mathf.Min((int)(t / noteLength), freqs.Length - 1);
            float localT = t - idx * noteLength;
            float f = freqs[idx];
            return (Sine(f, t) * 0.6f + Sine(f * 2f, t) * 0.15f) * Mathf.Exp(-localT * 6f) * 0.4f;
        });
    }

    float Noise() => (float)(noise.NextDouble() * 2.0 - 1.0);

    float Click(float t, float at)
    {
        if (t < at) return 0f;
        float lt = t - at;
        return (Noise() * 0.6f + Sine(2500f, t) * 0.4f) * Mathf.Exp(-lt * 120f);
    }

    static float Sine(float freq, float t) => Mathf.Sin(2f * Mathf.PI * freq * t);

    // Toon die van f0 naar f1 glijdt in d seconden
    static float Sweep(float f0, float f1, float d, float t) =>
        Mathf.Sin(2f * Mathf.PI * (f0 * t + (f1 - f0) * t * t / (2f * d)));

    // ---------- Geluiden automatisch koppelen (alleen in de editor) ----------

#if UNITY_EDITOR
    private Object lastFolder;

    void OnValidate()
    {
        if (soundFolder != null && soundFolder != lastFolder)
        {
            lastFolder = soundFolder;
            AutoAssign();
        }
    }

    [ContextMenu("Geluiden opnieuw koppelen")]
    void AutoAssign()
    {
        if (soundFolder == null) return;
        string folder = UnityEditor.AssetDatabase.GetAssetPath(soundFolder);
        if (!UnityEditor.AssetDatabase.IsValidFolder(folder))
        {
            Debug.LogWarning("SoundManager: sleep een MAP in Sound Folder, geen los bestand.");
            return;
        }

        var clips = new System.Collections.Generic.List<AudioClip>();
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:AudioClip", new[] { folder }))
        {
            AudioClip c = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            if (c != null) clips.Add(c);
        }

        // Per soort geluid: woorden waar we in de bestandsnaam naar zoeken (Kenney-namen en algemene namen)
        shoot = Match(clips, "laserSmall", "laserRetro", "shoot", "shot", "gun", "pistol", "rifle", "blaster");
        enemyShoot = Match(clips, "laserLarge", "enemyshot", "enemy_shot", "zap");
        hit = Match(clips, "impactMetal_light", "impactPlate_light", "hitmarker", "bullet_hit", "hit");
        impact = Match(clips, "impactGeneric_light", "impactWood_light", "impactSoft_medium", "ricochet", "impact");
        enemyDeath = Match(clips, "explosionCrunch", "lowFrequency_explosion", "explosion", "death", "die");
        playerHurt = Match(clips, "impactPunch_heavy", "impactPunch", "hurt", "pain", "damage");
        reload = Match(clips, "reload", "doorClose", "forceField", "switch");
        empty = Match(clips, "dryfire", "empty", "click", "tick");
        waveStart = Match(clips, "wave", "confirmation", "bong", "maximize", "alarm");
        gameOver = Match(clips, "gameover", "game_over", "lose", "error", "minimize");
        pickup = Match(clips, "powerUp", "pickup", "pick_up", "pluck", "coin", "drop");
        revive = Match(clips, "revive", "heal", "glass", "question");
        menuSelect = Match(clips, "select", "toggle", "click", "scroll");
        zombieGroan = Match(clips, "zombie", "groan", "growl", "monster");
        electric = Match(clips, "electric", "spark", "zap", "forceField");

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"SoundManager: {clips.Count} geluiden gevonden en gekoppeld. Kijk in de lijstjes of het klopt.");
    }

    // Zoekt geluiden waarvan de naam het eerste trefwoord bevat (anders het volgende, enz.)
    static AudioClip[] Match(System.Collections.Generic.List<AudioClip> clips, params string[] words)
    {
        foreach (string w in words)
        {
            var found = clips.FindAll(c => c.name.ToLower().Contains(w.ToLower()));
            if (found.Count > 0) return found.ToArray();
        }
        return new AudioClip[0];
    }
#endif
}
