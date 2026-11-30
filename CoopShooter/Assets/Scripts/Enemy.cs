using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Een vijand die naar de dichtstbijzijnde speler loopt (om obstakels heen) en aanvalt.
// Met "Can Shoot" aan houdt hij afstand en schiet hij op je.
//
// Verschillende vijanden maken: kopieer de Enemy-prefab (Ctrl+D) en pas de getallen
// en de kleur aan. Bijvoorbeeld een snelle zwakke, een trage tank, of een schutter.
public enum EnemyKind { Normaal, Renner, Tank, Ontploffer }

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(Health))]
public class Enemy : MonoBehaviour
{
    [Header("Beweging")]
    public float moveSpeed = 3f;
    public float turnSpeed = 8f;
    public float gravity = -20f;

    [Header("Slaan (dichtbij)")]
    public float attackDamage = 10f;
    public float attackRange = 1.8f;
    public float attackCooldown = 1f;

    [Header("Schieten (optioneel)")]
    public bool canShoot = false;
    public float shootRange = 18f;       // vanaf welke afstand hij schiet
    public float keepDistance = 10f;     // hoe ver hij van je af blijft staan
    public float shootCooldown = 1.5f;
    public float bulletDamage = 8f;
    public float bulletSpeed = 25f;
    public float aimSpread = 2f;         // hoe onnauwkeurig (graden)
    public Color bulletColor = new Color(1f, 0.25f, 0.2f);

    [Header("Beloning")]
    public int scoreValue = 10;

    [Header("Buit (pickups)")]
    [Range(0f, 1f)] public float healthDropChance = 0.12f;  // kans op een health-pakketje
    [Range(0f, 1f)] public float ammoDropChance = 0.2f;     // kans op een munitiekist
    [Range(0f, 1f)] public float powerUpDropChance = 0.04f; // kans op een power-up

    [Header("Uiterlijk")]
    public Color bodyColor = new Color(0.35f, 0.75f, 0.35f);
    public Color eyeColor = new Color(1f, 0.2f, 0.1f);
    public bool buildFace = true;        // gloeiende ogen en wenkbrauw

    [Header("3D-model (optioneel)")]
    public GameObject modelPrefab;                         // leeg = capsule met ogen
    public Vector3 modelOffset = new Vector3(0f, -1f, 0f); // -1 = voeten op de grond
    public Vector3 modelRotation = Vector3.zero;
    public float modelScale = 1f;
    public bool tintModel = false;                         // model in Body Color kleuren
    public bool autoHitbox = true;                         // raakvlak automatisch aan het model aanpassen
    public float hitboxPadding = 1.15f;                    // iets ruimer = makkelijker raken

    [Header("Animaties (worden automatisch gezocht in het 3D-model)")]
    public AnimationClip idleClip;
    public AnimationClip walkClip;
    public AnimationClip attackClip;
    public AnimationClip jumpClip;
    public AnimationClip deathClip;                        // leeg = hij valt gewoon om
    public float walkAnimSpeed = 1f;                       // loopanimatie sneller/langzamer

    private EnemyAnimator anim;

    [Header("Springen en klimmen")]
    public bool canJump = true;
    public float maxJumpHeight = 2.8f;   // hoe hoog hij ergens op kan springen (meter)
    public float jumpCooldown = 1.2f;

    [Header("Navigatie")]
    public float maxCollisionHeight = 2.2f;   // grote modellen (draak, eindbaas) passen zo nog door ramen en deuren
    public float relocateAfter = 8f;     // komt hij zo lang niet dichterbij en ziet niemand hem? Dan opnieuw neerzetten
    public float separationRadius = 1.3f;   // afstand die vijanden van elkaar houden
    public float separationStrength = 2f;
    public bool showPathInScene = true;     // route tekenen als je de vijand selecteert (Scene-venster)

    public bool IsBoss { get; private set; }
    public float BodyRadius { get; private set; } = 0.4f;   // hoe breed het model is (voor afstand houden)
    public EnemyKind Kind { get; private set; } = EnemyKind.Normaal;

    // Het raam waar hij achter gespawnd is: eerst de planken eruit slaan
    [HideInInspector] public WindowBarricade window;

    [Header("Ontploffer")]
    public float explodeRadius = 3.5f;
    public float explodeDamage = 45f;
    private float fuseUntil = -1f;
    private Light kindLight;

    // Alle levende vijanden (voor afstand houden)
    public static readonly List<Enemy> AllEnemies = new List<Enemy>();

    private Renderer bodyRenderer;
    private Transform modelObject;   // het 3D-model (wordt bij doodgaan een lijk)
    private float spawnScale = 1f;   // schaal toen het model werd gemeten
    private CharacterController controller;
    private Health health;
    private Health target;
    private PlayerMovement targetPlayer;
    private float verticalVelocity;
    private float nextAttackTime;
    private float nextShotTime;
    private float nextTargetSearch;

    // Route om obstakels heen
    private NavMeshPath path;
    private Vector3[] corners;
    private int cornerIndex;
    private float nextPathTime;
    private bool pathPartial;            // de speler is (nog) niet helemaal bereikbaar

    // Springen
    private bool jumping;
    private bool leftGround;
    private Vector3 jumpDir;
    private float jumpStartTime;
    private float nextJumpTime;

    // Vastzitten
    private Vector3 lastProgressPos;
    private float progressTimer;
    private float stuckTime;
    private Vector3 detourDir;
    private float detourUntil;
    private int stuckCount;              // hoe vaak achter elkaar vastgezeten
    private float bestDistance = float.MaxValue;   // dichtstbijzijnde afstand tot de speler tot nu toe
    private float lastProgressTime;                // wanneer hij voor het laatst dichterbij kwam
    private float lastStuckTime;
    private float lastDetourSide = 1f;

