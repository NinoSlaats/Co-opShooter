using System.Collections.Generic;
using UnityEngine;

// Power-ups die vijanden soms laten vallen. Ze werken voor het hele team.
// - Dubbele punten:  30 seconden 2x zoveel punten
// - Oneindig munitie: 20 seconden schieten zonder dat je munitie opgaat
// - Bom:             alle vijanden in één klap weg (de eindbaas verliest een kwart van zijn levens)
// - Volle munitie:   iedereen weer volle magazijnen en reserve
// Je hoeft dit script nergens op te zetten.
public static class PowerUps
{
    public static float DoublePointsDuration = 30f;
    public static float InfiniteAmmoDuration = 20f;
    public static int NukeBonus = 400;

    public static float DoublePointsUntil { get; private set; }
    public static float InfiniteAmmoUntil { get; private set; }
    public static bool NukeInProgress { get; private set; }

    public static bool DoublePoints => Time.time < DoublePointsUntil;
    public static bool InfiniteAmmo => Time.time < InfiniteAmmoUntil;
    public static float LastFlashTime { get; private set; } = -999f;   // voor het witte scherm bij de bom

    public static readonly PickupType[] All = { PickupType.DoublePoints, PickupType.InfiniteAmmo, PickupType.Nuke, PickupType.MaxAmmo };

    public static bool IsPowerUp(PickupType t) => t != PickupType.Health && t != PickupType.Ammo;

    public static PickupType RandomType() => All[Random.Range(0, All.Length)];

    public static void Reset()
    {
        DoublePointsUntil = 0f;
        InfiniteAmmoUntil = 0f;
        NukeInProgress = false;
    }

    public static string Name(PickupType t)
    {
        switch (t)
        {
            case PickupType.DoublePoints: return "DUBBELE PUNTEN";
            case PickupType.InfiniteAmmo: return "ONEINDIG MUNITIE";
            case PickupType.Nuke: return "BOM";
            case PickupType.MaxAmmo: return "VOLLE MUNITIE";
            default: return "";
        }
    }

    public static Color GetColor(PickupType t)
    {
        switch (t)
        {
            case PickupType.DoublePoints: return new Color(1f, 0.8f, 0.15f);
            case PickupType.InfiniteAmmo: return new Color(0.3f, 0.9f, 1f);
            case PickupType.Nuke: return new Color(1f, 0.25f, 0.2f);
            case PickupType.MaxAmmo: return new Color(0.9f, 0.9f, 0.9f);
            default: return Color.white;
        }
    }

    public static void Activate(PickupType t)
    {
        switch (t)
        {
            case PickupType.DoublePoints:
                DoublePointsUntil = Time.time + DoublePointsDuration;
                Announce($"{Name(t)}! ({DoublePointsDuration:0} sec)");
                break;

            case PickupType.InfiniteAmmo:
                InfiniteAmmoUntil = Time.time + InfiniteAmmoDuration;
                Announce($"{Name(t)}! ({InfiniteAmmoDuration:0} sec)");
                break;

            case PickupType.MaxAmmo:
                foreach (PlayerMovement p in PlayerMovement.All)
                {
                    Gun g = p.GetComponentInChildren<Gun>();
                    if (g != null) g.RefillAllWeapons();
                }
                Announce($"{Name(t)}!");
                break;

            case PickupType.Nuke:
                Nuke();
                break;
        }
    }

    static void Nuke()
    {
        NukeInProgress = true;
        LastFlashTime = Time.time;

        foreach (Enemy e in new List<Enemy>(Enemy.AllEnemies))
        {
            if (e == null) continue;
            Health h = e.GetComponent<Health>();
            if (h == null || h.IsDead) continue;
            h.TakeDamage(e.IsBoss ? h.maxHealth * 0.25f : h.CurrentHealth + 1f);
        }

        NukeInProgress = false;
        if (GameManager.Instance != null) GameManager.Instance.AddPoints(NukeBonus);
        SoundManager.Play2D(Sfx.EnemyDeath, 1f);
        Announce($"BOM! +{NukeBonus} punten");
    }

    static void Announce(string text)
    {
        foreach (PlayerMovement p in PlayerMovement.All) p.ShowMessage(text, 2.5f);
        SoundManager.Play2D(Sfx.WaveStart, 0.7f);
    }
}
