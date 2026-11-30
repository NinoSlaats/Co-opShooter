using System.Collections.Generic;
using UnityEngine;

// De Winkel (hoofdmenu): koop met munten van je prestaties
//  - een skin (kleur van je lichaam, die je teamgenoot ziet)
//  - een wapen-skin (kleur van al je wapens)
//  - een ander startwapen
// Speler 1 en speler 2 kiezen elk hun eigen spullen. Gekochte spullen zijn van allebei.
// Alles wordt op deze computer bewaard (PlayerPrefs).
public static class Shop
{
    public enum Kind { Skin, WeaponSkin, StartWeapon }

    public class Item
    {
        public string id, name;
        public Kind kind;
        public int price;
        public Color color;        // skin of wapen-skin
        public int weaponIndex;    // startwapen: plek in WeaponData.Defaults()

        public Item(string id, string name, Kind kind, int price, Color color, int weaponIndex = 0)
        {
            this.id = id; this.name = name; this.kind = kind; this.price = price;
            this.color = color; this.weaponIndex = weaponIndex;
        }
    }

    public static readonly List<Item> Items = new List<Item>
    {
        // Skins (eerste = gratis standaard)
        new Item("skin_std",   "Standaardkleur",   Kind.Skin, 0,   Color.clear),
        new Item("skin_rood",  "Skin: Rood",       Kind.Skin, 60,  new Color(0.9f, 0.2f, 0.2f)),
        new Item("skin_groen", "Skin: Groen",      Kind.Skin, 60,  new Color(0.25f, 0.8f, 0.3f)),
        new Item("skin_roze",  "Skin: Roze",       Kind.Skin, 80,  new Color(1f, 0.45f, 0.75f)),
        new Item("skin_zwart", "Skin: Zwart",      Kind.Skin, 120, new Color(0.08f, 0.08f, 0.1f)),
        new Item("skin_goud",  "Skin: Goud",       Kind.Skin, 250, new Color(1f, 0.8f, 0.2f)),

        // Wapen-skins
        new Item("wskin_std",   "Wapens: standaard", Kind.WeaponSkin, 0,   Color.clear),
        new Item("wskin_camo",  "Wapens: Camouflage",Kind.WeaponSkin, 100, new Color(0.3f, 0.42f, 0.22f)),
        new Item("wskin_neon",  "Wapens: Neon",      Kind.WeaponSkin, 180, new Color(0.7f, 0.3f, 1f)),
        new Item("wskin_goud",  "Wapens: Goud",      Kind.WeaponSkin, 350, new Color(1f, 0.78f, 0.15f)),

        // Startwapens
        new Item("start_pistool", "Startwapen: Pistool", Kind.StartWeapon, 0,   Color.clear, 0),
        new Item("start_smg",     "Startwapen: SMG",     Kind.StartWeapon, 150, Color.clear, 1),
        new Item("start_shotgun", "Startwapen: Shotgun", Kind.StartWeapon, 220, Color.clear, 2),
        new Item("start_geweer",  "Startwapen: Geweer",  Kind.StartWeapon, 300, Color.clear, 3),
    };

    public static bool Owns(Item item) => item.price == 0 || PlayerPrefs.GetInt("own_" + item.id, 0) == 1;

    static string SlotKey(Kind kind, int player) => $"sel_{kind}_{player}";

    public static Item Selected(Kind kind, int player)
    {
        string id = PlayerPrefs.GetString(SlotKey(kind, player), "");
        Item found = Items.Find(i => i.id == id && i.kind == kind);
        if (found != null && Owns(found)) return found;
        return Items.Find(i => i.kind == kind);   // de gratis standaard
    }

    public static bool IsSelected(Item item, int player) => Selected(item.kind, player) == item;

    // Kopen (als je hem nog niet hebt) en meteen kiezen. Geeft een bericht terug.
    public static string BuyOrSelect(Item item, int player)
    {
        if (!Owns(item))
        {
            if (!Achievements.SpendCoins(item.price)) return $"Niet genoeg munten (nodig: {item.price})";
            PlayerPrefs.SetInt("own_" + item.id, 1);
        }
        PlayerPrefs.SetString(SlotKey(item.kind, player), item.id);
        PlayerPrefs.Save();
        return $"{item.name} gekozen voor speler {player}";
    }

    // Alle gekochte spullen van één soort (voor het Uitrusting-scherm)
    public static List<Item> OwnedOf(Kind kind) => Items.FindAll(i => i.kind == kind && Owns(i));

    // Volgende / vorige gekochte skin of wapen kiezen
    public static Item Cycle(Kind kind, int player, int dir)
    {
        List<Item> owned = OwnedOf(kind);
        if (owned.Count == 0) return null;
        int index = owned.IndexOf(Selected(kind, player));
        index = (index + dir + owned.Count) % owned.Count;
        PlayerPrefs.SetString(SlotKey(kind, player), owned[index].id);
        PlayerPrefs.Save();
        return owned[index];
    }

    // ---------- Toepassen op een speler (bij het starten van een potje) ----------

    public static Color BodyColor(int player, Color fallback)
    {
        Item skin = Selected(Kind.Skin, player);
        return skin.color.a > 0f ? skin.color : fallback;
    }

    public static void ApplyLoadout(PlayerMovement p, int player)
    {
        Gun gun = p != null ? p.GetComponentInChildren<Gun>(true) : null;
        if (gun == null) return;

        Item wskin = Selected(Kind.WeaponSkin, player);
        Item start = Selected(Kind.StartWeapon, player);
        WeaponData[] defaults = WeaponData.Defaults();
        WeaponData weapon = defaults[Mathf.Clamp(start.weaponIndex, 0, defaults.Length - 1)];
        gun.SetLoadout(weapon, wskin.color);
    }
}
