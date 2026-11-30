using System.Collections.Generic;
using UnityEngine;

// De wapens van de speler. Zet dit script op de Main Camera.
// Je kunt 2 wapens dragen; nieuwe wapens koop je bij de wapenkasten.
//
//                 Toetsenbord/muis           PlayStation-controller
// Schieten        Linksklik                  R2
// Richten         Rechtsklik                 L2
// Herladen        R                          Vierkant
// Wisselen        Q, 1, 2 of scrollwiel      R1
//
// TryShoot() is public, zodat we in VR hetzelfde wapen kunnen gebruiken vanuit je hand.
public class Gun : MonoBehaviour
{
    [Header("Verwijzingen")]
    public Camera fpsCamera;

    [Header("Wapens")]
    public WeaponData startWeapon;            // leeg = pistool
    public int maxWeapons = 2;                // hoeveel wapens je tegelijk kunt dragen
    public bool infiniteReserve = false;      // aan = nooit door je munitie heen
    public float switchTime = 0.35f;          // tijd om te wisselen
    [HideInInspector] public float reloadSpeedMultiplier = 1f; // perk Snel Herladen
    [HideInInspector] public float fireRateMultiplier = 1f;    // perk Snelvuur
    public LayerMask hitLayers = ~0;

    [Header("Mes en granaten")]
    public float meleeDamage = 150f;
    public float meleeRange = 2.2f;
    public float meleeCooldown = 0.8f;
    public int grenadesPerWave = 2;
    public int maxGrenades = 4;
    public float throwForce = 14f;

    [Header("Positie in beeld")]
    public float aimSpeed = 6f;
    public Vector3 hipPosition = new Vector3(0.22f, -0.22f, 0.55f);
    public Vector3 aimPosition = new Vector3(0f, -0.08f, 0.4f);
    public float recoilRecovery = 14f;

    [Header("Effecten")]
    public bool showCrosshair = true;
    public Color hitMarkerColor = Color.yellow;
    public Color muzzleFlashColor = new Color(1f, 0.75f, 0.3f);

    // Eén wapen in je handen/rugzak, met zijn eigen munitie
    class WeaponSlot
    {
        public WeaponData data;
        public int ammo;
        public int reserve;
        public GameObject root;
        public Transform muzzle;
        public GameObject flash;
    }

    private readonly List<WeaponSlot> slots = new List<WeaponSlot>();
    private int current;
    private WeaponSlot Cur => current < slots.Count ? slots[current] : null;

    public WeaponData CurrentWeapon => Cur != null ? Cur.data : null;
    public int CurrentAmmo => Cur != null ? Cur.ammo : 0;
    public int ReserveAmmo => Cur != null ? Cur.reserve : 0;
    public int MagazineSize => Cur != null ? Cur.data.magazineSize : 0;
    public bool HasReserve => infiniteReserve || ReserveAmmo > 0;
    public int WeaponCount => slots.Count;
    public int CurrentIndex => current;
    public string GetWeaponName(int i) => i < slots.Count ? slots[i].data.weaponName : "";

    public bool IsAiming { get; private set; }
    public int Grenades { get; private set; }
    public bool IsMeleeing => Time.time < meleeUntil;
    public bool IsScoped => IsAiming && aimBlend > 0.85f && CurrentWeapon != null && CurrentWeapon.hasScope;
    public bool IsReloading { get; private set; }
    public float ReloadProgress { get; private set; }

    private float nextFireTime;
    private float normalFov = 60f;
    private float aimBlend;
    private float recoilOffset;
    private float recoilRotation;
    private float switchTimer;
    private float nextMeleeTime;
    private float meleeUntil;
    private Transform knife;
    private PlayerMovement ownerPlayer;
    private float lastHitTime = -999f;
    private bool lastHitWasKill;
    private float muzzleFlashUntil;
    private Material flashMaterial;
    private Transform weaponRoot;

    private PlayerInputSource input;
    private Health ownerHealth;
    private Transform owner;

