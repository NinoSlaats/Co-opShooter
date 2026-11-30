using UnityEngine;

// Een kast waar je met punten een "perk" (blijvend voordeel) koopt.
// Elke speler koopt perks voor zichzelf. Ga je neer, dan ben je ze kwijt.
// Wordt automatisch langs de muren gezet door de ArenaBuilder.
public enum PerkType { Taaiheid, SnelHerladen, Snelvuur, Sprinter, SnelOprapen }

public class PerkStation : BuyStation
{
    public PerkType perk;
    public int price = 1000;

    public override Color MapColor => PerkColor(perk);

    private Transform bottle;
    private float bobOffset;

    // ---------- Gegevens per perk ----------

    public static string PerkName(PerkType p)
    {
        switch (p)
        {
            case PerkType.Taaiheid: return "Taaiheid";
            case PerkType.SnelHerladen: return "Snel Herladen";
            case PerkType.Snelvuur: return "Snelvuur";
            case PerkType.Sprinter: return "Sprinter";
            default: return "Snel Oprapen";
        }
    }

    public static string PerkDescription(PerkType p)
    {
        switch (p)
        {
            case PerkType.Taaiheid: return "+50 max levens";
            case PerkType.SnelHerladen: return "bijna 2x zo snel herladen";
            case PerkType.Snelvuur: return "33% sneller schieten";
            case PerkType.Sprinter: return "20% sneller lopen";
            default: return "teamgenoot 2x zo snel oprapen (solo: 1x jezelf oprapen)";
        }
    }

    public static Color PerkColor(PerkType p)
    {
        switch (p)
        {
            case PerkType.Taaiheid: return new Color(1f, 0.25f, 0.25f);
            case PerkType.SnelHerladen: return new Color(0.3f, 1f, 0.4f);
            case PerkType.Snelvuur: return new Color(1f, 0.6f, 0.15f);
            case PerkType.Sprinter: return new Color(1f, 0.95f, 0.3f);
            default: return new Color(0.3f, 0.85f, 1f);
        }
    }

    public static int DefaultPrice(PerkType p)
    {
        switch (p)
        {
            case PerkType.Taaiheid: return 1500;
            case PerkType.SnelHerladen: return 1000;
            case PerkType.Snelvuur: return 1500;
            case PerkType.Sprinter: return 750;
            default: return 750;
        }
    }

    // ---------- Maken ----------

    public static PerkStation Create(PerkType perk, Vector3 localPosition, Quaternion localRotation, Transform parent)
    {
        GameObject go = new GameObject("PerkStation_" + PerkName(perk));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localRotation = localRotation;

        PerkStation station = go.AddComponent<PerkStation>();
        station.perk = perk;
        station.price = DefaultPrice(perk);
        station.BuildVisual();
        return station;
    }

    void Update()
    {
        if (bottle != null)
        {
            bottle.localPosition = new Vector3(0f, 1.5f + Mathf.Sin(Time.time * 2f + bobOffset) * 0.06f, 0f);
            bottle.Rotate(Vector3.up, 45f * Time.deltaTime, Space.World);
        }
    }

    // ---------- Kopen ----------

    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        if (!Power.Available) { affordable = false; return Power.NoPowerPrompt; }
        if (p.Perks != null && p.Perks.Has(perk))
        {
            affordable = false;
            return $"je hebt {PerkName(perk)} al";
        }

        int points = GameManager.Instance != null ? GameManager.Instance.Points : 0;
        affordable = points >= price;
        return $"{PerkName(perk)} kopen: {PerkDescription(perk)} ({price} punten)";
    }

    public override void TryBuy(PlayerMovement p)
    {
        if (!Power.Available) { p.ShowMessage("Geen stroom! Zet eerst de stroom aan met de hendel"); return; }
        if (p.Perks == null || GameManager.Instance == null) return;

        if (p.Perks.Has(perk))
        {
            p.ShowMessage($"Je hebt {PerkName(perk)} al");
            return;
        }

        if (!GameManager.Instance.SpendPoints(price, p))
        {
            p.ShowMessage("Niet genoeg punten!");
            SoundManager.Play(Sfx.Empty, transform.position);
            return;
        }

        p.Perks.Add(perk);
        p.ShowMessage($"{PerkName(perk)}: {PerkDescription(perk)}!", 2.5f);
        SoundManager.Play(Sfx.Revive, transform.position);
    }

    // ---------- Uiterlijk ----------

    void BuildVisual()
    {
        Color color = PerkColor(perk);
        Material baseMat = Gun.MakeColorMaterial(new Color(0.16f, 0.16f, 0.2f), false);
        Material glowMat = Gun.MakeColorMaterial(color, true);
        Material capMat = Gun.MakeColorMaterial(new Color(0.85f, 0.85f, 0.9f), false);

        // Voetstuk (met botsing)
        GameObject pedestal = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pedestal.name = "Pedestal";
        pedestal.transform.SetParent(transform, false);
        pedestal.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        pedestal.transform.localScale = new Vector3(1f, 1f, 0.6f);
        pedestal.GetComponent<Renderer>().sharedMaterial = baseMat;

        // Gloeiende rand
        GameObject rim = GameObject.CreatePrimitive(PrimitiveType.Cube);
        rim.name = "Rim";
        DestroyImmediate(rim.GetComponent<Collider>());
        rim.transform.SetParent(transform, false);
        rim.transform.localPosition = new Vector3(0f, 1.02f, 0f);
        rim.transform.localScale = new Vector3(1.06f, 0.05f, 0.66f);
        rim.GetComponent<Renderer>().sharedMaterial = glowMat;

        // Zwevend flesje
        GameObject bottleGo = new GameObject("Bottle");
        bottleGo.transform.SetParent(transform, false);
        bottle = bottleGo.transform;
        bobOffset = Random.Range(0f, 6f);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        DestroyImmediate(body.GetComponent<Collider>());
        body.transform.SetParent(bottle, false);
        body.transform.localScale = new Vector3(0.24f, 0.2f, 0.24f);
        body.GetComponent<Renderer>().sharedMaterial = glowMat;

        GameObject neck = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        DestroyImmediate(neck.GetComponent<Collider>());
        neck.transform.SetParent(bottle, false);
        neck.transform.localPosition = new Vector3(0f, 0.27f, 0f);
        neck.transform.localScale = new Vector3(0.1f, 0.08f, 0.1f);
        neck.GetComponent<Renderer>().sharedMaterial = glowMat;

        GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        DestroyImmediate(cap.GetComponent<Collider>());
        cap.transform.SetParent(bottle, false);
        cap.transform.localPosition = new Vector3(0f, 0.37f, 0f);
        cap.transform.localScale = new Vector3(0.12f, 0.03f, 0.12f);
        cap.GetComponent<Renderer>().sharedMaterial = capMat;

        // Licht in de kleur van de perk
        GameObject lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 1.5f, 0.3f);
        Light l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.range = 4f;
        l.intensity = 2f;
    }
}
