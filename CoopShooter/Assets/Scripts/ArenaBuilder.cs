using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

// Bouwt automatisch een arena: vloer, muren, kratten en pilaren om achter te schuilen,
// en plekken waar vijanden verschijnen. Maakt ook een NavMesh, zodat vijanden
// om obstakels heen lopen.
//
// Zet dit script op een leeg object "Arena" op positie (0, 0, 0).
// Opdracht-idee voor leerlingen: verander de getallen voor een andere arena,
// of bouw zelf een level en zet "Build Arena" uit.
public enum StationMode { MysteryBox, VasteKasten }
public enum ArenaLayout { ZombieMap, SimpeleArena }

public class ArenaBuilder : MonoBehaviour
{
    public static ArenaBuilder Instance { get; private set; }

    [Header("Grootte")]
    public bool buildArena = true;
    public ArenaLayout layout = ArenaLayout.ZombieMap;   // ZombieMap = kleine map met 4 gebieden, deuren en ramen
    [Range(0.8f, 3f)] public float zombieMapSize = 1.5f; // groter getal = grotere ZombieMap
    public bool traps = true;                            // elektrische val (ZombieMap)

    [Header("Modellen voor de ZombieMap (leeg = blokjes; worden vanzelf gezocht in de Military Base Pack)")]
    public GameObject containerModel;
    public GameObject barrelModel;
    public GameObject towerModel;
    public GameObject lampModel;
    public float arenaSize = 50f;
    public float wallHeight = 4f;
    public float wallThickness = 1f;

    [Header("Obstakels")]
    public int crateCount = 14;
    public int pillarCount = 6;
    public int randomSeed = 42;          // ander getal = andere indeling
    public float safeRadius = 6f;        // vrije ruimte in het midden waar de spelers beginnen

    [Header("Kleuren")]
    public Color floorColor = new Color(0.33f, 0.35f, 0.31f);
    public Color wallColor = new Color(0.45f, 0.42f, 0.38f);
    public Color crateColor = new Color(0.55f, 0.4f, 0.25f);
    public Color pillarColor = new Color(0.5f, 0.52f, 0.58f);
    public bool lightStrips = true;      // gloeiende lijnen langs de muren
    public Color stripColor = new Color(0.2f, 0.8f, 1f);

    [Header("Kasten")]
    public StationMode stationMode = StationMode.MysteryBox;
    public int mysteryBoxLocations = 3;  // op hoeveel plekken de box kan staan (hij verhuist soms)
    public int wunderFizzCount = 2;
    public int ammoStationCount = 2;
    public bool packAPunch = true;
    public bool buildWeaponStations = true;
    public WeaponData[] stationWeapons;  // leeg = standaardwapens (SMG, Shotgun, Geweer, Sniper)
    public bool buildPerkStations = true;

    [Header("Eigen map (zet Build Arena uit)")]
    public Transform mapRoot;            // sleep hier het object in waar je hele map onder staat
    public bool autoAddColliders = true; // modellen zonder botsing automatisch vast maken
    public bool autoPlaceStations = true; // geen Weapon/Perk-markers? Dan de kasten zelf neerzetten
    public float stationSpacing = 9f;     // minimale afstand tussen twee kasten (meter)

    [Header("Ramen, deuren en stroom (eigen map)")]
    public bool autoWindows = true;       // ramen zoeken waar de vijanden achter spawnen
    public int windowCount = 4;
    public bool autoDoors = true;         // deuren zoeken die jullie moeten openkopen
    public int doorCount = 2;
    public int[] doorPrices = { 750, 1250 };
    public bool requirePower = true;      // perks en Pack-a-Punch werken pas als de stroom aan is
    public bool easterEgg = true;         // missie: 3 onderdelen zoeken en het wonderwapen bouwen

    [Header("Navigatie")]
    public bool buildNavMesh = true;

    public bool SetupDone { get; private set; }   // alles neergezet? (de WaveSpawner wacht hierop)

    public List<Transform> SpawnPoints { get; } = new List<Transform>();

    private System.Random rng;

    private ZombieMapBuilder zombieMap;
    private int nextPlayerStart;

