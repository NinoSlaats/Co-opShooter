using UnityEngine;
using UnityEngine.AI;

// Een pakketje dat een vijand kan laten vallen: health (groen kruis) of munitie (gele kist).
// Loop eroverheen om het op te pakken. Na 20 seconden gaat het knipperen en verdwijnt het.
// Wordt automatisch gemaakt door Enemy; je hoeft dit nergens op te zetten.
public enum PickupType { Health, Ammo, DoublePoints, InfiniteAmmo, Nuke, MaxAmmo }

public class Pickup : MonoBehaviour
{
    public static readonly System.Collections.Generic.List<Pickup> All = new System.Collections.Generic.List<Pickup>();

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public PickupType type;
    public float amount = 35f;           // levens of kogels
    public float pickupRadius = 1.3f;
    public float lifetime = 20f;

    private float spawnTime;
    private Transform visual;

    // Zorgt dat iets dat een vijand laat vallen niet achter een raam, in een spawnhok,
    // of buiten de looproutekaart terechtkomt. Geeft het midden van het pakketje (1 m boven de grond).
    public static Vector3 ReachableDropPosition(Vector3 position, WindowBarricade window)
    {
        // Nog achter de planken? Dan aan de binnenkant van dat raam
        if (window != null && window.Planks > 0) return window.InsidePoint + Vector3.up;

        // Achter een raam (in een spawnhok)?
        foreach (WindowBarricade w in WindowBarricade.AllWindows)
        {
            if (w == null) continue;
            Vector3 d = position - w.transform.position;
            d.y = 0f;
            if (d.magnitude < 9f && Vector3.Dot(d, w.InsideDir) < 0.3f) return w.InsidePoint + Vector3.up;
        }
        if (MapAnalysis.IsSpawnZone(position))
        {
            WindowBarricade nearest = null;
            float best = float.MaxValue;
            foreach (WindowBarricade w in WindowBarricade.AllWindows)
            {
                float dist = Vector3.Distance(w.transform.position, position);
                if (dist < best) { best = dist; nearest = w; }
            }
            if (nearest != null) return nearest.InsidePoint + Vector3.up;
        }

        // Op de looproutekaart zetten, en alleen als de spelers er kunnen komen
        if (NavMesh.SamplePosition(position, out NavMeshHit hit, 4f, NavMesh.AllAreas))
        {
            bool connected = WalkableArea.IsConnected(hit.position, out bool hasNavMesh);
            if (connected || !hasNavMesh) return hit.position + Vector3.up;
        }

        // Anders: vlak bij de dichtstbijzijnde speler
        PlayerMovement closest = null;
        float bestD = float.MaxValue;
        foreach (PlayerMovement pl in PlayerMovement.All)
        {
            if (pl.IsDown) continue;
            float dist = Vector3.Distance(pl.transform.position, position);
            if (dist < bestD) { bestD = dist; closest = pl; }
        }
        if (closest != null && NavMesh.SamplePosition(closest.transform.position + closest.transform.forward * 2f, out NavMeshHit ph, 3f, NavMesh.AllAreas))
            return ph.position + Vector3.up;
        return position;
    }

    public static Pickup Spawn(PickupType type, Vector3 position)
    {
        GameObject root = new GameObject(type == PickupType.Health ? "HealthPickup" : "AmmoPickup");
        root.transform.position = new Vector3(position.x, position.y - 0.4f, position.z);

        Pickup p = root.AddComponent<Pickup>();
        p.type = type;
        p.amount = type == PickupType.Health ? 35f : 60f;
        if (PowerUps.IsPowerUp(type)) p.lifetime = 25f;
        p.BuildVisual();
        return p;
    }

    void Start()
    {
        spawnTime = Time.time;
    }

