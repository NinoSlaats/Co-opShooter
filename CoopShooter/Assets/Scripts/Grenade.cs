using UnityEngine;

// Een granaat: stuitert over de grond en ontploft na een paar seconden.
// Doet schade aan vijanden in de buurt (meer schade dichter bij het midden). Spelers raakt hij niet.
// Wordt gemaakt door het Gun-script (G / L1); je hoeft dit nergens op te zetten.
public class Grenade : MonoBehaviour
{
    public float fuseTime = 2.2f;
    public float radius = 6f;
    public float damage = 220f;
    public PlayerMovement thrower;

    private float explodeAt;

    public static void Throw(Vector3 position, Vector3 velocity, PlayerMovement thrower)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Granaat";
        go.transform.position = position;
        go.transform.localScale = Vector3.one * 0.22f;
        go.GetComponent<Renderer>().sharedMaterial = Gun.MakeColorMaterial(new Color(0.25f, 0.32f, 0.2f), false);

        // Stuiteren
        SphereCollider col = go.GetComponent<SphereCollider>();
        PhysicsMaterial bouncy = new PhysicsMaterial("Granaat") { bounciness = 0.35f, dynamicFriction = 0.6f, staticFriction = 0.6f };
        col.sharedMaterial = bouncy;

        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.4f;
        rb.linearVelocity = velocity;
        rb.angularVelocity = Random.insideUnitSphere * 10f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        // Niet tegen de gooier zelf botsen
        if (thrower != null)
        {
            foreach (Collider c in thrower.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(col, c);
        }

        // Klein knipperend lampje
        GameObject blink = new GameObject("Lampje");
        blink.transform.SetParent(go.transform, false);
        Light l = blink.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = Color.red;
        l.range = 2f;
        l.intensity = 2f;

        Grenade g = go.AddComponent<Grenade>();
        g.thrower = thrower;
    }

    void Start()
    {
        explodeAt = Time.time + fuseTime;
    }

    void Update()
    {
        // Steeds sneller knipperen
        Light l = GetComponentInChildren<Light>();
        if (l != null)
        {
            float left = explodeAt - Time.time;
            l.enabled = Mathf.Repeat(Time.time * Mathf.Lerp(12f, 3f, left / fuseTime), 1f) > 0.5f;
        }

        if (Time.time >= explodeAt) Explode();
    }

    void Explode()
    {
        Vector3 c = transform.position;
        Camera cam = thrower != null ? thrower.PlayerCamera : null;

        // Schade aan elke vijand binnen de straal (één keer per vijand)
        foreach (Enemy e in new System.Collections.Generic.List<Enemy>(Enemy.AllEnemies))
        {
            if (e == null) continue;
            float d = Vector3.Distance(c, e.transform.position);
            if (d > radius) continue;

            // Muur ertussen? Dan minder schade
            float wallFactor = Physics.Linecast(c + Vector3.up * 0.3f, e.transform.position, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore)
                               && hit.collider.GetComponentInParent<Enemy>() != e
                               && hit.collider.GetComponent<WindowBarricade>() == null ? 0.35f : 1f;

            Health h = e.GetComponent<Health>();
            if (h == null || h.IsDead) continue;

            float amount = damage * (1f - d / radius * 0.7f) * wallFactor;
            float before = h.CurrentHealth;
            h.TakeDamage(amount, thrower, false);
            float dealt = before - Mathf.Max(h.CurrentHealth, 0f);
            if (cam != null) DamageNumbers.Show(cam, h, e.transform.position + Vector3.up, dealt, h.IsDead);
        }

        ExplosionFX(c, radius);
        Destroy(gameObject);
    }

    // Vonken, rook, licht en geluid van een ontploffing (ook gebruikt door de ontploffer-vijand)
    public static void ExplosionFX(Vector3 c, float radius)
    {
        Debris.Burst(c, new Color(1f, 0.55f, 0.15f), 18, 0.15f);
        Debris.Burst(c, new Color(0.2f, 0.2f, 0.2f), 10, 0.25f);
        SoundManager.Play(Sfx.EnemyDeath, c, 1f, 0.05f, 0.6f);

        GameObject flash = new GameObject("Explosie");
        flash.transform.position = c + Vector3.up * 0.5f;
        Light fl = flash.AddComponent<Light>();
        fl.type = LightType.Point;
        fl.color = new Color(1f, 0.6f, 0.25f);
        fl.range = radius * 2f;
        fl.intensity = 8f;
        Destroy(flash, 0.15f);
    }
}