    void Awake()
    {
        Instance = this;
        if (SpelInstellingen.Current != null) SpelInstellingen.Current.ApplyToArena(this);
        if (!buildArena) return;

        if (layout == ArenaLayout.ZombieMap)
        {
            zombieMap = new ZombieMapBuilder(this);
            zombieMap.Build();
        }
        else Build();
    }

    // Startplek voor een speler (alleen bij de ZombieMap). Elke speler krijgt de volgende.
    public bool TakePlayerStart(out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        if (zombieMap == null || nextPlayerStart >= zombieMap.PlayerStarts.Count) return false;
        position = zombieMap.PlayerStarts[nextPlayerStart];
        rotation = zombieMap.PlayerStartRotations[nextPlayerStart];
        nextPlayerStart++;
        return true;
    }

    public List<WeaponData> WeaponPoolForMap() => WeaponPool();

#if UNITY_EDITOR
    // Zoekt de modellen voor de ZombieMap vanzelf in je project (Military Base Pack)
    void OnValidate()
    {
        if (containerModel == null) containerModel = FindPrefab("Container1");
        if (barrelModel == null) barrelModel = FindPrefab("Barrel2");
        if (towerModel == null) towerModel = FindPrefab("Tower1");
        if (lampModel == null) lampModel = FindPrefab("Lamp1");
    }

    [ContextMenu("Modellen opnieuw zoeken")]
    void FindModelsFromMenu()
    {
        containerModel = barrelModel = towerModel = lampModel = null;
        OnValidate();
        UnityEditor.EditorUtility.SetDirty(this);
    }

    static GameObject FindPrefab(string prefabName)
    {
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets(prefabName + " t:Prefab"))
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(path) == prefabName)
                return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        return null;
    }
