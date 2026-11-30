using System.Collections.Generic;
using UnityEngine;

// Bouwt een zombie-map met 5 gebieden, zoals in Call of Duty Zombies:
//
//   +---------------------------------------+
//   |            BUITENTERREIN              |   N (boven)
//   |  (box, munitie, missie-onderdeel,     |
//   |   wachttoren, containers)             |
//   +--------[D]--------+--------[E]--------+
//   |   BINNENPLAATS    |       LOODS       |
//   |  (box, munitie,  [C]  (Pack-a-Punch,  |
//   |   werkbank)       |   beide hendels)  |
//   +-------[B]---------+-------------------+
//   |       HAL         |    WERKPLAATS     |
//   |  START: box,     [A]  (box, Wunder-   |
//   |  munitie, fizz    |   fizz)           |
//   +-------------------+-------------------+
//
//   [A] [B] [C] [D] [E] = deuren die jullie openkopen (750, 1000, 1250, 1500, 1500 punten)
//   Na 2 deuren (B en D) ben je buiten. In de buitenmuren en het hek zitten ramen met planken;
//   daarachter ligt een klein hok waar de zombies spawnen: spelers kunnen daar nooit komen.
//
// Wordt gebruikt door de ArenaBuilder als je "Build Arena" aanzet en Layout = ZombieMap kiest.
public class ZombieMapBuilder
{
    const float WallHeight = 4.5f;
    const float Wall = 0.5f;           // muurdikte
    const float WindowGap = 2.6f;
    const float DoorGap = 4f;
    const float WindowTop = 3.2f;
    const float DoorTop = 3.8f;

    // Grootte: alle afstanden worden met k vermenigvuldigd (ArenaBuilder > Zombie Map Size)
    private readonly float k;

    // Buitenkant van het gebouw en de binnenmuren
    float MinX => -9f * k;
    float MaxX => 23f * k;
    float MinZ => -8f * k;
    float MaxZ => 22f * k;
    float MidX => 9f * k;     // muur tussen links en rechts
    float HalZ => 8f * k;     // muur tussen Hal en Binnenplaats
    float WerkZ => 6f * k;    // muur tussen Werkplaats en Loods

    // Buitenterrein (achter de Binnenplaats en de Loods)
    float OutMinX => -14f * k;
    float OutMaxX => 28f * k;
    float OutMaxZ => 48f * k;
    const float FenceHeight = 3f;

    private readonly ArenaBuilder arena;
    private readonly Transform root;
    private Material wallMat, trimMat, penWallMat, penFloorMat, crateMat, metalMat, groundMat, fenceMat, sandMat, leafMat, barkMat;

    class Opening
    {
        public Vector3 a, b, inside;   // a en b: de randen van het gat; inside: richting de spelers
        public bool isDoor;
        public int price;
        public string areaName;
        public List<Vector3> spawns = new List<Vector3>();
    }

    private readonly List<Opening> openings = new List<Opening>();

    public readonly List<Vector3> PlayerStarts = new List<Vector3>();
    public readonly List<Quaternion> PlayerStartRotations = new List<Quaternion>();

    public ZombieMapBuilder(ArenaBuilder arena)
    {
        this.arena = arena;
        root = arena.transform;
        k = Mathf.Clamp(arena.zombieMapSize, 0.8f, 3f);
    }

    // ---------- 1. Bouwen (in Awake, vóór de looproutekaart) ----------