    void OnEnable() { AllEnemies.Add(this); }
    void OnDisable() { AllEnemies.Remove(this); }

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        spawnScale = Mathf.Max(0.01f, transform.localScale.x);
        // Iets smaller botsen dan de looproutekaart breed is, zodat ze niet aan hoekjes blijven haken
        controller.radius = Mathf.Min(controller.radius, 0.4f);
        LimitCollisionHeight();
        health = GetComponent<Health>();
        health.onDeath.AddListener(OnDied);
        path = new NavMeshPath();
        nextShotTime = Time.time + Random.Range(0.5f, shootCooldown + 0.5f);
        lastProgressPos = transform.position;

        Renderer r = GetComponent<Renderer>();
        if (r == null) r = GetComponentInChildren<Renderer>();
        bodyRenderer = r;

        if (modelPrefab != null)
        {
            if (r != null) r.enabled = false; // capsule verbergen, het model neemt het over

            GameObject model = Instantiate(modelPrefab, transform);
            modelObject = model.transform;
            model.transform.localPosition = modelOffset;
            model.transform.localRotation = Quaternion.Euler(modelRotation);
            model.transform.localScale = Vector3.one * modelScale;
            Gun.StripPhysics(model);

            foreach (Animator anim in model.GetComponentsInChildren<Animator>()) anim.applyRootMotion = false;
            foreach (Renderer mr in model.GetComponentsInChildren<Renderer>())
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (tintModel) mr.material.color = bodyColor;
            }

            // Het hele model laten oplichten bij een treffer
            health.SetFlashRenderers(model.GetComponentsInChildren<Renderer>());

            if (autoHitbox) CreateHitbox(model);

