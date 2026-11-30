using UnityEngine;

// Der Wunderfizz (zoals in Black Ops 2/3 Zombies):
// betaal punten, er draaien flesjes rond in de automaat, en je krijgt een willekeurige perk
// die je nog niet hebt. Pak het flesje binnen een paar seconden (E / Driehoek).
// Wordt automatisch neergezet door de ArenaBuilder.
public class WunderFizz : BuyStation
{
    public int price = 1500;
    public float spinTime = 3.5f;
    public float takeTime = 9f;

    private enum State { Idle, Spinning, Ready }
    private State state = State.Idle;
    private float stateStart;
    private PlayerMovement buyer;
    private PerkType result;

    private Transform bottle;
    private Renderer[] bottleParts;
    private Light glowLight;
    private float nextSwap;
    private Color shownColor = Color.white;

    public override Color MapColor => new Color(0.85f, 0.4f, 1f);

    public static WunderFizz Create(Vector3 position, Quaternion rotation, Transform parent)
    {
        GameObject go = new GameObject("WunderFizz");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = rotation;
        WunderFizz w = go.AddComponent<WunderFizz>();
        w.useRange = 2.2f;
        w.BuildVisual();
        return w;
    }

    // ---------- Kopen en pakken ----------

    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        affordable = true;
        switch (state)
        {
            case State.Idle:
                if (!Power.Available) { affordable = false; return Power.NoPowerPrompt; }
                if (!HasPerkLeft(p)) { affordable = false; return "je hebt alle perks al"; }
                int points = GameManager.Instance != null ? GameManager.Instance.Points : 0;
                affordable = points >= price;
                return $"Der Wunderfizz: willekeurige perk ({price} punten)";
            case State.Ready:
                if (p != buyer) return $"(perk van {buyer.playerName})";
                return $"{PerkStation.PerkName(result)} pakken: {PerkStation.PerkDescription(result)}";
            default:
                return "";
        }
    }

    public override void TryBuy(PlayerMovement p)
    {
        if (p.Perks == null) return;

        if (state == State.Idle)
        {
            if (!Power.Available) { p.ShowMessage("Geen stroom! Zet eerst de stroom aan met de hendel"); return; }
            if (!HasPerkLeft(p))
            {
                p.ShowMessage("Je hebt alle perks al!");
                return;
            }
            if (GameManager.Instance == null || !GameManager.Instance.SpendPoints(price, p))
            {
                p.ShowMessage("Niet genoeg punten!");
                SoundManager.Play(Sfx.Empty, transform.position);
                return;
            }

            buyer = p;
            result = PickPerk(p);
            state = State.Spinning;
            stateStart = Time.time;
            SoundManager.Play(Sfx.WaveStart, transform.position, 0.7f);
            return;
        }

        if (state == State.Ready && p == buyer)
        {
            p.Perks.Add(result);
            p.ShowMessage($"{PerkStation.PerkName(result)}: {PerkStation.PerkDescription(result)}!", 2.5f);
            SoundManager.Play(Sfx.Revive, transform.position);
            state = State.Idle;
        }
    }

    static bool HasPerkLeft(PlayerMovement p)
    {
        if (p.Perks == null) return false;
        foreach (PerkType perk in System.Enum.GetValues(typeof(PerkType)))
        {
            if (!p.Perks.Has(perk)) return true;
        }
        return false;
    }

    static PerkType PickPerk(PlayerMovement p)
    {
        var options = new System.Collections.Generic.List<PerkType>();
        foreach (PerkType perk in System.Enum.GetValues(typeof(PerkType)))
        {
            if (!p.Perks.Has(perk)) options.Add(perk);
        }
        return options[Random.Range(0, options.Count)];
    }

    // ---------- Elke frame ----------

    void Update()
    {
        float t = Time.time - stateStart;
        PerkType[] all = (PerkType[])System.Enum.GetValues(typeof(PerkType));

        switch (state)
        {
            case State.Idle:
                bottle.gameObject.SetActive(false);
                SetGlow(new Color(0.85f, 0.4f, 1f), Power.Available ? 1.2f : 0.1f);
                break;

            case State.Spinning:
                bottle.gameObject.SetActive(true);
                if (Time.time >= nextSwap)
                {
                    float progress = t / spinTime;
                    nextSwap = Time.time + Mathf.Lerp(0.07f, 0.3f, progress * progress);
                    Color c = PerkStation.PerkColor(all[Random.Range(0, all.Length)]);
                    SetBottleColor(c);
                    SetGlow(c, 3f);
                    SoundManager.Play(Sfx.MenuSelect, transform.position, 0.3f, 0.15f);
                }
                if (t >= spinTime)
                {
                    Color c = PerkStation.PerkColor(result);
                    SetBottleColor(c);
                    SetGlow(c, 4f);
                    SoundManager.Play(Sfx.Pickup, transform.position);
                    state = State.Ready;
                    stateStart = Time.time;
                }
                break;

            case State.Ready:
                if (t >= takeTime) state = State.Idle;
                break;
        }

        bottle.Rotate(Vector3.up, 90f * Time.deltaTime, Space.Self);
    }

    void SetBottleColor(Color c)
    {
        if (c == shownColor) return;
        shownColor = c;
        Material m = Gun.MakeColorMaterial(c, true);
        foreach (Renderer r in bottleParts) r.sharedMaterial = m;
    }

    void SetGlow(Color c, float intensity)
    {
        glowLight.color = c;
        glowLight.intensity = Mathf.MoveTowards(glowLight.intensity, intensity, 10f * Time.deltaTime);
    }

    // ---------- Uiterlijk ----------

    void BuildVisual()
    {
        Material bodyMat = Gun.MakeColorMaterial(new Color(0.2f, 0.12f, 0.28f), false);
        Material trim = Gun.MakeColorMaterial(new Color(0.9f, 0.7f, 0.25f), false);
        Material glass = Gun.MakeColorMaterial(new Color(0.85f, 0.4f, 1f), true);

        // Automaat (met botsing)
        GameObject cabinet = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cabinet.name = "Automaat";
        cabinet.transform.SetParent(transform, false);
        cabinet.transform.localPosition = new Vector3(0f, 1.1f, -0.1f);
        cabinet.transform.localScale = new Vector3(1.1f, 2.2f, 0.7f);
        cabinet.GetComponent<Renderer>().sharedMaterial = bodyMat;

        // Raam, randen en lichtbord bovenop
        Part(transform, PrimitiveType.Cube, new Vector3(0f, 1.3f, 0.26f), new Vector3(0.8f, 0.9f, 0.02f), glass);
        Part(transform, PrimitiveType.Cube, new Vector3(0f, 2.25f, -0.1f), new Vector3(1.2f, 0.1f, 0.8f), trim);
        Part(transform, PrimitiveType.Cube, new Vector3(0f, 2.55f, -0.1f), new Vector3(1.0f, 0.45f, 0.12f), glass);
        Part(transform, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0.27f), new Vector3(0.5f, 0.12f, 0.04f), trim);

        // Flesje achter het raam (verschijnt bij het draaien)
        bottle = new GameObject("Flesje").transform;
        bottle.SetParent(transform, false);
        bottle.localPosition = new Vector3(0f, 1.2f, 0.42f);
        bottleParts = new[]
        {
            Part(bottle, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.22f, 0.2f, 0.22f), glass),
            Part(bottle, PrimitiveType.Cylinder, new Vector3(0f, 0.26f, 0f), new Vector3(0.09f, 0.08f, 0.09f), glass)
        };
        bottle.gameObject.SetActive(false);

        GameObject lightGo = new GameObject("Gloed");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 1.5f, 0.8f);
        glowLight = lightGo.AddComponent<Light>();
        glowLight.type = LightType.Point;
        glowLight.range = 5f;
        glowLight.intensity = 1.2f;
        glowLight.shadows = LightShadows.None;
    }

    static Renderer Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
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