    public void Build()
    {
        wallMat = Gun.MakeColorMaterial(new Color(0.46f, 0.44f, 0.4f), false);
        trimMat = Gun.MakeColorMaterial(new Color(0.3f, 0.28f, 0.26f), false);
        penWallMat = Gun.MakeColorMaterial(new Color(0.22f, 0.2f, 0.2f), false);
        penFloorMat = Gun.MakeColorMaterial(new Color(0.18f, 0.2f, 0.16f), false);
        crateMat = Gun.MakeColorMaterial(new Color(0.55f, 0.4f, 0.25f), false);
        metalMat = Gun.MakeColorMaterial(new Color(0.35f, 0.4f, 0.45f), false);
        groundMat = Gun.MakeColorMaterial(new Color(0.12f, 0.15f, 0.1f), false);
        fenceMat = Gun.MakeColorMaterial(new Color(0.32f, 0.33f, 0.3f), false);
        sandMat = Gun.MakeColorMaterial(new Color(0.55f, 0.5f, 0.36f), false);
        leafMat = Gun.MakeColorMaterial(new Color(0.16f, 0.32f, 0.14f), false);
        barkMat = Gun.MakeColorMaterial(new Color(0.3f, 0.2f, 0.12f), false);

        // Grond rondom (alleen om naar te kijken, zonder botsing)
        GameObject ground = Block("Grond", V(7f, 20f) + Vector3.down * 0.25f, new Vector3(64f * k, 0.1f, 78f * k), groundMat);
        Object.DestroyImmediate(ground.GetComponent<Collider>());

        // Vloeren per gebied (elk een eigen kleur)
        Floor("Vloer Hal", MinX, MidX, MinZ, HalZ, new Color(0.38f, 0.37f, 0.35f));
        Floor("Vloer Werkplaats", MidX, MaxX, MinZ, WerkZ, new Color(0.3f, 0.34f, 0.38f));
        Floor("Vloer Binnenplaats", MinX, MidX, HalZ, MaxZ, new Color(0.27f, 0.3f, 0.24f));
        Floor("Vloer Loods", MidX, MaxX, WerkZ, MaxZ, new Color(0.36f, 0.31f, 0.26f));
        Floor("Vloer Buitenterrein", OutMinX, OutMaxX, MaxZ, OutMaxZ, new Color(0.2f, 0.27f, 0.16f));

        // Deuren tussen de gebieden
        Opening doorA = Door(new Vector3(MidX, 0f, 0f), Vector3.forward, 750, "de Werkplaats");
        Opening doorB = Door(new Vector3(0f, 0f, HalZ), Vector3.right, 1000, "de Binnenplaats");
        Opening doorC = Door(new Vector3(MidX, 0f, 15f * k), Vector3.forward, 1250, "de Loods");
        // Naar buiten: vanuit de Binnenplaats (na 2 deuren) of vanuit de Loods (na 3 deuren)
        Opening doorD = Door(new Vector3(0f, 0f, MaxZ), Vector3.right, 1500, "het Buitenterrein");
        Opening doorE = Door(new Vector3(16f * k, 0f, MaxZ), Vector3.right, 1500, "het Buitenterrein");

        // Ramen in de buitenmuren (inside = richting binnen)
        Opening[] windows =
        {
            Window(new Vector3(-4f * k, 0f, MinZ), Vector3.right, Vector3.forward),   // Hal zuid
            Window(new Vector3(4f * k, 0f, MinZ), Vector3.right, Vector3.forward),    // Hal zuid
            Window(new Vector3(MinX, 0f, 0f), Vector3.forward, Vector3.right),        // Hal west
            Window(new Vector3(16f * k, 0f, MinZ), Vector3.right, Vector3.forward),   // Werkplaats zuid
            Window(new Vector3(MaxX, 0f, -1f * k), Vector3.forward, Vector3.left),    // Werkplaats oost
            Window(new Vector3(MinX, 0f, 15f * k), Vector3.forward, Vector3.right),   // Binnenplaats west
            Window(new Vector3(MaxX, 0f, 14f * k), Vector3.forward, Vector3.left),    // Loods oost
            // Buitenterrein: ramen in het hek
            Window(new Vector3(-8f * k, 0f, OutMaxZ), Vector3.right, Vector3.back),   // buiten noord
            Window(new Vector3(7f * k, 0f, OutMaxZ), Vector3.right, Vector3.back),    // buiten noord
            Window(new Vector3(22f * k, 0f, OutMaxZ), Vector3.right, Vector3.back),   // buiten noord
            Window(new Vector3(OutMinX, 0f, 35f * k), Vector3.forward, Vector3.right),// buiten west
            Window(new Vector3(OutMaxX, 0f, 36f * k), Vector3.forward, Vector3.left), // buiten oost
        };

        // Buitenmuren met de ramen erin
        WallLine(new Vector3(MinX, 0f, MinZ), new Vector3(MaxX, 0f, MinZ), new[] { windows[0], windows[1], windows[3] });
        WallLine(new Vector3(MinX, 0f, MaxZ), new Vector3(MaxX, 0f, MaxZ), new[] { doorD, doorE });
        WallLine(new Vector3(MinX, 0f, MinZ), new Vector3(MinX, 0f, MaxZ), new[] { windows[2], windows[5] });
        WallLine(new Vector3(MaxX, 0f, MinZ), new Vector3(MaxX, 0f, MaxZ), new[] { windows[4], windows[6] });

        // Hek om het buitenterrein
        WallLine(new Vector3(OutMinX, 0f, OutMaxZ), new Vector3(OutMaxX, 0f, OutMaxZ), new[] { windows[7], windows[8], windows[9] }, FenceHeight, fenceMat);
        WallLine(new Vector3(OutMinX, 0f, MaxZ), new Vector3(OutMinX, 0f, OutMaxZ), new[] { windows[10] }, FenceHeight, fenceMat);
        WallLine(new Vector3(OutMaxX, 0f, MaxZ), new Vector3(OutMaxX, 0f, OutMaxZ), new[] { windows[11] }, FenceHeight, fenceMat);
        WallLine(new Vector3(OutMinX, 0f, MaxZ), new Vector3(MinX, 0f, MaxZ), new Opening[0], FenceHeight, fenceMat);
        WallLine(new Vector3(MaxX, 0f, MaxZ), new Vector3(OutMaxX, 0f, MaxZ), new Opening[0], FenceHeight, fenceMat);

        // Binnenmuren met de deuren erin
        WallLine(new Vector3(MidX, 0f, MinZ), new Vector3(MidX, 0f, MaxZ), new[] { doorA, doorC });
        WallLine(new Vector3(MinX, 0f, HalZ), new Vector3(MidX, 0f, HalZ), new[] { doorB });
        WallLine(new Vector3(MidX, 0f, WerkZ), new Vector3(MaxX, 0f, WerkZ), new Opening[0]);

        // Achter elk raam een afgesloten spawnhok
        foreach (Opening w in windows) BuildSpawnPen(w);

        BuildCover();
        BuildOutside();
        BuildLights();
        BuildStations();

        // Spelers beginnen in de Hal
        PlayerStarts.Add(root.TransformPoint(new Vector3(-2f, 1.1f, -1f)));
        PlayerStarts.Add(root.TransformPoint(new Vector3(2f, 1.1f, -1f)));
        PlayerStartRotations.Add(root.rotation * Quaternion.Euler(0f, 0f, 0f));
        PlayerStartRotations.Add(root.rotation * Quaternion.Euler(0f, 0f, 0f));
    }

