using UnityEngine;

// Elektrische val (zoals in Call of Duty Zombies): koop hem aan bij het schakelpaneel,
// dan staat de vloer een tijdje onder stroom. Zombies die erover lopen gaan dood;
// spelers krijgen ook schade, dus pas op!
// Samenwerken: de een zet de val aan, de ander lokt de zombies erheen.
// Werkt alleen als de stroom aan is. Wordt neergezet door de ZombieMap.
public class TrapStation : BuyStation
{
    public int price = 1000;
    public float activeTime = 15f;
    public float cooldown = 30f;              // daarna even opladen
    public float playerDamagePerSecond = 35f;

    private Vector3 zoneCenter;
    private Vector3 zoneSize;
    private Quaternion zoneRotation;
    private float activeUntil = -1f;
    private float readyAt;
    private PlayerMovement buyer;
    private float nextTick;
    private float nextSpark;

    private Renderer[] plates;
    private Light zoneLight;
    private Light panelLamp;
    private Material offMat, onMat;

    public override Color MapColor => new Color(0.3f, 0.7f, 1f);

    bool Active => Time.time < activeUntil;

    // panel = schakelkast (lokaal t.o.v. parent), zone = midden en grootte van de val (lokaal)
    public static TrapStation Create(Vector3 panelPos, Quaternion panelRot, Vector3 zoneCenterLocal, Vector3 zoneSizeLocal,
                                     float zoneYaw, Transform parent)
    {
        GameObject go = new GameObject("Elektrische val");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = panelPos;
        go.transform.localRotation = panelRot;

        TrapStation t = go.AddComponent<TrapStation>();
        t.useRange = 2f;
        t.zoneCenter = parent.TransformPoint(zoneCenterLocal);
        t.zoneSize = zoneSizeLocal;
        t.zoneRotation = parent.rotation * Quaternion.Euler(0f, zoneYaw, 0f);
        t.BuildVisual();
        return t;
    }

    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        affordable = true;
        if (!Power.Available) { affordable = false; return Power.NoPowerPrompt; }
        if (Active) return $"(de val staat aan: nog {Mathf.CeilToInt(activeUntil - Time.time)} s)";
        if (Time.time < readyAt) { affordable = false; return $"(de val laadt op: {Mathf.CeilToInt(readyAt - Time.time)} s)"; }

