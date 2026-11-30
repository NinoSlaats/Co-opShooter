using UnityEngine;

// De werkbank waar je het wonderwapen bouwt
public class QuestBench : BuyStation
{
    public float buildTime = 3f;

    private float buildDoneAt = -1f;
    private PlayerMovement builder;
    private Transform weaponPreview;
    private bool built;

    public override Color MapColor => new Color(0.2f, 1f, 0.8f);

    public static QuestBench Create(Vector3 position, Quaternion rotation, Transform parent)
    {
        GameObject go = new GameObject("Werkbank (wonderwapen)");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = rotation;
        QuestBench b = go.AddComponent<QuestBench>();
        b.useRange = 2.3f;
        b.BuildVisual();
        return b;
    }

    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        affordable = true;
        if (!Quest.Complete)
        {
            affordable = false;
            return $"(werkbank: nog {Quest.PartsNeeded - Quest.Collected} onderdelen nodig voor het wonderwapen)";
        }
        if (!Power.Available) { affordable = false; return Power.NoPowerPrompt; }
        if (buildDoneAt > 0f) return "(het wonderwapen wordt gebouwd...)";
        if (Quest.Received.Contains(p)) { affordable = false; return "je hebt het wonderwapen al"; }
        return built ? "het Straalkanon pakken" : "het wonderwapen bouwen";
    }

    public override void TryBuy(PlayerMovement p)
    {
        if (!Quest.Complete)
        {
            p.ShowMessage($"Zoek eerst alle onderdelen ({Quest.Collected}/{Quest.PartsNeeded})");
            return;
        }
        if (!Power.Available) { p.ShowMessage("Geen stroom! Zet eerst de stroom aan met de hendel"); return; }
        if (buildDoneAt > 0f || Quest.Received.Contains(p)) return;

        if (!built)
        {
            builder = p;
            buildDoneAt = Time.time + buildTime;
            SoundManager.Play(Sfx.Electric, transform.position, 0.8f);
            p.ShowMessage("Het wonderwapen wordt gebouwd...", buildTime);
            return;
        }
        Give(p);
    }

    void Give(PlayerMovement p)
    {
        Gun gun = p.GetComponentInChildren<Gun>();
        if (gun == null) return;
        gun.GiveWeapon(WeaponData.MakeWonderWeapon());
        Quest.Received.Add(p);
        SoundManager.Play(Sfx.Revive, transform.position);
        foreach (PlayerMovement pl in PlayerMovement.All)
            pl.ShowMessage(pl == p ? "Je hebt het STRAALKANON! Elke kogel ontploft" : $"{p.playerName} heeft het Straalkanon! Haal het jouwe ook bij de werkbank", 4f);
    }

    void Update()
    {
        if (weaponPreview != null)
        {
            weaponPreview.gameObject.SetActive(built || buildDoneAt > 0f);
            weaponPreview.Rotate(Vector3.up, (buildDoneAt > 0f ? 400f : 40f) * Time.deltaTime, Space.World);
        }

        if (buildDoneAt > 0f && Time.time >= buildDoneAt)
        {
            buildDoneAt = -1f;
            built = true;
            Achievements.Unlock("wonder");
            if (builder != null) Give(builder);
        }
    }

    void BuildVisual()
    {
        Material wood = Gun.MakeColorMaterial(new Color(0.4f, 0.28f, 0.16f), false);
        Material metal = Gun.MakeColorMaterial(new Color(0.35f, 0.37f, 0.4f), false);
        Material glow = Gun.MakeColorMaterial(new Color(0.2f, 1f, 0.8f), true);

        // Tafel (met botsing)
        GameObject top = GameObject.CreatePrimitive(PrimitiveType.Cube);
        top.name = "Tafelblad";
        top.transform.SetParent(transform, false);
        top.transform.localPosition = new Vector3(0f, 0.9f, 0f);
        top.transform.localScale = new Vector3(2.2f, 0.12f, 1f);
        top.GetComponent<Renderer>().sharedMaterial = wood;
        foreach (Vector2 l in new[] { new Vector2(-1f, -0.4f), new Vector2(1f, -0.4f), new Vector2(-1f, 0.4f), new Vector2(1f, 0.4f) })
            Part(transform, PrimitiveType.Cube, new Vector3(l.x, 0.42f, l.y), new Vector3(0.1f, 0.85f, 0.1f), wood);

        // Bankschroef en gereedschap
        Part(transform, PrimitiveType.Cube, new Vector3(-0.7f, 1.05f, 0f), new Vector3(0.3f, 0.2f, 0.25f), metal);
        Part(transform, PrimitiveType.Cube, new Vector3(0.6f, 0.99f, 0.2f), new Vector3(0.5f, 0.05f, 0.08f), metal);

        // Drie lege plekken voor de onderdelen (lichten op)
        for (int i = 0; i < 3; i++) Part(transform, PrimitiveType.Cylinder, new Vector3(-0.3f + i * 0.3f, 0.97f, -0.25f), new Vector3(0.18f, 0.02f, 0.18f), glow);

        // Het wapen dat boven de tafel zweeft
        weaponPreview = new GameObject("Wonderwapen").transform;
        weaponPreview.SetParent(transform, false);
        weaponPreview.localPosition = new Vector3(0f, 1.5f, 0f);
        Gun.BuildWeaponVisual(weaponPreview, WeaponData.MakeWonderWeapon());
        weaponPreview.gameObject.SetActive(false);

        Light lamp = new GameObject("Lamp").AddComponent<Light>();
        lamp.transform.SetParent(transform, false);
        lamp.transform.localPosition = new Vector3(0f, 2.2f, 0.3f);
        lamp.type = LightType.Point;
        lamp.color = new Color(0.4f, 1f, 0.85f);
        lamp.range = 5f;
        lamp.intensity = 1.5f;
        lamp.shadows = LightShadows.None;
    }

    static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject p = GameObject.CreatePrimitive(type);
        DestroyImmediate(p.GetComponent<Collider>());
        p.transform.SetParent(parent, false);
        p.transform.localPosition = pos;
        p.transform.localScale = scale;
        p.GetComponent<Renderer>().sharedMaterial = mat;
    }
}
