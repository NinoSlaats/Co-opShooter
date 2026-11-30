using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Hulpfuncties voor de looproutekaart (NavMesh):
// is een plek verbonden met het "hoofdgebied" waar spelers en vijanden rondlopen?
//
// Het hoofdgebied wordt bepaald door de spawnplekken van de vijanden (MapMarkers),
// en als die er niet zijn door de plekken waar de spelers beginnen.
// Je hoeft dit script nergens op te zetten.
public static class WalkableArea
{
    private static readonly List<Vector3> playerStarts = new List<Vector3>();
    private static NavMeshPath path;

    // Wordt aangeroepen bij het starten van een nieuw spel
    public static void Clear()
    {
        playerStarts.Clear();
    }

    // Wordt aangeroepen door elke speler bij het begin
    public static void RegisterPlayerStart(Vector3 feetPosition)
    {
        if (NavMesh.SamplePosition(feetPosition, out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            playerStarts.Add(hit.position);
        }
    }

    static IEnumerable<Vector3> References()
    {
        ArenaBuilder arena = ArenaBuilder.Instance;
        if (arena != null)
        {
            foreach (Transform sp in arena.SpawnPoints)
            {
                if (sp != null) yield return sp.position;
            }
        }

        foreach (Vector3 p in playerStarts) yield return p;
    }

    // Een punt in het hoofdgebied (op de looproutekaart). False = er is geen looproutekaart.
    public static bool TryGetReference(out Vector3 point)
    {
        foreach (Vector3 r in References())
        {
            if (NavMesh.SamplePosition(r, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
            {
                point = hit.position;
                return true;
            }
        }

        point = Vector3.zero;
        return false;
    }

    // Kun je vanaf het hoofdgebied over de looproutekaart naar dit punt lopen?
    // hasNavMesh = false als er (nog) geen looproutekaart is.
    public static bool IsConnected(Vector3 navPoint, out bool hasNavMesh)
    {
        hasNavMesh = false;
        if (path == null) path = new NavMeshPath();

        foreach (Vector3 r in References())
        {
            if (!NavMesh.SamplePosition(r, out NavMeshHit start, 2.5f, NavMesh.AllAreas)) continue;
            hasNavMesh = true;

            if (NavMesh.CalculatePath(start.position, navPoint, NavMesh.AllAreas, path)
                && path.status == NavMeshPathStatus.PathComplete)
            {
                return true;
            }
        }

        return false;
    }

    // Het speelgebied: bij een eigen map de gebouwen, hekken, enz. (niet het hele grote terrein),
    // bij de automatische arena de arena zelf. "fallback" wordt gebruikt als er niets gevonden wordt.
    public static Bounds PlayAreaBounds(Bounds fallback)
    {
        ArenaBuilder arena = ArenaBuilder.Instance;
        if (arena == null) return fallback;

        Transform root = arena.buildArena ? arena.transform : arena.mapRoot;
        if (root == null) return fallback;

        bool found = false;
        Bounds b = new Bounds();
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
        {
            if (r.gameObject.layer == 31) continue; // minimap-onderdelen niet meetellen
            if (!found) { b = r.bounds; found = true; }
            else b.Encapsulate(r.bounds);
        }

        if (!found) return fallback;
        b.Expand(new Vector3(6f, 0f, 6f));
        return b;
    }
}
