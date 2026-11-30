using UnityEngine;

// Alle instellingen van één wapen. Dit is een "ScriptableObject": een bestand in je project
// waar je alleen getallen in invult, zonder code.
//
// Zelf een wapen maken: rechtsklik in het Project-venster → Create → CoopShooter → Wapen.
// Vul de getallen in, sleep eventueel een 3D-model in "Model Prefab",
// en sleep het wapen in de lijst "Station Weapons" van de ArenaBuilder.
public enum WeaponStyle { Pistol, SMG, Shotgun, Rifle, Sniper }

[CreateAssetMenu(fileName = "NieuwWapen", menuName = "CoopShooter/Wapen")]
public class WeaponData : ScriptableObject
{
    [Header("Algemeen")]
    public string weaponName = "Nieuw wapen";
    public int price = 1000;                 // punten in de wapenkast

    [Header("Schieten")]
    public float damage = 25f;               // schade per kogel
    public float fireRate = 8f;              // schoten per seconde
    public bool automatic = true;            // knop ingedrukt houden = doorschieten
    public int bulletsPerShot = 1;           // shotgun: meerdere hagelkorrels
    public float spread = 1f;                // spreiding in graden (0 = perfect recht)

    [Header("Munitie")]
    public int magazineSize = 30;
    public float reloadTime = 1.6f;
    public int startReserveAmmo = 120;
    public int maxReserveAmmo = 240;

    [Header("Kogels")]
    public float bulletSpeed = 90f;
    public float splashRadius = 0f;          // > 0 = kogels ontploffen en raken alles in de buurt
    public Color bulletColor = new Color(1f, 0.8f, 0.3f);

    [Header("Richten en terugslag")]
    public float aimFov = 35f;               // lager = meer inzoomen
    public float recoilKick = 0.05f;
    public float recoilAngle = 4f;

    [Header("Mystery Box")]
    [Range(0f, 1f)] public float boxChance = 1f;   // 1 = normaal, lager = zeldzamer uit de Mystery Box
    public bool special = false;                    // speciaal wapen: alleen (zelden) uit de Mystery Box

    [Header("Pack-a-Punch")]
    public bool packAPunched = false;        // al geüpgraded?

    // Maakt een geüpgradede kopie van dit wapen
    public WeaponData MakeUpgraded()
    {
        WeaponData u = Instantiate(this);
        u.name = name + "_PaP";
        u.weaponName = weaponName + " ++";
        u.packAPunched = true;
        u.damage *= 2f;
        u.magazineSize = Mathf.CeilToInt(magazineSize * 1.5f);
        u.maxReserveAmmo = Mathf.CeilToInt(maxReserveAmmo * 1.5f);
        u.startReserveAmmo = u.maxReserveAmmo;
        u.fireRate *= 1.15f;
        u.bulletColor = new Color(0.85f, 0.35f, 1f);
        u.bodyColor = new Color(0.3f, 0.12f, 0.4f);
        u.accentColor = new Color(0.75f, 0.3f, 1f);
        return u;
    }

    [Header("Vizier")]
    public bool hasScope = false;            // aan = echt sniper-vizier bij inzoomen

    [Header("Geluid")]
    public float shotVolume = 0.6f;
    public float soundPitch = 1f;            // hoger = hoger/lichter geluid

    [Header("Uiterlijk (blokjesversie)")]
    public WeaponStyle style = WeaponStyle.Rifle;
    public Color bodyColor = new Color(0.18f, 0.18f, 0.2f);
    public Color accentColor = new Color(0.35f, 0.35f, 0.38f);

    [Header("3D-model (optioneel)")]
    public GameObject modelPrefab;           // sleep hier een 3D-model in; leeg = blokjesversie
    public Vector3 modelPosition = Vector3.zero;
    public Vector3 modelRotation = Vector3.zero;
    public float modelScale = 1f;
    public Vector3 muzzlePosition = new Vector3(0f, 0.02f, 0.4f); // waar de kogels uitkomen (bij een model)

    // ---------- Standaardwapens (als je zelf nog niets gemaakt hebt) ----------

    private static WeaponData[] defaults;