#endif

    private bool placedStationFromMarker;

    IEnumerator Start()
    {
        if (!buildArena) UseMapMarkers();
        if (buildNavMesh) BakeNavMesh();
        if (buildArena)
        {
            if (zombieMap != null) zombieMap.CreateDoorsAndWindows();
            if (SpelInstellingen.Current != null) SpelInstellingen.Current.ApplyPrices();
            SetupDone = true;
            yield break;
        }

        // Even wachten tot de spelers echt op de looproutekaart staan (ze kunnen net vallen of nog spawnen)
        for (int i = 0; i < 60 && !TryGetStart(out _); i++) yield return null;

        // Smalle doorgangen zoeken voor ramen en deuren
        if ((autoWindows || autoDoors) && TryGetStart(out Vector3 start))
        {
            Bounds area = WalkableArea.PlayAreaBounds(new Bounds(start, new Vector3(60f, 10f, 60f)));
            yield return MapAnalysis.Run(start, area, autoWindows ? windowCount : 0, autoDoors ? doorCount : 0, randomSeed);
            if (MapAnalysis.Ready) CreateWindowsAndDoors();
        }

        if (autoPlaceStations && !placedStationFromMarker) AutoPlaceStations();
        if (SpelInstellingen.Current != null) SpelInstellingen.Current.ApplyPrices();
        SetupDone = true;
    }

    void CreateWindowsAndDoors()
    {
        foreach (MapAnalysis.Passage w in MapAnalysis.Windows) WindowBarricade.Create(w, transform);

        for (int i = 0; i < MapAnalysis.Doors.Count; i++)
        {
            int price = doorPrices != null && doorPrices.Length > 0 ? doorPrices[Mathf.Min(i, doorPrices.Length - 1)] : 1000;
            BuyableDoor.Create(MapAnalysis.Doors[i], price, "Gebied " + (char)('A' + i), transform);
        }
    }

    // Waar een kast het liefst staat
    enum ZonePref { Any, Start, Door }

    // Zelfde volgorde als CreateStations
    List<ZonePref> StationPrefs()
    {
        List<ZonePref> prefs = new List<ZonePref>();
        if (stationMode == StationMode.MysteryBox)
        {
            if (buildWeaponStations) for (int i = 0; i < Mathf.Max(1, mysteryBoxLocations); i++) prefs.Add(i == 0 ? ZonePref.Start : ZonePref.Any);
            if (buildPerkStations) for (int i = 0; i < wunderFizzCount; i++) prefs.Add(i == 0 ? ZonePref.Start : i == 1 ? ZonePref.Door : ZonePref.Any);
            for (int i = 0; i < ammoStationCount; i++) prefs.Add(i == 0 ? ZonePref.Start : ZonePref.Any);
            if (packAPunch) prefs.Add(ZonePref.Door);
        }
        else
        {
            if (buildWeaponStations) for (int i = 0; i < WeaponPool().Count; i++) prefs.Add(i < 2 ? ZonePref.Start : ZonePref.Any);
            if (buildPerkStations)
            {
                int n = System.Enum.GetValues(typeof(PerkType)).Length;
                for (int i = 0; i < n; i++) prefs.Add(i == 0 ? ZonePref.Start : i == 1 ? ZonePref.Door : ZonePref.Any);
            }
        }
        if (requirePower) { prefs.Add(ZonePref.Door); prefs.Add(ZonePref.Door); }   // stroom zit achter een deur
        if (easterEgg)
        {
            prefs.Add(ZonePref.Start);                                   // werkbank
            for (int i = 0; i < Quest.PartsNeeded; i++) prefs.Add(i == 0 ? ZonePref.Any : ZonePref.Door);
        }
        return prefs;
    }

    // Startplek voor het plaatsen van kasten: een speler op de looproutekaart, anders het referentiepunt van de map
    bool TryGetStart(out Vector3 start)
    {
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (p == null) continue;
            if (NavMesh.SamplePosition(p.transform.position, out NavMeshHit ph, 4f, NavMesh.AllAreas))
            {
                start = ph.position;
                return true;
            }
        }
        start = Vector3.zero;
        return false;
    }

    // ---------- Eigen map ----------

    // Zet wapenkasten, perk-kasten en spawnplekken neer op de plekken van de MapMarkers
    void UseMapMarkers()
    {
        if (mapRoot != null && autoAddColliders) AddColliders(mapRoot);

        List<WeaponData> defaultWeapons = WeaponPool();
        int nextWeapon = 0;
        bool box = stationMode == StationMode.MysteryBox;
        List<Vector3> boxSpots = new List<Vector3>();
        List<Quaternion> boxRots = new List<Quaternion>();

        foreach (MapMarker marker in MapMarker.All)
        {
            switch (marker.type)
            {
                case MarkerType.EnemySpawn:
                    GameObject sp = new GameObject("SpawnPoint");
                    sp.transform.SetParent(transform, true);
                    sp.transform.position = marker.transform.position + Vector3.up; // midden van de vijand
                    SpawnPoints.Add(sp.transform);
                    break;

                case MarkerType.Weapon when box:
                    boxSpots.Add(marker.transform.position);
                    boxRots.Add(marker.transform.rotation);
                    placedStationFromMarker = true;
                    break;

                case MarkerType.Perk when box:
                    WunderFizz.Create(Vector3.zero, Quaternion.identity, marker.transform);
                    placedStationFromMarker = true;
                    break;

                case MarkerType.Ammo:
                    AmmoStation.Create(Vector3.zero, Quaternion.identity, marker.transform);
                    placedStationFromMarker = true;
                    break;

                case MarkerType.Weapon:
                    WeaponData weapon = marker.weapon;
                    if (weapon == null && defaultWeapons.Count > 0)
                    {
                        weapon = defaultWeapons[nextWeapon % defaultWeapons.Count];
                        nextWeapon++;
                    }
                    if (weapon != null) WeaponStation.Create(weapon, Vector3.zero, Quaternion.identity, marker.transform);
                    placedStationFromMarker = true;
                    break;

                case MarkerType.Perk:
                    PerkStation.Create(marker.perk, Vector3.zero, Quaternion.identity, marker.transform);
                    placedStationFromMarker = true;
                    break;
            }
        }

        if (boxSpots.Count > 0) MysteryBox.Create(boxSpots, boxRots, WeaponPool());

        if (SpawnPoints.Count == 0)
        {
            Debug.LogWarning("ArenaBuilder: geen vijand-spawnplekken gevonden! Zet MapMarkers met type 'Enemy Spawn' in je map.");
        }
    }

    // ---------- Kasten maken ----------

    List<WeaponData> WeaponPool()
    {
        List<WeaponData> weapons = new List<WeaponData>();
        if (stationWeapons != null && stationWeapons.Length > 0)
        {
            foreach (WeaponData w in stationWeapons) if (w != null) weapons.Add(w);
        }
        else
        {
            foreach (WeaponData w in WeaponData.Defaults()) if (w.price > 0) weapons.Add(w);
        }
        return weapons;
    }

    // Hoeveel plekken er nodig zijn voor alle kasten
    int StationCount()
    {
        if (stationMode == StationMode.MysteryBox)
        {
            return (buildWeaponStations ? Mathf.Max(1, mysteryBoxLocations) : 0)
                   + (buildPerkStations ? wunderFizzCount : 0)
                   + ammoStationCount
                   + (packAPunch ? 1 : 0)
                   + (requirePower ? 2 : 0)
                   + (easterEgg ? Quest.PartsNeeded + 1 : 0);
        }
        return (buildWeaponStations ? WeaponPool().Count : 0)
               + (buildPerkStations ? System.Enum.GetValues(typeof(PerkType)).Length : 0)
               + (requirePower ? 2 : 0)
               + (easterEgg ? Quest.PartsNeeded + 1 : 0);
    }

    // Zet de kasten neer op de gegeven plekken (parent = null: wereld-coördinaten)
    void CreateStations(List<Vector3> spots, List<Quaternion> rots, Transform parent)
    {
        int index = 0;

        if (stationMode == StationMode.MysteryBox)
        {
            if (buildWeaponStations)
            {
                List<Vector3> boxSpots = new List<Vector3>();
                List<Quaternion> boxRots = new List<Quaternion>();
                for (int i = 0; i < Mathf.Max(1, mysteryBoxLocations) && index < spots.Count; i++, index++)
                {
                    boxSpots.Add(parent != null ? parent.TransformPoint(spots[index]) : spots[index]);
                    boxRots.Add(parent != null ? parent.rotation * rots[index] : rots[index]);
                }
                if (boxSpots.Count > 0) MysteryBox.Create(boxSpots, boxRots, WeaponPool());
            }
            if (buildPerkStations)
            {
                for (int i = 0; i < wunderFizzCount && index < spots.Count; i++, index++)
                    WunderFizz.Create(spots[index], rots[index], parent);
            }
            for (int i = 0; i < ammoStationCount && index < spots.Count; i++, index++)
                AmmoStation.Create(spots[index], rots[index], parent);
            if (packAPunch && index < spots.Count)
            {
                PackAPunch.Create(spots[index], rots[index], parent);
                index++;
            }
            CreateLevers(spots, rots, parent, index);
            return;
        }

        // Vaste kasten (zoals eerst): één kast per wapen en per perk
        if (buildWeaponStations)
        {
            foreach (WeaponData w in WeaponPool())
            {
                if (index >= spots.Count) break;
                WeaponStation.Create(w, spots[index], rots[index], parent);
                index++;
            }
        }
        if (buildPerkStations)
        {
            foreach (PerkType perk in System.Enum.GetValues(typeof(PerkType)))
            {
                if (index >= spots.Count) break;
                PerkStation.Create(perk, spots[index], rots[index], parent);
                index++;
            }
        }
        CreateLevers(spots, rots, parent, index);
    }

    void CreateLevers(List<Vector3> spots, List<Quaternion> rots, Transform parent, int index)
    {
        if (requirePower)
        {
            for (int i = 0; i < 2 && index < spots.Count; i++, index++)
                PowerSwitch.Create(spots[index], rots[index], parent);
        }
        if (easterEgg)
        {
            if (index < spots.Count) { QuestBench.Create(spots[index], rots[index], parent); index++; }
            for (int i = 0; i < Quest.PartsNeeded && index < spots.Count; i++, index++)
                QuestPart.Create(spots[index], parent);
        }
    }

    // Zet wapen- en perk-kasten automatisch op goede plekken in een eigen map:
    // op de looproutekaart, bereikbaar vanaf de spelers, niet te dicht op elkaar,
    // met genoeg ruimte ervoor en met de rug naar de dichtstbijzijnde muur.
    void AutoPlaceStations()
    {
        // Startpunt: waar de eerste speler staat
        bool hasStart = TryGetStart(out Vector3 start);
        if (!hasStart && WalkableArea.TryGetReference(out Vector3 refPoint)
            && NavMesh.SamplePosition(refPoint, out NavMeshHit rh, 4f, NavMesh.AllAreas))
        {
            start = rh.position;
            hasStart = true;
        }
        if (!hasStart)
        {
            Debug.LogWarning("ArenaBuilder: kon de kasten niet automatisch plaatsen (speler staat niet op de looproutekaart).");
            return;
        }

        int wanted = StationCount();
        if (wanted == 0) return;

        Bounds area = WalkableArea.PlayAreaBounds(new Bounds(start, new Vector3(60f, 10f, 60f)));
        System.Random rand = new System.Random(randomSeed);
        NavMeshPath path = new NavMeshPath();
        List<Vector3> chosen = new List<Vector3>();
        List<Quaternion> rotations = new List<Quaternion>();

        List<ZonePref> prefs = StationPrefs();
        bool zones = MapAnalysis.Ready;
        bool hasDoors = zones && MapAnalysis.Doors.Count > 0;

        float spacing = stationSpacing;
        for (int round = 0; round < 5 && chosen.Count < wanted; round++)
        {
            for (int attempt = 0; attempt < 600 && chosen.Count < wanted; attempt++)
            {
                Vector3 p = new Vector3(
                    area.min.x + (float)rand.NextDouble() * area.size.x,
                    start.y,
                    area.min.z + (float)rand.NextDouble() * area.size.z);

                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;
                Vector3 spot = hit.position;

                // Bereikbaar vanaf de spelers? (met de kaart-analyse: in welk gebied ligt het?)
                if (zones)
                {
                    int z = MapAnalysis.ZoneOf(spot);
                    if (z < 0 || z >= MapAnalysis.SpawnZoneBase) continue;   // onbereikbaar of achter een raam
                    ZonePref pref = chosen.Count < prefs.Count ? prefs[chosen.Count] : ZonePref.Any;
                    if (pref == ZonePref.Start && z != MapAnalysis.ZoneStart && round < 3) continue;
                    if (pref == ZonePref.Door && hasDoors && z == MapAnalysis.ZoneStart && round < 2) continue;
                    if (NearPassage(spot, 4f)) continue;
                }
                else if (!NavMesh.CalculatePath(start, spot, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;

                // Genoeg ruimte (niet in een smalle doorgang)?
                if (!NavMesh.FindClosestEdge(spot, out NavMeshHit edge, NavMesh.AllAreas)) continue;
                if (edge.distance < (round < 3 ? 1.2f : 0.7f)) continue;

                // Niet te dicht bij andere kasten, spawnplekken of de startplek
                if (Vector3.Distance(spot, start) < 4f) continue;
                bool tooClose = false;
                foreach (Vector3 c in chosen) if (Vector3.Distance(c, spot) < spacing) { tooClose = true; break; }
                foreach (Transform sp in SpawnPoints) if (sp != null && Vector3.Distance(sp.position, spot) < 6f) { tooClose = true; break; }
                if (tooClose) continue;

                // Rug naar de muur, voorkant naar de open ruimte
                Vector3 facing = spot - edge.position;
                facing.y = 0f;
                if (facing.sqrMagnitude < 0.01f) facing = start - spot;
                facing.y = 0f;
                if (facing.sqrMagnitude < 0.01f) facing = Vector3.forward;

                chosen.Add(spot);
                rotations.Add(Quaternion.LookRotation(facing.normalized));
            }
            spacing *= 0.7f; // lukt het niet? Dan iets dichter op elkaar
        }

        CreateStations(chosen, rotations, null);
        int index = chosen.Count;

        if (index < wanted) Debug.LogWarning($"ArenaBuilder: maar {index} van de {wanted} plekken gevonden voor kasten.");
        Debug.Log($"ArenaBuilder: {index} kasten automatisch neergezet. Liever zelf kiezen? Zet MapMarkers met type Weapon of Perk in je map.");
    }

    static bool NearPassage(Vector3 p, float distance)
    {
        foreach (MapAnalysis.Passage w in MapAnalysis.Windows) if (Vector3.Distance(w.center, p) < distance) return true;
        foreach (MapAnalysis.Passage d in MapAnalysis.Doors) if (Vector3.Distance(d.center, p) < distance) return true;
        return false;
    }

    // Geeft modellen zonder collider een MeshCollider, zodat je er niet doorheen loopt
    static void AddColliders(Transform root)
    {
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null || mf.GetComponent<Collider>() != null) continue;
            MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Build()
    {
        rng = new System.Random(randomSeed);
        float half = arenaSize / 2f;
        float t = wallThickness;

        Material floorMat = Gun.MakeColorMaterial(floorColor, false);
        Material wallMat = Gun.MakeColorMaterial(wallColor, false);
        Material crateMat = Gun.MakeColorMaterial(crateColor, false);
        Material pillarMat = Gun.MakeColorMaterial(pillarColor, false);
        Material stripMat = Gun.MakeColorMaterial(stripColor, true);

        // Vloer (bovenkant precies op hoogte 0)
        CreateBlock("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(arenaSize + t * 2f, 0.2f, arenaSize + t * 2f), floorMat, 0f);

        // Muren
        float wy = wallHeight / 2f;
        CreateBlock("Wall North", new Vector3(0f, wy, half + t / 2f), new Vector3(arenaSize + t * 2f, wallHeight, t), wallMat, 0f);
        CreateBlock("Wall South", new Vector3(0f, wy, -half - t / 2f), new Vector3(arenaSize + t * 2f, wallHeight, t), wallMat, 0f);
        CreateBlock("Wall East", new Vector3(half + t / 2f, wy, 0f), new Vector3(t, wallHeight, arenaSize), wallMat, 0f);
        CreateBlock("Wall West", new Vector3(-half - t / 2f, wy, 0f), new Vector3(t, wallHeight, arenaSize), wallMat, 0f);

        // Gloeiende lijnen onder- en bovenaan de muren
        if (lightStrips)
        {
            float inset = half - 0.03f;
            foreach (float y in new[] { 0.2f, wallHeight - 0.05f })
            {
                Strip(new Vector3(0f, y, inset), new Vector3(arenaSize, 0.08f, 0.06f), stripMat);
                Strip(new Vector3(0f, y, -inset), new Vector3(arenaSize, 0.08f, 0.06f), stripMat);
                Strip(new Vector3(inset, y, 0f), new Vector3(0.06f, 0.08f, arenaSize), stripMat);
                Strip(new Vector3(-inset, y, 0f), new Vector3(0.06f, 0.08f, arenaSize), stripMat);
            }
        }

        // Spawnplekken voor vijanden: hoeken en midden van elke muur
        float e = half - 3f;
        Vector3[] spawnPositions =
        {
            new Vector3(-e, 1f, -e), new Vector3(e, 1f, -e), new Vector3(-e, 1f, e), new Vector3(e, 1f, e),
            new Vector3(0f, 1f, e), new Vector3(0f, 1f, -e), new Vector3(e, 1f, 0f), new Vector3(-e, 1f, 0f)
        };
        foreach (Vector3 p in spawnPositions)
        {
            GameObject sp = new GameObject("SpawnPoint");
            sp.transform.SetParent(transform, false);
            sp.transform.localPosition = p;
            SpawnPoints.Add(sp.transform);
        }

        // Wapenkasten en perk-kasten langs de muren
        List<Vector3> avoid = new List<Vector3>(spawnPositions);
        float d = half - 0.8f;
        float o1 = half * 0.45f;
        float o2 = half * 0.2f;
        Vector3[] spots =
        {
            new Vector3(-o1, 0f, d), new Vector3(o1, 0f, -d), new Vector3(d, 0f, o1), new Vector3(-d, 0f, -o1),
            new Vector3(o1, 0f, d), new Vector3(-o1, 0f, -d), new Vector3(d, 0f, -o1), new Vector3(-d, 0f, o1),
            new Vector3(o2, 0f, d), new Vector3(-o2, 0f, -d), new Vector3(d, 0f, -o2), new Vector3(-d, 0f, o2)
        };
        float[] yaw = { 180f, 0f, -90f, 90f, 180f, 0f, -90f, 90f, 180f, 0f, -90f, 90f };
        List<Vector3> stationSpots = new List<Vector3>();
        List<Quaternion> stationRots = new List<Quaternion>();
        int needed = Mathf.Min(StationCount(), spots.Length);
        for (int i = 0; i < needed; i++)
        {
            stationSpots.Add(spots[i]);
            stationRots.Add(Quaternion.Euler(0f, yaw[i], 0f));
            avoid.Add(spots[i]);
        }
        CreateStations(stationSpots, stationRots, transform);

        Vector3[] avoidArr = avoid.ToArray();

        // Kratten
        for (int i = 0; i < crateCount; i++)
        {
            if (!FindFreeSpot(half - 4f, avoidArr, out Vector3 spot)) continue;
            float size = Range(1.2f, 2.4f);
            float height = rng.NextDouble() < 0.3 ? size * 1.6f : size; // soms een hoge stapel
            CreateBlock("Crate", new Vector3(spot.x, height / 2f, spot.z), new Vector3(size, height, size), crateMat, Range(0f, 90f));
        }

        // Pilaren
        for (int i = 0; i < pillarCount; i++)
        {
            if (!FindFreeSpot(half - 6f, avoidArr, out Vector3 spot)) continue;
            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pillar.name = "Pillar";
            pillar.transform.SetParent(transform, false);
            pillar.transform.localPosition = new Vector3(spot.x, wallHeight / 2f, spot.z);
            pillar.transform.localScale = new Vector3(1.4f, wallHeight / 2f, 1.4f);
            pillar.GetComponent<Renderer>().sharedMaterial = pillarMat;

            if (lightStrips)
            {
                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "PillarLight";
                DestroyImmediate(ring.GetComponent<Collider>());
                ring.transform.SetParent(transform, false);
                ring.transform.localPosition = new Vector3(spot.x, wallHeight - 0.4f, spot.z);
                ring.transform.localScale = new Vector3(1.5f, 0.05f, 1.5f);
                ring.GetComponent<Renderer>().sharedMaterial = stripMat;
            }
        }
    }

    bool FindFreeSpot(float limit, Vector3[] avoid, out Vector3 spot)
    {
        for (int attempt = 0; attempt < 30; attempt++)
        {
            Vector3 p = new Vector3(Range(-limit, limit), 0f, Range(-limit, limit));
            if (new Vector2(p.x, p.z).magnitude < safeRadius) continue;

            bool tooClose = false;
            foreach (Vector3 a in avoid)
            {
                if (Vector2.Distance(new Vector2(a.x, a.z), new Vector2(p.x, p.z)) < 4f) { tooClose = true; break; }
            }
            if (tooClose) continue;

            spot = p;
            return true;
        }
        spot = Vector3.zero;
        return false;
    }

    GameObject CreateBlock(string blockName, Vector3 position, Vector3 scale, Material mat, float yRotation)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = blockName;
        block.transform.SetParent(transform, false);
        block.transform.localPosition = position;
        block.transform.localRotation = Quaternion.Euler(0f, yRotation, 0f);
        block.transform.localScale = scale;
        block.GetComponent<Renderer>().sharedMaterial = mat;
        return block;
    }

    // Gloeiende strook zonder botsing (telt niet mee voor de NavMesh)
    void Strip(Vector3 position, Vector3 scale, Material mat)
    {
        GameObject strip = CreateBlock("LightStrip", position, scale, mat, 0f);
        DestroyImmediate(strip.GetComponent<Collider>());
        strip.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    float Range(float min, float max)
    {
        return min + (float)rng.NextDouble() * (max - min);
    }

    void BakeNavMesh()
    {
        // Bij een eigen map: looproutes over de hele map berekenen
        GameObject target = (!buildArena && mapRoot != null) ? mapRoot.gameObject : gameObject;
        bool onlyChildren = buildArena || mapRoot != null;

        NavMeshSurface surface = target.GetComponent<NavMeshSurface>();

        // Heb je de looproutekaart zelf al "gebakken" in de editor? Dan die gebruiken.
        if (surface != null && surface.navMeshData != null)
        {
            Debug.Log("ArenaBuilder: de gebakken looproutekaart (NavMesh) wordt gebruikt.");
            return;
        }

        if (surface == null) surface = target.AddComponent<NavMeshSurface>();
        surface.collectObjects = onlyChildren ? CollectObjects.Children : CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.BuildNavMesh();
    }
}
