using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

// Ronde minimap rechtsboven in beeld die met je kijkrichting meedraait.
// Je ziet de looproutes (donkergrijs), gebouwen (grijsblauw), obstakels (bruin),
// spelers (pijltjes), vijanden (rode stippen), kasten (vierkantjes) en pickups.
// Tab (toetsenbord) of Share (controller) = grote kaart van het hele speelgebied.
//
// Wordt automatisch toegevoegd aan de GameManager. Wil je de instellingen aanpassen?
// Voeg dit script dan zelf toe aan het GameManager-object.
// Let op: MinimapMask.shader moet in je project staan (in de Scripts-map), anders wordt de kaart vierkant.
public class Minimap : MonoBehaviour
{
    [Header("Weergave")]
    public bool showMinimap = true;
    public float size = 240f;                    // grootte in beeld (bij 1080p)
    public float zoomRadius = 30f;               // kleine kaart: zoveel meter om de speler heen
    public bool rotateWithPlayer = true;         // kaart draait mee (jij kijkt altijd naar boven)
    [Range(0.3f, 0.95f)] public float bigMapSize = 0.8f;
    public int textureSize = 1024;
    public int minimapLayer = 31;                // laag die alleen de minimap ziet (niet voor iets anders gebruiken)

    [Header("Kleuren")]
    public Color backgroundColor = new Color(0.04f, 0.05f, 0.07f);
    public Color walkableColor = new Color(0.22f, 0.25f, 0.3f);
    public Color buildingColor = new Color(0.38f, 0.45f, 0.58f);
    public Color obstacleColor = new Color(0.55f, 0.42f, 0.28f);
    public Color edgeColor = new Color(0.85f, 0.75f, 0.4f);
    public Color enemyColor = new Color(1f, 0.25f, 0.2f);
    public Color bossColor = new Color(0.8f, 0.25f, 1f);
    public Color weaponStationColor = new Color(1f, 0.8f, 0.2f);

    private Camera mapCam;
    private RenderTexture texture;
    private Material maskMaterial;
    private bool built;
    private float nextBuildTry;
    private bool fogWasOn;

    private Texture2D arrowTex;
    private Texture2D dotTex;
    private GUIStyle labelStyle;

