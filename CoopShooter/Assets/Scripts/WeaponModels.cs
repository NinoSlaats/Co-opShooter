using UnityEngine;

// Hier koppel je 3D-modellen (bijv. uit de Kenney Blaster Kit) aan de standaardwapens.
// Zet dit script op het Arena-object en sleep per wapen een model in het vakje "Model".
// Het model wordt automatisch op de goede grootte gezet, en de kogels komen uit de voorkant.
//
// Wijst het wapen de verkeerde kant op? Zet dan bij "Rotation" Y op 180 (of 90 / -90).
// Is het te groot of te klein? Pas "Length" aan (lengte van het wapen in meters).
public class WeaponModels : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        public string weaponName;            // moet precies gelijk zijn aan de wapennaam
        public GameObject model;
        public Vector3 rotation = Vector3.zero;
        public float length = 0.45f;         // hoe lang het wapen in beeld is
    }

    public Entry[] models =
    {
        new Entry { weaponName = "Pistool", length = 0.25f },
        new Entry { weaponName = "SMG", length = 0.35f },
        new Entry { weaponName = "Shotgun", length = 0.55f },
        new Entry { weaponName = "Geweer", length = 0.5f },
        new Entry { weaponName = "Sniper", length = 0.7f },
    };

    private static WeaponModels instance;

    void Awake()
    {
        instance = this;
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // Zoekt het model dat bij een wapennaam hoort (of null als er geen is)
    public static Entry Find(string weaponName)
    {
        if (instance == null) instance = FindAnyObjectByType<WeaponModels>();
        if (instance == null || instance.models == null) return null;

        foreach (Entry e in instance.models)
        {
            if (e != null && e.model != null && e.weaponName == weaponName) return e;
        }
        return null;
    }
}