    // ---------- 2. Na de looproutekaart: deuren en ramen ----------

    // Deuren en ramen pas NA het bakken maken, anders sluiten ze de looproute af
    public void CreateDoorsAndWindows()
    {
        foreach (Opening o in openings)
        {
            MapAnalysis.Passage p = new MapAnalysis.Passage
            {
                a = root.TransformPoint(o.a),
                b = root.TransformPoint(o.b),
                center = root.TransformPoint((o.a + o.b) * 0.5f),
                towardStart = root.TransformDirection(o.inside),
                width = Vector3.Distance(o.a, o.b)
            };

            if (o.isDoor)
            {
                BuyableDoor.Create(p, o.price, o.areaName, root);
            }
            else
            {
                foreach (Vector3 s in o.spawns) p.behindPoints.Add(root.TransformPoint(s));
                WindowBarricade.Create(p, root);
            }
        }
    }

    // ---------- Muren ----------

    Opening Door(Vector3 center, Vector3 along, int price, string areaName)
    {
        Opening o = new Opening
        {
            a = center - along * DoorGap * 0.5f,
            b = center + along * DoorGap * 0.5f,
            inside = Vector3.Cross(Vector3.up, along),
            isDoor = true,
            price = price,
            areaName = areaName
        };
        openings.Add(o);
        return o;
    }

