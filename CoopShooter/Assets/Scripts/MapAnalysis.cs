using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Bekijkt je map (de looproutekaart / NavMesh) als een raster van vakjes van ongeveer 1 meter,
// en zoekt smalle doorgangen die de map in stukken verdelen. Die gebruikt de ArenaBuilder voor:
//  - RAMEN: achter een raam ligt een stukje map waar alleen vijanden komen (daar spawnen ze).
//  - DEUREN: achter een deur ligt een nieuw gebied dat jullie samen openkopen.
// Elk vakje krijgt een "zone":  0 = startgebied,  1, 2... = achter deur 1, 2...,
// 1000 + n = spawngebied achter raam n (daar kunnen spelers nooit komen).
//
// Je hoeft dit nergens op te zetten; de ArenaBuilder roept het aan.
public static class MapAnalysis
{
    public const int ZoneUnknown = -1;
    public const int ZoneStart = 0;
    public const int SpawnZoneBase = 1000;

    public class Passage
    {
        public Vector3 a, b;              // van muur tot muur (op de looproutekaart)
        public Vector3 center;
        public Vector3 towardStart;       // richting de kant van de spelers (plat)
        public float width;
        public float behindArea;          // hoeveel m² erachter ligt
        public List<Vector3> behindPoints = new List<Vector3>();  // vakjes erachter (voor spawnplekken)
        internal List<int> cutEdges = new List<int>();
        internal int zone;
    }

    public static bool Ready { get; private set; }
    public static readonly List<Passage> Windows = new List<Passage>();
    public static readonly List<Passage> Doors = new List<Passage>();

    // Raster
    static float cell;
    static Vector3 origin;
    static int nx, nz;
    static Vector3[] pos;
    static bool[] valid;
    static int[] zone;
    static bool[] edgeOk;      // per vakje 2 randen: 0 = naar rechts (x+1), 1 = naar boven (z+1)
    static int startNode = -1;

    // Om niet bij elke herstart opnieuw te rekenen
    static string cachedScene;
    static Vector3 cachedStart;
    static int cachedSettings;

    public static int ZoneOf(Vector3 p)
    {
        if (!Ready) return ZoneUnknown;
        int n = NodeAt(p);
        return n < 0 ? ZoneUnknown : zone[n];
    }

    public static bool IsSpawnZone(Vector3 p) => ZoneOf(p) >= SpawnZoneBase;

    // ---------- Uitvoeren ----------

