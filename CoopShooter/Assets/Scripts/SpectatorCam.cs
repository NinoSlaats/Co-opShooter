using UnityEngine;

// Meekijken als je af bent: je camera hangt dan achter je teamgenoot (over zijn schouder),
// zodat je kunt zien wat hij doet en hem kunt waarschuwen of iets kunt pingen.
// Komt je teamgenoot de golf door, dan sta je weer op en werkt je eigen camera weer gewoon.
// Wordt automatisch toegevoegd door PlayerMovement; je hoeft niets te doen.
public class SpectatorCam : MonoBehaviour
{
    public float distance = 3f;       // hoe ver achter je teamgenoot
    public float height = 1.2f;       // hoe hoog boven hem
    public float followSpeed = 8f;

    public PlayerMovement Target { get; private set; }

    private PlayerMovement player;
    private bool wasSpectating;
    private Vector3 camPos;          // MouseLook zet de camera elke frame terug, dus wij onthouden zelf waar hij was
    private Quaternion camRot;

    void Awake()
    {
        player = GetComponent<PlayerMovement>();
    }

    // Na MouseLook, zodat wij het laatste woord hebben over de camera
    void LateUpdate()
    {
        Camera cam = player != null ? player.PlayerCamera : null;
        if (cam == null) return;

        if (!player.IsOut)
        {
            Target = null;
            wasSpectating = false;
            return;   // MouseLook zet de camera zelf weer goed
        }

        // Teamgenoot die nog staat
        Target = null;
        foreach (PlayerMovement p in PlayerMovement.All)
        {
            if (p != player && !p.IsDown) { Target = p; break; }
        }
        if (Target == null || Target.PlayerCamera == null) return;

        Transform eye = Target.PlayerCamera.transform;
        Vector3 back = -Target.transform.forward;
        Vector3 pivot = Target.transform.position + Vector3.up * height;

        // Niet door muren heen kijken
        float d = distance;
        if (Physics.SphereCast(pivot, 0.25f, back, out RaycastHit hit, distance, ~0, QueryTriggerInteraction.Ignore)
            && !hit.collider.transform.IsChildOf(Target.transform))
        {
            d = Mathf.Max(0.5f, hit.distance - 0.1f);
        }

        Vector3 wanted = pivot + back * d;
        Quaternion look = Quaternion.LookRotation(eye.forward, Vector3.up);

        if (!wasSpectating)
        {
            camPos = wanted;
            camRot = look;
            wasSpectating = true;
        }
        else
        {
            float k = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
            camPos = Vector3.Lerp(camPos, wanted, k);
            camRot = Quaternion.Slerp(camRot, look, k);
        }
        cam.transform.SetPositionAndRotation(camPos, camRot);
    }
}