    Opening Window(Vector3 center, Vector3 along, Vector3 inside)
    {
        Opening o = new Opening
        {
            a = center - along * WindowGap * 0.5f,
            b = center + along * WindowGap * 0.5f,
            inside = inside
        };
        openings.Add(o);
        return o;
    }

    // Muur van "from" tot "to" (recht, langs X of Z), met gaten voor ramen en deuren
    void WallLine(Vector3 from, Vector3 to, Opening[] holes, float height = WallHeight, Material mat = null)
    {
        Vector3 dir = (to - from).normalized;
        float length = Vector3.Distance(from, to);

        // Gaten sorteren langs de muur
        List<Opening> sorted = new List<Opening>(holes);
        sorted.Sort((x, y) => Vector3.Dot(x.a - from, dir).CompareTo(Vector3.Dot(y.a - from, dir)));

        float pos = -Wall * 0.5f; // muur loopt een halve dikte door in de hoeken
        foreach (Opening h in sorted)
        {
            float start = Mathf.Min(Vector3.Dot(h.a - from, dir), Vector3.Dot(h.b - from, dir));
            float end = Mathf.Max(Vector3.Dot(h.a - from, dir), Vector3.Dot(h.b - from, dir));
            WallPiece(from, dir, pos, start, 0f, height, mat);
            float top = h.isDoor ? DoorTop : WindowTop;
            WallPiece(from, dir, start, end, top, height, mat); // stuk boven het gat
            pos = end;
        }
        WallPiece(from, dir, pos, length + Wall * 0.5f, 0f, height, mat);
    }

    void WallPiece(Vector3 from, Vector3 dir, float start, float end, float bottom, float top, Material mat = null)
    {
        if (end - start < 0.01f || top - bottom < 0.01f) return;
        Vector3 center = from + dir * ((start + end) * 0.5f) + Vector3.up * ((bottom + top) * 0.5f);
        bool alongX = Mathf.Abs(dir.x) > 0.5f;
        Vector3 size = alongX ? new Vector3(end - start, top - bottom, Wall) : new Vector3(Wall, top - bottom, end - start);
        Block("Muur", center, size, mat != null ? mat : (bottom > 0f ? trimMat : wallMat));
    }

    // Klein afgesloten hok achter een raam: hier spawnen de zombies
    void BuildSpawnPen(Opening w)
    {
        Vector3 center = (w.a + w.b) * 0.5f;
        Vector3 outward = -w.inside;
        Vector3 along = (w.b - w.a).normalized;
        const float depth = 6f, halfWidth = 3.5f;

        Vector3 penCenter = center + outward * (depth * 0.5f + Wall * 0.5f);
        bool alongX = Mathf.Abs(along.x) > 0.5f;

        // Vloer
        Vector3 floorSize = alongX ? new Vector3(halfWidth * 2f, 0.2f, depth + Wall) : new Vector3(depth + Wall, 0.2f, halfWidth * 2f);
        Block("Spawnhok vloer", penCenter + Vector3.down * 0.1f, floorSize, penFloorMat);

        // Achtermuur en zijmuren
        Vector3 back = center + outward * (depth + Wall);
        Vector3 backSize = alongX ? new Vector3(halfWidth * 2f + Wall, WallHeight, Wall) : new Vector3(Wall, WallHeight, halfWidth * 2f + Wall);
        Block("Spawnhok muur", back + Vector3.up * WallHeight * 0.5f, backSize, penWallMat);

        Vector3 sideSize = alongX ? new Vector3(Wall, WallHeight, depth + Wall) : new Vector3(depth + Wall, WallHeight, Wall);
        Block("Spawnhok muur", penCenter + along * halfWidth + Vector3.up * WallHeight * 0.5f, sideSize, penWallMat);
        Block("Spawnhok muur", penCenter - along * halfWidth + Vector3.up * WallHeight * 0.5f, sideSize, penWallMat);

        // Spawnplekken in het hok
        foreach (float d in new[] { 3f, 4.5f })
        {
            foreach (float s in new[] { -1.8f, 0f, 1.8f })
            {
                w.spawns.Add(center + outward * d + along * s);
            }
        }

        // Rood lampje: hier komen ze vandaan
        Lamp(center + outward * 3f + Vector3.up * 3f, new Color(1f, 0.25f, 0.15f), 6f, 1.2f);
    }

