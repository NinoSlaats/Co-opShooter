using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Een dichtgetimmerd raam (zoals in Call of Duty Zombies).
// Vijanden spawnen ACHTER het raam, slaan de planken eruit en komen dan pas naar binnen.
// Spelers kunnen er nooit doorheen, maar wel de planken terugzetten voor punten
// (E / Driehoek ingedrukt houden aan de binnenkant).
//
// Wordt automatisch neergezet door de ArenaBuilder (op smalle doorgangen in je map).
// Zelf een raam maken kan ook: zet een Cube in een opening (niet onder Map), maak hem zo breed
// als de opening en voeg dit script toe. De kant die het verst van de spelers af ligt wordt de spawnkant.
public class WindowBarricade : BuyStation
{
    public static readonly List<WindowBarricade> AllWindows = new List<WindowBarricade>();

    public int maxPlanks = 6;
    public float rebuildTime = 0.7f;      // seconden per plank
    public int pointsPerPlank = 10;
    public float height = 2.6f;

    public int Planks { get; private set; }
    public Vector3 InsideDir { get; private set; }     // wijst naar de spelerskant
    public Vector3 OutsidePoint { get; private set; }  // hier staan vijanden te slaan
    public Vector3 InsidePoint { get; private set; }
    public Collider Blocker { get; private set; }
    public readonly List<Vector3> SpawnSpots = new List<Vector3>();

    public override Color MapColor => new Color(0.75f, 0.5f, 0.25f);
    public override bool Visible => Planks < maxPlanks;   // alleen kapotte ramen tonen

    private float width;
    private bool builtByCode;
    private readonly List<GameObject> plankObjects = new List<GameObject>();
    private float nextRebuild;
    private bool active = true;
    private float nextActiveCheck;
    private NavMeshPath path;

    // ---------- Maken ----------

    public static WindowBarricade Create(MapAnalysis.Passage p, Transform parent)
    {
        Vector3 across = p.b - p.a;
        across.y = 0f;
        float w = across.magnitude;

        GameObject go = new GameObject("Raam");
        go.transform.SetParent(parent, true);
        go.transform.position = new Vector3(p.center.x, Mathf.Min(p.a.y, p.b.y, p.center.y), p.center.z);
        go.transform.rotation = Quaternion.LookRotation(p.towardStart, Vector3.up);

        WindowBarricade wb = go.AddComponent<WindowBarricade>();
        wb.builtByCode = true;
        wb.Setup(w, p.towardStart);
        foreach (Vector3 s in p.behindPoints) wb.SpawnSpots.Add(s);
        return wb;
    }

    void Start()
    {
        if (!builtByCode) SetupFromCube();
        path = new NavMeshPath();

        // Vijanden mogen door de muur van het raam (spelers niet); de planken houden ze tegen
        foreach (Enemy e in Enemy.AllEnemies) e.IgnoreWindow(this);
    }

    protected override void OnEnable() { base.OnEnable(); AllWindows.Add(this); }
    protected override void OnDisable() { base.OnDisable(); AllWindows.Remove(this); }

    // Zelf neergezette Cube omzetten naar een raam
    void SetupFromCube()
    {
        Vector3 scale = transform.lossyScale;
        Vector3 bottom = transform.position - transform.up * scale.y * 0.5f;
        float w = scale.x;
        height = Mathf.Max(2.2f, scale.y);

        Renderer r = GetComponent<Renderer>();
        if (r != null) r.enabled = false;
        Collider c = GetComponent<Collider>();
        if (c != null) Destroy(c);

        // Welke kant ligt naar de spelers toe?
        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        fwd.Normalize();
        if (WalkableArea.TryGetReference(out Vector3 start) && Vector3.Dot(start - bottom, fwd) < 0f) fwd = -fwd;

        transform.localScale = Vector3.one;
        transform.position = bottom;
        transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        Setup(w, fwd);
        FindSpawnSpotsBehind();
    }

