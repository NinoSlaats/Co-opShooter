using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Laat de speler lopen, sprinten en springen, en regelt het oprapen (reviven) van je teamgenoot.
// Zet dit script op het "Player"-object, samen met een CharacterController en Health.
[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    // Lijst met alle actieve spelers. Vijanden en de GameManager gebruiken deze.
    public static readonly List<PlayerMovement> All = new List<PlayerMovement>();

    [Header("Speler")]
    public string playerName = "Speler 1";
    public bool buildVisibleBody = true;      // gekleurd lichaam zodat je teamgenoot je ziet

    [Header("Snelheid")]
    public float walkSpeed = 5f;
    public float sprintSpeed = 8f;

    [Header("Springen en zwaartekracht")]
    public float jumpHeight = 1.2f;
    public float gravity = -20f;

    [Header("Reviven (teamgenoot oprapen)")]
    public float reviveRange = 2.5f;          // hoe dichtbij je moet staan
    public float reviveTime = 2.5f;           // hoe lang je de knop moet vasthouden
    public float reviveHealth = 50f;          // met hoeveel levens je teamgenoot terugkomt

    [Header("Neer (co-op)")]
    public float bleedOutTime = 30f;          // zo lang heeft je teamgenoot om je op te rapen

    [HideInInspector] public float speedMultiplier = 1f;        // perk Sprinter
    [HideInInspector] public float reviveSpeedMultiplier = 1f;  // perk Snel Oprapen

    public PlayerInputSource Controls { get; private set; }
    public PlayerPerks Perks { get; private set; }
    public AntiCamp Camp { get; private set; }
    public PlayerStats Stats { get; private set; }
    public float LastMeleeHitTime { get; private set; } = -999f;   // wanneer een vijand je voor het laatst sloeg
    public Health Health { get; private set; }
    public Camera PlayerCamera { get; private set; }
    public PlayerMovement ReviveTarget { get; private set; }   // teamgenoot die je nu kunt oprapen
    public float ReviveProgress { get; private set; }          // 0 tot 1
    public bool IsDown => Health != null && Health.IsDead;
    public bool IsOut { get; private set; }                    // te lang neer: af tot de volgende golf
    public bool SelfReviving => selfReviveAt > 0f;             // solo + Snel Oprapen: staat zo zelf op
    public float SelfReviveLeft => Mathf.Max(0f, selfReviveAt - Time.time);
    private float selfReviveAt = -1f;
    public float BleedOutLeft { get; private set; }
    // Neer, maar je kunt nog schieten met een pistool (alleen in co-op)
    public bool InLastStand => IsDown && !IsOut && GameManager.Instance != null && GameManager.Instance.PlayerCount > 1;
    public BuyStation NearbyStation { get; private set; }      // kast waar je voor staat
    public string Message { get; private set; } = "";
    public bool HasMessage => Time.time < messageUntil;

    private float messageUntil;
    private bool wasDown;

    private CharacterController controller;
    private Renderer bodyRenderer;
    private float verticalVelocity;

    [Header("Alleen komen waar vijanden ook kunnen komen")]
    public bool stayOnWalkableArea = true;    // de rand van de looproutekaart (NavMesh) werkt als onzichtbare muur

    private Vector3 navAnchor;                // het punt op de looproutekaart onder de speler
    private bool hasNavAnchor;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        Health = GetComponent<Health>();

        Controls = GetComponent<PlayerInputSource>();
        if (Controls == null) Controls = gameObject.AddComponent<PlayerInputSource>();

        Perks = GetComponent<PlayerPerks>();
        if (Perks == null) Perks = gameObject.AddComponent<PlayerPerks>();

        Stats = GetComponent<PlayerStats>();
        if (Stats == null) Stats = gameObject.AddComponent<PlayerStats>();

        if (GetComponent<SpectatorCam>() == null) gameObject.AddComponent<SpectatorCam>();

        Camp = GetComponent<AntiCamp>();
        if (Camp == null) Camp = gameObject.AddComponent<AntiCamp>();

        PlayerCamera = GetComponentInChildren<Camera>(true);

        if (buildVisibleBody) BuildBody();
    }

    void Start()
    {
        // Zelfgebouwde zombie-map? Dan op de startplek in de Hal beginnen
        // (niet als je halverwege meedoet: dan sta je al naast je teamgenoot)
        bool joiningMidGame = GameManager.Instance != null && GameManager.Instance.State == GameState.Playing;
        if (!joiningMidGame && ArenaBuilder.Instance != null && ArenaBuilder.Instance.TakePlayerStart(out Vector3 startPos, out Quaternion startRot))
        {
            TeleportTo(startPos);
            transform.rotation = startRot;
        }

        // Startplek onthouden als "hoofdgebied" (voor als er geen spawnplekken in de map staan)
        WalkableArea.RegisterPlayerStart(new Vector3(transform.position.x, controller.bounds.min.y, transform.position.z));

        VisualSettings.ApplyToCamera(PlayerCamera); // nachtlucht en effecten op deze camera
    }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Update()
    {
        bool blocked = GameManager.InputBlocked;
        bool down = IsDown;
        bool canAct = !blocked && !down;

        UpdateBleedOut(down, blocked);

        // 1. Richting bepalen
        Vector2 input = canAct ? Controls.Move : Vector2.zero;
        float speed = (canAct && Controls.SprintHeld) ? sprintSpeed : walkSpeed;
        speed *= speedMultiplier;
        Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

        // 2. Zwaartekracht en springen
        if (controller.isGrounded && verticalVelocity < 0) verticalVelocity = -2f;

        if (canAct && controller.isGrounded && Controls.JumpPressed)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        verticalVelocity += gravity * Time.deltaTime;

        // 3. Bewegen
        // 3b. Onzichtbare muur aan de rand van de looproutekaart
        Vector3 step = move * Time.deltaTime;
        if (stayOnWalkableArea) step = ConstrainToWalkableArea(step);

        controller.Move(step + Vector3.up * verticalVelocity * Time.deltaTime);

        if (stayOnWalkableArea) UpdateNavAnchor(step);

        // 4. Teamgenoot oprapen
        UpdateRevive(canAct);

        // 5. Wapenkasten
        UpdateStations(canAct);
    }

    // ---------- Alleen op de looproutekaart ----------

    // Haalt het stuk van de beweging weg dat over de rand van de looproutekaart gaat,
    // zodat je langs de rand glijdt (net als langs een echte muur).
    Vector3 ConstrainToWalkableArea(Vector3 step)
    {
        if (!hasNavAnchor) return step;
        step.y = 0f;

        for (int i = 0; i < 2; i++)
        {
            if (step.sqrMagnitude < 0.0000001f) break;
            if (!NavMesh.Raycast(navAnchor, navAnchor + step, out NavMeshHit edge, NavMesh.AllAreas)) break;

            Vector3 n = edge.normal;
            n.y = 0f;
            if (n.sqrMagnitude < 0.0001f)
            {
                step = Vector3.zero;
                break;
            }
            n.Normalize();
            step -= n * Vector3.Dot(step, n); // alleen het deel langs de rand blijft over
        }

        return step;
    }

    // Houdt bij waar de speler op de looproutekaart staat
    void UpdateNavAnchor(Vector3 step)
    {
        float feet = controller.bounds.min.y;
        Vector3 feetPos = new Vector3(transform.position.x, feet, transform.position.z);

        if (controller.isGrounded || !hasNavAnchor)
        {
            if (NavMesh.SamplePosition(feetPos, out NavMeshHit hit, 1f, NavMesh.AllAreas)
                && Mathf.Abs(hit.position.y - feet) < 0.6f)
            {
                navAnchor = hit.position;
                hasNavAnchor = true;
                return;
            }

            // Op de grond maar ver van de looproutekaart (zou bijna nooit moeten gebeuren): terugzetten
            if (hasNavAnchor && controller.isGrounded)
            {
                Vector3 flat = feetPos - navAnchor;
                flat.y = 0f;
                if (flat.magnitude > 1f) TeleportTo(navAnchor + Vector3.up * (transform.position.y - feet));
            }
            return;
        }

        // In de lucht: het punt schuift mee over de looproutekaart
        if (NavMesh.SamplePosition(navAnchor + step, out NavMeshHit airHit, 0.6f, NavMesh.AllAreas))
        {
            navAnchor = airHit.position;
        }
    }

    // ---------- Neer, af en terugkomen ----------

    public void StartSelfRevive()
    {
        selfReviveAt = Time.time + 4f;
    }

    void UpdateBleedOut(bool down, bool blocked)
    {
        if (selfReviveAt > 0f && !blocked)
        {
            if (!down) selfReviveAt = -1f;
            else if (Time.time >= selfReviveAt)
            {
                selfReviveAt = -1f;
                Health.Revive(Health.maxHealth * 0.6f);
                SoundManager.Play(Sfx.Revive, transform.position);
                ShowMessage("Je staat weer op! (Snel Oprapen is op)", 3f);
                return;
            }
        }

        if (down && !wasDown) BleedOutLeft = bleedOutTime;
        wasDown = down;
        if (!down || IsOut || blocked) return;

        // De tijd staat stil zolang iemand je aan het oprapen is
        bool beingRevived = false;
        foreach (PlayerMovement other in All)
        {
            if (other != this && other.ReviveTarget == this && other.ReviveProgress > 0f) beingRevived = true;
        }
        if (!beingRevived) BleedOutLeft -= Time.deltaTime;

        if (BleedOutLeft <= 0f)
        {
            IsOut = true;
            if (bodyRenderer != null) bodyRenderer.enabled = false;
            ShowMessage("Je bent af! Bij de volgende golf kom je terug", 4f);
            foreach (PlayerMovement other in All)
            {
                if (other != this) other.ShowMessage($"{playerName} is af... Overleef deze golf, dan komt hij terug!", 4f);
            }
        }
    }

    // Terug in het spel (na een golf, of bij het meedoen)
    public void Respawn(Vector3 position)
    {
        IsOut = false;
        wasDown = false;
        if (bodyRenderer != null) bodyRenderer.enabled = true;
        if (Health != null) Health.Revive(Health.maxHealth);
        TeleportTo(position + Vector3.up * 1.1f);
        hasNavAnchor = false;
    }

    public void TeleportTo(Vector3 position)
    {
        controller.enabled = false;
        transform.position = position;
        controller.enabled = true;
        verticalVelocity = 0f;
    }

    // Wordt aangeroepen door een vijand die je slaat
    public void RegisterMeleeHit()
    {
        LastMeleeHitTime = Time.time;
    }

    // Kort bericht in beeld, bijv. "Shotgun gekocht!"
    public void ShowMessage(string text, float seconds = 2f)
    {
        Message = text;
        messageUntil = Time.time + seconds;
    }

    void UpdateStations(bool canAct)
    {
        NearbyStation = null;
        if (!canAct) return;

        float best = float.MaxValue;
        foreach (BuyStation station in BuyStation.All)
        {
            if (!station.Visible) continue;
            Vector3 d = station.transform.position - transform.position;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist <= station.useRange && dist < best)
            {
                best = dist;
                NearbyStation = station;
            }
        }

        // Oprapen van een teamgenoot gaat voor
        if (NearbyStation != null && ReviveTarget == null && Controls.InteractPressed)
        {
            NearbyStation.TryBuy(this);
        }
    }

    void UpdateRevive(bool canAct)
    {
        ReviveTarget = null;

        if (!canAct)
        {
            ReviveProgress = 0f;
            return;
        }

        // Zoek een neergeschoten teamgenoot in de buurt
        float best = reviveRange;
        foreach (PlayerMovement other in All)
        {
            if (other == this || !other.IsDown || other.IsOut) continue;
            float d = Vector3.Distance(transform.position, other.transform.position);
            if (d <= best)
            {
                best = d;
                ReviveTarget = other;
            }
        }

        if (ReviveTarget != null && Controls.InteractHeld)
        {
            ReviveProgress += Time.deltaTime * reviveSpeedMultiplier / reviveTime;
            if (ReviveProgress >= 1f)
            {
                ReviveTarget.Health.Revive(reviveHealth);
                Stats.Revives++;
                Achievements.Add("revives");
                SoundManager.Play(Sfx.Revive, transform.position);
                Debug.Log($"{playerName} heeft {ReviveTarget.playerName} opgeraapt!");
                ReviveProgress = 0f;
            }
        }
        else
        {
            ReviveProgress = 0f;
        }
    }

    // Gekleurde capsule zodat je teamgenoot je kan zien.
    // Je eigen camera zit erin, dus zelf zie je hem niet.
    void BuildBody()
    {
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        DestroyImmediate(body.GetComponent<Collider>());
        body.transform.SetParent(transform, false);
        bodyRenderer = body.GetComponent<Renderer>();
        SetBodyColor(new Color(0.3f, 0.55f, 1f));
    }

    public Color BodyColor { get; private set; } = new Color(0.3f, 0.55f, 1f);

    public void SetBodyColor(Color color)
    {
        BodyColor = color;
        Gun gun = GetComponentInChildren<Gun>(true);
        if (gun != null) gun.SetSleeveColor(color);   // je eigen arm in beeld, zodat je je skin ook zelf ziet
        if (bodyRenderer != null) bodyRenderer.sharedMaterial = Gun.MakeColorMaterial(color, false);
    }
}