    // Rekent alles uit (verspreid over een paar frames, zodat het spel niet hapert)
    public static IEnumerator Run(Vector3 start, Bounds area, int windowCount, int doorCount, int seed)
    {
        string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        int settings = windowCount * 100 + doorCount * 10 + seed * 7;
        if (Ready && scene == cachedScene && settings == cachedSettings && Vector3.Distance(start, cachedStart) < 2f)
            yield break; // al eerder uitgerekend voor deze map

        Ready = false;
        Windows.Clear();
        Doors.Clear();
        float t0 = Time.realtimeSinceStartup;

        // 1. Raster maken
        float surface = area.size.x * area.size.z;
        cell = Mathf.Max(1f, Mathf.Sqrt(surface / 45000f));
        origin = new Vector3(area.min.x, area.center.y, area.min.z);
        nx = Mathf.Max(2, Mathf.CeilToInt(area.size.x / cell));
        nz = Mathf.Max(2, Mathf.CeilToInt(area.size.z / cell));
        int count = nx * nz;
        pos = new Vector3[count];
        valid = new bool[count];
        zone = new int[count];
        edgeOk = new bool[count * 2];

        float searchRadius = Mathf.Max(2f, area.extents.y + 1f);
        for (int k = 0; k < nz; k++)
        {
            for (int i = 0; i < nx; i++)
            {
                int n = k * nx + i;
                Vector3 p = new Vector3(origin.x + i * cell, start.y, origin.z + k * cell);
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, searchRadius, NavMesh.AllAreas))
                {
                    Vector2 off = new Vector2(hit.position.x - p.x, hit.position.z - p.z);
                    if (off.magnitude < cell * 0.6f)
                    {
                        valid[n] = true;
                        pos[n] = hit.position;
                    }
                }
            }
            if (k % 20 == 0) yield return null;
        }

        // 2. Verbindingen tussen buurvakjes (kun je over de looproutekaart van het ene naar het andere?)
        for (int k = 0; k < nz; k++)
        {
            for (int i = 0; i < nx; i++)
            {
                int n = k * nx + i;
                if (!valid[n]) continue;
                if (i + 1 < nx) edgeOk[n * 2] = Connected(n, n + 1);
                if (k + 1 < nz) edgeOk[n * 2 + 1] = Connected(n, n + nx);
            }
            if (k % 20 == 0) yield return null;
        }

        startNode = NodeAt(start);
        if (startNode < 0)
        {
            Debug.LogWarning("MapAnalysis: de startplek ligt niet op de looproutekaart; geen ramen en deuren.");
            yield break;
        }

        HashSet<int> removed = new HashSet<int>();
        bool[] reach = Flood(removed, null);
        float total = Area(reach);
        for (int n = 0; n < zone.Length; n++) zone[n] = reach[n] ? ZoneStart : ZoneUnknown;   // niet bereikbaar = onbekend

        // 3. Smalle doorgangen zoeken
        List<Passage> candidates = new List<Passage>();
        yield return FindCandidates(reach, seed, candidates);
        int evals = 0;

        System.Random rand = new System.Random(seed);

        // 4. Ramen kiezen: achter het raam een stukje map waar alleen vijanden komen
        for (int w = 0; w < windowCount; w++)
        {
            float accessible = Area(reach);
            Passage best = null;
            bool[] bestBehind = null;
            float bestScore = float.MinValue;

            foreach (Passage c in candidates)
            {
                if (c.width > 5.5f || TooClose(c, Windows, 12f)) continue;
                if (!Reached(reach, c.center)) continue;
                if (++evals % 12 == 0) yield return null;
                bool[] behind = Behind(removed, c, reach, out float behindArea);
                if (behindArea < 40f || accessible - behindArea < total * 0.3f) continue;

                float score = -Mathf.Abs(Mathf.Log(behindArea / 160f)) + (float)rand.NextDouble() * 0.6f;
                if (score > bestScore) { bestScore = score; best = c; bestBehind = behind; }
            }
            yield return null;
            if (best == null) break;

            Apply(best, bestBehind, removed, SpawnZoneBase + Windows.Count);
            Windows.Add(best);
            candidates.Remove(best);
            reach = Flood(removed, null);
        }

        // 5. Deuren kiezen: achter de deur een nieuw gebied voor de spelers
        for (int d = 0; d < doorCount; d++)
        {
            float accessible = Area(reach);
            Passage best = null;
            bool[] bestBehind = null;
            float bestScore = float.MinValue;

            foreach (Passage c in candidates)
            {
                if (c.width > 8f || TooClose(c, Doors, 15f) || TooClose(c, Windows, 6f)) continue;
                if (!Reached(reach, c.center)) continue;
                if (++evals % 12 == 0) yield return null;
                bool[] behind = Behind(removed, c, reach, out float behindArea);
                float fraction = behindArea / accessible;
                if (fraction < 0.12f || fraction > 0.6f || behindArea < 60f) continue;

                // Er moet een raam in het startgebied overblijven, anders kunnen er geen vijanden komen
                if (Windows.Count > 0 && !AnyWindowStillOpen(removed, c)) continue;

                float score = -Mathf.Abs(fraction - 0.3f) * 4f + (float)rand.NextDouble() * 0.5f;
                if (score > bestScore) { bestScore = score; best = c; bestBehind = behind; }
            }
            yield return null;
            if (best == null) break;

            Apply(best, bestBehind, removed, 1 + Doors.Count);
            Doors.Add(best);
            candidates.Remove(best);
            reach = Flood(removed, null);
        }

        // Spawnpunten voor de ramen verzamelen
        foreach (Passage w in Windows) CollectBehindPoints(w, rand);

        cachedScene = scene;
        cachedStart = start;
        cachedSettings = settings;
        Ready = true;
        Debug.Log($"MapAnalysis: {Windows.Count} ramen en {Doors.Count} deuren gevonden " +
                  $"({nx}x{nz} vakjes van {cell:0.0} m, {(Time.realtimeSinceStartup - t0):0.0} s).");
    }

    // ---------- Raster ----------

    static int NodeAt(Vector3 p)
    {
        if (pos == null) return -1;
        int i = Mathf.RoundToInt((p.x - origin.x) / cell);
        int k = Mathf.RoundToInt((p.z - origin.z) / cell);
        int best = -1;
        float bestD = float.MaxValue;
        // Dichtstbijzijnde geldige vakje in de buurt (ook voor verschillende hoogtes)
        for (int dk = -1; dk <= 1; dk++)
        {
            for (int di = -1; di <= 1; di++)
            {
                int ii = i + di, kk = k + dk;
                if (ii < 0 || kk < 0 || ii >= nx || kk >= nz) continue;
                int n = kk * nx + ii;
                if (!valid[n]) continue;
                float d = (pos[n] - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = n; }
            }
        }
        return best;
    }

    static bool Reached(bool[] reach, Vector3 p)
    {
        int n = NodeAt(p);
        return n >= 0 && reach[n];
    }

    static bool Connected(int a, int b)
    {
        if (!valid[a] || !valid[b]) return false;
        if (Mathf.Abs(pos[a].y - pos[b].y) > cell + 0.6f) return false;
        return !NavMesh.Raycast(pos[a], pos[b], out _, NavMesh.AllAreas);
    }

    // Welke vakjes kun je vanaf de start bereiken (zonder de weggehaalde verbindingen)?
    static bool[] Flood(HashSet<int> removed, List<int> extraRemoved)
    {
        bool[] seen = new bool[valid.Length];
        Queue<int> q = new Queue<int>();
        seen[startNode] = true;
        q.Enqueue(startNode);

        HashSet<int> extra = extraRemoved != null ? new HashSet<int>(extraRemoved) : null;

        while (q.Count > 0)
        {
            int n = q.Dequeue();
            int i = n % nx, k = n / nx;
            // 4 buren: rechts, links, boven, onder
            TryVisit(n, n * 2, i + 1 < nx ? n + 1 : -1);
            TryVisit(n, i > 0 ? (n - 1) * 2 : -1, i > 0 ? n - 1 : -1);
            TryVisit(n, n * 2 + 1, k + 1 < nz ? n + nx : -1);
            TryVisit(n, k > 0 ? (n - nx) * 2 + 1 : -1, k > 0 ? n - nx : -1);
        }
        return seen;

        void TryVisit(int from, int edge, int to)
        {
            if (to < 0 || edge < 0 || seen[to] || !edgeOk[edge]) return;
            if (removed.Contains(edge) || (extra != null && extra.Contains(edge))) return;
            seen[to] = true;
            q.Enqueue(to);
        }
    }

    static float Area(bool[] set)
    {
        int c = 0;
        for (int n = 0; n < set.Length; n++) if (set[n]) c++;
        return c * cell * cell;
    }

    // ---------- Doorgangen ----------

    static IEnumerator FindCandidates(bool[] reach, int seed, List<Passage> list)
    {
        for (int n = 0; n < valid.Length; n++)
        {
            if (n % 3000 == 0) yield return null;
            if (!reach[n]) continue;
            Vector3 p = pos[n];
            if (!NavMesh.FindClosestEdge(p, out NavMeshHit wall, NavMesh.AllAreas)) continue;
            if (wall.distance < 0.6f || wall.distance > 3.8f) continue;

            // Richting van de muur naar de overkant
            Vector3 across = p - wall.position;
            across.y = 0f;
            if (across.sqrMagnitude < 0.01f) continue;
            across.Normalize();

            // Waar is de overkant?
            if (!NavMesh.Raycast(p, p + across * 9f, out NavMeshHit other, NavMesh.AllAreas)) continue;
            Vector3 a = wall.position, b = other.position;
            float width = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
            if (width < 1.6f || width > 8f) continue;
            if (Mathf.Abs(a.y - b.y) > 1.5f) continue;

            Vector3 center = (a + b) * 0.5f;
            if (NavMesh.SamplePosition(center, out NavMeshHit ch, 1f, NavMesh.AllAreas)) center = ch.position;

            // Is het echt een doorgang (je kunt erdoorheen lopen, aan beide kanten minstens 2 m)?
            Vector3 along = Vector3.Cross(Vector3.up, across);
            if (NavMesh.Raycast(center, center + along * 2f, out _, NavMesh.AllAreas)) continue;
            if (NavMesh.Raycast(center, center - along * 2f, out _, NavMesh.AllAreas)) continue;

            // Dubbele (vlak bij een andere) overslaan, de smalste houden
            bool replaced = false, skip = false;
            for (int j = 0; j < list.Count; j++)
            {
                if ((list[j].center - center).sqrMagnitude > 2.5f * 2.5f) continue;
                if (width < list[j].width) { list[j] = MakePassage(a, b, center, width, across); replaced = true; }
                else skip = true;
                break;
            }
            if (!replaced && !skip) list.Add(MakePassage(a, b, center, width, across));
        }

        // Te veel? Dan een willekeurige selectie (rekenen kost tijd)
        System.Random rand = new System.Random(seed + 1);
        while (list.Count > 140) list.RemoveAt(rand.Next(list.Count));

        foreach (Passage c in list) c.cutEdges = EdgesCrossing(c);
        list.RemoveAll(c => c.cutEdges.Count == 0);
    }

    static Passage MakePassage(Vector3 a, Vector3 b, Vector3 center, float width, Vector3 across)
    {
        // Iets de muren in laten lopen, zodat er geen kiertje overblijft
        return new Passage
        {
            a = a - across * 0.5f,
            b = b + across * 0.5f,
            center = center,
            width = width
        };
    }

    // Alle verbindingen in het raster die de lijn van a naar b kruisen
    static List<int> EdgesCrossing(Passage c)
    {
        List<int> edges = new List<int>();
        Vector2 a = new Vector2(c.a.x, c.a.z), b = new Vector2(c.b.x, c.b.z);
        int i0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - origin.x) / cell) - 1;
        int i1 = Mathf.CeilToInt((Mathf.Max(a.x, b.x) - origin.x) / cell) + 1;
        int k0 = Mathf.FloorToInt((Mathf.Min(a.y, b.y) - origin.z) / cell) - 1;
        int k1 = Mathf.CeilToInt((Mathf.Max(a.y, b.y) - origin.z) / cell) + 1;

        for (int k = Mathf.Max(0, k0); k <= Mathf.Min(nz - 1, k1); k++)
        {
            for (int i = Mathf.Max(0, i0); i <= Mathf.Min(nx - 1, i1); i++)
            {
                int n = k * nx + i;
                if (!valid[n]) continue;
                if (Mathf.Abs(pos[n].y - c.center.y) > 2.5f) continue;
                if (i + 1 < nx && edgeOk[n * 2] && Crosses(n, n + 1, a, b)) edges.Add(n * 2);
                if (k + 1 < nz && edgeOk[n * 2 + 1] && Crosses(n, n + nx, a, b)) edges.Add(n * 2 + 1);
            }
        }
        return edges;
    }

    static bool Crosses(int n1, int n2, Vector2 a, Vector2 b)
    {
        Vector2 p = new Vector2(pos[n1].x, pos[n1].z), q = new Vector2(pos[n2].x, pos[n2].z);
        return SegmentsIntersect(p, q, a, b);
    }

    static bool SegmentsIntersect(Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4)
    {
        float d1 = Cross(p4 - p3, p1 - p3), d2 = Cross(p4 - p3, p2 - p3);
        float d3 = Cross(p2 - p1, p3 - p1), d4 = Cross(p2 - p1, p4 - p1);
        return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
    }

    static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    // Wat raakt afgesloten van de start als deze doorgang dicht gaat?
    static bool[] Behind(HashSet<int> removed, Passage c, bool[] reachNow, out float area)
    {
        bool[] reached = Flood(removed, c.cutEdges);
        bool[] behind = new bool[reached.Length];
        int count = 0;
        for (int n = 0; n < reached.Length; n++)
        {
            if (reachNow[n] && !reached[n]) { behind[n] = true; count++; }
        }
        area = count * cell * cell;
        return behind;
    }

    static void Apply(Passage c, bool[] behind, HashSet<int> removed, int zoneId)
    {
        foreach (int e in c.cutEdges) removed.Add(e);
        c.zone = zoneId;
        c.behindArea = 0f;

        for (int n = 0; n < behind.Length; n++)
        {
            if (!behind[n]) continue;
            zone[n] = zoneId;
            c.behindArea += cell * cell;
        }

        // Welke kant is de spelerskant?
        Vector3 across = c.b - c.a;
        across.y = 0f;
        Vector3 along = Vector3.Cross(Vector3.up, across.normalized);
        int side = NodeAt(c.center + along * Mathf.Max(1.2f, cell * 1.5f));
        c.towardStart = (side >= 0 && behind[side]) ? -along : along;
    }

    // Blijft er (met deze deur dicht) nog een raam over dat vanaf de start bereikbaar is?
    static bool AnyWindowStillOpen(HashSet<int> removed, Passage door)
    {
        bool[] reached = Flood(removed, door.cutEdges);
        foreach (Passage w in Windows)
        {
            int n = NodeAt(w.center + w.towardStart * Mathf.Max(1.2f, cell * 1.5f));
            if (n >= 0 && reached[n]) return true;
        }
        return false;
    }

    static bool TooClose(Passage c, List<Passage> others, float distance)
    {
        foreach (Passage o in others) if ((o.center - c.center).sqrMagnitude < distance * distance) return true;
        return false;
    }

    static void CollectBehindPoints(Passage w, System.Random rand)
    {
        w.behindPoints.Clear();
        List<Vector3> near = new List<Vector3>(), far = new List<Vector3>();
        for (int n = 0; n < zone.Length; n++)
        {
            if (!valid[n] || zone[n] != w.zone) continue;
            float d = Vector3.Distance(pos[n], w.center);
            if (d < 2.5f) continue;
            if (d <= 16f) near.Add(pos[n]); else far.Add(pos[n]);
        }
        List<Vector3> source = near.Count > 0 ? near : far;
        for (int i = 0; i < 14 && source.Count > 0; i++)
        {
            int pick = rand.Next(source.Count);
            w.behindPoints.Add(source[pick]);
            source.RemoveAt(pick);
        }
    }
}
