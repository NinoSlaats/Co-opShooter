using System.Collections.Generic;
using UnityEngine;

// Schade-getallen die omhoog springen als je iets raakt,
// plus een levensbalkje boven vijanden die je net geraakt hebt.
// Wit = normaal, geel = grote treffer (100+), rood = uitgeschakeld.
// Je hoeft dit nergens op te zetten: het maakt zichzelf aan.
// Uitzetten kan bij de GameManager (Show Damage Numbers).
public class DamageNumbers : MonoBehaviour
{
    public static bool Enabled = true;

    class Entry
    {
        public Camera cam;          // alleen de schutter ziet zijn getallen
        public Object target;       // welk doel er geraakt is
        public Vector3 position;
        public float amount;
        public float time;
        public bool kill;
        public bool headshot;
        public float xOffset;
    }

    class Bar
    {
        public Camera cam;
        public Health health;
        public float time;
    }

    private const float Duration = 0.9f;
    private const float BarDuration = 3f;
    private readonly List<Bar> bars = new List<Bar>();
    private static DamageNumbers instance;
    private readonly List<Entry> entries = new List<Entry>();
    private GUIStyle style;

    public static void Show(Camera cam, Object target, Vector3 worldPosition, float amount, bool kill, bool headshot = false)
    {
        if (!Enabled || !GameSettings.ShowDamageNumbers || cam == null || amount <= 0f) return;

        if (instance == null)
        {
            instance = new GameObject("DamageNumbers").AddComponent<DamageNumbers>();
        }
        instance.Add(cam, target, worldPosition, amount, kill, headshot);
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    void Add(Camera cam, Object target, Vector3 worldPosition, float amount, bool kill, bool headshot)
    {
        // Levensbalkje boven het doel (ververst bij elke treffer)
        Health h = target as Health;
        if (h != null)
        {
            Bar bar = bars.Find(b => b.cam == cam && b.health == h);
            if (bar == null) bars.Add(new Bar { cam = cam, health = h, time = Time.time });
            else bar.time = Time.time;
        }

        // Alleen hagel van hetzelfde schot (zelfde moment) samenvoegen
        foreach (Entry e in entries)
        {
            if (e.cam == cam && e.target == target && Time.time - e.time < 0.03f)
            {
                e.amount += amount;
                e.kill |= kill;
                e.headshot |= headshot;
                e.position = worldPosition;
                e.time = Time.time;
                return;
            }
        }

        entries.Add(new Entry
        {
            cam = cam,
            target = target,
            position = worldPosition,
            amount = amount,
            time = Time.time,
            kill = kill,
            headshot = headshot,
            xOffset = Random.Range(-0.3f, 0.3f)
        });
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;

        float s = Mathf.Max(Screen.height / 1080f, 0.5f);
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        }

        DrawBars(s);

        for (int i = entries.Count - 1; i >= 0; i--)
        {
            Entry e = entries[i];
            float age = Time.time - e.time;

            if (age > Duration || e.cam == null)
            {
                entries.RemoveAt(i);
                continue;
            }
            if (!e.cam.isActiveAndEnabled) continue;

            // Omhoog zweven
            float t = age / Duration;
            Vector3 world = e.position + Vector3.up * (0.3f + t) + e.cam.transform.right * e.xOffset;
            Vector3 sp = e.cam.WorldToScreenPoint(world);
            if (sp.z <= 0f || !e.cam.pixelRect.Contains(new Vector2(sp.x, sp.y))) continue;

            float x = sp.x;
            float y = Screen.height - sp.y;

            // Even "ploppen" bij het verschijnen, aan het eind vervagen
            float pop = age < 0.1f ? Mathf.Lerp(1.6f, 1f, age / 0.1f) : 1f;
            float alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
            bool big = e.amount >= 100f;

            style.fontSize = Mathf.RoundToInt((e.kill ? 34f : 26f) * (big ? 1.2f : 1f) * pop * s);

            Color c = e.kill ? new Color(1f, 0.3f, 0.25f) : e.headshot ? new Color(1f, 0.55f, 0.1f) : big ? new Color(1f, 0.85f, 0.2f) : Color.white;
            string text = Mathf.RoundToInt(e.amount).ToString() + (e.headshot ? "!" : "");
            Rect rect = new Rect(x - 100f * s, y - 30f * s, 200f * s, 60f * s);

            style.normal.textColor = new Color(0f, 0f, 0f, 0.8f * alpha);
            GUI.Label(new Rect(rect.x + 2f * s, rect.y + 2f * s, rect.width, rect.height), text, style);

            c.a = alpha;
            style.normal.textColor = c;
            GUI.Label(rect, text, style);
        }
    }

    void DrawBars(float s)
    {
        for (int i = bars.Count - 1; i >= 0; i--)
        {
            Bar b = bars[i];
            float age = Time.time - b.time;

            if (b.health == null || b.health.IsDead || b.cam == null || age > BarDuration)
            {
                bars.RemoveAt(i);
                continue;
            }
            if (!b.cam.isActiveAndEnabled) continue;

            Transform t = b.health.transform;
            Vector3 world = t.position + Vector3.up * 1.4f * t.lossyScale.y;
            Vector3 sp = b.cam.WorldToScreenPoint(world);
            if (sp.z <= 0f || !b.cam.pixelRect.Contains(new Vector2(sp.x, sp.y))) continue;

            float alpha = age < BarDuration - 0.5f ? 1f : (BarDuration - age) / 0.5f;
            float pct = Mathf.Clamp01(b.health.CurrentHealth / b.health.maxHealth);

            // Kleiner als de vijand verder weg is
            float distScale = Mathf.Clamp(12f / sp.z, 0.5f, 1.2f);
            float w = 80f * s * distScale;
            float hgt = 9f * s * distScale;
            Rect bg = new Rect(sp.x - w / 2f, Screen.height - sp.y - hgt / 2f, w, hgt);

            GUI.color = new Color(0f, 0f, 0f, 0.7f * alpha);
            GUI.DrawTexture(bg, Texture2D.whiteTexture);
            Color fill = Color.Lerp(new Color(1f, 0.2f, 0.2f), new Color(0.3f, 1f, 0.3f), pct);
            fill.a = alpha;
            GUI.color = fill;
            float pad = 1.5f * s;
            GUI.DrawTexture(new Rect(bg.x + pad, bg.y + pad, (bg.width - pad * 2f) * pct, bg.height - pad * 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