            // Animaties
            if (idleClip != null || walkClip != null)
            {
                Animator animator = model.GetComponentInChildren<Animator>();
                if (animator == null) animator = model.AddComponent<Animator>();
                anim = gameObject.AddComponent<EnemyAnimator>();
                anim.Init(animator, idleClip, walkClip, attackClip, jumpClip, walkAnimSpeed);
            }
        }
        else
        {
            if (r != null) r.material.color = bodyColor;
            if (buildFace) BuildFace();
        }
    }

    void Start()
    {
        foreach (WindowBarricade w in WindowBarricade.AllWindows) IgnoreWindow(w);
    }

    // Vijanden lopen door de onzichtbare muur van een raam (de planken houden ze tegen, niet de muur)
    public void IgnoreWindow(WindowBarricade w)
    {
        if (w != null && w.Blocker != null && controller != null) Physics.IgnoreCollision(controller, w.Blocker);
    }

    // Grommen als er een speler in de buurt is (niet allemaal tegelijk)
    private float nextGroan;
    private static float lastGroanTime;

    void Groan()
    {
        if (Time.time < nextGroan) return;
        nextGroan = Time.time + Random.Range(4f, 9f);
        if (Time.time - lastGroanTime < 0.8f || NearestPlayerDistance() > 18f) return;
        lastGroanTime = Time.time;
        float pitch = Kind == EnemyKind.Tank || IsBoss ? 0.7f : Kind == EnemyKind.Renner ? 1.25f : 1f;
        SoundManager.Play(Sfx.ZombieGroan, transform.position, 0.55f, 0.15f, pitch);
    }

    void Update()
    {
        if (health.IsDead) return;
        float dt = Time.deltaTime;
        Groan();

        // Ontploffer: lont brandt, straks boem
        if (fuseUntil > 0f)
        {
            if (kindLight != null) kindLight.intensity = Mathf.Repeat(Time.time * 12f, 1f) > 0.5f ? 6f : 0.5f;
            if (Time.time >= fuseUntil) SelfDestruct();
            ApplyGravityOnly(dt);
            return;
        }
        if (kindLight != null) kindLight.intensity = 1.5f + Mathf.Sin(Time.time * 6f) * 0.8f;

        // Eerst door het raam: planken eruit slaan
        if (window != null)
        {
            if (window.Planks <= 0) { window = null; nextPathTime = 0f; }
            else { UpdateAtWindow(dt); return; }
        }

        if (Time.time >= nextTargetSearch)
        {
            target = FindClosestPlayer(out targetPlayer);
            nextTargetSearch = Time.time + 0.5f;
        }

        bool grounded = controller.isGrounded;
        bool wantMove = false;
        Vector3 move = Vector3.zero;

        if (target != null && !target.IsDead)
        {
            Vector3 targetPos = target.transform.position;
            Vector3 toTarget = targetPos - transform.position;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            float heightDiff = FeetY(target) - FeetY(this);   // positief = speler staat hoger

            // Staat de speler op een onbereikbare plek? Dan worden schutters agressiever.
            bool targetCamping = targetPlayer != null && targetPlayer.Camp != null && targetPlayer.Camp.IsUnreachable;

            bool canSee = canShoot && distance <= shootRange * (targetCamping ? 1.6f : 1f) && HasLineOfSight(target);

            // Nooit IN de speler lopen: minimaal zo ver weg blijven (breed model = verder weg)
            float bodyRadius = BodyRadius * (transform.localScale.x / Mathf.Max(0.01f, spawnScale));
            // De eindbaas is groot, maar moet echt dichtbij komen om te slaan (zijn botsvorm telt, niet zijn model)
            if (IsBoss) bodyRadius = controller.radius * transform.localScale.x;
            float minDistance = Mathf.Max(0.9f, bodyRadius + 0.55f);
            float meleeRange = IsBoss ? minDistance + 0.35f : Mathf.Max(attackRange, minDistance + 0.5f);
            float stopDistance = canSee ? keepDistance : Mathf.Max(meleeRange * 0.85f, minDistance + 0.1f);
            Vector3 lookDir = toTarget;

            if (jumping)
            {
                move = jumpDir * moveSpeed * 1.1f;
                lookDir = jumpDir;
            }
            else if (canJump && grounded && Time.time >= nextJumpTime
                     && heightDiff > 1f && heightDiff <= maxJumpHeight && distance < 3.5f)
            {
                // Speler staat vlakbij ergens bovenop: erachteraan springen
                StartJump(toTarget, heightDiff);
                move = jumpDir * moveSpeed;
            }
            else if (distance < minDistance && grounded)
            {
                // Te dichtbij: een stapje terug
                move = -toTarget.normalized * moveSpeed * 0.5f;
            }
            else if (distance > stopDistance)
            {
                Vector3 dir = GetMoveDirection(targetPos);
                if (dir.sqrMagnitude > 0.001f)
                {
                    // Niet voorbij het stoppunt schieten (snelle vijanden)
                    float maxSpeed = Mathf.Max(0.5f, (distance - stopDistance) / Mathf.Max(dt, 0.001f));
                    move = dir * Mathf.Min(moveSpeed, maxSpeed);
                    wantMove = true;
                    if (!canSee) lookDir = dir;
                }
                else if (grounded && pathPartial)
                {
                    // Geen route om het obstakel heen: richting de speler draaien en eroverheen springen
                    if (canJump && Time.time >= nextJumpTime && LowObstacleAhead(toTarget, out float wallHeight))
                    {
                        StartJump(toTarget, wallHeight);
                        move = jumpDir * moveSpeed;
                    }
                    else if (!LowObstacleAhead(toTarget, out _))
                    {
                        // Niets in de weg: gewoon rechtstreeks naar de speler lopen
                        Vector3 straight = toTarget.normalized;
                        move = straight * moveSpeed;
                        wantMove = true;
                    }
                }
            }

            if (lookDir.sqrMagnitude > 0.0001f)
            {
                Quaternion look = Quaternion.LookRotation(lookDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, turnSpeed * dt);
            }

            // Slaan als hij dichtbij is (en niet te ver onder of boven de speler staat)
            float reach = 1.2f + controller.height * transform.localScale.y * 0.5f;
            if (Kind == EnemyKind.Ontploffer && distance <= meleeRange + 0.4f && Mathf.Abs(heightDiff) < reach)
            {
                // Ontploffer slaat niet, maar steekt zijn lont aan
                fuseUntil = Time.time + 0.7f;
                SoundManager.Play(Sfx.Empty, transform.position, 1f, 0f, 1.6f);
            }
            else if (distance <= meleeRange && Mathf.Abs(heightDiff) < reach && Time.time >= nextAttackTime)
            {
                target.TakeDamage(attackDamage);
                if (targetPlayer != null) targetPlayer.RegisterMeleeHit();
                if (anim != null) anim.TriggerAttack();
                nextAttackTime = Time.time + attackCooldown;
            }

            // Schieten als hij je kan zien
            if (canSee && Time.time >= nextShotTime)
            {
                Shoot(target);
                if (anim != null) anim.TriggerAttack();
                if (targetCamping) nextShotTime = Time.time + shootCooldown * 0.6f;
            }
        }

        // Vangnet: komt hij al een tijd niet dichter bij de speler? Dan op een betere plek neerzetten
        CheckProgress();

        // Afstand houden van andere vijanden (geen klonten)
        move += Separation() * separationStrength;

        // Vastzitten herkennen
        CheckStuck(wantMove && grounded && !jumping, move, dt);

        // Zwaartekracht
        if (grounded && verticalVelocity < 0) verticalVelocity = -2f;
        verticalVelocity += gravity * dt;

        controller.Move((LimitSpeed(move) + Vector3.up * verticalVelocity) * dt);

        // Animatie laten weten hoe hard hij loopt
        if (anim != null)
        {
            Vector3 flat = controller.velocity;
            flat.y = 0f;
            anim.SetMovement(flat.magnitude / Mathf.Max(0.1f, moveSpeed), jumping);
        }

        // Sprong klaar?
        if (jumping)
        {
            if (!controller.isGrounded) leftGround = true;
            if ((leftGround && controller.isGrounded) || Time.time - jumpStartTime > 2f)
            {
                jumping = false;
                nextPathTime = 0f; // na het landen meteen een nieuwe route zoeken
            }
        }
    }

    // Botsvorm niet hoger dan maxCollisionHeight (voeten blijven op dezelfde plek).
    // Het model zelf blijft even groot; kogels gebruiken de aparte Hitbox.
    void LimitCollisionHeight()
    {
        float scale = Mathf.Max(0.01f, transform.lossyScale.y);
        float worldHeight = controller.height * scale;
        if (worldHeight <= maxCollisionHeight) return;

        float bottom = controller.center.y - controller.height * 0.5f;
        float newHeight = Mathf.Max(maxCollisionHeight / scale, controller.radius * 2f + 0.01f);
        controller.height = newHeight;
        controller.center = new Vector3(controller.center.x, bottom + newHeight * 0.5f, controller.center.z);
    }

    // Nooit sneller dan de speler kan sprinten (alle bewegingen bij elkaar opgeteld)
    static Vector3 LimitSpeed(Vector3 move)
    {
        Vector3 flat = new Vector3(move.x, 0f, move.z);
        float limit = WaveSpawner.EnemySpeedLimit;
        if (limit > 0f && flat.magnitude > limit) flat = flat.normalized * limit;
        return new Vector3(flat.x, move.y, flat.z);
    }

    // ---------- Raam ----------

    void UpdateAtWindow(float dt)
    {
        Vector3 stand = window.OutsidePoint;
        Vector3 to = stand - transform.position;
        to.y = 0f;
        float d = to.magnitude;
        Vector3 move = Vector3.zero;
        Vector3 look = window.InsideDir;

        if (d > 0.6f)
        {
            Vector3 dir = GetMoveDirection(stand + Vector3.up);
            move = dir * moveSpeed;
            if (dir.sqrMagnitude > 0.001f) look = dir;
        }
        if (d < 1.8f && Time.time >= nextAttackTime)
        {
            window.RemovePlank(transform.position);
            if (anim != null) anim.TriggerAttack();
            nextAttackTime = Time.time + attackCooldown * 1.4f;
        }

        Quaternion rot = Quaternion.LookRotation(new Vector3(look.x, 0f, look.z).normalized + Vector3.forward * 0.0001f);
        transform.rotation = Quaternion.Slerp(transform.rotation, rot, turnSpeed * dt);

        move += Separation() * separationStrength;
        if (controller.isGrounded && verticalVelocity < 0) verticalVelocity = -2f;
        verticalVelocity += gravity * dt;
        controller.Move((LimitSpeed(move) + Vector3.up * verticalVelocity) * dt);

        if (anim != null)
        {
            Vector3 flat = controller.velocity;
            flat.y = 0f;
            anim.SetMovement(flat.magnitude / Mathf.Max(0.1f, moveSpeed), false);
        }

        // Hij wacht bij het raam; dat is geen vastzitten
        lastProgressTime = Time.time;
        bestDistance = float.MaxValue;
    }

    void ApplyGravityOnly(float dt)
    {
        if (controller.isGrounded && verticalVelocity < 0) verticalVelocity = -2f;
        verticalVelocity += gravity * dt;
        controller.Move(Vector3.up * verticalVelocity * dt);
        if (anim != null) anim.SetMovement(0f, false);
    }

    // ---------- Soorten ----------

    // Maakt van deze vijand een renner, tank of ontploffer (wordt aangeroepen door de WaveSpawner)
    public void ApplyKind(EnemyKind kind)
    {
        Kind = kind;
        if (kind == EnemyKind.Normaal) return;

        float healthFactor = 1f, scale = 1f;
        Color tint = Color.white;
        switch (kind)
        {
            case EnemyKind.Renner:
                moveSpeed *= 1.6f; healthFactor = 0.6f; attackDamage *= 0.7f; scale = 0.85f;
                tint = new Color(1f, 0.95f, 0.45f); scoreValue = Mathf.RoundToInt(scoreValue * 1.2f);
                name = "Renner";
                break;
            case EnemyKind.Tank:
                moveSpeed *= 0.6f; healthFactor = 3.5f; attackDamage *= 2f; scale = 1.35f;
                tint = new Color(0.55f, 0.5f, 0.65f); scoreValue *= 3; canJump = false;
                powerUpDropChance *= 3f;
                name = "Tank";
                break;
            case EnemyKind.Ontploffer:
                moveSpeed *= 1.25f; healthFactor = 0.7f; scale = 0.95f;
                tint = new Color(1f, 0.55f, 0.25f); scoreValue = Mathf.RoundToInt(scoreValue * 1.5f);
                name = "Ontploffer";
                GameObject l = new GameObject("Gloed");
                l.transform.SetParent(transform, false);
                l.transform.localPosition = Vector3.up * 0.3f;
                kindLight = l.AddComponent<Light>();
                kindLight.type = LightType.Point;
                kindLight.color = new Color(1f, 0.5f, 0.15f);
                kindLight.range = 4f;
                kindLight.shadows = LightShadows.None;
                break;
        }

        health.SetMaxHealth(health.maxHealth * healthFactor);
        transform.localScale = Vector3.one * scale;
        LimitCollisionHeight();
        bodyColor = new Color(bodyColor.r * tint.r, bodyColor.g * tint.g, bodyColor.b * tint.b);
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r.name == "Face" || r is ParticleSystemRenderer) continue;
            if (!r.material.HasProperty("_BaseColor") && !r.material.HasProperty("_Color")) continue;
            r.material.color = r.material.color * tint;
        }
    }

    // De ontploffer gaat zelf af: schade aan spelers en vijanden in de buurt, geen punten
    // Het model blijft als lijk liggen: omvallen (of sterf-animatie) en dan wegzakken
    void LeaveCorpse()
    {
        Vector3 away = transform.position - (health.LastAttacker != null ? health.LastAttacker.transform.position : transform.position - transform.forward);
        float scale = transform.localScale.y;
        health.StopFlash();   // niet rood blijven

        if (modelObject != null)
        {
            if (anim != null) anim.enabled = false;   // eigen animaties stoppen
            Corpse.Create(modelObject, deathClip, away, scale);
            return;
        }

        // Geen model: een kopie van de capsule met ogen laten omvallen
        if (bodyRenderer == null) return;
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        Destroy(body.GetComponent<Collider>());
        body.transform.SetPositionAndRotation(transform.position, transform.rotation);
        body.transform.localScale = transform.localScale;
        body.GetComponent<Renderer>().sharedMaterial = Gun.MakeColorMaterial(bodyColor * 0.7f, false);
        foreach (Transform child in new List<Transform>(GetComponentsInChildren<Transform>()))
        {
            if (child.name == "Face") child.SetParent(body.transform, true);
        }
        Corpse.Create(body.transform, null, away, scale);
    }

    void SelfDestruct()
    {
        Explode(true);
        Destroy(gameObject);
    }

    void Explode(bool hurtPlayers)
    {
        Vector3 c = transform.position;
        Grenade.ExplosionFX(c, explodeRadius);

        if (hurtPlayers)
        {
            foreach (PlayerMovement p in PlayerMovement.All)
            {
                if (p.IsDown) continue;
                float d = Vector3.Distance(p.transform.position, c);
                if (d > explodeRadius) continue;
                p.Health.TakeDamage(explodeDamage * (1f - d / explodeRadius * 0.6f));
                p.RegisterMeleeHit();
            }
        }

        foreach (Enemy other in new List<Enemy>(AllEnemies))
        {
            if (other == null || other == this) continue;
            float d = Vector3.Distance(other.transform.position, c);
            if (d > explodeRadius) continue;
            Health h = other.GetComponent<Health>();
            if (h != null && !h.IsDead) h.TakeDamage(explodeDamage * 2f * (1f - d / explodeRadius * 0.6f), health.LastAttacker, false);
        }
    }

    private float lastSeenTime;
    private float nextSeenCheck;

    float NearestPlayerDistance()
    {
        float best = float.MaxValue;
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (!p.IsOut) best = Mathf.Min(best, Vector3.Distance(p.transform.position, transform.position));
        }
        return best;
    }

    void CheckProgress()
    {
        if (lastProgressTime == 0f) lastProgressTime = Time.time;
        if (target == null || target.IsDead || IsBoss)
        {
            lastProgressTime = Time.time;
            return;
        }

        float d = Vector3.Distance(transform.position, target.transform.position);

        // Dichtbij genoeg (aan het vechten of schieten)? Dan is alles goed
        float closeEnough = canShoot ? shootRange : attackRange + 2f;
        if (d <= closeEnough || d < bestDistance - 1f)
        {
            bestDistance = Mathf.Min(bestDistance, d);
            lastProgressTime = Time.time;
            return;
        }

        // Is hij de laatste tijd door iemand gezien? Dan nooit verplaatsen (anders verdwijnt hij voor je neus)
        if (Time.time >= nextSeenCheck)
        {
            nextSeenCheck = Time.time + 0.3f;
            if (WaveSpawner.SeenByPlayer(transform.position + Vector3.up * 0.5f) || NearestPlayerDistance() < 20f)
                lastSeenTime = Time.time;
        }

        if (Time.time - lastProgressTime > relocateAfter && Time.time - lastSeenTime > 5f && WaveSpawner.Instance != null)
        {
            WaveSpawner.Instance.Relocate(this);
            bestDistance = float.MaxValue;
            lastProgressTime = Time.time;
            stuckCount = 0;
            corners = null;
            nextPathTime = 0f;
            verticalVelocity = 0f;
        }
    }

    // ---------- Springen ----------

    void StartJump(Vector3 direction, float height)
    {
        direction.y = 0f;
        jumpDir = direction.sqrMagnitude > 0.001f ? direction.normalized : transform.forward;
        verticalVelocity = Mathf.Sqrt(2f * -gravity * (Mathf.Min(height, maxJumpHeight) + 0.5f));
        jumping = true;
        leftGround = false;
        jumpStartTime = Time.time;
        nextJumpTime = Time.time + jumpCooldown;
    }

    // Kijkt hoe hoog het obstakel voor de vijand is. Geeft false als er niets is of als het te hoog is.
    bool LowObstacleAhead(Vector3 direction, out float height)
    {
        height = 0f;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f) return false;
        direction.Normalize();

        float feet = FeetY(this);
        float radius = controller.radius * transform.localScale.x;
        float highest = 0f;

        // Op een paar afstanden voor de vijand kijken hoe hoog het is
        float[] distances = { 0.4f, 0.7f, 1.0f, 1.4f, 1.9f };
        foreach (float extra in distances)
        {
            Vector3 probe = transform.position + direction * (radius + extra);
            Vector3 top = new Vector3(probe.x, feet + maxJumpHeight + 0.5f, probe.z);

            // Zit het bovenste punt in een muur? Dan is het obstakel te hoog.
            if (Physics.CheckSphere(top, 0.2f, ~0, QueryTriggerInteraction.Ignore)) return false;

            if (Physics.Raycast(top, Vector3.down, out RaycastHit hit, maxJumpHeight + 1f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<Enemy>() != null) continue;
                if (hit.collider.GetComponentInParent<PlayerMovement>() != null) continue;
                highest = Mathf.Max(highest, hit.point.y - feet);
            }
        }

        height = highest;
        return height > controller.stepOffset + 0.1f && height <= maxJumpHeight;
    }

    // ---------- Vastzitten ----------

    void CheckStuck(bool trying, Vector3 move, float dt)
    {
        if (!trying)
        {
            progressTimer = 0f;
            stuckTime = 0f;
            lastProgressPos = transform.position;
            return;
        }

        progressTimer += dt;
        if (progressTimer < 0.4f) return;

        Vector3 moved = transform.position - lastProgressPos;
        moved.y = 0f;
        bool barelyMoved = moved.magnitude < moveSpeed * progressTimer * 0.3f;

        stuckTime = barelyMoved ? stuckTime + progressTimer : 0f;
        progressTimer = 0f;
        lastProgressPos = transform.position;

        if (stuckTime >= 0.4f)
        {
            stuckTime = 0f;
            HandleStuck(move);
        }
    }

    void HandleStuck(Vector3 move)
    {
        Vector3 forward = move;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = transform.forward;
        forward.Normalize();

        // Hoe vaak zit hij al achter elkaar vast?
        if (Time.time - lastStuckTime > 4f) stuckCount = 0;
        stuckCount++;
        lastStuckTime = Time.time;

        // 1. Laag obstakel? Eroverheen springen
        if (canJump && Time.time >= nextJumpTime && LowObstacleAhead(forward, out float h))
        {
            StartJump(forward, h);
            return;
        }

        // 2. Zit hij heel vaak vast? Dan even terug naar de looproute zetten
        if (stuckCount >= 5)
        {
            stuckCount = 0;
            UnstickToRoute();
            return;
        }

        // 3. Al een paar keer vast: een klein sprongetje kan helpen (randjes, hobbels)
        if (stuckCount >= 3 && canJump && Time.time >= nextJumpTime)
        {
            StartJump(forward, 0.6f);
            return;
        }

        // 4. Opzij lopen: eerst naar de kant met de meeste ruimte, daarna steeds de andere kant
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float side;
        if (stuckCount == 1) side = FreeDistance(right) >= FreeDistance(-right) ? 1f : -1f;
        else side = -lastDetourSide;
        lastDetourSide = side;

        detourDir = (right * side - forward * 0.3f).normalized;
        detourUntil = Time.time + 0.5f + 0.35f * stuckCount; // elke keer iets langer uitwijken
        nextPathTime = 0f; // na het uitwijken een nieuwe route
    }

    // Zet de vijand terug op de looproute (het vorige punt van zijn route, of het dichtstbijzijnde punt)
    void UnstickToRoute()
    {
        Vector3 target;
        if (corners != null && cornerIndex > 0 && cornerIndex - 1 < corners.Length) target = corners[cornerIndex - 1];
        else if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas)) target = hit.position;
        else return;

        float centerHeight = transform.position.y - FeetY(this);
        controller.enabled = false;
        transform.position = target + Vector3.up * (centerHeight + 0.05f);
        controller.enabled = true;
        verticalVelocity = 0f;
        nextPathTime = 0f;
    }

    float FreeDistance(Vector3 direction)
    {
        Vector3 origin = transform.position + Vector3.up * 0.2f;
        if (Physics.Raycast(origin, direction, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore)) return hit.distance;
        return 3f;
    }

    Vector3 Separation()
    {
        Vector3 push = Vector3.zero;
        float myRadius = separationRadius * transform.localScale.x;

        foreach (Enemy other in AllEnemies)
        {
            if (other == this) continue;
            Vector3 d = transform.position - other.transform.position;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist > 0.01f && dist < myRadius) push += d / dist * (1f - dist / myRadius);
        }

        return push;
    }

    // ---------- Route zoeken ----------

    Vector3 GetMoveDirection(Vector3 targetPos)
    {
        // Even opzij aan het lopen (na vastzitten)
        if (Time.time < detourUntil) return detourDir;

        if (Time.time >= nextPathTime)
        {
            nextPathTime = Time.time + 0.3f;
            UpdatePath(targetPos);
        }

        if (corners != null)
        {
            while (cornerIndex < corners.Length)
            {
                Vector3 to = corners[cornerIndex] - transform.position;
                to.y = 0f;
                float d = to.magnitude;

                if (d < 0.5f)
                {
                    cornerIndex++;
                    continue;
                }

                // Bocht afsnijden als de volgende hoek al vrij bereikbaar is
                if (d < 1.5f && cornerIndex + 1 < corners.Length && ClearPathTo(corners[cornerIndex + 1]))
                {
                    cornerIndex++;
                    continue;
                }

                return to / d;
            }

            // Einde van de route, maar de speler is niet helemaal bereikbaar: hier wachten
            if (pathPartial) return Vector3.zero;
        }

        // Geen route gevonden (of geen NavMesh): gewoon rechtdoor
        Vector3 direct = targetPos - transform.position;
        direct.y = 0f;
        return direct.normalized;
    }

    void UpdatePath(Vector3 targetPos)
    {
        corners = null;
        pathPartial = false;

        if (NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, 2.5f, NavMesh.AllAreas)
            && NavMesh.SamplePosition(targetPos, out NavMeshHit endHit, 4f, NavMesh.AllAreas)
            && NavMesh.CalculatePath(startHit.position, endHit.position, NavMesh.AllAreas, path)
            && path.status != NavMeshPathStatus.PathInvalid
            && path.corners.Length > 1)
        {
            corners = path.corners;
            cornerIndex = 1;
            pathPartial = path.status == NavMeshPathStatus.PathPartial;
        }
    }

    // Kan de vijand rechtstreeks naar dit punt lopen zonder ergens tegenaan te botsen?
    bool ClearPathTo(Vector3 point)
    {
        Vector3 origin = transform.position;
        Vector3 to = point - origin;
        to.y = 0f;
        float dist = to.magnitude;
        if (dist < 0.01f) return true;

        float radius = controller.radius * transform.localScale.x * 0.8f;
        RaycastHit[] hits = Physics.SphereCastAll(origin, radius, to / dist, dist, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit h in hits)
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponentInParent<Enemy>() != null) continue;
            if (h.collider.GetComponentInParent<PlayerMovement>() != null) continue;
            return false;
        }
        return true;
    }

    static float FeetY(Component c)
    {
        CharacterController cc = c.GetComponent<CharacterController>();
        return cc != null ? cc.bounds.min.y : c.transform.position.y - 1f;
    }

    // Route tekenen in het Scene-venster als je de vijand selecteert (handig om te testen)
    void OnDrawGizmosSelected()
    {
        if (!showPathInScene || corners == null) return;
        Gizmos.color = pathPartial ? new Color(1f, 0.5f, 0.1f) : Color.yellow;
        for (int i = 0; i < corners.Length - 1; i++)
        {
            Gizmos.DrawLine(corners[i] + Vector3.up * 0.2f, corners[i + 1] + Vector3.up * 0.2f);
            Gizmos.DrawWireSphere(corners[i + 1] + Vector3.up * 0.2f, 0.15f);
        }
    }

    // ---------- Schieten ----------

    bool HasLineOfSight(Health t)
    {
        Vector3 eye = transform.position + Vector3.up * 0.5f;
        Vector3 aim = t.transform.position + Vector3.up * 0.5f;

        if (Physics.Linecast(eye, aim, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
        {
            return hit.collider.GetComponentInParent<Health>() == t;
        }
        return true;
    }

    void Shoot(Health t)
    {
        nextShotTime = Time.time + shootCooldown;

        Vector3 eye = transform.position + Vector3.up * 0.5f;
        Vector3 aim = t.transform.position + Vector3.up * 0.4f;
        Vector3 dir = (aim - eye).normalized;
        dir = Quaternion.Euler(Random.Range(-aimSpread, aimSpread), Random.Range(-aimSpread, aimSpread), 0f) * dir;

        Bullet.Spawn(eye + dir * 0.7f, dir, bulletSpeed, bulletDamage, 4f,
                     transform, true, bulletColor, new Color(1f, 0.4f, 0.3f), ~0);
        SoundManager.Play(Sfx.EnemyShoot, eye, 0.6f);
    }

    // ---------- Overig ----------

    Health FindClosestPlayer(out PlayerMovement bestPlayer)
    {
        Health best = null;
        bestPlayer = null;
        float bestDistance = float.MaxValue;

        foreach (PlayerMovement player in PlayerMovement.All)
        {
            Health h = player.Health;
            if (h == null || h.IsDead) continue;

            float d = (player.transform.position - transform.position).sqrMagnitude;
            if (d < bestDistance)
            {
                bestDistance = d;
                best = h;
                bestPlayer = player;
            }
        }

        return best;
    }

    // Zit dit punt in de bovenste ~22% van de vijand (het hoofd)?
    public bool IsHeadshot(Vector3 point)
    {
        Bounds b = controller.bounds;
        Transform hb = transform.Find("Hitbox");
        if (hb != null)
        {
            Collider c = hb.GetComponent<Collider>();
            if (c != null) b = c.bounds;
        }
        return point.y >= b.max.y - b.size.y * 0.22f;
    }

    void OnDied()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.AddKill(scoreValue, health.LastAttacker, health.LastHitHeadshot, health.LastHitMelee);

        // Neergeschoten ontploffer: boem, maar alleen andere vijanden krijgen schade
        if (Kind == EnemyKind.Ontploffer) Explode(false);
        else LeaveCorpse();

        SoundManager.Play(Sfx.EnemyDeath, transform.position);
        Debris.Burst(transform.position + Vector3.up * 0.3f, bodyColor, IsBoss ? 40 : 12, 0.18f * transform.localScale.x);

        // Soms iets laten vallen (altijd op een plek waar de spelers kunnen komen)
        Vector3 dropPos = Pickup.ReachableDropPosition(transform.position, window);
        if (IsBoss)
        {
            Achievements.Unlock("boss");
            // Eindbaas laat altijd health, munitie én een power-up vallen
            Pickup.Spawn(PickupType.Health, dropPos + Vector3.right);
            Pickup.Spawn(PickupType.Ammo, dropPos - Vector3.right);
            Pickup.Spawn(PowerUps.RandomType(), dropPos + Vector3.forward);
            return;
        }

        // Power-up (niet tijdens een bom, anders komen er tientallen tegelijk)
        if (!PowerUps.NukeInProgress && Random.value < powerUpDropChance)
        {
            Pickup.Spawn(PowerUps.RandomType(), dropPos);
            return;
        }

        float roll = Random.value;
        if (roll < healthDropChance) Pickup.Spawn(PickupType.Health, dropPos);
        else if (roll < healthDropChance + ammoDropChance) Pickup.Spawn(PickupType.Ammo, dropPos);
    }

    // ---------- Eindbaas ----------

    // Maakt van deze vijand een eindbaas: groot, sterk, en hij schiet salvo's
    public void MakeBoss(float health, float scale)
    {
        IsBoss = true;
        name = "Eindbaas";
        transform.localScale = Vector3.one * scale;
        LimitCollisionHeight();

        moveSpeed = Mathf.Max(1.5f, moveSpeed * 0.7f);
        attackDamage = 35f;
        attackRange = 1.2f;   // slaan alleen als hij bijna tegen je aan staat
        attackCooldown = 1.2f;

        canShoot = true;
        shootRange = 25f;
        keepDistance = 6f;
        shootCooldown = 0.45f;
        bulletDamage = 10f;
        bulletSpeed = 30f;
        aimSpread = 4f;

        scoreValue = 100;
        bodyColor = new Color(0.45f, 0.15f, 0.6f);
        if (bodyRenderer != null && bodyRenderer.enabled) bodyRenderer.material.color = bodyColor;

        GetComponent<Health>().SetMaxHealth(health);
    }

    // ---------- Hitbox ----------

    // Maakt een onzichtbare capsule precies om het 3D-model heen, zodat kogels
    // raken waar je het model ziet (en niet alleen de oude capsule).
    void CreateHitbox(GameObject model)
    {
        Renderer[] rs = model.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;

        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);

        Vector3 scale = transform.lossyScale;
        Vector3 localCenter = transform.InverseTransformPoint(b.center);
        Vector3 localSize = new Vector3(b.size.x / scale.x, b.size.y / scale.y, b.size.z / scale.z);

        GameObject hb = new GameObject("Hitbox");
        hb.transform.SetParent(transform, false);

        CapsuleCollider cap = hb.AddComponent<CapsuleCollider>();
        cap.isTrigger = true;     // botst niet, wordt alleen door kogels gebruikt
        cap.direction = 1;        // rechtop
        cap.center = localCenter;
        cap.height = localSize.y * hitboxPadding;
        cap.radius = Mathf.Max(localSize.x, localSize.z) * 0.5f * 0.85f * hitboxPadding;
        BodyRadius = cap.radius * Mathf.Max(scale.x, scale.z) / hitboxPadding;
    }

    // ---------- Gezicht ----------

    private static readonly Dictionary<Color, Material> faceMaterials = new Dictionary<Color, Material>();

    static Material FaceMaterial(Color c, bool glow)
    {
        if (!faceMaterials.TryGetValue(c, out Material m) || m == null)
        {
            m = Gun.MakeColorMaterial(c, glow);
            faceMaterials[c] = m;
        }
        return m;
    }

    void BuildFace()
    {
        Material eyeMat = FaceMaterial(eyeColor, true);
        Material browMat = FaceMaterial(new Color(0.08f, 0.08f, 0.1f), false);

        FacePart(PrimitiveType.Sphere, new Vector3(-0.16f, 0.55f, 0.46f), Vector3.one * 0.14f, eyeMat);
        FacePart(PrimitiveType.Sphere, new Vector3(0.16f, 0.55f, 0.46f), Vector3.one * 0.14f, eyeMat);
        FacePart(PrimitiveType.Cube, new Vector3(0f, 0.7f, 0.42f), new Vector3(0.55f, 0.07f, 0.12f), browMat);
    }

    void FacePart(PrimitiveType type, Vector3 localPos, Vector3 scale, Material mat)
    {
        GameObject p = GameObject.CreatePrimitive(type);
        p.name = "Face";
        DestroyImmediate(p.GetComponent<Collider>());
        p.transform.SetParent(transform, false);
        p.transform.localPosition = localPos;
        p.transform.localScale = scale;
        Renderer r = p.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // ---------- Animaties automatisch zoeken (alleen in de editor) ----------

#if UNITY_EDITOR
    void OnValidate()
    {
        if (modelPrefab == null) return;
        if (idleClip != null && walkClip != null && attackClip != null && deathClip != null) return;
        FindAnimations();
    }

    [ContextMenu("Animaties opnieuw zoeken")]
    void FindAnimationsFromMenu()
    {
        idleClip = walkClip = attackClip = jumpClip = deathClip = null;
        FindAnimations();
    }

    void FindAnimations()
    {
        string path = UnityEditor.AssetDatabase.GetAssetPath(modelPrefab);
        if (string.IsNullOrEmpty(path)) return;

        AnimationClip run = null;
        foreach (Object o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path))
        {
            AnimationClip c = o as AnimationClip;
            if (c == null || c.name.StartsWith("__preview__")) continue;
            string n = c.name.ToLower();

            if (deathClip == null && (n.Contains("death") || n.Contains("dead") || n.Contains("die"))) deathClip = c;
            else if (idleClip == null && n.Contains("idle")) idleClip = c;
            else if (walkClip == null && n.Contains("walk")) walkClip = c;
            else if (run == null && n.Contains("run")) run = c;
            else if (jumpClip == null && n.Contains("jump")) jumpClip = c;
            else if (attackClip == null && !n.Contains("react") && !n.Contains("reci") && !n.Contains("rece")
                     && (n.Contains("attack") || n.Contains("bite") || n.Contains("punch") || n.Contains("slash")
                         || n.Contains("headbutt") || n.Contains("hit") || n.Contains("swing")))
                attackClip = c;
        }

        if (walkClip == null) walkClip = run;

        // Vliegende of kruipende monsters (vleermuis, draak, slang...) hebben geen "walk" of "idle":
        // dan zoeken we op andere woorden, en gebruiken we die animatie voor allebei
        if (walkClip == null || idleClip == null)
        {
            string[] moveWords = { "fly", "flying", "hover", "move", "crawl", "slither", "hop", "swim", "float" };
            foreach (Object o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path))
            {
                AnimationClip c = o as AnimationClip;
                if (c == null || c.name.StartsWith("__preview__") || c == attackClip) continue;
                string n = c.name.ToLower();
                foreach (string w in moveWords)
                {
                    if (!n.Contains(w)) continue;
                    if (walkClip == null) walkClip = c;
                    if (idleClip == null && (n.Contains("idle") || n.Contains("hover") || n.Contains("fly"))) idleClip = c;
                    break;
                }
            }
            if (idleClip == null) idleClip = walkClip;
            if (walkClip == null) walkClip = idleClip;
        }

        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}
