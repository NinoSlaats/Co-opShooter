using System.Collections.Generic;
using UnityEngine;

// Prestaties (achievements) en munten.
// Haal je een prestatie, dan krijg je munten. Met munten koop je in de Winkel (hoofdmenu)
// skins en een ander startwapen. Alles wordt op deze computer bewaard (PlayerPrefs).
//
// Opdracht-idee voor leerlingen: voeg een eigen prestatie toe aan de lijst hieronder
// en roep Achievements.Add of Achievements.Unlock aan op de juiste plek in het spel.
public static class Achievements
{
    public class Def
    {
        public string id, name, description;
        public int reward;          // munten
        public string counter;      // leeg = gewoon aan/uit (Unlock)
        public int target;          // zoveel moet de teller halen

        public Def(string id, string name, string description, int reward, string counter = "", int target = 1)
        {
            this.id = id; this.name = name; this.description = description;
            this.reward = reward; this.counter = counter; this.target = target;
        }
    }

    public static readonly List<Def> All = new List<Def>
    {
        new Def("kill1",      "Eerste bloed",      "Schakel je eerste zombie uit",                  10, "kills", 1),
        new Def("kill100",    "Zombiejager",       "Schakel in totaal 100 zombies uit",              25, "kills", 100),
        new Def("kill1000",   "Zombieverdelger",   "Schakel in totaal 1000 zombies uit",             75, "kills", 1000),
        new Def("head50",     "Scherpschutter",    "Maak in totaal 50 headshot-kills",               30, "headshots", 50),
        new Def("knife25",    "Mesmeester",        "Maak in totaal 25 kills met het mes",            25, "knife", 25),
        new Def("wave5",      "Overlever",         "Haal golf 5",                                    20),
        new Def("wave10",     "Volhouder",         "Haal golf 10",                                   50),
        new Def("wave20",     "Legende",           "Haal golf 20",                                  100),
        new Def("nodown10",   "Ongedeerd",         "Haal golf 10 zonder dat iemand neer gaat",       60),
        new Def("revive10",   "Teamspeler",        "Raap in totaal 10 keer je teamgenoot op",        30, "revives", 10),
        new Def("power",      "Elektricien",       "Zet de stroom aan",                              15),
        new Def("wonder",     "Uitvinder",         "Bouw het Straalkanon bij de werkbank",           40),
        new Def("boss",       "Baasverslaander",   "Versla een eindbaas",                            40),
        new Def("planks50",   "Timmerman",         "Zet in totaal 50 planken terug",                 20, "planks", 50),
        new Def("box20",      "Gokker",            "Gebruik de Mystery Box 20 keer",                 20, "box", 20),
        new Def("zeldzaam",   "Geluksvogel",       "Krijg een zeldzaam wapen uit de Mystery Box",    25),
        new Def("pap",        "Opgewaardeerd",     "Upgrade een wapen met Pack-a-Punch",             20),
        new Def("door5",      "Ontdekkingsreiziger","Open 5 deuren in één potje",                    20, "doorsGame", 5),
    };

    // ---------- Munten ----------

    public static int Coins
    {
        get => PlayerPrefs.GetInt("coins", 0);
        private set { PlayerPrefs.SetInt("coins", Mathf.Max(0, value)); PlayerPrefs.Save(); }
    }

    public static void AddCoins(int amount) => Coins += amount;

    public static bool SpendCoins(int amount)
    {
        if (Coins < amount) return false;
        Coins -= amount;
        return true;
    }

    // ---------- Tellers en prestaties ----------

    public static bool IsUnlocked(string id) => PlayerPrefs.GetInt("ach_" + id, 0) == 1;
    public static int Count(string counter) => PlayerPrefs.GetInt("cnt_" + counter, 0);

    // Teller ophogen (bijv. kills) en kijken of er een prestatie bij hoort
    public static void Add(string counter, int amount = 1)
    {
        int value = Count(counter) + amount;
        PlayerPrefs.SetInt("cnt_" + counter, value);
        foreach (Def d in All)
        {
            if (d.counter == counter && value >= d.target) Unlock(d.id);
        }
    }

    // Tellers die maar één potje gelden (bijv. deuren open)
    public static void ResetGameCounters()
    {
        PlayerPrefs.SetInt("cnt_doorsGame", 0);
    }

    public static void Unlock(string id)
    {
        if (IsUnlocked(id)) return;
        Def d = All.Find(x => x.id == id);
        if (d == null) return;

        PlayerPrefs.SetInt("ach_" + id, 1);
        AddCoins(d.reward);   // slaat ook op
        PopupText = $"PRESTATIE: {d.name}  (+{d.reward} munten)";
        PopupUntil = Time.unscaledTime + 4f;
        SoundManager.Play2D(Sfx.Revive, 0.8f);
    }

    public static int UnlockedCount()
    {
        int n = 0;
        foreach (Def d in All) if (IsUnlocked(d.id)) n++;
        return n;
    }

    // Voortgang als tekst, bijv. "37 / 100"
    public static string Progress(Def d)
    {
        if (IsUnlocked(d.id)) return "gehaald";
        if (string.IsNullOrEmpty(d.counter) || d.target <= 1) return "";
        return $"{Mathf.Min(Count(d.counter), d.target)} / {d.target}";
    }

    // ---------- Melding in beeld ----------

    public static string PopupText { get; private set; } = "";
    public static float PopupUntil { get; private set; }
    public static bool HasPopup => Time.unscaledTime < PopupUntil;

    // Golf gehaald (wordt aangeroepen door de GameManager)
    public static void WaveReached(int wave, bool nobodyWentDown)
    {
        if (wave >= 5) Unlock("wave5");
        if (wave >= 10) Unlock("wave10");
        if (wave >= 20) Unlock("wave20");
        if (wave >= 10 && nobodyWentDown) Unlock("nodown10");
    }
}