    public static WeaponData[] Defaults()
    {
        if (defaults == null || defaults[0] == null)
        {
            defaults = new[]
            {
                Make("Pistool", WeaponStyle.Pistol, 0, 34f, 4f, false, 1, 0.5f, 12, 1.2f, 72, 120, 80f, 45f, 0.04f, 5f, 1.25f, new Color(1f, 0.85f, 0.4f)),
                Make("SMG", WeaponStyle.SMG, 750, 18f, 13f, true, 1, 2.5f, 35, 1.5f, 140, 280, 85f, 45f, 0.03f, 2.5f, 1.35f, new Color(0.5f, 1f, 0.6f)),
                Make("Shotgun", WeaponStyle.Shotgun, 1000, 14f, 1.4f, false, 8, 6f, 6, 2.2f, 36, 60, 70f, 45f, 0.12f, 10f, 0.75f, new Color(1f, 0.55f, 0.25f)),
                Make("Geweer", WeaponStyle.Rifle, 1500, 28f, 8f, true, 1, 1f, 30, 1.6f, 120, 240, 90f, 35f, 0.05f, 4f, 1f, new Color(1f, 0.8f, 0.3f)),
                Make("Sniper", WeaponStyle.Sniper, 2000, 150f, 1.1f, false, 1, 0f, 5, 2.4f, 25, 40, 160f, 15f, 0.14f, 12f, 0.6f, new Color(0.5f, 0.8f, 1f)),
            };
        }
        return defaults;
    }

    // Speciale wapens: alleen uit de Mystery Box, en veel zeldzamer dan de gewone wapens
    private static WeaponData[] specials;

    public static WeaponData[] Specials()
    {
        if (specials == null || specials[0] == null)
        {
            WeaponData rocket = Make("Raketwerper", WeaponStyle.Rifle, 0, 260f, 0.9f, false, 1, 0.3f, 3, 2.6f, 18, 24,
                                     45f, 40f, 0.2f, 12f, 0.5f, new Color(1f, 0.45f, 0.15f));
            rocket.splashRadius = 4.5f;
            rocket.bodyColor = new Color(0.25f, 0.28f, 0.2f);
            rocket.accentColor = new Color(1f, 0.45f, 0.15f);

            WeaponData bow = Make("Kruisboog", WeaponStyle.Sniper, 0, 420f, 1.1f, false, 1, 0.1f, 5, 1.8f, 30, 40,
                                  75f, 30f, 0.06f, 6f, 1.6f, new Color(0.9f, 0.9f, 1f));
            bow.shotVolume = 0.3f;   // heel stil
            bow.bodyColor = new Color(0.35f, 0.22f, 0.12f);
            bow.accentColor = new Color(0.7f, 0.7f, 0.75f);

            WeaponData minigun = Make("Minigun", WeaponStyle.SMG, 0, 20f, 22f, true, 1, 3.5f, 150, 3.2f, 300, 450,
                                      95f, 50f, 0.015f, 1.2f, 1.5f, new Color(1f, 0.95f, 0.5f));
            minigun.bodyColor = new Color(0.15f, 0.15f, 0.17f);
            minigun.accentColor = new Color(0.8f, 0.7f, 0.2f);

            specials = new[] { rocket, bow, minigun };
            foreach (WeaponData s in specials)
            {
                s.special = true;
                s.boxChance = 0.12f;
            }
        }
        return specials;
    }

    // Het wonderwapen uit de missie: weinig kogels, maar elke kogel ontploft
    public static WeaponData MakeWonderWeapon()
    {
        WeaponData w = Make("Straalkanon", WeaponStyle.Rifle, 0, 220f, 3f, false, 1, 0.3f, 20, 2f, 120, 160,
                            70f, 40f, 0.06f, 5f, 0.7f, new Color(0.3f, 1f, 0.5f));
        w.splashRadius = 3.5f;
        w.bodyColor = new Color(0.15f, 0.3f, 0.2f);
        w.accentColor = new Color(0.3f, 1f, 0.5f);
        return w;
    }

    static WeaponData Make(string weaponName, WeaponStyle style, int price, float damage, float fireRate, bool automatic,
                           int pellets, float spread, int mag, float reload, int startReserve, int maxReserve,
                           float bulletSpeed, float aimFov, float kick, float angle, float pitch, Color bulletColor)
    {
        WeaponData w = CreateInstance<WeaponData>();
        w.name = weaponName;
        w.weaponName = weaponName;
        w.style = style;
        w.price = price;
        w.damage = damage;
        w.fireRate = fireRate;
        w.automatic = automatic;
        w.bulletsPerShot = pellets;
        w.spread = spread;
        w.magazineSize = mag;
        w.reloadTime = reload;
        w.startReserveAmmo = startReserve;
        w.maxReserveAmmo = maxReserve;
        w.bulletSpeed = bulletSpeed;
        w.aimFov = aimFov;
        w.recoilKick = kick;
        w.recoilAngle = angle;
        w.soundPitch = pitch;
        w.bulletColor = bulletColor;
        w.hasScope = style == WeaponStyle.Sniper;
        return w;
    }
}
