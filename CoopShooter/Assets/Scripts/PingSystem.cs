using System.Collections.Generic;
using UnityEngine;

// Pingen: wijs iets aan voor je teamgenoot (F of middelste muisknop / D-pad omhoog).
// Kijk je naar een vijand, kast of plek, dan verschijnt daar een gekleurde markering met de afstand,
// in beeld én op de minimap. Ook neergegane teamgenoten krijgen automatisch een markering.
// Wordt automatisch gemaakt door de GameManager.
public class PingSystem : MonoBehaviour
{
    public float pingDuration = 7f;
    public float maxDistance = 150f;

    public class Ping
    {
        public PlayerMovement owner;
        public Vector3 point;
        public Transform follow;     // vijand of kast: de markering beweegt mee
        public Vector3 followOffset;
        public string label;
        public Color color;
        public float until;

        public Vector3 Position => follow != null ? follow.position + followOffset : point;
    }

    public static readonly List<Ping> Active = new List<Ping>();

    private GUIStyle labelStyle;
    private float styleScale = -1f;

    void Awake()
    {
        Active.Clear();
    }

    void Update()
    {
        // Verlopen pings en pings op dode vijanden weghalen
        Active.RemoveAll(x => Time.time > x.until || (x.follow == null && x.label == "Vijand!") || x.owner == null);

        if (GameManager.InputBlocked) return;
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (p.Controls != null && p.Controls.PingPressed) DoPing(p);   // ook als je af bent en meekijkt
        }
    }

    void DoPing(PlayerMovement p)
    {
        Camera cam = p.PlayerCamera;
        if (cam == null) return;

        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        RaycastHit[] hits = Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        Ping ping = null;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.GetComponentInParent<PlayerMovement>() != null) continue;   // jezelf of je teamgenoot

            Enemy enemy = hit.collider.GetComponentInParent<Enemy>();
            if (enemy != null)
            {
                ping = new Ping { follow = enemy.transform, followOffset = Vector3.up * 1.4f * enemy.transform.localScale.y,
                                  label = enemy.IsBoss ? "Eindbaas!" : "Vijand!", color = new Color(1f, 0.25f, 0.2f) };
                break;
            }
            if (hit.collider.isTrigger) continue;   // pickups e.d. overslaan

            BuyStation station = hit.collider.GetComponentInParent<BuyStation>();
            if (station == null) station = NearestStation(hit.point, 2f);
            if (station != null)
            {
                ping = new Ping { follow = station.transform, followOffset = Vector3.up * 2.3f,
                                  label = StationName(station), color = station.MapColor };
                break;
            }

            ping = new Ping { point = hit.point + Vector3.up * 0.3f, label = "Hier!", color = p.BodyColor };
            break;
        }
        if (ping == null) return;

        ping.owner = p;
        ping.until = Time.time + pingDuration;
        Active.RemoveAll(x => x.owner == p);   // per speler één ping tegelijk
        Active.Add(ping);
        SoundManager.Play2D(Sfx.MenuSelect, 0.7f);
    }

    static BuyStation NearestStation(Vector3 point, float range)
    {
        BuyStation best = null;
        float bestD = range;
        foreach (BuyStation s in BuyStation.All)
        {
            if (s == null || !s.Visible) continue;
            float d = Vector3.Distance(s.transform.position, point);
            if (d < bestD) { bestD = d; best = s; }
        }
        return best;
    }

    public static string StationName(BuyStation s)
    {
        switch (s)
        {
            case MysteryBox _: return "Mystery Box";
            case WunderFizz _: return "Wunderfizz";
            case PerkStation ps: return PerkStation.PerkName(ps.perk);
            case WeaponStation _: return "Wapen";
            case AmmoStation _: return "Munitie";
            case PackAPunch _: return "Pack-a-Punch";
            case BuyableDoor _: return "Deur";
            case PowerSwitch _: return "Stroom";
            case WindowBarricade _: return "Raam";
            case TrapStation _: return "Val";
            case QuestPart _: return "Onderdeel";
            case QuestBench _: return "Werkbank";
            default: return "Hier!";
        }
    }

    // ---------- Tekenen ----------

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (GameManager.Instance == null || GameManager.Instance.State != GameState.Playing) return;

        float s = Mathf.Max(Screen.height / 1080f, 0.5f);
        if (labelStyle == null || !Mathf.Approximately(s, styleScale))
        {
            styleScale = s;
            labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(17 * s) };
        }

        foreach (PlayerMovement viewer in PlayerMovement.All)
        {
            Camera cam = viewer.PlayerCamera;
            if (cam == null) continue;
            Rect view = GameManager.GuiRect(cam);

            foreach (Ping ping in Active)
            {
                float fade = Mathf.Clamp01((ping.until - Time.time) / 1f);
                string who = ping.owner == viewer ? "" : $" ({ping.owner.playerName})";
                DrawMarker(cam, view, viewer, ping.Position, ping.label + who, ping.color, fade, s, false);
            }

            // Neergegane teamgenoot: altijd een markering met hoeveel tijd hij nog heeft
            foreach (PlayerMovement other in PlayerMovement.All)
            {
                if (other == viewer || !other.IsDown || other.IsOut) continue;
                bool blink = Mathf.Repeat(Time.time * 2f, 1f) > 0.5f;
                string text = $"{other.playerName} oprapen! {Mathf.CeilToInt(other.BleedOutLeft)}s";
                DrawMarker(cam, view, viewer, other.transform.position + Vector3.up * 0.6f, text,
                           blink ? Color.white : new Color(1f, 0.3f, 0.3f), 1f, s, true);
            }
        }
        GUI.color = Color.white;
    }

    void DrawMarker(Camera cam, Rect view, PlayerMovement viewer, Vector3 world, string text, Color color, float alpha, float s, bool plus)
    {
        Vector3 sp = cam.WorldToScreenPoint(world);
        bool behind = sp.z < 0f;
        Vector2 gp = new Vector2(sp.x, Screen.height - sp.y);
        if (behind) gp = new Vector2(view.center.x - (gp.x - view.center.x), view.yMax);   // achter je: onderaan

        // Binnen het eigen stuk scherm houden (aan de rand als hij buiten beeld is)
        float margin = 40f * s;
        bool clamped = behind || !view.Contains(gp);
        gp.x = Mathf.Clamp(gp.x, view.x + margin, view.xMax - margin);
        gp.y = Mathf.Clamp(gp.y, view.y + margin, view.yMax - margin * 2f);

        float size = (clamped ? 16f : 22f) * s;
        Color c = color;
        c.a = alpha;

        // Schaduw + ruitje (of kruisje voor oprapen)
        Matrix4x4 old = GUI.matrix;
        GUIUtility.RotateAroundPivot(plus ? 0f : 45f, gp);
        GUI.color = new Color(0f, 0f, 0f, 0.6f * alpha);
        GUI.DrawTexture(new Rect(gp.x - size / 2f - 2f, gp.y - size / 2f - 2f, size + 4f, size + 4f), Texture2D.whiteTexture);
        GUI.color = c;
        if (plus)
        {
            GUI.DrawTexture(new Rect(gp.x - size / 2f, gp.y - size / 6f, size, size / 3f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(gp.x - size / 6f, gp.y - size / 2f, size / 3f, size), Texture2D.whiteTexture);
        }
        else
        {
            GUI.DrawTexture(new Rect(gp.x - size / 2f, gp.y - size / 2f, size, size), Texture2D.whiteTexture);
        }
        GUI.matrix = old;

        int meters = Mathf.RoundToInt(Vector3.Distance(viewer.transform.position, world));
        Rect label = new Rect(gp.x - 150f * s, gp.y + size * 0.7f, 300f * s, 26f * s);
        GUI.color = new Color(0f, 0f, 0f, 0.8f * alpha);
        GUI.Label(new Rect(label.x + 1.5f, label.y + 1.5f, label.width, label.height), $"{text}  {meters}m", labelStyle);
        GUI.color = new Color(c.r, c.g, c.b, alpha);
        GUI.Label(label, $"{text}  {meters}m", labelStyle);
    }
}