    // Huidige weergave (wordt per speler ingesteld tijdens het tekenen)
    private Vector2 viewCenter;   // midden in kaart-coördinaten (0-1)
    private float viewHalf;       // halve breedte in kaart-coördinaten
    private float viewAngle;      // draaiing in graden (0 = noord boven)
    private bool viewRound;

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += BeforeRender;
        RenderPipelineManager.endCameraRendering += AfterRender;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeforeRender;
        RenderPipelineManager.endCameraRendering -= AfterRender;
    }

    void OnDestroy()
    {
        if (texture != null) texture.Release();
    }

    void Update()
    {
        // De looproutekaart kan pas na het starten klaar zijn, dus een paar keer proberen
        if (!built && Time.unscaledTime >= nextBuildTry)
        {
            nextBuildTry = Time.unscaledTime + 1f;
            TryBuild();
        }

    }

    void LateUpdate()
    {
        // Spelerscamera's mogen de minimap-laag niet zien
        int bit = 1 << minimapLayer;
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (p.PlayerCamera != null) p.PlayerCamera.cullingMask &= ~bit;
        }
    }

    // ---------- Minimap opbouwen ----------

    void TryBuild()
    {
        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        if (tri.vertices == null || tri.vertices.Length == 0) return; // nog geen looproutekaart

        GameObject root = new GameObject("MinimapObjects");

        // 1. De looproutes als vlakken
        Mesh mesh = new Mesh();
        mesh.indexFormat = IndexFormat.UInt32;
        Vector3[] verts = new Vector3[tri.vertices.Length];
        for (int i = 0; i < verts.Length; i++) verts[i] = tri.vertices[i] + Vector3.up * 0.05f;
        mesh.vertices = verts;
        mesh.triangles = tri.indices;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        GameObject overlay = new GameObject("Looproutes");
        overlay.layer = minimapLayer;
        overlay.transform.SetParent(root.transform, false);
        overlay.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = overlay.AddComponent<MeshRenderer>();
        mr.sharedMaterial = FlatMaterial(walkableColor);
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;

        // 2. Gebouwen en obstakels als vormen
        BuildObstacles(root.transform);

        // 3. Camera hoog boven het speelgebied die alleen de minimap-laag ziet
        Bounds b = WalkableArea.PlayAreaBounds(mesh.bounds);
        texture = new RenderTexture(textureSize, textureSize, 16);
        texture.name = "MinimapTexture";
        texture.wrapMode = TextureWrapMode.Clamp;

        GameObject camGo = new GameObject("MinimapCamera");
        camGo.transform.SetParent(root.transform, false);
        mapCam = camGo.AddComponent<Camera>();
        mapCam.orthographic = true;
        mapCam.orthographicSize = Mathf.Max(b.extents.x, b.extents.z) * 1.05f;
        float top = Mathf.Max(b.max.y, mesh.bounds.max.y) + 60f;
        mapCam.transform.position = new Vector3(b.center.x, top, b.center.z);
        mapCam.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // noorden (+Z) is boven
        mapCam.clearFlags = CameraClearFlags.SolidColor;
        mapCam.backgroundColor = backgroundColor;
        mapCam.cullingMask = 1 << minimapLayer;
        mapCam.nearClipPlane = 1f;
        mapCam.farClipPlane = top - Mathf.Min(b.min.y, mesh.bounds.min.y) + 20f;
        mapCam.targetTexture = texture;
        mapCam.depth = -10f;

        // 4. Ronde, draaiende weergave (als de shader in het project staat)
        Shader mask = Shader.Find("Hidden/CoopShooter/MinimapMask");
        if (mask != null) maskMaterial = new Material(mask);
        else Debug.LogWarning("Minimap: MinimapMask.shader niet gevonden, de kaart wordt vierkant. Zet het bestand in je Scripts-map.");

        built = true;
    }

    // Maakt voor elke botsing in de map een vlak blok op de minimap
    void BuildObstacles(Transform parent)
    {
        ArenaBuilder arena = ArenaBuilder.Instance;
        if (arena == null) return;
        Transform mapRoot = arena.buildArena ? arena.transform : arena.mapRoot;
        if (mapRoot == null) return;

        Material buildingMat = FlatMaterial(buildingColor);
        Material obstacleMat = FlatMaterial(obstacleColor);

        foreach (Collider col in mapRoot.GetComponentsInChildren<Collider>())
        {
            if (col is TerrainCollider || col.isTrigger) continue;

            Bounds local;
            bool hasLocal = true;
            if (col is MeshCollider mc && mc.sharedMesh != null) local = mc.sharedMesh.bounds;
            else if (col is BoxCollider bc) local = new Bounds(bc.center, bc.size);
            else { local = col.bounds; hasLocal = false; }

            Vector3 worldSize = hasLocal ? Vector3.Scale(local.size, col.transform.lossyScale) : local.size;
            if (Mathf.Abs(worldSize.y) < 0.35f) continue;                         // platte dingen (vloer, lijnen)
            if (Mathf.Abs(worldSize.x) * Mathf.Abs(worldSize.z) < 0.05f) continue; // heel dun (palen)

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyImmediate(box.GetComponent<Collider>());
            box.name = "Obstakel";
            box.layer = minimapLayer;

            if (hasLocal)
            {
                box.transform.SetParent(col.transform, false);
                box.transform.localPosition = local.center;
                box.transform.localRotation = Quaternion.identity;
                box.transform.localScale = local.size;
                box.transform.SetParent(parent, true);
            }
            else
            {
                box.transform.SetParent(parent, false);
                box.transform.position = local.center;
                box.transform.localScale = local.size;
            }

            Renderer r = box.GetComponent<Renderer>();
            r.sharedMaterial = IsBuilding(col.transform) ? buildingMat : obstacleMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }

    static bool IsBuilding(Transform t)
    {
        while (t != null)
        {
            string n = t.name.ToLower();
            if (n.Contains("building") || n.Contains("hangar") || n.Contains("garage") || n.Contains("tower") || n.Contains("wall"))
                return true;
            t = t.parent;
        }
        return false;
    }

    static Material FlatMaterial(Color color)
    {
        Material m = Gun.MakeColorMaterial(color * 0.3f, false);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", color);
        return m;
    }

    // Mist uit tijdens het tekenen van de minimap (anders wordt alles grijs)
    void BeforeRender(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != mapCam) return;
        fogWasOn = RenderSettings.fog;
        RenderSettings.fog = false;
    }

    void AfterRender(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != mapCam) return;
        RenderSettings.fog = fogWasOn;
    }

    // ---------- Tekenen in beeld ----------

    void OnGUI()
    {
        if (!showMinimap || !GameSettings.ShowMinimap || !built || GameManager.InputBlocked) return;
        if (Event.current.type != EventType.Repaint) return;

        if (arrowTex == null) CreateTextures();
        float s = Mathf.Max(Screen.height / 1080f, 0.5f);

        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (p.PlayerCamera == null) continue;
            Rect screen = GameManager.GuiRect(p.PlayerCamera);

            // Tab / Share ingedrukt: grote kaart links, scoreboard rechts (dat tekent de GameManager)
            if (p.Controls != null && p.Controls.OverviewHeld)
            {
                float d = Mathf.Min(screen.width * 0.46f, screen.height * bigMapSize);
                DrawMap(new Rect(screen.x + screen.width * 0.27f - d / 2f, screen.center.y - d / 2f, d, d), p, s, true);
            }
            else
            {
                float d = Mathf.Min(size * s, screen.width * 0.35f);
                DrawMap(new Rect(screen.xMax - d - 20f * s, screen.y + 20f * s, d, d), p, s, false);
            }
        }
    }

    void DrawMap(Rect r, PlayerMovement viewer, float s, bool full)
    {
        // Welk stuk van de kaart, en hoe gedraaid?
        if (full)
        {
            viewCenter = new Vector2(0.5f, 0.5f);
            viewHalf = 0.5f;
            viewAngle = 0f;
            viewRound = false;
        }
        else
        {
            Vector3 c = mapCam.WorldToViewportPoint(viewer.transform.position);
            viewCenter = new Vector2(c.x, c.y);
            viewHalf = zoomRadius / (2f * mapCam.orthographicSize);
            viewAngle = rotateWithPlayer ? Heading(viewer.transform) : 0f;
            viewRound = maskMaterial != null;
        }

        Rect uvRect = new Rect(viewCenter.x - viewHalf, viewCenter.y - viewHalf, viewHalf * 2f, viewHalf * 2f);

        if (viewRound)
        {
            // Rond en draaiend (via de shader)
            float border = 4f * s;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(r.x - border, r.y - border, r.width + border * 2f, r.height + border * 2f), dotTex);
            GUI.color = Color.white;

            maskMaterial.SetVector("_UVRect", new Vector4(uvRect.x, uvRect.y, uvRect.width, uvRect.height));
            maskMaterial.SetFloat("_Rotation", -viewAngle * Mathf.Deg2Rad);
            maskMaterial.SetColor("_Background", backgroundColor);
            maskMaterial.SetColor("_EdgeColor", edgeColor);
            maskMaterial.SetFloat("_Edge", 0.025f);
            Graphics.DrawTexture(r, texture, maskMaterial);
        }
        else
        {
            // Vierkant, noord boven
            float border = 3f * s;
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.DrawTexture(new Rect(r.x - border, r.y - border, r.width + border * 2f, r.height + border * 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTextureWithTexCoords(r, texture, uvRect);
        }

        float icon = Mathf.Clamp(r.width / 26f, 7f * s, 16f * s);

        // Pickups
        foreach (Pickup pk in Pickup.All)
        {
            if (pk == null) continue;
            if (PowerUps.IsPowerUp(pk.type))
            {
                DrawIcon(r, pk.transform.position, dotTex, icon * 1.1f, PowerUps.GetColor(pk.type), 0f, true);
                continue;
            }
            Color c = pk.type == PickupType.Health ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.85f, 0.3f);
            DrawIcon(r, pk.transform.position, dotTex, icon * 0.6f, c, 0f, false);
        }

        // Kasten
        foreach (BuyStation st in BuyStation.All)
        {
            if (st == null || !st.Visible) continue;
            bool box = st is MysteryBox;
            DrawIcon(r, st.transform.position, Texture2D.whiteTexture, icon * (box ? 1.2f : 0.8f), st.MapColor, box ? 45f : 0f, box);
        }

        // Vijanden
        foreach (Enemy e in Enemy.AllEnemies)
        {
            if (e == null) continue;
            // Buiten beeld: klein puntje aan de rand, in de richting waar hij is
            if (e.IsBoss) DrawIcon(r, e.transform.position, dotTex, icon * 1.6f, bossColor, 0f, true, 0.6f);
            else DrawIcon(r, e.transform.position, dotTex, icon * 0.75f, enemyColor, 0f, true, 0.55f);
        }

        // Pings van de spelers (knipperend ruitje)
        foreach (PingSystem.Ping pg in PingSystem.Active)
        {
            if (Mathf.Repeat(Time.time * 3f, 1f) < 0.25f) continue;
            DrawIcon(r, pg.Position, Texture2D.whiteTexture, icon * 1.3f, pg.color, 45f, true, 0.8f);
        }

        // Spelers (pijltje in de kijkrichting; jezelf groter met witte rand; teamgenoot aan de rand als hij ver weg is)
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            float angle = Heading(p.transform) - viewAngle;
            if (p.IsOut) continue;
            Color c = p.IsDown ? Color.gray : p.BodyColor;

            if (p == viewer) DrawIcon(r, p.transform.position, arrowTex, icon * 2f, Color.white, angle, true);
            DrawIcon(r, p.transform.position, arrowTex, icon * (p == viewer ? 1.55f : 1.35f), c, angle, true);
        }

        // Noorden
        if (labelStyle == null) labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        labelStyle.fontSize = Mathf.RoundToInt(16f * s);
        Vector2 north = ToScreen(r, new Vector2(viewCenter.x, viewCenter.y + viewHalf), out _, true);
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.DrawTexture(new Rect(north.x - 11f * s, north.y - 11f * s, 22f * s, 22f * s), dotTex);
        GUI.color = edgeColor;
        GUI.Label(new Rect(north.x - 15f * s, north.y - 15f * s, 30f * s, 30f * s), "N", labelStyle);

        if (full)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.85f);
            GUI.Label(new Rect(r.x, r.yMax + 6f * s, r.width, 30f * s),
                "Grijs = looproute   Blauwgrijs = gebouw   Rood = vijand   Vierkant = kast   Geel = stroom   Bruin = kapot raam   Wit = deur",
                labelStyle);
        }
        GUI.color = Color.white;
    }

    static float Heading(Transform t)
    {
        Vector3 f = t.forward;
        return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
    }

    // Van kaart-coördinaten (0-1) naar een punt op het scherm, rekening houdend met zoom en draaiing
    Vector2 ToScreen(Rect r, Vector2 mapPoint, out bool inside, bool clampToEdge)
    {
        Vector2 local = (mapPoint - viewCenter) / (viewHalf * 2f); // -0.5 .. 0.5

        float a = viewAngle * Mathf.Deg2Rad;
        float cs = Mathf.Cos(a);
        float sn = Mathf.Sin(a);
        Vector2 rot = new Vector2(local.x * cs - local.y * sn, local.x * sn + local.y * cs);

        float limit = 0.46f;
        if (viewRound)
        {
            inside = rot.magnitude <= limit;
            if (!inside && clampToEdge) rot = rot.normalized * limit;
        }
        else
        {
            inside = Mathf.Abs(rot.x) <= 0.5f && Mathf.Abs(rot.y) <= 0.5f;
            if (!inside && clampToEdge) rot = new Vector2(Mathf.Clamp(rot.x, -0.48f, 0.48f), Mathf.Clamp(rot.y, -0.48f, 0.48f));
        }

        return new Vector2(r.center.x + rot.x * r.width, r.center.y - rot.y * r.height);
    }

    void DrawIcon(Rect r, Vector3 world, Texture tex, float iconSize, Color color, float angle, bool clampToEdge, float edgeScale = 1f)
    {
        Vector3 vp = mapCam.WorldToViewportPoint(world);
        Vector2 pos = ToScreen(r, new Vector2(vp.x, vp.y), out bool inside, clampToEdge);
        if (!inside && !clampToEdge) return;

        // Aan de rand (buiten beeld): kleiner en iets doorzichtiger
        if (!inside)
        {
            iconSize *= edgeScale;
            color.a *= 0.8f;
        }

        GUI.color = color;
        Rect icon = new Rect(pos.x - iconSize / 2f, pos.y - iconSize / 2f, iconSize, iconSize);
        if (angle != 0f)
        {
            Matrix4x4 old = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, pos);
            GUI.DrawTexture(icon, tex);
            GUI.matrix = old;
        }
        else
        {
            GUI.DrawTexture(icon, tex);
        }
    }

    // ---------- Plaatjes voor de iconen ----------

    void CreateTextures()
    {
        const int n = 64;
        arrowTex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        dotTex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        Color[] arrow = new Color[n * n];
        Color[] dot = new Color[n * n];
        float c = (n - 1) / 2f;

        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                // Rondje met zachte rand
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                dot[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(c - d));

                // Pijltje: punt boven, inkeping onder
                float t = y / (float)(n - 1);            // 0 onder, 1 boven
                float halfWidth = (1f - t) * c * 0.85f;
                float notch = Mathf.Max(0f, 0.25f - Mathf.Abs(x - c) / n) * n * 0.6f;
                bool inside = Mathf.Abs(x - c) <= halfWidth && y >= 4 + notch;
                arrow[y * n + x] = inside ? Color.white : Color.clear;
            }
        }

        arrowTex.SetPixels(arrow);
        arrowTex.Apply();
        dotTex.SetPixels(dot);
        dotTex.Apply();
    }
}