    void Update()
    {
        float age = Time.time - spawnTime;

        // Zweven en draaien
        if (visual != null)
        {
            visual.localPosition = Vector3.up * Mathf.Sin(Time.time * 2.5f) * 0.12f;
            visual.Rotate(Vector3.up, 90f * Time.deltaTime, Space.World);

            // Knipperen vlak voordat hij verdwijnt
            if (age > lifetime - 5f) visual.gameObject.SetActive(Mathf.Repeat(age * 6f, 1f) > 0.3f);
        }

        if (age > lifetime)
        {
            Destroy(gameObject);
            return;
        }

        // Staat er een speler op?
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (p.IsDown) continue;

            Vector3 d = p.transform.position - transform.position;
            d.y = 0f;
            if (d.magnitude <= pickupRadius && TryApply(p))
            {
                SoundManager.Play(Sfx.Pickup, transform.position);
                Destroy(gameObject);
                return;
            }
        }
    }

    // Geeft true als de speler het pakketje echt nodig had
    bool TryApply(PlayerMovement p)
    {
        // Power-ups werken voor het hele team
        if (PowerUps.IsPowerUp(type))
        {
            PowerUps.Activate(type);
            return true;
        }

        if (type == PickupType.Health)
        {
            if (p.Health == null || p.Health.CurrentHealth >= p.Health.maxHealth) return false;
            p.Health.Heal(amount);
            return true;
        }

        Gun gun = p.GetComponentInChildren<Gun>();
        return gun != null && gun.AddReserveAmmo(Mathf.RoundToInt(amount));
    }

    // ---------- Uiterlijk ----------

    void BuildVisual()
    {
        visual = new GameObject("Visual").transform;
        visual.SetParent(transform, false);

        Color glow;

        if (PowerUps.IsPowerUp(type))
        {
            glow = BuildPowerUpVisual();
        }
        else if (type == PickupType.Health)
        {
            glow = new Color(0.2f, 1f, 0.35f);
            Material box = Gun.MakeColorMaterial(new Color(0.92f, 0.95f, 0.92f), false);
            Material cross = Gun.MakeColorMaterial(glow, true);

            Part(Vector3.zero, new Vector3(0.45f, 0.45f, 0.45f), box);
            // Kruis op alle vier de kanten
            Part(Vector3.zero, new Vector3(0.3f, 0.1f, 0.47f), cross);
            Part(Vector3.zero, new Vector3(0.1f, 0.3f, 0.47f), cross);
            Part(Vector3.zero, new Vector3(0.47f, 0.1f, 0.3f), cross);
            Part(Vector3.zero, new Vector3(0.47f, 0.3f, 0.1f), cross);
        }
        else
        {
            glow = new Color(1f, 0.8f, 0.2f);
            Material box = Gun.MakeColorMaterial(new Color(0.3f, 0.33f, 0.2f), false);
            Material stripe = Gun.MakeColorMaterial(glow, true);

            Part(Vector3.zero, new Vector3(0.55f, 0.32f, 0.38f), box);
            Part(Vector3.zero, new Vector3(0.57f, 0.07f, 0.4f), stripe);
            // Kogeltjes bovenop
            Part(new Vector3(-0.12f, 0.22f, 0f), new Vector3(0.07f, 0.13f, 0.07f), stripe);
            Part(new Vector3(0f, 0.22f, 0f), new Vector3(0.07f, 0.13f, 0.07f), stripe);
            Part(new Vector3(0.12f, 0.22f, 0f), new Vector3(0.07f, 0.13f, 0.07f), stripe);
        }

        GameObject lightObj = new GameObject("Glow");
        lightObj.transform.SetParent(visual, false);
        Light l = lightObj.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = glow;
        l.range = PowerUps.IsPowerUp(type) ? 6f : 3f;
        l.intensity = PowerUps.IsPowerUp(type) ? 3f : 1.5f;
    }

    // Power-ups: groter, met een eigen vorm en een lichtstraal omhoog (van ver te zien)
    Color BuildPowerUpVisual()
    {
        Color c = PowerUps.GetColor(type);
        Material glowMat = Gun.MakeColorMaterial(c, true);
        Material darkMat = Gun.MakeColorMaterial(new Color(0.1f, 0.1f, 0.12f), false);

        switch (type)
        {
            case PickupType.DoublePoints: // gouden munt
                Shape(PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.6f, 0.06f, 0.6f), glowMat, Quaternion.Euler(90f, 0f, 0f));
                Shape(PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.42f, 0.07f, 0.42f), darkMat, Quaternion.Euler(90f, 0f, 0f));
                Shape(PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.3f, 0.08f, 0.3f), glowMat, Quaternion.Euler(90f, 0f, 0f));
                break;

            case PickupType.InfiniteAmmo: // twee ringen (oneindig-teken)
                Shape(PrimitiveType.Sphere, new Vector3(-0.2f, 0f, 0f), Vector3.one * 0.32f, glowMat, Quaternion.identity);
                Shape(PrimitiveType.Sphere, new Vector3(0.2f, 0f, 0f), Vector3.one * 0.32f, glowMat, Quaternion.identity);
                Shape(PrimitiveType.Sphere, new Vector3(-0.2f, 0f, 0f), Vector3.one * 0.16f, darkMat, Quaternion.identity);
                Shape(PrimitiveType.Sphere, new Vector3(0.2f, 0f, 0f), Vector3.one * 0.16f, darkMat, Quaternion.identity);
                break;

            case PickupType.Nuke: // bom met lont
                Shape(PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.5f, darkMat, Quaternion.identity);
                Shape(PrimitiveType.Cube, new Vector3(0f, 0.28f, 0f), new Vector3(0.12f, 0.1f, 0.12f), darkMat, Quaternion.identity);
                Shape(PrimitiveType.Sphere, new Vector3(0f, 0.38f, 0f), Vector3.one * 0.12f, glowMat, Quaternion.identity);
                Shape(PrimitiveType.Cube, Vector3.zero, new Vector3(0.52f, 0.06f, 0.52f), glowMat, Quaternion.identity);
                break;

            default: // volle munitie: grote kist
                Shape(PrimitiveType.Cube, Vector3.zero, new Vector3(0.7f, 0.4f, 0.45f), darkMat, Quaternion.identity);
                Shape(PrimitiveType.Cube, Vector3.zero, new Vector3(0.72f, 0.08f, 0.47f), glowMat, Quaternion.identity);
                Shape(PrimitiveType.Cube, new Vector3(0f, 0.12f, 0f), new Vector3(0.1f, 0.42f, 0.47f), glowMat, Quaternion.identity);
                break;
        }

        // Lichtstraal omhoog
        GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        DestroyImmediate(beam.GetComponent<Collider>());
        beam.transform.SetParent(transform, false);
        beam.transform.localPosition = new Vector3(0f, 3f, 0f);
        beam.transform.localScale = new Vector3(0.08f, 3f, 0.08f);
        Renderer br = beam.GetComponent<Renderer>();
        br.sharedMaterial = glowMat;
        br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        visual.localScale = Vector3.one * 1.3f;
        return c;
    }

    void Shape(PrimitiveType shapeType, Vector3 localPos, Vector3 scale, Material mat, Quaternion rot)
    {
        GameObject part = GameObject.CreatePrimitive(shapeType);
        DestroyImmediate(part.GetComponent<Collider>());
        part.transform.SetParent(visual, false);
        part.transform.localPosition = localPos;
        part.transform.localRotation = rot;
        part.transform.localScale = scale;
        Renderer r = part.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void Part(Vector3 localPos, Vector3 scale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        DestroyImmediate(part.GetComponent<Collider>());
        part.transform.SetParent(visual, false);
        part.transform.localPosition = localPos;
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = mat;
    }
}