        int points = GameManager.Instance != null ? GameManager.Instance.Points : 0;
        affordable = points >= price;
        return $"elektrische val aanzetten ({price} punten)";
    }

    public override void TryBuy(PlayerMovement p)
    {
        if (!Power.Available) { p.ShowMessage("Geen stroom! Zet eerst de stroom aan met de hendel"); return; }
        if (Active || Time.time < readyAt || GameManager.Instance == null) return;
        if (!GameManager.Instance.SpendPoints(price, p))
        {
            p.ShowMessage("Niet genoeg punten!");
            SoundManager.Play(Sfx.Empty, transform.position);
            return;
        }

        buyer = p;
        activeUntil = Time.time + activeTime;
        readyAt = activeUntil + cooldown;
        SoundManager.Play(Sfx.Electric, zoneCenter, 1f);
        foreach (PlayerMovement pl in PlayerMovement.All)
        {
            if (pl != p) pl.ShowMessage($"{p.playerName} heeft de elektrische val aangezet! Niet op de vloer gaan staan", 3f);
        }
    }

    bool InZone(Vector3 worldPos)
    {
        Vector3 local = Quaternion.Inverse(zoneRotation) * (worldPos - zoneCenter);
        return Mathf.Abs(local.x) <= zoneSize.x * 0.5f && Mathf.Abs(local.z) <= zoneSize.z * 0.5f && local.y > -1f && local.y < 3f;
    }

    void Update()
    {
        bool on = Active;

        // Uiterlijk
        foreach (Renderer r in plates) r.sharedMaterial = on && Random.value > 0.25f ? onMat : offMat;
        zoneLight.enabled = on;
        if (on) zoneLight.intensity = Random.Range(2f, 6f);
        panelLamp.color = !Power.Available ? new Color(0.3f, 0.3f, 0.3f) : on ? new Color(0.3f, 0.7f, 1f) : Time.time < readyAt ? Color.red : Color.green;

        if (!on) return;

        if (Time.time >= nextSpark)
        {
            nextSpark = Time.time + Random.Range(0.08f, 0.25f);
            Vector3 local = new Vector3(Random.Range(-0.5f, 0.5f) * zoneSize.x, 0.1f, Random.Range(-0.5f, 0.5f) * zoneSize.z);
            Debris.Burst(zoneCenter + zoneRotation * local, new Color(0.5f, 0.85f, 1f), 3, 0.05f);
        }

        if (Time.time < nextTick) return;
        nextTick = Time.time + 0.15f;
        if (Random.value < 0.25f) SoundManager.Play(Sfx.Electric, zoneCenter, 0.35f, 0.2f);

        foreach (Enemy e in new System.Collections.Generic.List<Enemy>(Enemy.AllEnemies))
        {
            if (e == null || e.IsBoss || !InZone(e.transform.position)) continue;
            Health h = e.GetComponent<Health>();
            if (h != null && !h.IsDead) h.TakeDamage(h.CurrentHealth + 1f, buyer, false);
        }
        foreach (Enemy e in new System.Collections.Generic.List<Enemy>(Enemy.AllEnemies))
        {
            // De eindbaas overleeft het, maar krijgt flink schade
            if (e == null || !e.IsBoss || !InZone(e.transform.position)) continue;
            Health h = e.GetComponent<Health>();
            if (h != null && !h.IsDead) h.TakeDamage(h.maxHealth * 0.02f, buyer, false);
        }
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (!p.IsDown && InZone(p.transform.position)) p.Health.TakeDamage(playerDamagePerSecond * 0.15f);
        }
    }

    // ---------- Uiterlijk ----------

    void BuildVisual()
    {
        Material metal = Gun.MakeColorMaterial(new Color(0.28f, 0.3f, 0.32f), false);
        Material stripe = Gun.MakeColorMaterial(new Color(1f, 0.8f, 0.1f), true);
        offMat = Gun.MakeColorMaterial(new Color(0.15f, 0.18f, 0.22f), false);
        onMat = Gun.MakeColorMaterial(new Color(0.4f, 0.8f, 1f), true);

        // Schakelkast aan de muur (met botsing)
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "Schakelkast";
        box.transform.SetParent(transform, false);
        box.transform.localPosition = new Vector3(0f, 1.3f, -0.1f);
        box.transform.localScale = new Vector3(0.7f, 0.9f, 0.25f);
        box.GetComponent<Renderer>().sharedMaterial = metal;
        Part(transform, new Vector3(0f, 1.8f, 0.03f), new Vector3(0.7f, 0.08f, 0.02f), stripe);

        GameObject lampGo = new GameObject("Lampje");
        lampGo.transform.SetParent(transform, false);
        lampGo.transform.localPosition = new Vector3(0f, 1.3f, 0.3f);
        panelLamp = lampGo.AddComponent<Light>();
        panelLamp.type = LightType.Point;
        panelLamp.range = 2.5f;
        panelLamp.intensity = 1.5f;
        panelLamp.shadows = LightShadows.None;

        // Metalen platen op de vloer (zonder botsing)
        GameObject zone = new GameObject("Valzone");
        zone.transform.position = zoneCenter;
        zone.transform.rotation = zoneRotation;
        zone.transform.SetParent(transform, true);
        int strips = Mathf.Max(2, Mathf.RoundToInt(zoneSize.z / 0.8f));
        plates = new Renderer[strips];
        for (int i = 0; i < strips; i++)
        {
            float z = -zoneSize.z * 0.5f + (i + 0.5f) * zoneSize.z / strips;
            plates[i] = Part(zone.transform, new Vector3(0f, 0.02f, z), new Vector3(zoneSize.x, 0.03f, zoneSize.z / strips * 0.7f), offMat);
        }
        // Gele waarschuwingsranden
        Part(zone.transform, new Vector3(0f, 0.025f, zoneSize.z * 0.5f + 0.1f), new Vector3(zoneSize.x, 0.03f, 0.15f), stripe);
        Part(zone.transform, new Vector3(0f, 0.025f, -zoneSize.z * 0.5f - 0.1f), new Vector3(zoneSize.x, 0.03f, 0.15f), stripe);

        GameObject lightGo = new GameObject("Vonken");
        lightGo.transform.SetParent(zone.transform, false);
        lightGo.transform.localPosition = Vector3.up * 0.8f;
        zoneLight = lightGo.AddComponent<Light>();
        zoneLight.type = LightType.Point;
        zoneLight.color = new Color(0.5f, 0.8f, 1f);
        zoneLight.range = Mathf.Max(zoneSize.x, zoneSize.z) + 3f;
        zoneLight.shadows = LightShadows.None;
        zoneLight.enabled = false;
    }

    static Renderer Part(Transform parent, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject p = GameObject.CreatePrimitive(PrimitiveType.Cube);
        DestroyImmediate(p.GetComponent<Collider>());
        p.transform.SetParent(parent, false);
        p.transform.localPosition = pos;
        p.transform.localScale = scale;
        Renderer r = p.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return r;
    }
}
