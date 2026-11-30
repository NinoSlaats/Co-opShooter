using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Laat vijanden in golven verschijnen. Elke golf heeft meer, snellere en sterkere vijanden.
// Zet dit script op het GameManager-object en sleep je Enemy-prefab in "Enemy Prefab".
// Extra vijandtypes (snel, tank, schutter) zet je in "Extra Enemy Types".
public class WaveSpawner : MonoBehaviour
{
    public static WaveSpawner Instance { get; private set; }

    [System.Serializable]
    public class EnemyType
    {
        public Enemy prefab;
        public int fromWave = 2;     // vanaf welke golf deze vijand meedoet
        public int weight = 1;       // hoe vaak hij gekozen wordt (hoger = vaker)
    }

    [Header("Vijanden")]
    public Enemy enemyPrefab;                  // de standaard vijand
    public int defaultWeight = 3;
    public EnemyType[] extraEnemyTypes;        // optioneel: andere soorten vijanden

    [Header("Spawnplekken")]
    public Transform[] spawnPoints;            // leeg = automatisch van de ArenaBuilder
    public float spawnRadius = 20f;            // zonder spawnplekken: cirkel om het midden
    public Vector3 arenaCenter = Vector3.zero;
    public float minDistanceToPlayer = 12f;    // niet vlak naast een speler verschijnen
    public float maxDistanceToPlayer = 40f;    // en ook niet heel ver weg
    public bool preferOutOfSight = true;       // het liefst ergens waar de spelers niet kijken

    [Header("Golven")]
    public int enemiesFirstWave = 3;
    public int extraEnemiesPerWave = 2;
    public float timeBetweenSpawns = 0.8f;
    public int maxAliveAtOnce = 24;            // nooit meer vijanden tegelijk (de rest komt als er plek is)
    public float timeBetweenWaves = 5f;
    public float speedIncreasePerWave = 0.08f;
    [Range(0.5f, 1f)] public float maxSpeedVsPlayer = 0.92f;  // zombies max 92% van de sprintsnelheid van de speler
    public float healthIncreasePerWave = 0.15f;

    [Header("Soorten vijanden (automatisch)")]
    public bool enemyVariants = true;
    public int runnersFromWave = 3;        // snel maar zwak
    [Range(0f, 1f)] public float runnerChance = 0.2f;
    public int explodersFromWave = 4;      // ontploft als hij dichtbij komt
    [Range(0f, 1f)] public float exploderChance = 0.12f;
    public int tanksFromWave = 6;          // traag maar heel sterk
    [Range(0f, 1f)] public float tankChance = 0.1f;

    [Header("Eindbaas")]
    public int firstBossWave = 8;              // de eerste eindbaas komt in deze golf
    public int bossEveryWaves = 5;             // daarna elke zoveel golven weer een (0 = nooit)
    [Range(0.2f, 2f)] public float bossHealthScale = 0.6f;   // lager = eindbaas sneller dood
    public Enemy bossPrefab;                   // leeg = een grote versie van de standaard vijand
    public float bossHealth = 2000f;
    public float bossScale = 2.5f;

    [Header("Speciale rondes")]
    public int firstSpecialWave = 5;           // eerste speciale ronde
    public int specialEveryWaves = 5;          // daarna elke zoveel golven (niet in een eindbaas-golf)
    public int specialBonusPoints = 500;       // extra punten als je een speciale ronde overleeft

    public int CurrentWave { get; private set; }
    public SpecialRound CurrentSpecial { get; private set; } = SpecialRound.Geen;
    public float NextWaveCountdown { get; private set; }
    public bool WaitingForNextWave { get; private set; }
    public Enemy CurrentBoss { get; private set; }

    private readonly List<Enemy> aliveEnemies = new List<Enemy>();

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        if (enemyPrefab == null)
        {
            Debug.LogError("WaveSpawner: sleep een Enemy-prefab in het vakje 'Enemy Prefab'!");
            enabled = false;
            return;
        }

