using UnityEngine;

// Eén onderdeel van het wonderwapen
public class QuestPart : BuyStation
{
    private bool taken;
    private Transform visual;
    private Vector3 basePos;

    public override Color MapColor => new Color(0.2f, 1f, 0.8f);
    public override bool Visible => !taken;

    public static QuestPart Create(Vector3 position, Transform parent)
    {
        GameObject go = new GameObject("Onderdeel");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        QuestPart q = go.AddComponent<QuestPart>();
        q.useRange = 1.8f;
        q.BuildVisual();
        return q;
    }

    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        affordable = true;
        return $"onderdeel van het wonderwapen oprapen ({Quest.Collected + 1}/{Quest.PartsNeeded})";
    }

    public override void TryBuy(PlayerMovement p)
    {
        if (taken) return;
        taken = true;
        Quest.Collected++;
        visual.gameObject.SetActive(false);
        SoundManager.Play(Sfx.Pickup, transform.position, 1f, 0f, 0.8f);

        string msg = Quest.Complete
            ? "Alle onderdelen gevonden! Bouw het wonderwapen bij de werkbank (stroom moet aan zijn)"
            : $"{p.playerName} heeft een onderdeel gevonden! ({Quest.Collected}/{Quest.PartsNeeded})";
        foreach (PlayerMovement pl in PlayerMovement.All) pl.ShowMessage(msg, 4f);
    }

    void Update()
    {
        if (taken) return;
        visual.Rotate(Vector3.up, 70f * Time.deltaTime, Space.World);
        visual.localPosition = basePos + Vector3.up * Mathf.Sin(Time.time * 2f) * 0.1f;
    }

    void BuildVisual()
    {
        Material glow = Gun.MakeColorMaterial(new Color(0.2f, 1f, 0.8f), true);
        Material metal = Gun.MakeColorMaterial(new Color(0.4f, 0.42f, 0.45f), false);

        visual = new GameObject("Model").transform;
        visual.SetParent(transform, false);
        basePos = new Vector3(0f, 1f, 0f);
        visual.localPosition = basePos;

        // Een tandwiel-achtig onderdeel met een gloeiende kern
        Part(PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.45f, 0.06f, 0.45f), metal).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        Part(PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.18f, glow);
        for (int i = 0; i < 6; i++)
        {
            Renderer tooth = Part(PrimitiveType.Cube, Quaternion.Euler(0f, 0f, i * 60f) * Vector3.up * 0.25f, new Vector3(0.08f, 0.1f, 0.08f), metal);
            tooth.transform.localRotation = Quaternion.Euler(0f, 0f, i * 60f);
        }

        Light l = new GameObject("Gloed").AddComponent<Light>();
        l.transform.SetParent(visual, false);
        l.type = LightType.Point;
        l.color = new Color(0.2f, 1f, 0.8f);
        l.range = 4f;
        l.intensity = 2f;
        l.shadows = LightShadows.None;
    }

    Renderer Part(PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject p = GameObject.CreatePrimitive(type);
        DestroyImmediate(p.GetComponent<Collider>());
        p.transform.SetParent(visual, false);
        p.transform.localPosition = pos;
        p.transform.localScale = scale;
        Renderer r = p.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        return r;
    }
}