    void Start()
    {
        if (fpsCamera == null) fpsCamera = GetComponent<Camera>();
        if (fpsCamera != null)
        {
            normalFov = fpsCamera.fieldOfView;
            fpsCamera.nearClipPlane = 0.05f;
        }

        input = GetComponentInParent<PlayerInputSource>();
        ownerHealth = GetComponentInParent<Health>();
        owner = ownerHealth != null ? ownerHealth.transform : transform.root;
        ownerPlayer = GetComponentInParent<PlayerMovement>();
        Grenades = grenadesPerWave;

        flashMaterial = MakeColorMaterial(muzzleFlashColor, true);

        GameObject rootGo = new GameObject("Weapons");
        rootGo.transform.SetParent(fpsCamera != null ? fpsCamera.transform : transform, false);
        weaponRoot = rootGo.transform;
        weaponRoot.localPosition = hipPosition;

        GiveWeapon(startWeapon != null ? startWeapon : WeaponData.Defaults()[0]);
        SetSleeveColor(ownerPlayer != null ? ownerPlayer.BodyColor : sleeveColor);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        WeaponSlot s = Cur;

        // Neer in co-op? Dan schiet je nog met een pistool (laatste kans)
        UpdateLastStand();
        s = Cur;
        bool lastStand = lastStandSlot != null;

        bool blocked = GameManager.InputBlocked
                       || (ownerHealth != null && ownerHealth.IsDead && !lastStand)
                       || input == null
                       || s == null;

        // Herladen loopt door
        if (IsReloading && s != null)
        {
            ReloadProgress += dt / (s.data.reloadTime * reloadSpeedMultiplier);
            if (ReloadProgress >= 1f)
            {
                int need = s.data.magazineSize - s.ammo;
                int take = infiniteReserve ? need : Mathf.Min(need, s.reserve);
                s.ammo += take;
                if (!infiniteReserve) s.reserve -= take;
                IsReloading = false;
                ReloadProgress = 0f;
            }
        }

        switchTimer = Mathf.Max(0f, switchTimer - dt);

        IsAiming = !blocked && !IsReloading && input.AimHeld;

        UpdateAimAndRecoil(dt);
        UpdateKnife();

        foreach (WeaponSlot slot in slots)
        {
            if (slot.flash != null) slot.flash.SetActive(slot == s && Time.time < muzzleFlashUntil);
        }

        if (blocked || fpsCamera == null) return;

        // Wisselen
        if (switchTimer <= 0f && !lastStand)
        {
            int pick = input.SlotPressed;
            if (pick >= 0 && pick < slots.Count) SelectSlot(pick);
            else if (input.SwitchPressed && slots.Count > 1) SelectSlot((current + 1) % slots.Count);
        }

        if (input.ReloadPressed) StartReload();
        if (input.MeleePressed && !lastStand) TryMelee();
        if (input.GrenadePressed && !lastStand) TryThrowGrenade();
        if (IsMeleeing) return;

        bool wantsToShoot = s.data.automatic ? input.FireHeld : input.FirePressed;
        if (wantsToShoot)
        {
            TryShoot(fpsCamera.transform.position, fpsCamera.transform.forward);
        }
    }

    int SlotWithAmmo()
    {
        for (int i = 0; i < slots.Count; i++)
        {
            if (i != current && (slots[i].ammo > 0 || slots[i].reserve > 0 || infiniteReserve)) return i;
        }
        return -1;
    }

    // Aan het eind van een golf: elk wapen minstens één magazijn reserve
    public void GiveSpareMagazine()
    {
        foreach (WeaponSlot slot in slots)
        {
            if (slot == lastStandSlot) continue;
            if (slot.ammo == 0 && slot.reserve < slot.data.magazineSize) slot.reserve = slot.data.magazineSize;
        }
    }

    // ---------- Arm in je eigen beeld (in je skin-kleur) ----------

    private Transform sleeve;
    private Color sleeveColor = new Color(0.3f, 0.55f, 1f);

    public void SetSleeveColor(Color c)
    {
        sleeveColor = c;
        if (weaponRoot == null) return;   // Start maakt hem straks
        if (sleeve == null) BuildSleeve();
        Material m = MakeColorMaterial(c, false);
        foreach (Renderer r in sleeve.GetComponentsInChildren<Renderer>()) r.sharedMaterial = m;
    }