        StartCoroutine(RunWaves());
    }

    IEnumerator RunWaves()
    {
        // Wachten tot de map klaar is (ramen, deuren en kasten neergezet)
        while (ArenaBuilder.Instance != null && !ArenaBuilder.Instance.SetupDone) yield return null;

        while (true)
        {
            WaitingForNextWave = true;
            NextWaveCountdown = timeBetweenWaves;
            while (NextWaveCountdown > 0f)
            {
                NextWaveCountdown -= Time.deltaTime;
                yield return null;
            }
            WaitingForNextWave = false;

            CurrentWave++;
            SoundManager.Play2D(Sfx.WaveStart, 0.8f);
            int count = enemiesFirstWave + (CurrentWave - 1) * extraEnemiesPerWave;
            count = Mathf.Max(2, Mathf.RoundToInt(count * GameSettings.EnemyCountMul));   // moeilijkheid

            // Speciale ronde?
            CurrentSpecial = PickSpecial(CurrentWave);
            if (CurrentSpecial == SpecialRound.Horde) count = Mathf.RoundToInt(count * 1.8f);
            if (CurrentSpecial != SpecialRound.Geen)
            {
                foreach (PlayerMovement p in PlayerMovement.All) p.ShowMessage(SpecialIntro(CurrentSpecial), 4f);
            }

            // Eindbaas-golf: de baas plus minder gewone vijanden
            if (IsBossWave(CurrentWave))
            {
                SpawnBoss();
                count = Mathf.Max(1, count / 2);
            }
            for (int i = 0; i < count; i++)
            {
                while (CountAlive() >= maxAliveAtOnce) yield return null;
                SpawnEnemy();
                yield return new WaitForSeconds(timeBetweenSpawns);
            }

            while (CountAlive() > 0) yield return null;

            // Speciale ronde overleefd: volle munitie en extra punten
            if (CurrentSpecial != SpecialRound.Geen)
            {
                PowerUps.Activate(PickupType.MaxAmmo);
                if (GameManager.Instance != null) GameManager.Instance.AddPoints(specialBonusPoints);
                foreach (PlayerMovement p in PlayerMovement.All) p.ShowMessage($"{SpecialName(CurrentSpecial)} overleefd! Volle munitie + {specialBonusPoints} punten", 4f);
                CurrentSpecial = SpecialRound.Geen;
            }

            if (GameManager.Instance != null) GameManager.Instance.WaveCleared(CurrentWave);
        }
    }

    void SpawnEnemy()
    {
        Enemy prefab = PickEnemyType();
        Vector3 position = PickSpawn(out WindowBarricade window);

        EnemyKind kind = CurrentSpecial == SpecialRound.Renners ? EnemyKind.Renner : PickKind();
        float scale = kind == EnemyKind.Tank ? 1.35f : kind == EnemyKind.Renner ? 0.85f : 1f;
        Enemy enemy = Instantiate(prefab, position + Vector3.up * (scale - 1f), Quaternion.identity);
        if (enemyVariants) enemy.ApplyKind(kind);
        enemy.window = window;

        int waveIndex = CurrentWave - 1;
        enemy.moveSpeed = Mathf.Min(enemy.moveSpeed * (1f + speedIncreasePerWave * waveIndex) * GameSettings.EnemySpeedMul, MaxEnemySpeed());

        // Levens: groeit per golf, aangepast aan de moeilijkheid (en zwakker in een horde-ronde)
        float special = CurrentSpecial == SpecialRound.Horde ? 0.45f : CurrentSpecial == SpecialRound.Renners ? 0.8f : 1f;
        Health h = enemy.GetComponent<Health>();
        h.SetMaxHealth(h.maxHealth * (1f + healthIncreasePerWave * GameSettings.HealthGrowthMul * waveIndex) * GameSettings.EnemyHealthMul * special);
        ScaleDamage(enemy);

        aliveEnemies.Add(enemy);
    }

    void SpawnBoss()
    {
        Enemy prefab = bossPrefab != null ? bossPrefab : enemyPrefab;
        Vector3 position = PickSpawnPosition();   // de eindbaas past niet door een raam
        position.y += bossScale - 1f; // voeten op de grond (spawnplek ligt 1 boven de grond)

        Enemy boss = Instantiate(prefab, position, Quaternion.identity);
        int waveIndex = CurrentWave - 1;
        // Levens: basis x schaal, groeit maar half zo hard per golf als gewone vijanden; in co-op iets meer
        float players = Mathf.Max(1, PlayerMovement.All.Count);
        float hp = bossHealth * bossHealthScale * (1f + healthIncreasePerWave * 0.5f * waveIndex) * (players > 1 ? 1.4f : 1f);
        hp *= GameSettings.EnemyHealthMul;
        boss.MakeBoss(hp, bossScale);
        ScaleDamage(boss);

        aliveEnemies.Add(boss);
        CurrentBoss = boss;

        foreach (PlayerMovement p in PlayerMovement.All) p.ShowMessage("Een EINDBAAS komt eraan!", 3f);
    }

    Enemy PickEnemyType()
    {
        int total = defaultWeight;
        if (extraEnemyTypes != null)
        {
            foreach (EnemyType t in extraEnemyTypes)
            {
                if (t.prefab != null && CurrentWave >= t.fromWave) total += Mathf.Max(0, t.weight);
            }
        }

        int roll = Random.Range(0, total);
        if (roll < defaultWeight) return enemyPrefab;
        roll -= defaultWeight;

        foreach (EnemyType t in extraEnemyTypes)
        {
            if (t.prefab == null || CurrentWave < t.fromWave) continue;
            if (roll < t.weight) return t.prefab;
            roll -= t.weight;
        }

        return enemyPrefab;
    }

    // Snel mogen ze zijn, maar nooit sneller dan de (langzaamste) speler kan sprinten
    // Snelheidsgrens voor ALLE bewegingen van vijanden (ook springen, opzij duwen en uitwijken).
    // Wordt elke frame bijgewerkt, zodat een sprintende speler altijd sneller is.
    public static float EnemySpeedLimit { get; private set; } = 6.5f;

    void Update()
    {
        EnemySpeedLimit = MaxEnemySpeed();
    }

    float MaxEnemySpeed()
    {
        float slowest = float.MaxValue;
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (p.IsOut) continue;
            slowest = Mathf.Min(slowest, p.sprintSpeed * Mathf.Max(0.1f, p.speedMultiplier));
        }
        if (slowest == float.MaxValue) slowest = 8f;
        return slowest * Mathf.Min(maxSpeedVsPlayer, 0.85f);   // nooit meer dan 85% van jouw sprint
    }

    // Schade van vijanden aanpassen aan de moeilijkheid
    static void ScaleDamage(Enemy e)
    {
        float m = GameSettings.EnemyDamageMul;
        e.attackDamage *= m;
        e.bulletDamage *= m;
        e.explodeDamage *= m;
    }

    // ---------- Speciale rondes ----------

    SpecialRound PickSpecial(int wave)
    {
        if (specialEveryWaves <= 0 || wave < firstSpecialWave || IsBossWave(wave)) return SpecialRound.Geen;
        if ((wave - firstSpecialWave) % specialEveryWaves != 0) return SpecialRound.Geen;
        int r = Random.Range(0, 3);
        return r == 0 ? SpecialRound.Renners : r == 1 ? SpecialRound.Horde : SpecialRound.Goud;
    }

    public static string SpecialName(SpecialRound r)
    {
        switch (r)
        {
            case SpecialRound.Renners: return "RENNERS-RONDE";
            case SpecialRound.Horde: return "HORDE-RONDE";
            case SpecialRound.Goud: return "GOUDEN RONDE";
            default: return "";
        }
    }

    static string SpecialIntro(SpecialRound r)
    {
        switch (r)
        {
            case SpecialRound.Renners: return "RENNERS-RONDE! Alleen snelle zombies (wel zwakker)";
            case SpecialRound.Horde: return "HORDE-RONDE! Heel veel zombies, maar ze gaan snel dood";
            case SpecialRound.Goud: return "GOUDEN RONDE! Elke kill is dubbel zoveel punten waard";
            default: return "";
        }
    }

    bool IsBossWave(int wave)
    {
        if (bossEveryWaves <= 0 || wave < firstBossWave) return false;
        return (wave - firstBossWave) % bossEveryWaves == 0;
    }

    EnemyKind PickKind()
    {
        if (!enemyVariants) return EnemyKind.Normaal;
        float roll = Random.value;
        if (CurrentWave >= tanksFromWave && roll < tankChance) return EnemyKind.Tank;
        roll -= CurrentWave >= tanksFromWave ? tankChance : 0f;
        if (CurrentWave >= explodersFromWave && roll < exploderChance) return EnemyKind.Ontploffer;
        roll -= CurrentWave >= explodersFromWave ? exploderChance : 0f;
        if (CurrentWave >= runnersFromWave && roll < runnerChance) return EnemyKind.Renner;
        return EnemyKind.Normaal;
    }

    // Spawnplek: achter een raam als die er zijn (dan moet de vijand eerst de planken eruit slaan),
    // anders een plek uit PickSpawnPosition.
    public Vector3 PickSpawn(out WindowBarricade window)
    {
        window = WindowBarricade.PickForSpawn();
        if (window != null) return window.RandomSpawnSpot() + Vector3.up;
        return PickSpawnPosition();
    }

    // Kiest een plek voor een nieuwe vijand:
    // op de looproutekaart, verbonden met de spelers, niet te dichtbij en niet te ver weg,
    // en het liefst ergens waar geen speler naar kijkt (achter een gebouw).
    public Vector3 PickSpawnPosition()
    {
        // Spawnplekken van de ArenaBuilder (of van de MapMarkers in je eigen map)
        if ((spawnPoints == null || spawnPoints.Length == 0) && ArenaBuilder.Instance != null && ArenaBuilder.Instance.SpawnPoints.Count > 0)
        {
            spawnPoints = ArenaBuilder.Instance.SpawnPoints.ToArray();
        }

        bool useMarkers = spawnPoints != null && spawnPoints.Length > 0;
        Bounds area = WalkableArea.PlayAreaBounds(new Bounds(arenaCenter, new Vector3(spawnRadius * 2f, 10f, spawnRadius * 2f)));

        Vector3 fallback = Vector3.zero;
        bool hasFallback = false;
        Vector3 visibleOption = Vector3.zero;
        bool hasVisibleOption = false;

        for (int attempt = 0; attempt < 40; attempt++)
        {
            Vector3 p;
            if (useMarkers)
            {
                p = spawnPoints[Random.Range(0, spawnPoints.Length)].position;
            }
            else
            {
                p = new Vector3(Random.Range(area.min.x, area.max.x), area.center.y, Random.Range(area.min.z, area.max.z));
            }

            // Op de looproutekaart en verbonden met de spelers?
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, useMarkers ? 3f : 6f, NavMesh.AllAreas)) continue;
            if (MapAnalysis.IsSpawnZone(hit.position)) continue;   // achter een raam: alleen via PickSpawn
            bool connected = WalkableArea.IsConnected(hit.position, out bool hasNavMesh);
            if (hasNavMesh && !connected) continue;

            Vector3 spot = hit.position + Vector3.up; // midden van de vijand, 1 boven de grond
            if (!hasFallback) { fallback = spot; hasFallback = true; }

            // Afstand tot de dichtstbijzijnde speler
            float nearest = NearestPlayerDistance(spot);
            if (nearest < minDistanceToPlayer) continue;
            if (nearest > maxDistanceToPlayer && !useMarkers) continue;

            if (!preferOutOfSight || !SeenByPlayer(spot)) return spot;

            if (!hasVisibleOption) { visibleOption = spot; hasVisibleOption = true; }
        }

        if (hasVisibleOption) return visibleOption;
        if (hasFallback) return fallback;
        return arenaCenter + Vector3.up;
    }

    float NearestPlayerDistance(Vector3 p)
    {
        float best = float.MaxValue;
        foreach (PlayerMovement player in PlayerMovement.All)
        {
            best = Mathf.Min(best, Vector3.Distance(player.transform.position, p));
        }
        return best;
    }

    // Kan een speler dit punt zien? (in beeld en niet achter een muur)
    public static bool SeenByPlayer(Vector3 p)
    {
        foreach (PlayerMovement player in PlayerMovement.All)
        {
            Camera cam = player.PlayerCamera;
            if (cam == null) continue;

            Vector3 vp = cam.WorldToViewportPoint(p);
            if (vp.z <= 0f || vp.x < -0.1f || vp.x > 1.1f || vp.y < -0.1f || vp.y > 1.1f) continue;

            // Zichtlijn: ramen (onzichtbare muur) en vijanden blokkeren het zicht niet
            Vector3 eye = cam.transform.position;
            Vector3 to = p - eye;
            bool blocked = false;
            foreach (RaycastHit hit in Physics.RaycastAll(eye, to.normalized, to.magnitude, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<Enemy>() != null) continue;
                if (hit.collider.GetComponent<WindowBarricade>() != null) continue;
                if (hit.collider.transform.IsChildOf(player.transform)) continue;
                blocked = true;
                break;
            }
            if (!blocked) return true;
        }
        return false;
    }

    // Zet een vastzittende vijand op een nieuwe, betere plek
    public void Relocate(Enemy enemy)
    {
        WindowBarricade window = null;
        Vector3 spot = enemy.IsBoss ? PickSpawnPosition() : PickSpawn(out window);
        enemy.window = window;
        CharacterController cc = enemy.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        enemy.transform.position = spot + Vector3.up * (enemy.transform.localScale.y - 1f);
        if (cc != null) cc.enabled = true;
    }

    bool FarFromPlayers(Vector3 p)
    {
        foreach (PlayerMovement player in PlayerMovement.All)
        {
            if (Vector3.Distance(player.transform.position, p) < minDistanceToPlayer) return false;
        }
        return true;
    }

    public int CountAlive()
    {
        aliveEnemies.RemoveAll(e => e == null);
        return aliveEnemies.Count;
    }
}

// Speciale rondes (zie WaveSpawner)
public enum SpecialRound { Geen, Renners, Horde, Goud }