    // ---------- Inrichting ----------

    void BuildCover()
    {
        Material red = Gun.MakeColorMaterial(new Color(0.6f, 0.25f, 0.2f), false);
        Material blue = Gun.MakeColorMaterial(new Color(0.2f, 0.4f, 0.55f), false);

        // Hal: pilaren en kratten
        Pillar(V(-5f, 3.5f));
        Pillar(V(5f, 3.5f));
        Crate(V(-6f, -4f), 1.2f, 0f);
        Crate(V(6.5f, -3f), 1.4f, 20f);
        Crate(V(-2.5f, 5.5f), 1.1f, 40f);
        Block("Balie", V(3f, 5.5f) + Vector3.up * 0.55f, new Vector3(3.5f, 1.1f, 1f), trimMat);

        // Werkplaats: werkbanken en kratten
        Block("Werkbank", V(14f, -3f) + Vector3.up * 0.5f, new Vector3(4f, 1f, 1.2f), metalMat);
        Block("Werkbank", V(19f, 1.5f) + Vector3.up * 0.5f, new Vector3(1.2f, 1f, 4f), metalMat);
        Block("Kast", V(20.5f, -6f) + Vector3.up * 1.1f, new Vector3(3f, 2.2f, 1f), metalMat);
        Crate(V(12f, 3f), 1.2f, 10f);
        Crate(V(17f, -5.5f), 1.3f, 30f);

        // Binnenplaats: vrachtwagen, kratten en vaten
        Block("Vrachtwagen", V(-3f, 15f) + Vector3.up * 1.2f, new Vector3(2.4f, 2.4f, 6f), metalMat);
        Block("Vrachtwagen cabine", V(-3f, 15f) + new Vector3(0f, 1.6f, 3.9f), new Vector3(2.4f, 3.2f, 1.8f), red);
        Crate(V(4f, 12f), 1.3f, 35f);
        Crate(V(5f, 19f), 1.1f, 0f);
        Crate(V(-6f, 19.5f), 1.2f, 15f);
        Barrel(V(-6.5f, 10.5f));
        Barrel(V(6.8f, 9.8f));
        Barrel(V(2f, 16.5f));

        // Loods: containers en kratten
        Container(V(14f, 11f), 0f, red);
        Container(V(18.5f, 17f), 90f, blue);
        Container(V(12.5f, 16.5f) + new Vector3(0.6f, 0f, 0f), 90f, metalMat);
        Crate(V(12f, 19.5f), 1.2f, 15f);
        Crate(V(21f, 9f), 1.3f, 5f);
    }

    // ---------- Buitenterrein ----------

