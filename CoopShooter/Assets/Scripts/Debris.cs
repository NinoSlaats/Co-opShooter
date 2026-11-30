using System.Collections.Generic;
using UnityEngine;

// Kleine blokjes die wegspatten als een vijand doodgaat.
// Wordt automatisch gebruikt door Enemy; je hoeft dit nergens op te zetten.
public class Debris : MonoBehaviour
{
    private Vector3 velocity;
    private Vector3 spin;
    private float life;
    private float maxLife = 1f;
    private Vector3 startScale;
    private float groundY;

    private static readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();

    public static void Burst(Vector3 position, Color color, int count = 10, float size = 0.18f)
    {
        float ground = position.y - 1.3f; // ongeveer de grond onder de vijand
        if (!materials.TryGetValue(color, out Material mat) || mat == null)
        {
            mat = Gun.MakeColorMaterial(color, false);
            materials[color] = mat;
        }

        for (int i = 0; i < count; i++)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Debris";
            DestroyImmediate(cube.GetComponent<Collider>());
            cube.transform.position = position + Random.insideUnitSphere * 0.3f;
            cube.transform.rotation = Random.rotation;
            cube.transform.localScale = Vector3.one * size * Random.Range(0.6f, 1.2f);

            Renderer r = cube.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Debris d = cube.AddComponent<Debris>();
            d.velocity = Random.insideUnitSphere * 4f + Vector3.up * Random.Range(3f, 6f);
            d.spin = Random.insideUnitSphere * 720f;
            d.maxLife = Random.Range(0.8f, 1.3f);
            d.groundY = ground + 0.05f;
        }
    }

    void Start()
    {
        startScale = transform.localScale;
    }

    void Update()
    {
        float dt = Time.deltaTime;

        velocity += Vector3.up * -15f * dt;
        transform.position += velocity * dt;

        // Een beetje stuiteren op de grond
        if (transform.position.y < groundY && velocity.y < 0f)
        {
            Vector3 p = transform.position;
            p.y = groundY;
            transform.position = p;
            velocity.y *= -0.3f;
            velocity.x *= 0.6f;
            velocity.z *= 0.6f;
        }

        transform.Rotate(spin * dt);

        life += dt;
        transform.localScale = startScale * Mathf.Clamp01(1f - life / maxLife);
        if (life >= maxLife) Destroy(gameObject);
    }
}
