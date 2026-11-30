using System.Collections.Generic;
using UnityEngine;

// Een markering in je eigen map. Zet dit script op een leeg object en kies het type:
// - Enemy Spawn: hier verschijnen vijanden (zet er minstens 4 neer, verspreid over de map)
// - Weapon:      Mystery Box-modus: een plek waar de Mystery Box kan staan (zet er een paar neer)
//                Vaste-kasten-modus: een wapenkast (leeg wapen = automatisch het volgende standaardwapen)
// - Perk:        Mystery Box-modus: een Der Wunderfizz-automaat. Vaste-kasten-modus: een perk-kast
// - Ammo:        een munitiekist
//
// Werkt alleen als bij de ArenaBuilder "Build Arena" UIT staat.
// In het Scene-venster zie je gekleurde bolletjes en pijlen, zodat je ze makkelijk kunt plaatsen.
// De blauwe pijl (voorkant) wijst de kant op waar de speler voor de kast staat.
public enum MarkerType { EnemySpawn, Weapon, Perk, Ammo }

public class MapMarker : MonoBehaviour
{
    public static readonly List<MapMarker> All = new List<MapMarker>();

    public MarkerType type = MarkerType.EnemySpawn;
    public WeaponData weapon;            // alleen bij type Weapon (leeg = automatisch)
    public PerkType perk;                // alleen bij type Perk

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    // Tekent de markering in het Scene-venster (niet in het spel)
    void OnDrawGizmos()
    {
        switch (type)
        {
            case MarkerType.EnemySpawn: Gizmos.color = new Color(1f, 0.2f, 0.2f); break;
            case MarkerType.Weapon: Gizmos.color = new Color(0.4f, 0.9f, 1f); break;
            case MarkerType.Ammo: Gizmos.color = new Color(1f, 0.75f, 0.2f); break;
            default: Gizmos.color = PerkStation.PerkColor(perk); break;
        }

        Vector3 p = transform.position;

        if (type == MarkerType.EnemySpawn)
        {
            Gizmos.DrawWireSphere(p + Vector3.up, 0.6f);
            Gizmos.DrawLine(p, p + Vector3.up * 2f);
        }
        else
        {
            Gizmos.DrawWireCube(p + Vector3.up * 0.5f, new Vector3(1.2f, 1f, 0.6f));
            Gizmos.DrawLine(p + Vector3.up * 0.5f, p + Vector3.up * 0.5f + transform.forward * 1.5f);
        }
    }
}
