using UnityEngine;

// Houdt de statistieken van één speler bij (voor het scoreboard en het eindscherm).
// Wordt automatisch aan elke speler toegevoegd; je hoeft niets te doen.
public class PlayerStats : MonoBehaviour
{
    public int Kills;
    public int Headshots;
    public int KnifeKills;
    public int Revives;          // teamgenoot opgeraapt
    public int Downs;            // zelf neergegaan
    public int PointsEarned;
    public int PointsSpent;
    public float DamageDone;

    // ---------- Highscore (bewaard op de computer) ----------

    public static int BestWave => PlayerPrefs.GetInt("best_wave", 0);
    public static int BestScore => PlayerPrefs.GetInt("best_score", 0);

    // Geeft true als dit een nieuwe highscore is
    public static bool SubmitHighscore(int wave, int score)
    {
        bool better = wave > BestWave || (wave == BestWave && score > BestScore);
        if (better)
        {
            PlayerPrefs.SetInt("best_wave", wave);
            PlayerPrefs.SetInt("best_score", score);
            PlayerPrefs.Save();
        }
        return better;
    }
}
