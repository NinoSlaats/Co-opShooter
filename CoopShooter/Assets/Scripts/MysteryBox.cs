using System.Collections.Generic;
using UnityEngine;

// De Mystery Box (zoals in Call of Duty Zombies):
// betaal punten, het deksel gaat open, er draaien wapens boven de kist en je krijgt er één willekeurig.
// Pak het wapen binnen een paar seconden (E / Driehoek), anders gaat de kist weer dicht.
// Soms komt er een teddybeer uit: dan krijg je je punten terug en verhuist de box naar een andere plek.
//
// Wordt automatisch neergezet door de ArenaBuilder (één box, met een paar plekken waar hij kan staan).
public class MysteryBox : BuyStation
{
    public int price = 950;
    public float spinTime = 4.5f;        // hoe lang de wapens ronddraaien
    public float takeTime = 9f;          // hoe lang je hebt om het wapen te pakken
    [Range(0f, 1f)] public float moveChance = 0.15f; // kans op de teddybeer
    public int safeSpins = 3;            // de eerste keren verhuist hij nooit
    public bool randomStartLocation = false; // uit = de box begint elk potje op dezelfde plek
    public List<WeaponData> weaponPool = new List<WeaponData>();
    public bool includeSpecials = true;  // zeldzame speciale wapens (raketwerper, kruisboog, minigun)

    private enum State { Idle, Spinning, Ready, Moving }
    private State state = State.Idle;

    private readonly List<Vector3> locations = new List<Vector3>();
    private readonly List<Quaternion> rotations = new List<Quaternion>();
    private int current;

    private PlayerMovement buyer;
    private WeaponData result;
    private bool teddy;
    private float stateStart;
    private int spins;

    private Transform body;
    private Transform lidPivot;
    private Transform preview;
    private Light insideLight;
    private float nextSwap;
    private WeaponData shown;

    public override Color MapColor => new Color(0.4f, 0.9f, 1f);
    public override bool Visible => state != State.Moving;

    // ---------- Maken ----------

    public static MysteryBox Create(List<Vector3> worldPositions, List<Quaternion> worldRotations, List<WeaponData> pool)
    {
        GameObject go = new GameObject("MysteryBox");
        MysteryBox box = go.AddComponent<MysteryBox>();
        box.locations.AddRange(worldPositions);
        box.rotations.AddRange(worldRotations);
        box.weaponPool.AddRange(pool);
        if (box.includeSpecials)
            foreach (WeaponData s in WeaponData.Specials()) if (!box.weaponPool.Contains(s)) box.weaponPool.Add(s);
        box.useRange = 2.4f;
        box.BuildVisual();
        box.MoveTo(0);
        return box;
    }

    void Start()
    {
        if (randomStartLocation && locations.Count > 1) MoveTo(Random.Range(0, locations.Count));
    }

    void MoveTo(int index)
    {
        current = index;
        transform.position = locations[index];
        transform.rotation = rotations[index];
    }

    // ---------- Kopen en pakken ----------

    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        int points = GameManager.Instance != null ? GameManager.Instance.Points : 0;
        affordable = true;

