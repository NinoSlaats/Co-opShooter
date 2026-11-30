using UnityEngine;

// Onzichtbare muur: houdt spelers tegen (bijvoorbeeld om niet op een dak te kunnen komen),
// maar je ziet hem niet tijdens het spelen. Kogels vliegen er gewoon doorheen.
//
// Gebruik: maak een Cube (3D Object → Cube), zet hem op de plek die je wilt afsluiten,
// maak hem zo groot als nodig (Scale), en voeg dit script toe.
// In het Scene-venster blijft hij rood zichtbaar, zodat je hem kunt terugvinden.
public class InvisibleWall : MonoBehaviour
{
    void Awake()
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = false;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.25f, 0.25f, 0.3f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawCube(Vector3.zero, Vector3.one);
        Gizmos.color = new Color(1f, 0.25f, 0.25f, 0.9f);
        Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
    }
}
