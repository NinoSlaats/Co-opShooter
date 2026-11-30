using UnityEngine;
using UnityEngine.AI;

// Een deur of versperring die jullie samen openkopen met punten. Daarachter ligt een nieuw gebied.
// Vijanden kunnen pas door de opening als de deur open is.
//
// Gebruik:
// 1. Maak een Cube (3D Object → Cube) en zet hem in een doorgang of tussen twee gebouwen.
//    Maak hem zo groot dat de doorgang helemaal dicht is.
// 2. Voeg dit script toe en kies een prijs.
// 3. BELANGRIJK: zet de deur NIET onder het Map-object, en bak de looproutekaart (Bake) gewoon opnieuw.
//    De looproute loopt dan door de doorgang heen, en de deur sluit hem af zolang hij dicht is.
public class BuyableDoor : BuyStation
{
    public int price = 1000;
    public string areaName = "nieuw gebied";
    public bool showBarricadeLook = true;   // planken en strepen erop, zodat je ziet dat het een deur is

    private bool open;
    private float openStart = -1f;
    private Vector3 closedPosition;

    public override Color MapColor => new Color(0.9f, 0.9f, 0.9f);
    public override bool Visible => !open;

    // Automatisch een deur maken in een doorgang (gebruikt door de ArenaBuilder)
    public static BuyableDoor Create(MapAnalysis.Passage p, int price, string areaName, Transform parent)
    {
        Vector3 across = p.b - p.a;
        across.y = 0f;
        float height = 3.2f;
        float ground = Mathf.Min(p.a.y, p.b.y, p.center.y);

        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Deur - " + areaName;
        go.transform.SetParent(parent, true);
        go.transform.position = new Vector3(p.center.x, ground + height * 0.5f - 0.1f, p.center.z);
        go.transform.rotation = Quaternion.LookRotation(Vector3.Cross(across.normalized, Vector3.up), Vector3.up);
        go.transform.localScale = new Vector3(across.magnitude, height, 0.5f);

        BuyableDoor d = go.AddComponent<BuyableDoor>();   // Awake gebruikt de schaal hierboven
        d.price = price;
        d.areaName = areaName;
        return d;
    }

    void Awake()
    {
        closedPosition = transform.position;

        // Groot genoeg bereik, ook bij een brede deur
        Vector3 s = transform.lossyScale;
        useRange = Mathf.Max(s.x, s.z) * 0.5f + 1.8f;

        // Blokkeert de looproute zolang hij dicht is
        NavMeshObstacle obstacle = GetComponent<NavMeshObstacle>();
        if (obstacle == null) obstacle = gameObject.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.size = Vector3.one;     // de schaal van de Cube bepaalt de echte grootte
        obstacle.center = Vector3.zero;
        obstacle.carving = true;
        obstacle.carveOnlyStationary = false;

        if (showBarricadeLook) DecorateAsBarricade();
    }

    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        int points = GameManager.Instance != null ? GameManager.Instance.Points : 0;
        affordable = points >= price;
        return open ? "" : $"{areaName} openen ({price} punten)";
    }

    public override void TryBuy(PlayerMovement p)
    {
        if (open || GameManager.Instance == null) return;

        if (!GameManager.Instance.SpendPoints(price, p))
        {
            p.ShowMessage("Niet genoeg punten! Spaar samen met je teamgenoot.");
            SoundManager.Play(Sfx.Empty, transform.position);
            return;
        }

        open = true;
        Achievements.Add("doorsGame");
        openStart = Time.time;
        foreach (PlayerMovement pl in PlayerMovement.All) pl.ShowMessage($"{p.playerName} heeft {areaName} geopend!", 3f);
        SoundManager.Play(Sfx.WaveStart, transform.position, 1f, 0f, 0.8f);
    }

    void Update()
    {
        if (!open) return;

        // In de grond zakken, daarna helemaal weg
        float t = Time.time - openStart;
        transform.position = closedPosition + Vector3.down * (t * t * 4f);

        if (t > 1.2f)
        {
            NavMeshObstacle obstacle = GetComponent<NavMeshObstacle>();
            if (obstacle != null) obstacle.enabled = false;
            gameObject.SetActive(false);
        }
    }

    // Planken en waarschuwingsstrepen, zodat je ziet dat je hier iets kunt openen
    void DecorateAsBarricade()
    {
        Renderer r = GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = Gun.MakeColorMaterial(new Color(0.32f, 0.22f, 0.14f), false);

        Material plank = Gun.MakeColorMaterial(new Color(0.5f, 0.36f, 0.2f), false);
        Material stripe = Gun.MakeColorMaterial(new Color(1f, 0.75f, 0.1f), true);

        for (int i = 0; i < 3; i++)
        {
            float y = -0.3f + i * 0.3f;
            float tilt = (i % 2 == 0 ? 8f : -8f);
            Part(new Vector3(0f, y, -0.52f), new Vector3(1.05f, 0.12f, 0.04f), plank, tilt);
            Part(new Vector3(0f, y, 0.52f), new Vector3(1.05f, 0.12f, 0.04f), plank, -tilt);
        }
        Part(new Vector3(0f, 0.42f, -0.53f), new Vector3(1.02f, 0.05f, 0.03f), stripe, 0f);
        Part(new Vector3(0f, 0.42f, 0.53f), new Vector3(1.02f, 0.05f, 0.03f), stripe, 0f);
    }

    void Part(Vector3 localPos, Vector3 localScale, Material mat, float tilt)
    {
        GameObject p = GameObject.CreatePrimitive(PrimitiveType.Cube);
        DestroyImmediate(p.GetComponent<Collider>());
        p.transform.SetParent(transform, false);
        p.transform.localPosition = localPos;
        p.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
        p.transform.localScale = localScale;
        p.GetComponent<Renderer>().sharedMaterial = mat;
    }
}