    void BuildSleeve()
    {
        sleeve = new GameObject("Arm").transform;
        sleeve.SetParent(weaponRoot, false);
        sleeve.localPosition = new Vector3(0.04f, -0.09f, -0.12f);
        sleeve.localRotation = Quaternion.Euler(70f, 0f, 0f);

        GameObject arm = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        DestroyImmediate(arm.GetComponent<Collider>());
        arm.name = "Mouw";
        arm.transform.SetParent(sleeve, false);
        arm.transform.localPosition = new Vector3(0f, -0.12f, 0f);
        arm.transform.localScale = new Vector3(0.09f, 0.16f, 0.09f);

        GameObject hand = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        DestroyImmediate(hand.GetComponent<Collider>());
        hand.name = "Hand";
        hand.transform.SetParent(sleeve, false);
        hand.transform.localPosition = new Vector3(0f, 0.04f, 0f);
        hand.transform.localScale = Vector3.one * 0.075f;

        foreach (Renderer r in sleeve.GetComponentsInChildren<Renderer>())
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // ---------- Winkel: startwapen en wapen-skin ----------

    private Color weaponSkin = Color.clear;   // doorzichtig = geen skin

    // Wordt aangeroepen bij het starten van een potje (Shop.ApplyLoadout)
    public void SetLoadout(WeaponData start, Color skin)
    {
        weaponSkin = skin;
        if (start == null) return;

        if (slots.Count == 0)
        {
            startWeapon = start;   // Start() heeft nog niet gedraaid: dan geeft die dit wapen
            return;
        }

        // Al begonnen: alles weg en opnieuw met het startwapen
        foreach (WeaponSlot s in slots) if (s.root != null) Destroy(s.root);
        slots.Clear();
        current = 0;
        GiveWeapon(start);
    }

    void ApplyWeaponSkin(GameObject root)
    {
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r.name == "MuzzleFlash" || r is ParticleSystemRenderer) continue;
            if (!r.material.HasProperty("_BaseColor") && !r.material.HasProperty("_Color")) continue;
            Color c = r.material.color;
            r.material.color = Color.Lerp(c, weaponSkin, 0.65f);
        }
    }

    // ---------- Laatste kans (neer in co-op) ----------

    private WeaponSlot lastStandSlot;
    private int slotBeforeLastStand;

    void UpdateLastStand()
    {
        bool want = ownerPlayer != null && ownerPlayer.InLastStand;

        if (want && lastStandSlot == null && weaponRoot != null)
        {
            slotBeforeLastStand = current;
            lastStandSlot = CreateSlot(WeaponData.Defaults()[0]);   // pistool
            lastStandSlot.reserve = 999;
            slots.Add(lastStandSlot);
            SelectSlot(slots.Count - 1, true);
        }
        else if (!want && lastStandSlot != null)
        {
            int index = slots.IndexOf(lastStandSlot);
            if (lastStandSlot.root != null) Destroy(lastStandSlot.root);
            if (index >= 0) slots.RemoveAt(index);
            lastStandSlot = null;
            if (slots.Count > 0) SelectSlot(Mathf.Clamp(slotBeforeLastStand, 0, slots.Count - 1), true);
        }
    }

    // ---------- Wapens krijgen en wisselen ----------

    public bool HasWeapon(WeaponData w) => FindSlot(w) != null;

    WeaponSlot FindSlot(WeaponData w)
    {
        foreach (WeaponSlot slot in slots)
        {
            if (slot.data == w || slot.data.weaponName == w.weaponName) return slot;
        }
        return null;
    }

    public bool IsFullOnAmmo(WeaponData w)
    {
        WeaponSlot slot = FindSlot(w);
        return slot != null && slot.ammo >= w.magazineSize && (infiniteReserve || slot.reserve >= w.maxReserveAmmo);
    }

    public void RefillAmmo(WeaponData w)
    {
        WeaponSlot slot = FindSlot(w);
        if (slot == null) return;
        slot.ammo = w.magazineSize;
        slot.reserve = w.maxReserveAmmo;
        if (slot == Cur) { IsReloading = false; ReloadProgress = 0f; }
    }

    // Geeft je een wapen. Zijn je handen vol, dan vervangt het je huidige wapen.
    public void GiveWeapon(WeaponData w)
    {
        WeaponSlot existing = FindSlot(w);
        if (existing != null)
        {
            RefillAmmo(w);
            SelectSlot(slots.IndexOf(existing));
            return;
        }

        WeaponSlot slot = CreateSlot(w);

        if (slots.Count < maxWeapons)
        {
            slots.Add(slot);
            SelectSlot(slots.Count - 1, true);
        }
        else
        {
            Destroy(slots[current].root);
            slots[current] = slot;
            SelectSlot(current, true);
        }
    }

    public void SelectSlot(int index, bool force = false)
    {
        if (index < 0 || index >= slots.Count) return;
        if (index == current && !force) return;

        current = index;
        for (int i = 0; i < slots.Count; i++) slots[i].root.SetActive(i == current);

        IsReloading = false;
        ReloadProgress = 0f;
        switchTimer = switchTime;
        SoundManager.Play(Sfx.Empty, transform.position, 0.5f);
    }

    WeaponSlot CreateSlot(WeaponData w)
    {
        WeaponSlot slot = new WeaponSlot
        {
            data = w,
            ammo = w.magazineSize,
            reserve = w.startReserveAmmo
        };

        slot.root = new GameObject(w.weaponName);
        slot.root.transform.SetParent(weaponRoot, false);
        slot.muzzle = BuildWeaponVisual(slot.root.transform, w);
        if (weaponSkin.a > 0f) ApplyWeaponSkin(slot.root);

        // Mondingsvuur
        GameObject flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        flash.name = "MuzzleFlash";
        DestroyImmediate(flash.GetComponent<Collider>());
        flash.transform.SetParent(slot.muzzle, false);
        flash.transform.localScale = Vector3.one * (w.style == WeaponStyle.Shotgun ? 0.14f : 0.08f);
        Renderer r = flash.GetComponent<Renderer>();
        r.sharedMaterial = flashMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Light flashLight = flash.AddComponent<Light>();
        flashLight.type = LightType.Point;
        flashLight.color = muzzleFlashColor;
        flashLight.range = 4f;
        flashLight.intensity = 3f;
        flash.SetActive(false);
        slot.flash = flash;

        return slot;
    }

    // ---------- Herladen en munitie ----------

    public void StartReload()
    {
        WeaponSlot s = Cur;
        if (s == null || IsReloading || s.ammo == s.data.magazineSize) return;

        if (!HasReserve)
        {
            SoundManager.Play(Sfx.Empty, transform.position);
            return;
        }

        IsReloading = true;
        ReloadProgress = 0f;
        SoundManager.Play(Sfx.Reload, transform.position, 0.7f);
    }

    // ---------- Mes ----------

    public void TryMelee()
    {
        if (Time.time < nextMeleeTime || fpsCamera == null) return;
        nextMeleeTime = Time.time + meleeCooldown;
        meleeUntil = Time.time + 0.3f;
        if (knife == null) BuildKnife();

        SoundManager.Play(Sfx.Empty, transform.position, 0.8f, 0.1f, 0.6f);

        // Raak de dichtstbijzijnde vijand vóór je
        Vector3 origin = fpsCamera.transform.position;
        Vector3 dir = fpsCamera.transform.forward;
        RaycastHit[] hits = Physics.SphereCastAll(origin, 0.5f, dir, meleeRange, ~0, QueryTriggerInteraction.Collide);
        Health best = null;
        float bestDist = float.MaxValue;
        Vector3 bestPoint = origin + dir;
        foreach (RaycastHit h in hits)
        {
            Health hp = h.collider.GetComponentInParent<Health>();
            if (hp == null || hp.IsDead || hp.GetComponent<Enemy>() == null) continue;
            if (h.distance < bestDist) { bestDist = h.distance; best = hp; bestPoint = h.point == Vector3.zero ? hp.transform.position : h.point; }
        }

        if (best == null) return;

        float before = best.CurrentHealth;
        best.TakeDamage(meleeDamage, ownerPlayer, false, true);
        float dealt = before - Mathf.Max(best.CurrentHealth, 0f);
        if (ownerPlayer != null && ownerPlayer.Stats != null) ownerPlayer.Stats.DamageDone += dealt;
        RegisterHit(best.IsDead);
        DamageNumbers.Show(fpsCamera, best, bestPoint, dealt, best.IsDead);
        SoundManager.Play(Sfx.Hit, bestPoint, 1f, 0.05f, 0.7f);
    }

    void BuildKnife()
    {
        knife = new GameObject("Mes").transform;
        knife.SetParent(fpsCamera.transform, false);
        Material blade = MakeColorMaterial(new Color(0.75f, 0.78f, 0.8f), false);
        Material handle = MakeColorMaterial(new Color(0.12f, 0.1f, 0.08f), false);
        CreatePart(knife, "Lemmet", new Vector3(0f, 0f, 0.18f), new Vector3(0.02f, 0.05f, 0.28f), blade, Quaternion.identity);
        CreatePart(knife, "Handvat", new Vector3(0f, 0f, -0.02f), new Vector3(0.035f, 0.05f, 0.12f), handle, Quaternion.identity);
        knife.gameObject.SetActive(false);
    }

    void UpdateKnife()
    {
        if (knife == null) return;
        bool active = IsMeleeing;
        knife.gameObject.SetActive(active);
        if (weaponRoot != null && active) weaponRoot.gameObject.SetActive(false);
        if (!active) return;

        // Zwaai van rechts naar links
        float t = 1f - (meleeUntil - Time.time) / 0.3f;
        knife.localPosition = Vector3.Lerp(new Vector3(0.35f, -0.15f, 0.45f), new Vector3(-0.25f, -0.25f, 0.55f), t);
        knife.localRotation = Quaternion.Euler(10f, Mathf.Lerp(-40f, 50f, t), Mathf.Lerp(-30f, 20f, t));
    }

    // ---------- Granaten ----------

    public void TryThrowGrenade()
    {
        if (Grenades <= 0 || fpsCamera == null)
        {
            if (Grenades <= 0 && ownerPlayer != null) ownerPlayer.ShowMessage("Geen granaten meer (je krijgt er nieuwe bij de volgende golf)", 1.5f);
            return;
        }
        Grenades--;
        Vector3 pos = fpsCamera.transform.position + fpsCamera.transform.forward * 0.6f + Vector3.down * 0.15f;
        Vector3 vel = fpsCamera.transform.forward * throwForce + Vector3.up * 3f;
        Grenade.Throw(pos, vel, ownerPlayer);
        SoundManager.Play(Sfx.Empty, transform.position, 0.6f, 0.05f, 0.5f);
    }

    // Nieuwe golf: granaten erbij
    public void RefillGrenades()
    {
        Grenades = Mathf.Min(maxGrenades, Grenades + grenadesPerWave);
    }

    // ---------- Pack-a-Punch ----------

    // Upgradet het wapen in je hand. Geeft false als dat niet kan.
    public bool UpgradeCurrentWeapon()
    {
        WeaponSlot s = Cur;
        if (s == null || s.data.packAPunched) return false;

        WeaponData up = s.data.MakeUpgraded();
        Destroy(s.root);
        WeaponSlot fresh = CreateSlot(up);
        fresh.ammo = up.magazineSize;
        fresh.reserve = up.maxReserveAmmo;
        slots[current] = fresh;
        SelectSlot(current, true);
        return true;
    }

    // Alle wapens helemaal vol (power-up "Volle munitie")
    public void RefillAllWeapons()
    {
        foreach (WeaponSlot slot in slots)
        {
            slot.ammo = slot.data.magazineSize;
            slot.reserve = slot.data.maxReserveAmmo;
        }
        IsReloading = false;
        ReloadProgress = 0f;
    }

    // Munitie erbij voor je huidige wapen (van een pickup). Geeft false als je al vol zit.
    public bool AddReserveAmmo(int amount)
    {
        WeaponSlot s = Cur;
        if (s == null || infiniteReserve || s.reserve >= s.data.maxReserveAmmo) return false;

        // Munitiekist geeft ongeveer 2 magazijnen, maar minstens "amount" bij kleine wapens
        int add = Mathf.Max(s.data.magazineSize * 2, Mathf.Min(amount, s.data.maxReserveAmmo / 2));
        s.reserve = Mathf.Min(s.reserve + add, s.data.maxReserveAmmo);
        return true;
    }

    // ---------- Schieten ----------

    public bool TryShoot(Vector3 origin, Vector3 direction)
    {
        WeaponSlot s = Cur;
        if (s == null || IsReloading || switchTimer > 0f) return false;
        if (Time.time < nextFireTime) return false;

        WeaponData w = s.data;

        if (s.ammo <= 0)
        {
            if (HasReserve)
            {
                StartReload();
            }
            else
            {
                nextFireTime = Time.time + 0.35f;
                SoundManager.Play(Sfx.Empty, transform.position);

                // Helemaal leeg? Dan automatisch je andere wapen pakken (als dat nog munitie heeft)
                int other = SlotWithAmmo();
                if (other >= 0 && other != current && lastStandSlot == null)
                {
                    SelectSlot(other);
                    if (ownerPlayer != null) ownerPlayer.ShowMessage($"{s.data.weaponName} is leeg - je pakt je {slots[other].data.weaponName}", 2.5f);
                }
            }
            return false;
        }

        // Pistool (niet automatisch): zo snel schieten als je kunt klikken ("trigger finger"),
        // met een heel korte pauze zodat één klik nooit twee schoten wordt
        bool triggerFinger = w.style == WeaponStyle.Pistol && !w.automatic;
        float cooldown = 1f / (w.fireRate * fireRateMultiplier);
        nextFireTime = Time.time + (triggerFinger ? Mathf.Min(cooldown, 0.06f) : cooldown);
        if (!PowerUps.InfiniteAmmo) s.ammo--;   // power-up: munitie gaat niet op
        SoundManager.Play(Sfx.Shoot, transform.position, w.shotVolume, 0.06f, w.soundPitch);

        recoilOffset = Mathf.Min(recoilOffset + w.recoilKick, 0.2f);
        recoilRotation = Mathf.Min(recoilRotation + w.recoilAngle * (IsAiming ? 0.5f : 1f), 20f);
        muzzleFlashUntil = Time.time + 0.05f;

        // Waar richt je op?
        Vector3 aimPoint = origin + direction * 150f;
        float nearest = 150f;
        foreach (RaycastHit hit in Physics.RaycastAll(origin, direction, 150f, hitLayers, QueryTriggerInteraction.Collide))
        {
            // Onzichtbare muren, ramen en losse triggers niet meetellen
            if (hit.collider.GetComponent<WindowBarricade>() != null || hit.collider.GetComponent<InvisibleWall>() != null) continue;
            if (hit.collider.isTrigger && hit.collider.GetComponentInParent<Health>() == null) continue;
            if (owner != null && hit.collider.transform.IsChildOf(owner)) continue;
            if (hit.distance < nearest)
            {
                nearest = hit.distance;
                aimPoint = hit.point;
            }
        }

        // Door het vizier: kogel komt recht uit het midden van je beeld
        Vector3 spawnPos = (IsScoped || s.muzzle == null) ? origin + direction * 0.3f : s.muzzle.position;
        Vector3 baseDir = aimPoint - spawnPos;
        if (baseDir.magnitude < 1f) baseDir = direction;
        baseDir.Normalize();

        float spread = w.spread * (IsAiming ? 0.4f : 1f);
        int pellets = Mathf.Max(1, w.bulletsPerShot);

        // Staat een vijand vlak voor (of half in) je? Dan raak je hem direct
        if (PointBlankHit(origin, direction, w.damage * pellets)) return true;

        for (int i = 0; i < pellets; i++)
        {
            Vector3 dir = spread > 0f ? ApplySpread(baseDir, spread) : baseDir;
            Bullet.Spawn(spawnPos, dir, w.bulletSpeed, w.damage, 3f,
                         owner, false, w.bulletColor, hitMarkerColor, hitLayers, w.splashRadius);
        }

        return true;
    }

    // Een kogel kan een vijand niet raken als je camera al in zijn raakvlak zit.
    // Daarom kijken we eerst of er een vijand vlak voor je loop staat.
    bool PointBlankHit(Vector3 origin, Vector3 direction, float damage)
    {
        Collider[] near = Physics.OverlapSphere(origin + direction * 0.6f, 0.55f, hitLayers, QueryTriggerInteraction.Collide);
        Health best = null;
        float bestDist = float.MaxValue;
        foreach (Collider c in near)
        {
            Enemy e = c.GetComponentInParent<Enemy>();
            if (e == null) continue;
            Health h = e.GetComponent<Health>();
            if (h == null || h.IsDead) continue;
            Vector3 to = e.transform.position - origin;
            to.y = 0f;
            Vector3 flatDir = new Vector3(direction.x, 0f, direction.z).normalized;
            if (to.sqrMagnitude > 0.01f && Vector3.Dot(to.normalized, flatDir) < 0.2f) continue;   // niet achter je
            float d = to.magnitude;
            if (d < bestDist) { bestDist = d; best = h; }
        }
        if (best == null) return false;

        Vector3 point = origin + direction * 0.6f;
        float before = best.CurrentHealth;
        best.TakeDamage(damage, ownerPlayer, false);
        float dealt = before - Mathf.Max(best.CurrentHealth, 0f);
        if (ownerPlayer != null && ownerPlayer.Stats != null) ownerPlayer.Stats.DamageDone += dealt;
        RegisterHit(best.IsDead);
        DamageNumbers.Show(fpsCamera, best, point, dealt, best.IsDead);
        SoundManager.Play(Sfx.Hit, point, 0.7f);
        return true;
    }

    static Vector3 ApplySpread(Vector3 direction, float angle)
    {
        Vector2 r = Random.insideUnitCircle * angle;
        return Quaternion.LookRotation(direction) * Quaternion.Euler(r.y, r.x, 0f) * Vector3.forward;
    }

    // ---------- Richten, terugslag en animaties ----------

    void UpdateAimAndRecoil(float dt)
    {
        WeaponData w = CurrentWeapon;
        float aimFov = w != null ? w.aimFov : 35f;

        aimBlend = Mathf.MoveTowards(aimBlend, IsAiming ? 1f : 0f, aimSpeed * dt);
        float smooth = Mathf.SmoothStep(0f, 1f, aimBlend);

        if (fpsCamera != null) fpsCamera.fieldOfView = Mathf.Lerp(normalFov, aimFov, smooth);

        recoilOffset = Mathf.Lerp(recoilOffset, 0f, recoilRecovery * dt);
        recoilRotation = Mathf.Lerp(recoilRotation, 0f, recoilRecovery * dt);

        float reloadDip = IsReloading ? Mathf.Sin(ReloadProgress * Mathf.PI) : 0f;
        float switchDip = switchTime > 0f ? switchTimer / switchTime : 0f;

        if (weaponRoot != null)
        {
            weaponRoot.localPosition = Vector3.Lerp(hipPosition, aimPosition, smooth)
                                       + Vector3.back * recoilOffset
                                       + Vector3.down * (0.12f * reloadDip + 0.3f * switchDip);
            weaponRoot.localRotation = Quaternion.Euler(-recoilRotation + 40f * reloadDip + 30f * switchDip, 0f, -25f * reloadDip);

            // Door een vizier kijk je niet tegen je eigen wapen aan
            bool knockedOut = ownerHealth != null && ownerHealth.IsDead && lastStandSlot == null;
            bool showWeapon = !IsScoped && !IsMeleeing && !knockedOut;
            if (weaponRoot.gameObject.activeSelf != showWeapon) weaponRoot.gameObject.SetActive(showWeapon);
        }
    }

    // ---------- Wapen bouwen (3D-model of blokjes) ----------

    // Bouwt het uiterlijk van een wapen onder "parent" en geeft het punt terug waar de kogels uitkomen.
    // Wordt ook gebruikt door de wapenkasten.
    public static Transform BuildWeaponVisual(Transform parent, WeaponData w)
    {
        Transform muzzle;

        if (w.modelPrefab != null)
        {
            GameObject model = Instantiate(w.modelPrefab, parent);
            model.transform.localPosition = w.modelPosition;
            model.transform.localRotation = Quaternion.Euler(w.modelRotation);
            model.transform.localScale = Vector3.one * w.modelScale;
            StripPhysics(model);

            muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(parent, false);
            muzzle.localPosition = w.muzzlePosition;
            return muzzle;
        }

        // Model uit de WeaponModels-lijst (automatisch op maat gemaakt)
        WeaponModels.Entry entry = WeaponModels.Find(w.weaponName.Replace(" ++", ""));
        if (entry != null)
        {
            GameObject model = Instantiate(entry.model, parent);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(entry.rotation);
            model.transform.localScale = Vector3.one;
            StripPhysics(model);

            Bounds lb = LocalBounds(parent, model);
            float scale = entry.length / Mathf.Max(lb.size.z, 0.001f);
            model.transform.localScale = Vector3.one * scale;
            model.transform.localPosition = -lb.center * scale; // midden van het wapen op het nulpunt

            muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(parent, false);
            muzzle.localPosition = new Vector3(0f, 0f, entry.length / 2f); // voorkant van de loop
            return muzzle;
        }

        Material body = MakeColorMaterial(w.bodyColor, false);
        Material accent = MakeColorMaterial(w.accentColor, false);
        Vector3 muzzlePos;

        switch (w.style)
        {
            case WeaponStyle.Pistol:
                CreatePart(parent, "Body", new Vector3(0f, 0f, 0.05f), new Vector3(0.05f, 0.08f, 0.2f), body, Quaternion.identity);
                CreatePart(parent, "Grip", new Vector3(0f, -0.08f, -0.02f), new Vector3(0.045f, 0.12f, 0.06f), body, Quaternion.Euler(15f, 0f, 0f));
                CreatePart(parent, "Barrel", new Vector3(0f, 0.015f, 0.18f), new Vector3(0.03f, 0.03f, 0.08f), accent, Quaternion.identity);
                muzzlePos = new Vector3(0f, 0.015f, 0.23f);
                break;

            case WeaponStyle.SMG:
                CreatePart(parent, "Body", new Vector3(0f, 0f, 0.05f), new Vector3(0.06f, 0.09f, 0.28f), body, Quaternion.identity);
                CreatePart(parent, "Barrel", new Vector3(0f, 0.01f, 0.25f), new Vector3(0.03f, 0.03f, 0.12f), accent, Quaternion.identity);
                CreatePart(parent, "Grip", new Vector3(0f, -0.08f, -0.05f), new Vector3(0.045f, 0.11f, 0.05f), body, Quaternion.Euler(15f, 0f, 0f));
                CreatePart(parent, "Magazine", new Vector3(0f, -0.11f, 0.08f), new Vector3(0.04f, 0.17f, 0.05f), accent, Quaternion.identity);
                muzzlePos = new Vector3(0f, 0.01f, 0.32f);
                break;

            case WeaponStyle.Shotgun:
                CreatePart(parent, "Body", new Vector3(0f, 0f, 0f), new Vector3(0.07f, 0.09f, 0.35f), body, Quaternion.identity);
                CreatePart(parent, "Barrel", new Vector3(0f, 0.03f, 0.3f), new Vector3(0.05f, 0.05f, 0.35f), accent, Quaternion.identity);
                CreatePart(parent, "Pump", new Vector3(0f, -0.025f, 0.25f), new Vector3(0.065f, 0.05f, 0.12f), accent, Quaternion.identity);
                CreatePart(parent, "Grip", new Vector3(0f, -0.09f, -0.1f), new Vector3(0.05f, 0.12f, 0.06f), body, Quaternion.Euler(15f, 0f, 0f));
                CreatePart(parent, "Stock", new Vector3(0f, -0.02f, -0.24f), new Vector3(0.05f, 0.08f, 0.15f), accent, Quaternion.identity);
                muzzlePos = new Vector3(0f, 0.03f, 0.48f);
                break;

            case WeaponStyle.Sniper:
                CreatePart(parent, "Body", new Vector3(0f, 0f, 0f), new Vector3(0.06f, 0.09f, 0.45f), body, Quaternion.identity);
                CreatePart(parent, "Barrel", new Vector3(0f, 0.015f, 0.42f), new Vector3(0.03f, 0.03f, 0.4f), accent, Quaternion.identity);
                CreatePart(parent, "Scope", new Vector3(0f, 0.085f, 0.02f), new Vector3(0.045f, 0.045f, 0.2f), accent, Quaternion.identity);
                CreatePart(parent, "Grip", new Vector3(0f, -0.09f, -0.1f), new Vector3(0.05f, 0.12f, 0.06f), body, Quaternion.Euler(15f, 0f, 0f));
                CreatePart(parent, "Stock", new Vector3(0f, -0.02f, -0.3f), new Vector3(0.05f, 0.1f, 0.18f), accent, Quaternion.identity);
                muzzlePos = new Vector3(0f, 0.015f, 0.62f);
                break;

            default: // Rifle
                CreatePart(parent, "Body", new Vector3(0f, 0f, 0f), new Vector3(0.07f, 0.1f, 0.4f), body, Quaternion.identity);
                CreatePart(parent, "Barrel", new Vector3(0f, 0.015f, 0.28f), new Vector3(0.035f, 0.035f, 0.2f), accent, Quaternion.identity);
                CreatePart(parent, "Grip", new Vector3(0f, -0.09f, -0.1f), new Vector3(0.05f, 0.12f, 0.06f), body, Quaternion.Euler(15f, 0f, 0f));
                CreatePart(parent, "Magazine", new Vector3(0f, -0.09f, 0.06f), new Vector3(0.045f, 0.12f, 0.07f), accent, Quaternion.identity);
                CreatePart(parent, "Sight", new Vector3(0f, 0.065f, -0.05f), new Vector3(0.02f, 0.03f, 0.06f), accent, Quaternion.identity);
                muzzlePos = new Vector3(0f, 0.015f, 0.39f);
                break;
        }

        muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(parent, false);
        muzzle.localPosition = muzzlePos;
        return muzzle;
    }

    static void CreatePart(Transform parent, string partName, Vector3 position, Vector3 scale, Material material, Quaternion rotation)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = partName;
        DestroyImmediate(part.GetComponent<Collider>());

        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localRotation = rotation;
        part.transform.localScale = scale;

        Renderer r = part.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // Afmetingen van een model, gemeten in de ruimte van "space"
    static Bounds LocalBounds(Transform space, GameObject model)
    {
        bool found = false;
        Bounds result = new Bounds(Vector3.zero, Vector3.zero);

        void Add(Bounds meshBounds, Transform t)
        {
            Vector3 c = meshBounds.center, e = meshBounds.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                Vector3 p = space.InverseTransformPoint(t.TransformPoint(corner));
                if (!found) { result = new Bounds(p, Vector3.zero); found = true; }
                else result.Encapsulate(p);
            }
        }

        foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh != null) Add(mf.sharedMesh.bounds, mf.transform);
        }
        foreach (SkinnedMeshRenderer sr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (sr.sharedMesh != null) Add(sr.sharedMesh.bounds, sr.transform);
        }

        if (!found) result = new Bounds(Vector3.zero, Vector3.one);
        return result;
    }

    // Haalt botsingen/natuurkunde uit een 3D-model, zodat het je eigen kogels niet tegenhoudt
    public static void StripPhysics(GameObject model)
    {
        foreach (Rigidbody rb in model.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
        foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    // ---------- Materialen ----------

    private static Material baseMaterial;

    private static Material glowMaterial;

    // Maakt een gekleurd materiaal op basis van Unity's standaardmateriaal (werkt altijd, nooit roze).
    public static Material MakeColorMaterial(Color color, bool glow)
    {
        if (baseMaterial == null)
        {
            // In de .exe zit alleen wat Unity "gebruikt" ziet. Daarom staan er twee kant-en-klare
            // materialen in Assets/Resources/CoopShooter (de bouwknop maakt ze), zodat de juiste
            // URP-shader altijd meegaat. Anders worden zelfgemaakte muren roze.
            baseMaterial = Resources.Load<Material>("CoopShooter/BaseLit");
            glowMaterial = Resources.Load<Material>("CoopShooter/GlowLit");

            if (baseMaterial == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit != null) baseMaterial = new Material(lit);
                else
                {
                    GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    baseMaterial = temp.GetComponent<Renderer>().sharedMaterial;
                    DestroyImmediate(temp);
                }
            }
        }

        Material mat = new Material(glow && glowMaterial != null ? glowMaterial : baseMaterial);
        mat.color = color;

        if (glow)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 3f);
        }

        return mat;
    }

    // ---------- Hitmarker ----------

    // Wordt aangeroepen door een kogel van dit wapen die iets met levens raakt
    public void RegisterHit(bool kill)
    {
        lastHitTime = Time.time;
        lastHitWasKill = kill;
    }

    void DrawHitMarker(float x, float y, float s)
    {
        float since = Time.time - lastHitTime;
        if (since > 0.2f) return;

        Color c = lastHitWasKill ? new Color(1f, 0.2f, 0.2f) : Color.white;
        c.a = 1f - since / 0.2f;
        GUI.color = c;

        Matrix4x4 old = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, new Vector2(x, y));
        float gap = 7f * s, len = 9f * s, t = 3f * s;
        GUI.DrawTexture(new Rect(x - gap - len, y - t / 2f, len, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(x + gap, y - t / 2f, len, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(x - t / 2f, y - gap - len, t, len), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(x - t / 2f, y + gap, t, len), Texture2D.whiteTexture);
        GUI.matrix = old;
        GUI.color = Color.white;
    }

    // ---------- Sniper-vizier ----------

    private static Texture2D scopeTexture;

    // Zwart plaatje met een rond doorzichtig gat in het midden
    static Texture2D ScopeTexture()
    {
        if (scopeTexture != null) return scopeTexture;

        int size = 512;
        scopeTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        scopeTexture.wrapMode = TextureWrapMode.Clamp;
        Color[] pixels = new Color[size * size];
        float c = (size - 1) / 2f;
        float radius = size * 0.47f;
        float edge = size * 0.015f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                float a = Mathf.Clamp01((d - radius) / edge);
                pixels[y * size + x] = new Color(0f, 0f, 0f, a);
            }
        }

        scopeTexture.SetPixels(pixels);
        scopeTexture.Apply();
        return scopeTexture;
    }

    void DrawScope(Rect r, float s)
    {
        float d = Mathf.Min(r.width, r.height);
        Rect sq = new Rect(r.center.x - d / 2f, r.center.y - d / 2f, d, d);

        GUI.DrawTexture(sq, ScopeTexture());

        // Zwarte randen naast het ronde gat
        GUI.color = Color.black;
        GUI.DrawTexture(new Rect(r.x, r.y, sq.x - r.x + 1f, r.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(sq.xMax - 1f, r.y, r.xMax - sq.xMax + 1f, r.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, sq.y - r.y + 1f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.x, sq.yMax - 1f, r.width, r.yMax - sq.yMax + 1f), Texture2D.whiteTexture);

        // Dradenkruis
        float t = 2f * s;
        GUI.DrawTexture(new Rect(sq.x, r.center.y - t / 2f, d, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.center.x - t / 2f, sq.y, t, d), Texture2D.whiteTexture);

        // Rood puntje in het midden
        GUI.color = new Color(1f, 0.15f, 0.15f);
        float dot = 5f * s;
        GUI.DrawTexture(new Rect(r.center.x - dot / 2f, r.center.y - dot / 2f, dot, dot), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    // ---------- Richtkruis (wordt groter bij meer spreiding) ----------

    void OnGUI()
    {
        if (fpsCamera == null) return;
        if (GameManager.InputBlocked || (ownerHealth != null && ownerHealth.IsDead && lastStandSlot == null)) return;

        Rect r = GameManager.GuiRect(fpsCamera);
        float s = Mathf.Max(Screen.height / 1080f, 0.5f);
        float x = r.center.x;
        float y = r.center.y;

        if (IsScoped)
        {
            DrawScope(r, s);
            DrawHitMarker(x, y, s);
            return;
        }

        DrawHitMarker(x, y, s);
        if (!showCrosshair) return;

        if (aimBlend > 0.5f && (CurrentWeapon == null || CurrentWeapon.spread < 3f))
        {
            float dot = 4f * s;
            GUI.DrawTexture(new Rect(x - dot / 2f, y - dot / 2f, dot, dot), Texture2D.whiteTexture);
            return;
        }

        float spread = CurrentWeapon != null ? CurrentWeapon.spread * (aimBlend > 0.5f ? 0.4f : 1f) : 1f;
        float gap = (4f + spread * 5f) * s;
        float len = 9f * s;
        float t = 3f * s;

        GUI.DrawTexture(new Rect(x - gap - len, y - t / 2f, len, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(x + gap, y - t / 2f, len, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(x - t / 2f, y - gap - len, t, len), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(x - t / 2f, y + gap, t, len), Texture2D.whiteTexture);
    }
}
