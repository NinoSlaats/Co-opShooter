using System.Collections.Generic;
using UnityEngine;

// Een wapenkast waar je met punten een wapen (of munitie) kunt kopen.
// Loop ernaartoe en druk op E (toetsenbord) of Driehoek (controller).
// Wordt automatisch langs de muren gezet door de ArenaBuilder.
public class WeaponStation : BuyStation
{
    public WeaponData weapon;
    public Color glowColor = new Color(1f, 0.75f, 0.2f);

    private Transform preview;

    public int RefillPrice => Mathf.Max(200, weapon.price / 2);

    // Maakt een nieuwe wapenkast (het voetstuk wordt meteen gebouwd, zodat de NavMesh het meeneemt)
    public static WeaponStation Create(WeaponData weapon, Vector3 localPosition, Quaternion localRotation, Transform parent)
    {
        GameObject go = new GameObject("WeaponStation_" + weapon.weaponName);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localRotation = localRotation;

        WeaponStation station = go.AddComponent<WeaponStation>();
        station.weapon = weapon;
        station.BuildVisual();
        return station;
    }

    void Update()
    {
        if (preview != null) preview.Rotate(Vector3.up, 60f * Time.deltaTime, Space.World);
    }

    // Tekst die in beeld komt als je ervoor staat
    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        Gun gun = p.GetComponentInChildren<Gun>();
        bool has = gun != null && gun.HasWeapon(weapon);
        int cost = has ? RefillPrice : weapon.price;
        int points = GameManager.Instance != null ? GameManager.Instance.Points : 0;
        affordable = points >= cost;
        return has
            ? $"munitie voor {weapon.weaponName} kopen ({cost} punten)"
            : $"{weapon.weaponName} kopen ({cost} punten)";
    }

    public override void TryBuy(PlayerMovement p)
    {
        Gun gun = p.GetComponentInChildren<Gun>();
        if (gun == null || GameManager.Instance == null) return;

        bool has = gun.HasWeapon(weapon);
        int cost = has ? RefillPrice : weapon.price;

        if (has && gun.IsFullOnAmmo(weapon))
        {
            p.ShowMessage("Je munitie is al vol");
            return;
        }

        if (!GameManager.Instance.SpendPoints(cost, p))
        {
            p.ShowMessage("Niet genoeg punten!");
            SoundManager.Play(Sfx.Empty, transform.position);
            return;
        }

        if (has)
        {
            gun.RefillAmmo(weapon);
            p.ShowMessage("Munitie bijgevuld!");
        }
        else
        {
            gun.GiveWeapon(weapon);
            p.ShowMessage($"{weapon.weaponName} gekocht!");
        }

        SoundManager.Play(Sfx.Pickup, transform.position);
    }

    // ---------- Uiterlijk ----------

    void BuildVisual()
    {
        Material baseMat = Gun.MakeColorMaterial(new Color(0.2f, 0.21f, 0.25f), false);
        Material glowMat = Gun.MakeColorMaterial(glowColor, true);

        // Voetstuk (met botsing, zodat je er niet doorheen loopt)
        GameObject pedestal = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pedestal.name = "Pedestal";
        pedestal.transform.SetParent(transform, false);
        pedestal.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        pedestal.transform.localScale = new Vector3(1.2f, 1f, 0.6f);
        pedestal.GetComponent<Renderer>().sharedMaterial = baseMat;

        // Gloeiende rand bovenop
        GameObject rim = GameObject.CreatePrimitive(PrimitiveType.Cube);
        rim.name = "Rim";
        DestroyImmediate(rim.GetComponent<Collider>());
        rim.transform.SetParent(transform, false);
        rim.transform.localPosition = new Vector3(0f, 1.02f, 0f);
        rim.transform.localScale = new Vector3(1.26f, 0.05f, 0.66f);
        rim.GetComponent<Renderer>().sharedMaterial = glowMat;

        // Draaiend wapen erboven
        GameObject previewGo = new GameObject("Preview");
        previewGo.transform.SetParent(transform, false);
        previewGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        previewGo.transform.localScale = Vector3.one * 2f;
        preview = previewGo.transform;
        Gun.BuildWeaponVisual(preview, weapon);

        // Lichtje
        GameObject lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 1.6f, 0.3f);
        Light l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = glowColor;
        l.range = 4f;
        l.intensity = 2f;
    }
}