    void BuildOutside()
    {
        Material red = Gun.MakeColorMaterial(new Color(0.5f, 0.3f, 0.2f), false);
        Material green = Gun.MakeColorMaterial(new Color(0.25f, 0.38f, 0.25f), false);

        // Wachttoren in de hoek
        Tower(V(-10f, 44f));

        // Containers en een vrachtwagen als dekking
        Container(V(2f, 31f), 0f, green);
        Container(V(15f, 40f), 90f, red);
        Container(V(23f, 30f), 0f, metalMat);
        Block("Vrachtwagen", V(8f, 37f) + Vector3.up * 1.2f, new Vector3(6f, 2.4f, 2.4f), metalMat);
        Block("Vrachtwagen cabine", V(8f, 37f) + new Vector3(3.9f, 1.6f, 0f), new Vector3(1.8f, 3.2f, 2.4f), red);

        // Zandzakken
        Block("Zandzakken", V(-3f, 36f) + Vector3.up * 0.45f, new Vector3(4f, 0.9f, 1f), sandMat);
        Block("Zandzakken", V(19f, 34f) + Vector3.up * 0.45f, new Vector3(1f, 0.9f, 4f), sandMat);
        Block("Zandzakken", V(25f, 43f) + Vector3.up * 0.45f, new Vector3(4f, 0.9f, 1f), sandMat);

        // Bomen
        foreach (Vector2 t in new[] { new Vector2(-9f, 29f), new Vector2(-4f, 42f), new Vector2(4f, 45f),
                                      new Vector2(13f, 46f), new Vector2(26f, 38f), new Vector2(-12f, 37f), new Vector2(10f, 28f) })
            Tree(V(t.x, t.y));

        // Vaten
        Barrel(V(-6f, 24f));
        Barrel(V(26f, 25f));
        Barrel(V(20f, 45.5f));

        // Straatlantaarns
        foreach (Vector2 l in new[] { new Vector2(-6f, 33f), new Vector2(12f, 33f), new Vector2(0f, 45f), new Vector2(22f, 40f) })
            StreetLamp(V(l.x, l.y));
    }

    void BuildLights()
    {
        float range = 16f * k;
        Lamp(V(0f, 0f) + Vector3.up * 4f, new Color(1f, 0.85f, 0.6f), range, 1.6f);
        Lamp(V(16f, -1f) + Vector3.up * 4f, new Color(0.7f, 0.85f, 1f), range, 1.5f);
        Lamp(V(0f, 15f) + Vector3.up * 4f, new Color(0.8f, 1f, 0.8f), range, 1.3f);
        Lamp(V(16f, 14f) + Vector3.up * 4f, new Color(1f, 0.75f, 0.5f), range, 1.5f);
        Lamp(V(7f, 37f) + Vector3.up * 8f, new Color(0.6f, 0.7f, 1f), range * 1.8f, 1.2f);   // maanlicht buiten
    }

