using System.Collections.Generic;
using UnityEngine;

// Houdt bij welke perks een speler heeft en past de voordelen toe.
// Wordt automatisch aan de Player toegevoegd; je hoeft niets te doen.
public class PlayerPerks : MonoBehaviour
{
    public bool losePerksWhenDown = true;    // neer = perks kwijt

    private readonly HashSet<PerkType> owned = new HashSet<PerkType>();
    private PlayerMovement player;
    private Health health;
    private Gun gun;
    private bool wasDown;

    public IEnumerable<PerkType> Owned => owned;
    public bool Has(PerkType perk) => owned.Contains(perk);

    void Awake()
    {
        player = GetComponent<PlayerMovement>();
        health = GetComponent<Health>();
    }

    Gun GetGun()
    {
        if (gun == null) gun = GetComponentInChildren<Gun>();
        return gun;
    }

    void Update()
    {
        bool down = player != null && player.IsDown;

        // Solo met Snel Oprapen: je staat één keer zelf weer op (de perk gaat daarna weg)
        if (down && !wasDown && Has(PerkType.SnelOprapen) && GameManager.Instance != null && GameManager.Instance.PlayerCount == 1)
            player.StartSelfRevive();

        if (down && !wasDown && losePerksWhenDown && owned.Count > 0)
        {
            RemoveAll();
            player.ShowMessage("Je bent je perks kwijt!", 2.5f);
        }

        wasDown = down;
    }

    public bool Add(PerkType perk)
    {
        if (!owned.Add(perk)) return false;
        Apply(perk, true);
        return true;
    }

    public void RemoveAll()
    {
        foreach (PerkType perk in new List<PerkType>(owned)) Apply(perk, false);
        owned.Clear();
    }

    // Zet het voordeel van een perk aan (on = true) of uit (on = false)
    void Apply(PerkType perk, bool on)
    {
        Gun g = GetGun();

        switch (perk)
        {
            case PerkType.Taaiheid:
                if (health != null) health.ChangeMaxHealth(health.maxHealth + (on ? 50f : -50f), on);
                break;

            case PerkType.SnelHerladen:
                if (g != null) g.reloadSpeedMultiplier = on ? 0.55f : 1f;
                break;

            case PerkType.Snelvuur:
                if (g != null) g.fireRateMultiplier = on ? 1.33f : 1f;
                break;

            case PerkType.Sprinter:
                if (player != null) player.speedMultiplier = on ? 1.2f : 1f;
                break;

            case PerkType.SnelOprapen:
                if (player != null) player.reviveSpeedMultiplier = on ? 2f : 1f;
                break;
        }
    }
}
