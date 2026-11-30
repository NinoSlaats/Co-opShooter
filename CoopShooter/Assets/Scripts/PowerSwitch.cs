using System.Collections.Generic;
using UnityEngine;

// De stroom (zoals in Call of Duty Zombies): perks, de Wunderfizz en Pack-a-Punch werken pas als de stroom aan is.
// - Solo: haal één hendel over.
// - Co-op: jullie moeten ALLEBEI een hendel overhalen, binnen een paar seconden na elkaar.
//   Overleg dus wie naar welke hendel gaat (gele bliksem op de minimap)!
// Wordt automatisch neergezet door de ArenaBuilder. Zonder hendels staat de stroom gewoon aan.
public static class Power
{
    public static bool Required;          // zijn er hendels in de map?
    public static bool On;

    public static bool Available => !Required || On;

    public static void Reset()
    {
        Required = false;
        On = false;
    }

    public const string NoPowerPrompt = "je hebt eerst stroom nodig: zoek de hendel (gele bliksem op de kaart)";
}

public class PowerSwitch : BuyStation
{
    public static readonly List<PowerSwitch> Levers = new List<PowerSwitch>();

    public float pullWindow = 6f;          // zo lang heeft je teamgenoot om de andere hendel over te halen

    private float pulledAt = -999f;
    private PlayerMovement puller;
    private Transform handle;
    private Light lamp;
    private Renderer bolt;

    public override Color MapColor => new Color(1f, 0.95f, 0.2f);
    public override bool Visible => !Power.On;

    bool RecentlyPulled => Time.time - pulledAt < pullWindow;

    public static PowerSwitch Create(Vector3 position, Quaternion rotation, Transform parent)
    {
        GameObject go = new GameObject("Stroomhendel");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = rotation;
        PowerSwitch ps = go.AddComponent<PowerSwitch>();
        ps.useRange = 2f;
        ps.BuildVisual();
        Power.Required = true;
        return ps;
    }

    protected override void OnEnable() { base.OnEnable(); Levers.Add(this); }
    protected override void OnDisable() { base.OnDisable(); Levers.Remove(this); }

    // Hoeveel verschillende spelers moeten een hendel overhalen?
    static int Needed()
    {
        int alive = 0;
        foreach (PlayerMovement p in PlayerMovement.All) if (!p.IsDown) alive++;
        return Mathf.Clamp(Mathf.Min(alive, Levers.Count), 1, 2);
    }

    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        affordable = true;
        if (Power.On) return "";
        if (RecentlyPulled)
        {
            int left = Mathf.CeilToInt(pullWindow - (Time.time - pulledAt));
            return $"(hendel is over! Je teamgenoot moet nu de andere hendel overhalen: {left}s)";
        }
        return Needed() > 1 ? "hendel overhalen (allebei tegelijk een hendel!)" : "hendel overhalen: stroom aanzetten";
    }

    public override void TryBuy(PlayerMovement p)
    {
        if (Power.On || RecentlyPulled) return;
        pulledAt = Time.time;
        puller = p;
        SoundManager.Play(Sfx.Reload, transform.position, 1f, 0f, 0.6f);

        // Genoeg verschillende spelers aan verschillende hendels?
        HashSet<PlayerMovement> pullers = new HashSet<PlayerMovement>();
        foreach (PowerSwitch l in Levers) if (l.RecentlyPulled && l.puller != null) pullers.Add(l.puller);

        if (pullers.Count >= Needed())
        {
            TurnOn();
            return;
        }

        p.ShowMessage("Hendel over! Nu moet je teamgenoot snel de andere hendel overhalen", 3f);
        foreach (PlayerMovement other in PlayerMovement.All)
        {
            if (other != p) other.ShowMessage($"{p.playerName} heeft een hendel overgehaald! Snel naar de andere (gele bliksem)", 3f);
        }
    }

    static void TurnOn()
    {
        Power.On = true;
        SoundManager.Play2D(Sfx.WaveStart, 1f);
        Achievements.Unlock("power");
        foreach (PlayerMovement p in PlayerMovement.All)
            p.ShowMessage("DE STROOM IS AAN! Perks en Pack-a-Punch werken nu", 4f);
    }

    void Update()
    {
        bool down = Power.On || RecentlyPulled;
        float target = down ? 50f : -50f;
        Vector3 e = handle.localEulerAngles;
        float x = Mathf.MoveTowardsAngle(e.x, target, 300f * Time.deltaTime);
        handle.localRotation = Quaternion.Euler(x, 0f, 0f);

        if (Power.On)
        {
            lamp.color = new Color(0.3f, 1f, 0.4f);
            lamp.intensity = 2f;
        }
        else
        {
            lamp.color = new Color(1f, 0.9f, 0.2f);
            lamp.intensity = RecentlyPulled ? 3f + Mathf.Sin(Time.time * 20f) : 1.2f + Mathf.Sin(Time.time * 3f) * 0.6f;
        }
    }

    // ---------- Uiterlijk ----------

    void BuildVisual()
    {
        Material metal = Gun.MakeColorMaterial(new Color(0.3f, 0.32f, 0.3f), false);
        Material yellow = Gun.MakeColorMaterial(new Color(1f, 0.85f, 0.1f), true);
        Material black = Gun.MakeColorMaterial(new Color(0.08f, 0.08f, 0.08f), false);
        Material red = Gun.MakeColorMaterial(new Color(0.8f, 0.1f, 0.1f), false);

        // Kast met paal (met botsing)
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "Schakelkast";
        box.transform.SetParent(transform, false);
        box.transform.localPosition = new Vector3(0f, 1.1f, -0.15f);
        box.transform.localScale = new Vector3(0.8f, 1.2f, 0.3f);
        box.GetComponent<Renderer>().sharedMaterial = metal;

        Part(PrimitiveType.Cube, new Vector3(0f, 0.25f, -0.15f), new Vector3(0.25f, 0.5f, 0.25f), metal, transform);
        Part(PrimitiveType.Cube, new Vector3(0f, 1.45f, 0.01f), new Vector3(0.6f, 0.35f, 0.02f), black, transform);
        bolt = Part(PrimitiveType.Cube, new Vector3(0f, 1.45f, 0.025f), new Vector3(0.1f, 0.28f, 0.02f), yellow, transform);
        bolt.transform.localRotation = Quaternion.Euler(0f, 0f, 25f);

        // Hendel
        handle = new GameObject("Hendel").transform;
        handle.SetParent(transform, false);
        handle.localPosition = new Vector3(0f, 1.0f, 0.05f);
        Part(PrimitiveType.Cube, new Vector3(0f, 0.22f, 0.05f), new Vector3(0.06f, 0.45f, 0.06f), metal, handle);
        Part(PrimitiveType.Cube, new Vector3(0f, 0.45f, 0.05f), new Vector3(0.3f, 0.08f, 0.08f), red, handle);

        GameObject l = new GameObject("Lamp");
        l.transform.SetParent(transform, false);
        l.transform.localPosition = new Vector3(0f, 2f, 0.4f);
        lamp = l.AddComponent<Light>();
        lamp.type = LightType.Point;
        lamp.range = 5f;
        lamp.shadows = LightShadows.None;
    }

    static Renderer Part(PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Transform parent)
    {
        GameObject p = GameObject.CreatePrimitive(type);
        DestroyImmediate(p.GetComponent<Collider>());
        p.transform.SetParent(parent, false);
        p.transform.localPosition = pos;
        p.transform.localScale = scale;
        Renderer r = p.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        return r;
    }
}
