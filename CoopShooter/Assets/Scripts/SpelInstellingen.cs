using UnityEngine;

// DOCENTEN-INSTELLINGEN: één bestand waarin je het hele spel aanpast, zonder code.
//
// Gebruik:
// 1. Rechtsklik in het Project-venster → Create → CoopShooter → Spel Instellingen.
// 2. Geef het bestand een naam (bijv. "Opdracht 1 - Makkelijk") en vul de getallen in.
// 3. Klik op het GameManager-object en sleep het bestand in het vakje "Instellingen".
// Zo kun je per opdracht of per klas een ander bestand maken en snel wisselen.
// Leeg vakje = de instellingen op de losse scripts worden gebruikt.
[CreateAssetMenu(fileName = "SpelInstellingen", menuName = "CoopShooter/Spel Instellingen")]
public class SpelInstellingen : ScriptableObject
{
    public static SpelInstellingen Current { get; private set; }

    [Header("Punten")]
    public int startPunten = 0;
    public int puntenPerKill = 100;              // zonder headshot/mes
    public int golfBonus = 250;
    public int headshotBonus = 50;
    public int mesBonus = 30;

    [Header("Prijzen")]
    public int mysteryBoxPrijs = 950;
    public int wunderfizzPrijs = 1500;
    public int munitiePrijs = 500;
    public int packAPunchPrijs = 5000;
    public int valPrijs = 1000;
    [Range(0.25f, 3f)] public float deurPrijsFactor = 1f;   // 0,5 = alle deuren half zo duur

    [Header("Golven en vijanden")]
    public int vijandenEersteGolf = 3;
    public int extraVijandenPerGolf = 2;
    public float pauzeTussenGolven = 5f;
    public int maxVijandenTegelijk = 24;
    [Range(0.5f, 1f)] public float maxSnelheidTovSpeler = 0.92f;
    public bool soortenVijanden = true;          // renners, tanks en ontploffers

    [Header("Eindbaas")]
    public int eersteEindbaasGolf = 8;
    public int eindbaasElkeZoveelGolven = 5;     // 0 = geen eindbaas
    [Range(0.2f, 2f)] public float eindbaasLevens = 0.6f;

    [Header("Samenwerken")]
    public float tijdOmOpTeRapen = 30f;          // bloed-timer als je neer bent
    public float oprapenDuurt = 2.5f;            // zo lang E / Driehoek vasthouden
    public int puntenBijLaterMeedoen = 1000;

    [Header("Map en onderdelen")]
    [Range(0.8f, 3f)] public float zombieMapGrootte = 1.5f;
    public bool stroomNodig = true;
    public bool packAPunch = true;
    public bool missieWonderwapen = true;
    public bool vallen = true;

    [Header("Overig")]
    public bool schadeGetallen = true;

    // ---------- Toepassen ----------

    public static void Use(SpelInstellingen settings) { Current = settings; }

    public void ApplyToGame(GameManager gm, WaveSpawner ws)
    {
        if (gm != null)
        {
            gm.startPoints = startPunten;
            gm.pointsPerScore = Mathf.Max(1, puntenPerKill / 10);   // 1 score = 10 punten
            gm.waveBonus = golfBonus;
            gm.headshotBonus = headshotBonus;
            gm.knifeBonus = mesBonus;
            gm.lateJoinPoints = puntenBijLaterMeedoen;
            gm.showDamageNumbers = schadeGetallen;
        }
        if (ws != null)
        {
            ws.enemiesFirstWave = vijandenEersteGolf;
            ws.extraEnemiesPerWave = extraVijandenPerGolf;
            ws.timeBetweenWaves = pauzeTussenGolven;
            ws.maxAliveAtOnce = maxVijandenTegelijk;
            ws.maxSpeedVsPlayer = maxSnelheidTovSpeler;
            ws.enemyVariants = soortenVijanden;
            ws.firstBossWave = eersteEindbaasGolf;
            ws.bossEveryWaves = eindbaasElkeZoveelGolven;
            ws.bossHealthScale = eindbaasLevens;
        }
    }

    public void ApplyToArena(ArenaBuilder a)
    {
        if (a == null) return;
        a.zombieMapSize = zombieMapGrootte;
        a.requirePower = stroomNodig;
        a.packAPunch = packAPunch;
        a.easterEgg = missieWonderwapen;
        a.traps = vallen;
    }

    public void ApplyToPlayer(PlayerMovement p)
    {
        if (p == null) return;
        p.bleedOutTime = tijdOmOpTeRapen;
        p.reviveTime = oprapenDuurt;
    }

    // Prijzen van alle kasten en deuren die nu in de map staan
    public void ApplyPrices()
    {
        foreach (BuyStation s in BuyStation.All)
        {
            switch (s)
            {
                case MysteryBox b: b.price = mysteryBoxPrijs; break;
                case WunderFizz w: w.price = wunderfizzPrijs; break;
                case AmmoStation am: am.price = munitiePrijs; break;
                case PackAPunch pap: pap.price = packAPunchPrijs; break;
                case TrapStation t: t.price = valPrijs; break;
                case BuyableDoor d: d.price = Mathf.RoundToInt(d.price * deurPrijsFactor / 10f) * 10; break;
            }
        }
    }
}
