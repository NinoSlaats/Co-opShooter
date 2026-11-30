using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Wat er van een vijand overblijft als hij doodgaat: hij valt om (of speelt zijn sterf-animatie),
// blijft even liggen en zakt dan langzaam de grond in. Botst nergens tegen en telt niet meer mee.
// Wordt gemaakt door Enemy; je hoeft dit nergens op te zetten.
public class Corpse : MonoBehaviour
{
    public float lieTime = 2.5f;      // zo lang blijft hij liggen
    public float sinkTime = 1.5f;     // daarna zakt hij zo lang weg

    private float startTime;
    private bool tipOver;             // geen sterf-animatie? Dan omvallen
    private Quaternion startRot, endRot;
    private Vector3 startPos;
    private PlayableGraph graph;
    private AnimationClipPlayable clipPlayable;
    private float clipLength;
    private float height = 1f;

    // visual = het model (of de capsule) dat van de vijand losgehaald is
    public static void Create(Transform visual, AnimationClip deathClip, Vector3 fallDirection, float scale)
    {
        GameObject root = new GameObject("Dode vijand");
        root.transform.position = visual.position;
        root.transform.rotation = visual.rotation;
        visual.SetParent(root.transform, true);

        Corpse c = root.AddComponent<Corpse>();
        c.height = Mathf.Max(0.5f, scale);

        Animator animator = visual.GetComponentInChildren<Animator>();
        if (deathClip != null && animator != null)
        {
            c.clipPlayable = AnimationPlayableUtilities.PlayClip(animator, deathClip, out c.graph);
            c.clipLength = deathClip.length;
        }
        else
        {
            c.tipOver = true;
            fallDirection.y = 0f;
            if (fallDirection.sqrMagnitude < 0.01f) fallDirection = -root.transform.forward;
            Vector3 axis = Vector3.Cross(Vector3.up, fallDirection.normalized);
            c.startRot = root.transform.rotation;
            c.endRot = Quaternion.AngleAxis(85f, axis) * c.startRot;
        }
    }

    void Start()
    {
        startTime = Time.time;
        startPos = transform.position;
    }

    void Update()
    {
        float t = Time.time - startTime;

        // Sterf-animatie: op het laatste beeld blijven liggen (niet opnieuw beginnen)
        if (graph.IsValid() && clipLength > 0f && t >= clipLength - 0.03f && clipPlayable.GetSpeed() > 0.0)
            clipPlayable.SetSpeed(0.0);

        // Omvallen (snel, met een klein stuiterje aan het eind)
        if (tipOver && t < 0.5f)
        {
            float k = Mathf.Clamp01(t / 0.45f);
            k = k * k;   // versnellen, zoals vallen
            transform.rotation = Quaternion.Slerp(startRot, endRot, k);
        }

        // Wegzakken
        if (t > lieTime)
        {
            float s = Mathf.Clamp01((t - lieTime) / sinkTime);
            transform.position = startPos + Vector3.down * s * height * 1.4f;
        }

        if (t > lieTime + sinkTime) Destroy(gameObject);
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }
}
