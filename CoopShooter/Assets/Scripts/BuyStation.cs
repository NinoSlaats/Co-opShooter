using System.Collections.Generic;
using UnityEngine;

// Basis voor alles wat je met punten kunt kopen (wapenkasten en perk-kasten).
// Spelers zoeken de dichtstbijzijnde kast in deze lijst en drukken op E / Driehoek.
//
// Opdracht-idee voor leerlingen: maak een eigen soort kast door een nieuw script
// te schrijven dat "BuyStation" uitbreidt (bijv. een kast die een geschutstoren bouwt).
public abstract class BuyStation : MonoBehaviour
{
    public static readonly List<BuyStation> All = new List<BuyStation>();

    public float useRange = 2.2f;

    // Kleur op de minimap, en of hij nu zichtbaar/bruikbaar is
    public virtual Color MapColor => new Color(1f, 0.8f, 0.2f);
    public virtual bool Visible => true;

    protected virtual void OnEnable() { All.Add(this); }
    protected virtual void OnDisable() { All.Remove(this); }

    // Tekst in beeld als je ervoor staat
    public abstract string GetPrompt(PlayerMovement p, out bool affordable);

    // Wordt aangeroepen als de speler op E / Driehoek drukt
    public abstract void TryBuy(PlayerMovement p);
}
