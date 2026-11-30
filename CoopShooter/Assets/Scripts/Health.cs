using UnityEngine;
using UnityEngine.Events;

// Levens voor alles wat kapot kan: doelwitten, vijanden en de spelers.
// Zet dit script op elk object dat schade moet kunnen krijgen.
public class Health : MonoBehaviour
{
    public float maxHealth = 100f;
    public bool destroyOnDeath = true;   // UIT zetten voor de speler!

    [Header("Feedback")]
    public bool flashOnHit = true;       // kort oplichten bij een treffer
    public Color flashColor = Color.red;

    [Header("Events")]
    public UnityEvent onDeath;           // hier kun je dingen aan koppelen (score, geluid...)

    public float CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }
    public float LastDamageTime { get; private set; } = -999f; // wanneer je voor het laatst geraakt bent

    private Renderer[] rends;
    private Color[] originalColors;
    private bool flashing;
    private bool isPlayer;

    void Awake()
    {
        CurrentHealth = maxHealth;
        Renderer r = GetComponentInChildren<Renderer>();
        rends = r != null ? new[] { r } : new Renderer[0];
        isPlayer = GetComponent<PlayerMovement>() != null;
    }

    public PlayerMovement LastAttacker { get; private set; }   // welke speler het laatst raakte
    public bool LastHitHeadshot { get; private set; }
    public bool LastHitMelee { get; private set; }

    public void TakeDamage(float amount)
    {
        TakeDamage(amount, null, false, false);
    }

    public void TakeDamage(float amount, PlayerMovement attacker, bool headshot, bool melee = false)
    {
        if (!IsDead && attacker != null)
        {
            LastAttacker = attacker;
            LastHitHeadshot = headshot;
            LastHitMelee = melee;
        }

        if (IsDead) return;

        CurrentHealth -= amount;
        LastDamageTime = Time.time;
        if (isPlayer) SoundManager.Play(Sfx.PlayerHurt, transform.position, 0.8f);

        if (flashOnHit && rends.Length > 0)
        {
            if (!flashing)
            {
                // onthoud de echte kleuren
                originalColors = new Color[rends.Length];
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] != null) originalColors[i] = rends[i].material.color;
                }
                flashing = true;
            }

            foreach (Renderer r in rends)
            {
                if (r != null) r.material.color = flashColor;
            }

            CancelInvoke(nameof(ResetColor));
            Invoke(nameof(ResetColor), 0.1f);
        }

        if (CurrentHealth <= 0)
        {
            Die();
        }
    }

    public void Heal(float amount)
    {
        if (IsDead) return;
        CurrentHealth = Mathf.Min(CurrentHealth + amount, maxHealth);
    }

    // Verandert de maximale levens en vult ze helemaal bij (handig voor sterkere vijanden)
    public void SetMaxHealth(float newMax)
    {
        maxHealth = newMax;
        CurrentHealth = newMax;
    }

    // Max levens aanpassen (perk). fill = meteen helemaal bijvullen
    public void ChangeMaxHealth(float newMax, bool fill)
    {
        maxHealth = Mathf.Max(1f, newMax);
        if (IsDead) return;
        CurrentHealth = fill ? maxHealth : Mathf.Min(CurrentHealth, maxHealth);
    }

    // Weer tot leven wekken (teamgenoot oprapen)
    public void Revive(float healthAmount)
    {
        IsDead = false;
        CurrentHealth = Mathf.Clamp(healthAmount, 1f, maxHealth);
    }

    // Andere onderdelen laten oplichten bij een treffer (bijv. alle delen van een 3D-model)
    public void SetFlashRenderers(Renderer[] renderers)
    {
        if (flashing) ResetColor();
        rends = renderers ?? new Renderer[0];
    }

    // Rood oplichten meteen stoppen (bijv. voordat een lijk achterblijft)
    public void StopFlash()
    {
        CancelInvoke(nameof(ResetColor));
        if (flashing) ResetColor();
    }

    void ResetColor()
    {
        if (originalColors != null)
        {
            for (int i = 0; i < rends.Length && i < originalColors.Length; i++)
            {
                if (rends[i] != null) rends[i].material.color = originalColors[i];
            }
        }
        flashing = false;
    }

    void Die()
    {
        IsDead = true;
        CurrentHealth = 0;
        if (isPlayer)
        {
            PlayerStats stats = GetComponent<PlayerStats>();
            if (stats != null) stats.Downs++;
        }
        onDeath?.Invoke();

        if (destroyOnDeath)
        {
            Destroy(gameObject);
        }
    }
}
