using System.Collections.Generic;
using UnityEngine;

// Een echte kogel die je ziet vliegen. Wordt gemaakt met Bullet.Spawn(...)
// door het geweer van de speler en door vijanden die schieten.
// Je hoeft dit script nergens op te zetten.
public class Bullet : MonoBehaviour
{
    public float speed = 90f;
    public float damage = 25f;
    public float maxLifetime = 3f;
    public LayerMask hitLayers = ~0;
    public Transform owner;              // wie schoot (die raak je niet)
    public bool fromEnemy;               // vijandkogels raken geen vijanden, spelerkogels geen spelers
    public Material hitMarkerMaterial;
    public float splashRadius;           // > 0 = ontploft bij een treffer

    private float dieTime;

    public static float HeadshotMultiplier = 2f;   // headshots doen zoveel keer meer schade

    private static readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();

    // Maakt een nieuwe kogel. Wordt gebruikt door Gun en Enemy.
    public static Bullet Spawn(Vector3 position, Vector3 direction, float speed, float damage, float lifetime,
                               Transform owner, bool fromEnemy, Color color, Color hitColor, LayerMask hitLayers,
                               float splashRadius = 0f)
    {
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        b.name = fromEnemy ? "EnemyBullet" : "Bullet";
        DestroyImmediate(b.GetComponent<Collider>());

        b.transform.position = position;
        b.transform.rotation = Quaternion.LookRotation(direction);
        b.transform.localScale = new Vector3(0.05f, 0.05f, 0.35f);

        Material mat = GetMaterial(color);
        Renderer r = b.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        TrailRenderer trail = b.AddComponent<TrailRenderer>();
        trail.time = 0.08f;
        trail.startWidth = 0.03f;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.1f;
        trail.sharedMaterial = mat;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        Bullet bullet = b.AddComponent<Bullet>();
        bullet.speed = speed;
        bullet.damage = damage;
        bullet.maxLifetime = lifetime;
        bullet.owner = owner;
        bullet.fromEnemy = fromEnemy;
        bullet.hitLayers = hitLayers;
        bullet.hitMarkerMaterial = GetMaterial(hitColor);
        bullet.splashRadius = splashRadius;
        if (splashRadius > 0f) b.transform.localScale = new Vector3(0.16f, 0.16f, 0.5f);   // dikke groene kogel
        return bullet;
    }

    // Ontploffing van het wonderwapen: schade aan alle andere vijanden in de buurt
    void Splash(Vector3 point, Health direct)
    {
        Grenade.ExplosionFX(point, splashRadius);
        PlayerMovement shooter = owner != null ? owner.GetComponent<PlayerMovement>() : null;
        Gun shooterGun = owner != null ? owner.GetComponentInChildren<Gun>() : null;

        foreach (Enemy e in new List<Enemy>(Enemy.AllEnemies))
        {
            if (e == null) continue;
            Health h = e.GetComponent<Health>();
            if (h == null || h.IsDead || h == direct) continue;
            float d = Vector3.Distance(point, e.transform.position);
            if (d > splashRadius) continue;

            float before = h.CurrentHealth;
            h.TakeDamage(damage * (1f - d / splashRadius * 0.5f), shooter, false);
            float dealt = before - Mathf.Max(h.CurrentHealth, 0f);
            if (shooter != null && shooter.Stats != null) shooter.Stats.DamageDone += dealt;
            if (shooterGun != null) DamageNumbers.Show(shooterGun.fpsCamera, h, e.transform.position + Vector3.up, dealt, h.IsDead);
        }
    }

    static Material GetMaterial(Color color)
    {
        if (!materials.TryGetValue(color, out Material mat) || mat == null)
        {
            mat = Gun.MakeColorMaterial(color, true);
            materials[color] = mat;
        }
        return mat;
    }

    void Start()
    {
        dieTime = Time.time + maxLifetime;
    }

    void Update()
    {
        float step = speed * Time.deltaTime;

        if (CheckHit(step, out RaycastHit hit))
        {
            OnHit(hit);
            return;
        }

        transform.position += transform.forward * step;

        if (Time.time > dieTime) Destroy(gameObject);
    }

    bool CheckHit(float distance, out RaycastHit result)
    {
        result = default;
        bool found = false;
        float closest = float.MaxValue;

        RaycastHit[] hits = Physics.RaycastAll(transform.position, transform.forward, distance, hitLayers, QueryTriggerInteraction.Collide);
        foreach (RaycastHit h in hits)
        {
            // Onzichtbare muren houden alleen spelers tegen, geen kogels
            if (h.collider.GetComponent<InvisibleWall>() != null) continue;
            if (h.collider.GetComponent<WindowBarricade>() != null) continue;   // door de planken heen schieten mag

            // Triggers tellen alleen mee als het een hitbox is (iets met levens)
            if (h.collider.isTrigger && h.collider.GetComponentInParent<Health>() == null) continue;

            if (owner != null && h.collider.transform.IsChildOf(owner)) continue;

            // Geen "friendly fire"
            if (fromEnemy && h.collider.GetComponentInParent<Enemy>() != null) continue;
            if (!fromEnemy && h.collider.GetComponentInParent<PlayerMovement>() != null) continue;

            if (h.distance < closest)
            {
                closest = h.distance;
                result = h;
                found = true;
            }
        }

        return found;
    }

    void OnHit(RaycastHit hit)
    {
        Health health = hit.collider.GetComponentInParent<Health>();
        if (splashRadius > 0f && !fromEnemy) Splash(hit.point, health);
        if (health != null)
        {
            // Headshot? Dubbele schade
            PlayerMovement shooter = (!fromEnemy && owner != null) ? owner.GetComponent<PlayerMovement>() : null;
            Enemy enemyHit = health.GetComponent<Enemy>();
            bool headshot = !fromEnemy && enemyHit != null && enemyHit.IsHeadshot(hit.point);
            float amount = headshot ? damage * HeadshotMultiplier : damage;

            float before = health.CurrentHealth;
            health.TakeDamage(amount, shooter, headshot);
            float dealt = before - Mathf.Max(health.CurrentHealth, 0f);
            if (shooter != null && shooter.Stats != null) shooter.Stats.DamageDone += dealt;

            if (!fromEnemy)
            {
                SoundManager.Play(Sfx.Hit, hit.point, 0.7f);

                // Hitmarker en schade-getal voor de schutter
                Gun shooterGun = owner != null ? owner.GetComponentInChildren<Gun>() : null;
                if (shooterGun != null)
                {
                    shooterGun.RegisterHit(health.IsDead);
                    DamageNumbers.Show(shooterGun.fpsCamera, health, hit.point, dealt, health.IsDead, headshot);
                }
            }
        }
        else
        {
            SoundManager.Play(Sfx.Impact, hit.point, 0.4f);
        }

        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = "HitMarker";
        DestroyImmediate(marker.GetComponent<Collider>());
        marker.transform.position = hit.point;
        marker.transform.localScale = Vector3.one * 0.08f;
        Renderer r = marker.GetComponent<Renderer>();
        if (hitMarkerMaterial != null) r.sharedMaterial = hitMarkerMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Destroy(marker, 1f);

        Destroy(gameObject);
    }
}
