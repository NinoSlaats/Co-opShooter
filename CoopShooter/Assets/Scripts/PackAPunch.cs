using UnityEngine;

// Pack-a-Punch: upgrade het wapen in je hand voor veel punten.
// Het wapen doet daarna dubbele schade, heeft een groter magazijn en meer reserve,
// en schiet paarse kogels. Elk wapen kan één keer geüpgraded worden.
// Wordt automatisch neergezet door de ArenaBuilder.
public class PackAPunch : BuyStation
{
    public int price = 5000;
    public float upgradeTime = 3f;      // zo lang duurt het upgraden

    private PlayerMovement user;
    private float doneAt = -1f;
    private Light glow;
    private Transform ring;

    public override Color MapColor => new Color(0.75f, 0.3f, 1f);

    public static PackAPunch Create(Vector3 position, Quaternion rotation, Transform parent)
    {
        GameObject go = new GameObject("PackAPunch");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = rotation;
        PackAPunch p = go.AddComponent<PackAPunch>();
        p.useRange = 2.4f;
        p.BuildVisual();
        return p;
    }

    bool Busy => doneAt > 0f;

    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        affordable = true;
        if (Busy) return p == user ? "(je wapen wordt geüpgraded...)" : "(bezig met upgraden)";

        if (!Power.Available) { affordable = false; return Power.NoPowerPrompt; }
        Gun gun = p.GetComponentInChildren<Gun>();
        if (gun == null || gun.CurrentWeapon == null) return "";
        if (gun.CurrentWeapon.packAPunched) { affordable = false; return "je wapen is al geüpgraded"; }

        int points = GameManager.Instance != null ? GameManager.Instance.Points : 0;
        affordable = points >= price;
        return $"Pack-a-Punch: {gun.CurrentWeapon.weaponName} upgraden ({price} punten)";
    }

    public override void TryBuy(PlayerMovement p)
    {
        if (Busy) return;
        if (!Power.Available) { p.ShowMessage("Geen stroom! Zet eerst de stroom aan met de hendel"); return; }
        Gun gun = p.GetComponentInChildren<Gun>();
        if (gun == null || gun.CurrentWeapon == null || GameManager.Instance == null) return;

        if (gun.CurrentWeapon.packAPunched)
        {
            p.ShowMessage("Dit wapen is al geüpgraded");
            return;
        }
        if (!GameManager.Instance.SpendPoints(price, p))
        {
            p.ShowMessage("Niet genoeg punten!");
            SoundManager.Play(Sfx.Empty, transform.position);
            return;
        }

        user = p;
        doneAt = Time.time + upgradeTime;
        SoundManager.Play(Sfx.WaveStart, transform.position, 0.9f, 0f, 0.7f);
        p.ShowMessage("Je wapen wordt geüpgraded...", upgradeTime);
    }

    void Update()
    {
        // Ring draait sneller tijdens het upgraden
        float speed = Busy ? 600f : 40f;
        ring.Rotate(Vector3.up, speed * Time.deltaTime, Space.Self);
        glow.intensity = Mathf.MoveTowards(glow.intensity, Busy ? 6f : (Power.Available ? 2f : 0.15f), 10f * Time.deltaTime);

        if (Busy && Time.time >= doneAt)
        {
            doneAt = -1f;
            if (user != null)
            {
                Gun gun = user.GetComponentInChildren<Gun>();
                if (gun != null && gun.UpgradeCurrentWeapon())
                {
                    Achievements.Unlock("pap");
                    user.ShowMessage($"{gun.CurrentWeapon.weaponName}!", 2.5f);
                    SoundManager.Play(Sfx.Revive, transform.position);
                }
            }
            user = null;
        }
    }

    void BuildVisual()
    {
        Material metal = Gun.MakeColorMaterial(new Color(0.18f, 0.18f, 0.22f), false);
        Material purple = Gun.MakeColorMaterial(new Color(0.75f, 0.3f, 1f), true);
        Material gold = Gun.MakeColorMaterial(new Color(0.9f, 0.7f, 0.25f), false);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Machine";
        body.transform.SetParent(transform, false);
        body.transform.localPosition = new Vector3(0f, 0.75f, 0f);
        body.transform.localScale = new Vector3(1.6f, 1.5f, 1f);
        body.GetComponent<Renderer>().sharedMaterial = metal;

        Part(transform, PrimitiveType.Cube, new Vector3(0f, 1.0f, 0.51f), new Vector3(1.2f, 0.5f, 0.02f), purple);
        Part(transform, PrimitiveType.Cube, new Vector3(0f, 1.52f, 0f), new Vector3(1.7f, 0.06f, 1.1f), gold);
        Part(transform, PrimitiveType.Cube, new Vector3(0f, 0.04f, 0f), new Vector3(1.7f, 0.08f, 1.1f), gold);

        // Draaiende ring bovenop
        ring = new GameObject("Ring").transform;
        ring.SetParent(transform, false);
        ring.localPosition = new Vector3(0f, 1.85f, 0f);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI * 2f / 8f;
            Part(ring, PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f), new Vector3(0.18f, 0.18f, 0.18f), purple);
        }
        Part(ring, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.35f, gold);

        GameObject lightGo = new GameObject("Gloed");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 1.6f, 0.8f);
        glow = lightGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(0.75f, 0.3f, 1f);
        glow.range = 6f;
        glow.intensity = 2f;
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