    void BuildStations()
    {
        // Mystery Box: start in de Hal, kan verhuizen naar de Werkplaats of de Binnenplaats
        if (arena.buildWeaponStations)
        {
            List<Vector3> boxSpots = new List<Vector3>
            {
                root.TransformPoint(new Vector3(0f, 0f, MinZ + 0.8f)),
                root.TransformPoint(new Vector3(MaxX - 0.8f, 0f, 2.5f * k)),
                root.TransformPoint(new Vector3(MinX + 0.8f, 0f, 19f * k)),
                root.TransformPoint(new Vector3(OutMinX + 0.8f, 0f, 27f * k))      // buiten
            };
            List<Quaternion> boxRots = new List<Quaternion>
            {
                root.rotation * Quaternion.Euler(0f, 0f, 0f),
                root.rotation * Quaternion.Euler(0f, -90f, 0f),
                root.rotation * Quaternion.Euler(0f, 90f, 0f),
                root.rotation * Quaternion.Euler(0f, 90f, 0f)
            };
            MysteryBox.Create(boxSpots, boxRots, arena.WeaponPoolForMap());
        }

        if (arena.buildPerkStations)
        {
            WunderFizz.Create(new Vector3(MinX + 0.8f, 0f, 5f * k), Quaternion.Euler(0f, 90f, 0f), root);
            WunderFizz.Create(new Vector3(16f * k, 0f, WerkZ - 0.8f), Quaternion.Euler(0f, 180f, 0f), root);
        }

        AmmoStation.Create(new Vector3(MinX + 0.8f, 0f, -5f * k), Quaternion.Euler(0f, 90f, 0f), root);
        AmmoStation.Create(new Vector3(MidX - 0.8f, 0f, 20f * k), Quaternion.Euler(0f, -90f, 0f), root);
        AmmoStation.Create(new Vector3(OutMaxX - 0.8f, 0f, 28f * k), Quaternion.Euler(0f, -90f, 0f), root);   // buiten

        // Elektrische val in de doorgang tussen de Hal en de Werkplaats (deur A), schakelkast in de Hal
        if (arena.traps)
            TrapStation.Create(new Vector3(MidX - 0.5f, 0f, 3.5f * k), Quaternion.Euler(0f, -90f, 0f),
                               new Vector3(MidX, 0f, 0f), new Vector3(DoorGap + 0.4f, 1f, 5f), 90f, root);

        // Missie: werkbank in de Binnenplaats, onderdelen in de Werkplaats, de Loods en buiten
        if (arena.easterEgg)
        {
            QuestBench.Create(new Vector3(4f * k, 0f, MaxZ - 1.2f), Quaternion.Euler(0f, 180f, 0f), root);
            QuestPart.Create(new Vector3(13f * k, 0f, -6f * k), root);
            QuestPart.Create(new Vector3(15f * k, 0f, 20f * k), root);
            QuestPart.Create(new Vector3(-10f * k, 0f, 41f * k), root);
        }

        if (arena.packAPunch) PackAPunch.Create(new Vector3(MaxX - 0.8f, 0f, 19.5f * k), Quaternion.Euler(0f, -90f, 0f), root);

        if (arena.requirePower)
        {
            // Allebei achterin de Loods (het laatste gebied), in twee verschillende hoeken
            PowerSwitch.Create(new Vector3(11f * k, 0f, MaxZ - 0.7f), Quaternion.Euler(0f, 180f, 0f), root);   // Loods, noordwest
            PowerSwitch.Create(new Vector3(MaxX - 0.7f, 0f, 7f * k), Quaternion.Euler(0f, -90f, 0f), root);  // Loods, zuidoost
        }
    }

    // ---------- Bouwblokjes ----------

    Vector3 V(float x, float z) => new Vector3(x * k, 0f, z * k);

    void Floor(string name, float x0, float x1, float z0, float z1, Color color)
    {
        Block(name, new Vector3((x0 + x1) * 0.5f, -0.1f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 0.2f, z1 - z0),
              Gun.MakeColorMaterial(color, false));
    }

    // Een model uit de Military Base Pack neerzetten (voeten op de grond, midden op de plek).
    // Geen model? Dan "fallback" (blokjes).
    GameObject Prop(GameObject prefab, Vector3 localPos, float yaw, float maxSize)
    {
        if (prefab == null) return null;
        GameObject g = Object.Instantiate(prefab, root);
        g.transform.localPosition = localPos;
        g.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

        Renderer[] rs = g.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return g;
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);

        // Veel te groot? Dan kleiner maken
        float biggest = Mathf.Max(b.size.x, b.size.z);
        if (maxSize > 0f && biggest > maxSize)
        {
            g.transform.localScale *= maxSize / biggest;
            b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        }

        Vector3 target = root.TransformPoint(localPos);
        g.transform.position += new Vector3(target.x - b.center.x, target.y - b.min.y, target.z - b.center.z);