        switch (state)
        {
            case State.Idle:
                affordable = points >= price;
                return $"Mystery Box openen ({price} punten)";
            case State.Ready:
                if (teddy) return "";
                if (p != buyer) return $"(wapen van {buyer.playerName})";
                return $"{result.weaponName} pakken";
            default:
                return "";
        }
    }

    public override void TryBuy(PlayerMovement p)
    {
        if (state == State.Idle)
        {
            if (GameManager.Instance == null || !GameManager.Instance.SpendPoints(price, p))
            {
                p.ShowMessage("Niet genoeg punten!");
                SoundManager.Play(Sfx.Empty, transform.position);
                return;
            }

            buyer = p;
            spins++;
            teddy = spins > safeSpins && locations.Count > 1 && Random.value < moveChance;
            result = PickWeapon(p);
            Achievements.Add("box", 1);
            SetState(State.Spinning);
            SoundManager.Play(Sfx.WaveStart, transform.position, 0.8f);
            return;
        }

        if (state == State.Ready && !teddy && p == buyer)
        {
            Gun gun = p.GetComponentInChildren<Gun>();
            if (gun != null) gun.GiveWeapon(result);
            if (result.special)
            {
                foreach (PlayerMovement pl in PlayerMovement.All)
                    pl.ShowMessage(pl == p ? $"ZELDZAAM WAPEN: {result.weaponName}!" : $"{p.playerName} heeft een zeldzaam wapen: {result.weaponName}!", 3.5f);
                Achievements.Unlock("zeldzaam");
            }
            else p.ShowMessage($"{result.weaponName}!");
            SoundManager.Play(Sfx.Pickup, transform.position);
            SetState(State.Idle);
        }
    }

    WeaponData PickWeapon(PlayerMovement p)
    {
        if (weaponPool.Count == 0) return WeaponData.Defaults()[0];

        // Liefst een wapen dat de speler nog niet heeft
        Gun gun = p.GetComponentInChildren<Gun>();
        List<WeaponData> options = new List<WeaponData>();
        foreach (WeaponData w in weaponPool)
        {
            if (gun == null || !gun.HasWeapon(w)) options.Add(w);
        }
        if (options.Count == 0) options.AddRange(weaponPool);

        // Speciale wapens komen veel minder vaak (boxChance per wapen)
        float total = 0f;
        foreach (WeaponData w in options) total += Mathf.Max(0.001f, w.boxChance);
        float roll = Random.value * total;
        foreach (WeaponData w in options)
        {
            roll -= Mathf.Max(0.001f, w.boxChance);
            if (roll <= 0f) return w;
        }
        return options[options.Count - 1];
    }

    void SetState(State s)
    {
        state = s;
        stateStart = Time.time;
    }

    // ---------- Elke frame ----------

    void Update()
    {
        float t = Time.time - stateStart;
        float lidTarget = state == State.Idle || state == State.Moving ? 0f : -105f;
        float lidAngle = Mathf.MoveTowardsAngle(lidPivot.localEulerAngles.x, lidTarget, 300f * Time.deltaTime);
        lidPivot.localRotation = Quaternion.Euler(lidAngle, 0f, 0f);

        insideLight.intensity = Mathf.MoveTowards(insideLight.intensity, state == State.Idle ? 0.8f : 4f, 8f * Time.deltaTime);

        switch (state)
        {
            case State.Idle:
                ShowPreview(null);
                break;

            case State.Spinning:
                // Wapen stijgt langzaam op en wisselt steeds langzamer
                preview.localPosition = new Vector3(0f, Mathf.Lerp(0.75f, 1.45f, t / spinTime), 0f);
                if (Time.time >= nextSwap)
                {
                    float progress = t / spinTime;
                    nextSwap = Time.time + Mathf.Lerp(0.06f, 0.35f, progress * progress);
                    ShowPreview(weaponPool.Count > 0 ? weaponPool[Random.Range(0, weaponPool.Count)] : null);
                    SoundManager.Play(Sfx.MenuSelect, transform.position, 0.35f, 0.15f);
                }
                if (t >= spinTime)
                {
                    if (teddy)
                    {
                        ShowTeddy();
                        foreach (PlayerMovement pl in PlayerMovement.All) pl.ShowMessage("Teddybeer! De Mystery Box verhuist...", 3f);
                        SoundManager.Play2D(Sfx.GameOver, 0.7f);
                    }
                    else
                    {
                        ShowPreview(result);
                        SoundManager.Play(Sfx.Pickup, transform.position);
                    }
                    SetState(State.Ready);
                }
                break;

            case State.Ready:
                // Het wapen zakt langzaam terug: schiet op!
                float sink = t / takeTime;
                preview.localPosition = new Vector3(0f, Mathf.Lerp(1.45f, 0.8f, sink), 0f);
                if (teddy && t >= 1.5f)
                {
                    // Punten terug, en weg
                    if (GameManager.Instance != null) GameManager.Instance.AddPoints(price);
                    SetState(State.Moving);
                }
                else if (!teddy && t >= takeTime)
                {
                    SetState(State.Idle);
                }
                break;

            case State.Moving:
                // Omhoog vliegen en verdwijnen, dan op een nieuwe plek verschijnen
                if (t < 2f)
                {
                    body.localPosition = Vector3.up * (t * t * 3f);
                    body.localScale = Vector3.one * Mathf.Lerp(1f, 0.2f, t / 2f);
                    ShowPreview(null);
                }
                else if (t < 5f)
                {
                    body.gameObject.SetActive(false);
                }
                else
                {
                    int next = current;
                    for (int i = 0; i < 10 && next == current; i++) next = Random.Range(0, locations.Count);
                    MoveTo(next);
                    body.localPosition = Vector3.zero;
                    body.localScale = Vector3.one;
                    body.gameObject.SetActive(true);
                    spins = 0;
                    foreach (PlayerMovement pl in PlayerMovement.All) pl.ShowMessage("De Mystery Box staat op een nieuwe plek!", 3f);
                    SetState(State.Idle);
                }
                break;
        }

        if (preview != null) preview.Rotate(Vector3.up, 30f * Time.deltaTime, Space.Self);
    }

    void ShowPreview(WeaponData w)
    {
        if (w == shown && preview.childCount > 0 == (w != null)) return;
        shown = w;
        for (int i = preview.childCount - 1; i >= 0; i--) Destroy(preview.GetChild(i).gameObject);
        if (w == null) return;

        GameObject holder = new GameObject("Wapen");
        holder.transform.SetParent(preview, false);
        holder.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); // langs de kist
        holder.transform.localScale = Vector3.one * 2f;
        Gun.BuildWeaponVisual(holder.transform, w);
    }

    void ShowTeddy()
    {
        ShowPreview(null);
        shown = null;
        Material fur = Gun.MakeColorMaterial(new Color(0.55f, 0.35f, 0.2f), false);
        Material eye = Gun.MakeColorMaterial(Color.black, false);
        GameObject holder = new GameObject("Teddy");
        holder.transform.SetParent(preview, false);
        Part(holder.transform, PrimitiveType.Sphere, new Vector3(0f, 0f, 0f), new Vector3(0.45f, 0.5f, 0.4f), fur);
        Part(holder.transform, PrimitiveType.Sphere, new Vector3(0f, 0.38f, 0f), Vector3.one * 0.32f, fur);
        Part(holder.transform, PrimitiveType.Sphere, new Vector3(-0.13f, 0.52f, 0f), Vector3.one * 0.12f, fur);
        Part(holder.transform, PrimitiveType.Sphere, new Vector3(0.13f, 0.52f, 0f), Vector3.one * 0.12f, fur);
        Part(holder.transform, PrimitiveType.Sphere, new Vector3(-0.06f, 0.42f, 0.14f), Vector3.one * 0.05f, eye);
        Part(holder.transform, PrimitiveType.Sphere, new Vector3(0.06f, 0.42f, 0.14f), Vector3.one * 0.05f, eye);
    }

    // ---------- Uiterlijk ----------

    void BuildVisual()
    {
        Material wood = Gun.MakeColorMaterial(new Color(0.35f, 0.22f, 0.12f), false);
        Material gold = Gun.MakeColorMaterial(new Color(0.9f, 0.7f, 0.25f), false);
        Material glow = Gun.MakeColorMaterial(new Color(0.4f, 0.9f, 1f), true);

        body = new GameObject("Kist").transform;
        body.SetParent(transform, false);

        // Kist (met botsing)
        GameObject chest = GameObject.CreatePrimitive(PrimitiveType.Cube);
        chest.name = "Chest";
        chest.transform.SetParent(body, false);
        chest.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        chest.transform.localScale = new Vector3(1.5f, 0.7f, 0.8f);
        chest.GetComponent<Renderer>().sharedMaterial = wood;

        // Gouden randen
        Part(body, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0f), new Vector3(1.54f, 0.06f, 0.84f), gold);
        Part(body, PrimitiveType.Cube, new Vector3(-0.72f, 0.35f, 0f), new Vector3(0.08f, 0.72f, 0.84f), gold);
        Part(body, PrimitiveType.Cube, new Vector3(0.72f, 0.35f, 0f), new Vector3(0.08f, 0.72f, 0.84f), gold);
        Part(body, PrimitiveType.Cube, new Vector3(0f, 0.4f, 0.41f), new Vector3(0.18f, 0.22f, 0.04f), gold); // slot

        // Gloeiende binnenkant
        Part(body, PrimitiveType.Cube, new Vector3(0f, 0.705f, 0f), new Vector3(1.4f, 0.01f, 0.7f), glow);

        // Deksel dat open kan
        lidPivot = new GameObject("DekselScharnier").transform;
        lidPivot.SetParent(body, false);
        lidPivot.localPosition = new Vector3(0f, 0.7f, -0.4f);
        Part(lidPivot, PrimitiveType.Cube, new Vector3(0f, 0.06f, 0.4f), new Vector3(1.54f, 0.12f, 0.84f), wood);
        Part(lidPivot, PrimitiveType.Cube, new Vector3(0f, 0.13f, 0.4f), new Vector3(0.3f, 0.02f, 0.84f), gold);

        // Licht uit de kist
        GameObject lightGo = new GameObject("Gloed");
        lightGo.transform.SetParent(body, false);
        lightGo.transform.localPosition = new Vector3(0f, 1.1f, 0f);
        insideLight = lightGo.AddComponent<Light>();
        insideLight.type = LightType.Point;
        insideLight.color = new Color(0.4f, 0.9f, 1f);
        insideLight.range = 6f;
        insideLight.intensity = 0.8f;
        insideLight.shadows = LightShadows.None;

        // Lichtstraal omhoog (van ver te zien)
        GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        DestroyImmediate(beam.GetComponent<Collider>());
        beam.name = "Lichtstraal";
        beam.transform.SetParent(body, false);
        beam.transform.localPosition = new Vector3(0f, 12f, 0f);
        beam.transform.localScale = new Vector3(0.25f, 12f, 0.25f);
        Renderer br = beam.GetComponent<Renderer>();
        br.sharedMaterial = glow;
        br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // Plek voor het ronddraaiende wapen
        preview = new GameObject("Preview").transform;
        preview.SetParent(body, false);
        preview.localPosition = new Vector3(0f, 0.8f, 0f);
    }

    static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject p = GameObject.CreatePrimitive(type);
        DestroyImmediate(p.GetComponent<Collider>());
        p.transform.SetParent(parent, false);
        p.transform.localPosition = pos;
        p.transform.localScale = scale;
        p.GetComponent<Renderer>().sharedMaterial = mat;
    }
}
