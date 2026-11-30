using UnityEngine;
using UnityEngine.AI;

// Anti-kampeer-regel: sta je te lang op een hoge plek waar vijanden niet bij kunnen
// (bijvoorbeeld op een dak), dan krijg je eerst een waarschuwing en daarna langzaam schade.
//
// Wordt automatisch aan elke speler toegevoegd. Wil je de getallen aanpassen?
// Voeg dit script dan zelf toe aan Player (en Player 2) en verander de waarden daar.
public class AntiCamp : MonoBehaviour
{
    public bool ruleEnabled = true;
    public float graceTime = 4f;          // zo lang mag je er zonder waarschuwing staan
    public float warningTime = 6f;        // aftellen voordat je schade krijgt
    public float damagePerSecond = 10f;
    public float meleeResetTime = 3f;     // net door een vijand geslagen? dan kunnen ze er blijkbaar wel bij
    public float safeHeight = 2.5f;       // zo hoog boven de grond mag je staan (vijanden springen tot ~2.8 m)

    public bool IsUnreachable { get; private set; }
    public float UnreachableTime { get; private set; }
    public string WarningText { get; private set; } = "";

    private PlayerMovement player;
    private CharacterController controller;
    private float nextCheck;
    private float damageTick;

    void Awake()
    {
        player = GetComponent<PlayerMovement>();
        controller = GetComponent<CharacterController>();
    }

    void Update()
    {
        WarningText = "";

        // Menu of pauze: niets doen (de tijd telt niet door)
        if (GameManager.InputBlocked) return;

        if (!ruleEnabled || player == null || player.IsDown || !EnemiesActive())
        {
            IsUnreachable = false;
            UnreachableTime = 0f;
            return;
        }

        // Twee keer per seconde controleren (alleen als je op iets staat, niet tijdens een sprong)
        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.5f;
            if (controller == null || controller.isGrounded) IsUnreachable = CheckUnreachable();
        }

        bool meleedRecently = Time.time - player.LastMeleeHitTime < meleeResetTime;
        if (!IsUnreachable || meleedRecently)
        {
            UnreachableTime = 0f;
            damageTick = 0f;
            return;
        }

        UnreachableTime += Time.deltaTime;
        float t = UnreachableTime - graceTime;
        if (t < 0f) return;

        if (t < warningTime)
        {
            WarningText = $"Vijanden kunnen hier niet bij je komen!\nKom naar beneden, anders krijg je schade over {Mathf.CeilToInt(warningTime - t)}...";
            return;
        }

        WarningText = "Kom naar beneden! Je krijgt schade!";
        damageTick += Time.deltaTime;
        if (damageTick >= 0.5f)
        {
            damageTick = 0f;
            if (player.Health != null) player.Health.TakeDamage(damagePerSecond * 0.5f);
        }
    }

    // Alleen tijdens een golf (in de pauze tussen golven mag je overal staan)
    bool EnemiesActive()
    {
        WaveSpawner ws = GameManager.Instance != null ? GameManager.Instance.waveSpawner : null;
        return ws == null || ws.CountAlive() > 0;
    }

    // Sta je hoog op een plek die niet verbonden is met het hoofdgebied?
    bool CheckUnreachable()
    {
        if (!WalkableArea.TryGetReference(out Vector3 groundPoint)) return false; // geen looproutekaart

        float feet = controller != null ? controller.bounds.min.y : transform.position.y - 1f;
        Vector3 feetPos = new Vector3(transform.position.x, feet, transform.position.z);
        bool high = feet - groundPoint.y > safeHeight;

        // Niet op de looproutekaart, of je staat ergens bovenop
        if (!NavMesh.SamplePosition(feetPos, out NavMeshHit me, 1.5f, NavMesh.AllAreas)) return high;
        if (Mathf.Abs(me.position.y - feet) > 0.8f) return high;

        // Op de looproutekaart: alleen onbereikbaar als het een los stuk is én hoog ligt
        return high && !WalkableArea.IsConnected(me.position, out _);
    }
}
