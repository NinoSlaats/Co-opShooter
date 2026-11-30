using UnityEngine;

// Instellingen die de speler in het menu kan aanpassen. Ze worden onthouden (ook na afsluiten).
// Je hoeft dit script nergens op te zetten.
public static class GameSettings
{
    public static float MouseSensitivity { get; private set; } = 1f;   // 1 = normaal
    public static float PadSensitivity { get; private set; } = 1f;
    public static float Volume { get; private set; } = 0.8f;
    public static float Brightness { get; private set; } = 1f;         // bovenop de helderheid van VisualSettings
    public static bool InvertY { get; private set; }
    public static bool ShowMinimap { get; private set; } = true;
    public static bool ShowDamageNumbers { get; private set; } = true;
    public static bool ShowFps { get; private set; } = true;           // FPS-teller linksboven (ook F3)
    public static int Difficulty { get; private set; } = 1;            // 0 = Makkelijk, 1 = Normaal, 2 = Moeilijk

    // ---------- Moeilijkheid ----------
    // Alles wat makkelijker/moeilijker wordt, staat hier bij elkaar. Pas gerust de getallen aan.
    //                                              Makkelijk  Normaal  Moeilijk
    static readonly float[] enemyHealth  = {          0.6f,     0.8f,    1.15f };   // levens van zombies
    static readonly float[] enemyDamage  = {          0.5f,     0.7f,    1.1f  };   // schade die zombies doen
    static readonly float[] enemyCount   = {          0.7f,     0.85f,   1.1f  };   // aantal zombies per golf
    static readonly float[] enemySpeed   = {          0.85f,    0.93f,   1.0f  };   // snelheid van zombies
    static readonly float[] healthGrowth = {          0.5f,     0.7f,    1.0f  };   // hoe snel zombies sterker worden per golf
    static readonly float[] pointsMul    = {          1.5f,     1.2f,    1.0f  };   // punten per kill
    static readonly int[]   startBonus   = {          750,      500,     0     };   // extra punten bij de start

    public static float EnemyHealthMul => enemyHealth[Difficulty];
    public static float EnemyDamageMul => enemyDamage[Difficulty];
    public static float EnemyCountMul => enemyCount[Difficulty];
    public static float EnemySpeedMul => enemySpeed[Difficulty];
    public static float HealthGrowthMul => healthGrowth[Difficulty];
    public static float PointsMul => pointsMul[Difficulty];
    public static int StartBonus => startBonus[Difficulty];
    public static string DifficultyName => Difficulty == 0 ? "Makkelijk" : Difficulty == 2 ? "Moeilijk" : "Normaal";

    private static bool loaded;

    public static void Load()
    {
        if (loaded) return;
        loaded = true;
        MouseSensitivity = PlayerPrefs.GetFloat("set_mouse", 1f);
        PadSensitivity = PlayerPrefs.GetFloat("set_pad", 1f);
        Volume = PlayerPrefs.GetFloat("set_volume", 0.8f);
        Brightness = PlayerPrefs.GetFloat("set_brightness", 1f);
        InvertY = PlayerPrefs.GetInt("set_inverty", 0) == 1;
        ShowMinimap = PlayerPrefs.GetInt("set_minimap", 1) == 1;
        ShowDamageNumbers = PlayerPrefs.GetInt("set_dmgnumbers", 1) == 1;
        ShowFps = PlayerPrefs.GetInt("set_fps2", 1) == 1;
        Difficulty = Mathf.Clamp(PlayerPrefs.GetInt("set_difficulty", 1), 0, 2);
        Apply();
    }

    public static void Save()
    {
        PlayerPrefs.SetFloat("set_mouse", MouseSensitivity);
        PlayerPrefs.SetFloat("set_pad", PadSensitivity);
        PlayerPrefs.SetFloat("set_volume", Volume);
        PlayerPrefs.SetFloat("set_brightness", Brightness);
        PlayerPrefs.SetInt("set_inverty", InvertY ? 1 : 0);
        PlayerPrefs.SetInt("set_minimap", ShowMinimap ? 1 : 0);
        PlayerPrefs.SetInt("set_dmgnumbers", ShowDamageNumbers ? 1 : 0);
        PlayerPrefs.SetInt("set_fps2", ShowFps ? 1 : 0);
        PlayerPrefs.SetInt("set_difficulty", Difficulty);
        PlayerPrefs.Save();
    }

    // Past de instellingen meteen toe in het spel
    public static void Apply()
    {
        AudioListener.volume = Volume;
        if (VisualSettings.Instance != null) VisualSettings.Instance.Refresh();
    }

    // FPS-teller snel aan/uit (F3)
    public static void ToggleFps()
    {
        ShowFps = !ShowFps;
        Save();
    }

    // ---------- Rijen in het instellingenmenu ----------

    public const int RowCount = 10; // laatste rij = "Terug"
    public const int DifficultyRow = 8;

    public static string Label(int row)
    {
        switch (row)
        {
            case 0: return "Muisgevoeligheid";
            case 1: return "Controllergevoeligheid";
            case 2: return "Volume";
            case 3: return "Helderheid";
            case 4: return "Y-as omdraaien";
            case 5: return "Minimap";
            case 6: return "Schade-getallen";
            case 7: return "FPS-teller (F3)";
            case 8: return "Moeilijkheid";
            default: return "Terug";
        }
    }

    public static bool IsToggle(int row) => row >= 4 && row <= 7;
    public static bool IsSlider(int row) => row >= 0 && row <= 3;

    public static void SliderRange(int row, out float min, out float max)
    {
        switch (row)
        {
            case 2: min = 0f; max = 1f; break;
            case 3: min = 0.5f; max = 2f; break;
            default: min = 0.2f; max = 3f; break;
        }
    }

    public static float GetValue(int row)
    {
        switch (row)
        {
            case 0: return MouseSensitivity;
            case 1: return PadSensitivity;
            case 2: return Volume;
            case 3: return Brightness;
            case 4: return InvertY ? 1f : 0f;
            case 5: return ShowMinimap ? 1f : 0f;
            case 6: return ShowDamageNumbers ? 1f : 0f;
            case 7: return ShowFps ? 1f : 0f;
            case 8: return Difficulty;
            default: return 0f;
        }
    }

    public static void SetValue(int row, float value)
    {
        SliderRange(row, out float min, out float max);
        if (IsSlider(row)) value = Mathf.Round(Mathf.Clamp(value, min, max) * 20f) / 20f; // stapjes van 0.05

        switch (row)
        {
            case 0: MouseSensitivity = value; break;
            case 1: PadSensitivity = value; break;
            case 2: Volume = value; break;
            case 3: Brightness = value; break;
            case 4: InvertY = value > 0.5f; break;
            case 5: ShowMinimap = value > 0.5f; break;
            case 6: ShowDamageNumbers = value > 0.5f; break;
            case 7: ShowFps = value > 0.5f; break;
            case 8: Difficulty = ((Mathf.RoundToInt(value) % 3) + 3) % 3; break;   // rondje: Makkelijk -> Normaal -> Moeilijk
        }

        Apply();
        Save();
    }

    public static string ValueText(int row)
    {
        if (IsToggle(row)) return GetValue(row) > 0.5f ? "AAN" : "UIT";
        if (row == DifficultyRow) return DifficultyName;
        if (row == 2) return $"{Mathf.RoundToInt(Volume * 100f)}%";
        if (IsSlider(row)) return GetValue(row).ToString("0.00");
        return "";
    }
}