    void Setup(float w, Vector3 inside)
    {
        width = w;
        InsideDir = inside.normalized;
        useRange = width * 0.5f + 1.6f;

        Vector3 c = transform.position;
        OutsidePoint = Snap(c - InsideDir * 0.9f);
        InsidePoint = Snap(c + InsideDir * 1.0f);

        // Onzichtbare muur: houdt spelers tegen (vijanden negeren hem)
        BoxCollider box = gameObject.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, height * 0.5f, 0f);
        box.size = new Vector3(width, height, 0.35f);
        Blocker = box;

        BuildVisual();
        Planks = maxPlanks;
        UpdatePlanks();
    }

    static Vector3 Snap(Vector3 p)
    {
        return NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) ? hit.position : p;
    }

    void FindSpawnSpotsBehind()
    {
        Vector3 c = transform.position;
        Vector3 side = Vector3.Cross(Vector3.up, InsideDir);
        for (int i = 0; i < 40 && SpawnSpots.Count < 10; i++)
        {
            Vector3 p = c - InsideDir * Random.Range(3f, 12f) + side * Random.Range(-5f, 5f);
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) continue;
            if (Vector3.Dot(hit.position - c, InsideDir) > -2f) continue;   // moet echt achter het raam liggen
            SpawnSpots.Add(hit.position);
        }
        if (SpawnSpots.Count == 0) SpawnSpots.Add(OutsidePoint - InsideDir * 1.5f);
    }

    // ---------- Spawnen ----------

    // Kan een vijand hier vandaan bij de spelers komen? (Niet als dit raam achter een dichte deur ligt.)
    public bool IsActive
    {
        get
        {
            if (Time.time >= nextActiveCheck)
            {
                nextActiveCheck = Time.time + 1.5f;
                active = false;
                foreach (PlayerMovement p in PlayerMovement.All)
                {
                    if (p.IsDown) continue;
                    if (!NavMesh.SamplePosition(p.transform.position, out NavMeshHit ph, 3f, NavMesh.AllAreas)) continue;
                    if (NavMesh.CalculatePath(InsidePoint, ph.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
                    {
                        active = true;
                        break;
                    }
                }
            }
            return active;
        }
    }

    public Vector3 RandomSpawnSpot()
    {
        return SpawnSpots.Count > 0 ? SpawnSpots[Random.Range(0, SpawnSpots.Count)] : OutsidePoint - InsideDir * 1.5f;
    }

    // Kiest een raam om een vijand achter te laten spawnen (dichtbij de spelers vaker)
    public static WindowBarricade PickForSpawn()
    {
        float total = 0f;
        List<WindowBarricade> options = new List<WindowBarricade>();
        List<float> weights = new List<float>();

        foreach (WindowBarricade w in AllWindows)
        {
            if (w == null || !w.IsActive) continue;
            float nearest = float.MaxValue;
            foreach (PlayerMovement p in PlayerMovement.All)
            {
                if (!p.IsDown) nearest = Mathf.Min(nearest, Vector3.Distance(p.transform.position, w.transform.position));
            }
            float weight = 1f / (1f + Mathf.Max(0f, nearest - 20f) / 10f);
            options.Add(w);
            weights.Add(weight);
            total += weight;
        }

        // Geen enkel raam bereikbaar (bijv. alles achter dichte deuren)? Dan toch een willekeurig raam
        if (options.Count == 0)
        {
            if (AllWindows.Count == 0) return null;
            return AllWindows[Random.Range(0, AllWindows.Count)];
        }
        float roll = Random.value * total;
        for (int i = 0; i < options.Count; i++)
        {
            roll -= weights[i];
            if (roll <= 0f) return options[i];
        }
        return options[options.Count - 1];
    }

    // ---------- Planken ----------

    public void RemovePlank(Vector3 by)
    {
        if (Planks <= 0) return;
        Planks--;
        GameObject plank = plankObjects[Planks];
        Debris.Burst(plank.transform.position, new Color(0.5f, 0.35f, 0.2f), 6, 0.12f);
        SoundManager.Play(Sfx.Hit, plank.transform.position, 0.8f, 0.1f, 0.55f);
        UpdatePlanks();
    }

    bool OnInside(PlayerMovement p)
    {
        return Vector3.Dot(p.transform.position - transform.position, InsideDir) > 0f;
    }

    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        affordable = true;
        if (Planks >= maxPlanks || !OnInside(p)) return "";
        string key = p.Controls != null ? p.Controls.Key("E", "Driehoek") : "E";
        return $"(houd {key} ingedrukt: raam dichttimmeren, +{pointsPerPlank} punten per plank)";
    }

    public override void TryBuy(PlayerMovement p) { }   // timmeren gaat met ingedrukt houden (zie Update)

    void Update()
    {
        if (Planks >= maxPlanks || Time.time < nextRebuild || GameManager.InputBlocked) return;

        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (p.IsDown || p.NearbyStation != this || p.Controls == null || !p.Controls.InteractHeld || !OnInside(p)) continue;

            Planks++;
            Achievements.Add("planks");
            UpdatePlanks();
            nextRebuild = Time.time + rebuildTime;
            if (GameManager.Instance != null) GameManager.Instance.AddPoints(pointsPerPlank);
            if (p.Stats != null) p.Stats.PointsEarned += pointsPerPlank;
            SoundManager.Play(Sfx.Reload, transform.position + Vector3.up, 0.8f, 0.15f, 0.8f);
            break;
        }
    }

    void UpdatePlanks()
    {
        for (int i = 0; i < plankObjects.Count; i++) plankObjects[i].SetActive(i < Planks);
    }

    // ---------- Uiterlijk ----------

    void BuildVisual()
    {
        Material frame = Gun.MakeColorMaterial(new Color(0.25f, 0.22f, 0.2f), false);
        Material wood = Gun.MakeColorMaterial(new Color(0.5f, 0.36f, 0.2f), false);

        // Kozijn: twee palen en een balk bovenop
        Part(new Vector3(-width * 0.5f, height * 0.5f, 0f), new Vector3(0.2f, height, 0.3f), frame, 0f);
        Part(new Vector3(width * 0.5f, height * 0.5f, 0f), new Vector3(0.2f, height, 0.3f), frame, 0f);
        Part(new Vector3(0f, height, 0f), new Vector3(width + 0.2f, 0.2f, 0.3f), frame, 0f);

        // Planken (schuin en recht door elkaar)
        for (int i = 0; i < maxPlanks; i++)
        {
            float y = 0.35f + i * (height - 0.6f) / Mathf.Max(1, maxPlanks - 1);
            float tilt = (i % 3 == 0) ? 0f : (i % 2 == 0 ? 9f : -9f);
            plankObjects.Add(Part(new Vector3(0f, y, -0.05f), new Vector3(width + 0.1f, 0.22f, 0.07f), wood, tilt));
        }
    }

    GameObject Part(Vector3 localPos, Vector3 size, Material mat, float tilt)
    {
        GameObject p = GameObject.CreatePrimitive(PrimitiveType.Cube);
        DestroyImmediate(p.GetComponent<Collider>());
        p.transform.SetParent(transform, false);
        p.transform.localPosition = localPos;
        p.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
        p.transform.localScale = size;
        p.GetComponent<Renderer>().sharedMaterial = mat;
        return p;
    }

    void OnDrawGizmos()
    {
        // In de Scene: pijl naar de spelerskant
        Gizmos.color = Color.green;
        Vector3 c = transform.position + Vector3.up;
        Vector3 dir = Application.isPlaying ? InsideDir : transform.forward;
        Gizmos.DrawLine(c, c + dir * 1.5f);
    }
}