        // Zonder botsing? Dan er een geven, zodat je er niet doorheen loopt
        foreach (MeshFilter mf in g.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh != null && mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        }
        return g;
    }

    void Container(Vector3 p, float yaw, Material fallback)
    {
        if (Prop(arena.containerModel, p, yaw, 7f) != null) return;
        GameObject c = Block("Container", p + Vector3.up * 1.3f, new Vector3(6f, 2.6f, 2.4f), fallback);
        c.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    void Tower(Vector3 p)
    {
        if (Prop(arena.towerModel, p, 0f, 7f) != null) return;
        foreach (Vector2 o in new[] { new Vector2(-1.3f, -1.3f), new Vector2(1.3f, -1.3f), new Vector2(-1.3f, 1.3f), new Vector2(1.3f, 1.3f) })
            Block("Toren poot", p + new Vector3(o.x, 2.5f, o.y), new Vector3(0.3f, 5f, 0.3f), barkMat);
        Block("Toren vloer", p + Vector3.up * 5f, new Vector3(3.4f, 0.3f, 3.4f), barkMat);
        Block("Toren dak", p + Vector3.up * 7f, new Vector3(3.8f, 0.2f, 3.8f), trimMat);
        Lamp(p + Vector3.up * 6f, new Color(1f, 0.9f, 0.6f), 14f, 1.5f);
    }

    void Tree(Vector3 p)
    {
        GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        trunk.name = "Boom";
        trunk.transform.SetParent(root, false);
        trunk.transform.localPosition = p + Vector3.up * 1.5f;
        trunk.transform.localScale = new Vector3(0.45f, 1.5f, 0.45f);
        trunk.GetComponent<Renderer>().sharedMaterial = barkMat;

        float size = Random.Range(2.6f, 3.6f);
        GameObject crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        crown.name = "Bladeren";
        Object.DestroyImmediate(crown.GetComponent<Collider>());   // alleen de stam botst
        crown.transform.SetParent(root, false);
        crown.transform.localPosition = p + Vector3.up * (3f + size * 0.35f);
        crown.transform.localScale = new Vector3(size, size * 0.9f, size);
        crown.GetComponent<Renderer>().sharedMaterial = leafMat;
    }

    void StreetLamp(Vector3 p)
    {
        if (Prop(arena.lampModel, p, 0f, 3f) == null)
        {
            GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Lantaarnpaal";
            pole.transform.SetParent(root, false);
            pole.transform.localPosition = p + Vector3.up * 2.2f;
            pole.transform.localScale = new Vector3(0.15f, 2.2f, 0.15f);
            pole.GetComponent<Renderer>().sharedMaterial = trimMat;
        }
        Lamp(p + Vector3.up * 4.2f, new Color(1f, 0.85f, 0.55f), 12f, 1.6f);
    }

    void Pillar(Vector3 p)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        g.name = "Pilaar";
        g.transform.SetParent(root, false);
        g.transform.localPosition = p + Vector3.up * WallHeight * 0.5f;
        g.transform.localScale = new Vector3(1.1f, WallHeight * 0.5f, 1.1f);
        g.GetComponent<Renderer>().sharedMaterial = trimMat;
    }

    void Crate(Vector3 p, float size, float yaw)
    {
        GameObject c = Block("Krat", p + Vector3.up * size * 0.5f, Vector3.one * size, crateMat);
        c.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    void Barrel(Vector3 p)
    {
        if (Prop(arena.barrelModel, p, Random.Range(0f, 360f), 1.2f) != null) return;
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        g.name = "Barrel";
        g.transform.SetParent(root, false);
        g.transform.localPosition = p + Vector3.up * 0.6f;
        g.transform.localScale = new Vector3(0.8f, 0.6f, 0.8f);
        g.GetComponent<Renderer>().sharedMaterial = Gun.MakeColorMaterial(new Color(0.35f, 0.45f, 0.25f), false);
    }

    void Lamp(Vector3 p, Color color, float range, float intensity)
    {
        GameObject g = new GameObject("Lamp");
        g.transform.SetParent(root, false);
        g.transform.localPosition = p;
        Light l = g.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.range = range;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
    }

    GameObject Block(string name, Vector3 localPos, Vector3 size, Material mat)
    {
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = name;
        b.transform.SetParent(root, false);
        b.transform.localPosition = localPos;
        b.transform.localScale = size;
        b.GetComponent<Renderer>().sharedMaterial = mat;
        return b;
    }
}
