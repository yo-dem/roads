using System.Numerics;

namespace Roads.World;

/// <summary>I luoghi che i cartelli indicano.</summary>
public enum SignKind { Centre, Station, Airport }

/// <summary>Un palo di cartelli a un incrocio: dove sta e le frecce (testo, direzione in cui punta, tipo).</summary>
public sealed class Signpost
{
    public Vector2 Pos;
    public readonly List<(string Text, Vector2 Dir, SignKind Kind)> Blades = new();
}

/// <summary>
/// I cartelli stradali: a ogni incrocio un palo con le frecce verso i luoghi importanti — il centro della città, la
/// stazione più vicina (col suo nome: ce n'è più d'una) e l'aeroporto — con la distanza in km. Ogni freccia punta lungo
/// la strada da prendere lì, non in linea d'aria: il percorso più breve sulla rete stradale (Dijkstra da ogni luogo).
/// Si calcola alla creazione del mondo, su qualsiasi mappa (mancano le frecce dei luoghi che non ci sono).
/// </summary>
public static class Signposts
{
    public static List<Signpost> All { get; private set; } = new();

    private const float MinSpacing = 34f;     // tra un palo e l'altro (in città non uno a ogni angolo)
    private const float MaxDistance = 1400f;  // oltre, la freccia non c'è
    private const float UnitMeters = 2f;      // un'unità del mondo è circa due metri

    public static void Build(RoadNetwork net, Railway rail)
    {
        All = new();
        var targets = new List<(string Text, SignKind Kind, RoadNode Node, Vector2 Where)>();
        var city = net.Settlements.FirstOrDefault(s => s.City);
        if (city != null && Nearest(net, city.Pos) is { } c) targets.Add(("CENTRO", SignKind.Centre, c, city.Pos));
        foreach (var st in rail.Stations)
        {
            Vector2 at = st.Forecourt ?? rail.At(st.S);
            string name = st.Name.Replace("Stazione di ", "STAZ. ").Replace("Fermata ", "FERM. ").ToUpperInvariant();
            if (Nearest(net, at) is { } n) targets.Add((name, SignKind.Station, n, at));
        }
        if (Airport.Current is { } ap && Nearest(net, ap.World(Airport.GateX, Airport.MinZ - 6f)) is { } a)
            targets.Add(("AEROPORTO", SignKind.Airport, a, ap.Center));
        if (targets.Count == 0) return;

        // Distanza lungo le strade da ogni luogo a ogni nodo
        var dist = targets.Select(t => Dijkstra(net, t.Node)).ToList();

        // Gli incroci (3 o più strade), dai più importanti: un palo ciascuno, non troppo vicini tra loro
        foreach (var j in net.Nodes.Where(n => n.Degree >= 3).OrderByDescending(n => n.Degree).ThenBy(n => n.Id))
        {
            if (All.Any(s => Vector2.Distance(s.Pos, j.Pos) < MinSpacing)) continue;
            var post = new Signpost();
            // La stazione più vicina (una sola), il centro e l'aeroporto
            int bestStation = -1;
            for (int t = 0; t < targets.Count; t++)
                if (targets[t].Kind == SignKind.Station && dist[t].TryGetValue(j, out float ds)
                    && (bestStation < 0 || ds < dist[bestStation][j])) bestStation = t;
            for (int t = 0; t < targets.Count; t++)
            {
                if (targets[t].Kind == SignKind.Station && t != bestStation) continue;
                if (!dist[t].TryGetValue(j, out float d) || d > MaxDistance) continue;
                if (Vector2.Distance(j.Pos, targets[t].Where) < 45f) continue; // ci si è già
                if (Toward(j, dist[t]) is not { } dir) continue;
                float km = d * UnitMeters / 1000f;
                string far = km < 1f ? $"{MathF.Round(km * 10f) * 100f:F0} M" : $"{km:F1} KM".Replace('.', ',');
                post.Blades.Add(($"{targets[t].Text} {far}", dir, targets[t].Kind));
            }
            if (post.Blades.Count == 0) continue;
            if (Corner(net, j) is not { } at) continue;
            post.Pos = at;
            All.Add(post);
        }
        Console.WriteLine($"Cartelli: {All.Count} pali agli incroci");
    }

    private static RoadNode? Nearest(RoadNetwork net, Vector2 p) =>
        net.Nodes.Where(n => n.Degree > 0).MinBy(n => Vector2.DistanceSquared(n.Pos, p));

    /// <summary>Distanza lungo le strade da <paramref name="from"/> a ogni nodo raggiungibile.</summary>
    private static Dictionary<RoadNode, float> Dijkstra(RoadNetwork net, RoadNode from)
    {
        var dist = new Dictionary<RoadNode, float> { [from] = 0f };
        var queue = new PriorityQueue<RoadNode, float>();
        queue.Enqueue(from, 0f);
        while (queue.TryDequeue(out var n, out float d))
        {
            if (d > dist[n] + 1e-3f) continue;
            foreach (var e in n.Edges)
            {
                var o = e.Other(n);
                float nd = d + e.Length;
                if (dist.TryGetValue(o, out float old) && old <= nd) continue;
                dist[o] = nd;
                queue.Enqueue(o, nd);
            }
        }
        return dist;
    }

    /// <summary>La direzione in cui partire dall'incrocio per arrivare al luogo: la strada che porta sul percorso più breve.</summary>
    private static Vector2? Toward(RoadNode j, Dictionary<RoadNode, float> dist)
    {
        RoadEdge? best = null;
        float bestD = float.MaxValue;
        foreach (var e in j.Edges)
            if (dist.TryGetValue(e.Other(j), out float d) && d + e.Length < bestD)
            {
                bestD = d + e.Length;
                best = e;
            }
        return best?.LeaveDir(j);
    }

    /// <summary>Il posto del palo: sull'angolo più largo dell'incrocio, appena fuori dalla carreggiata.</summary>
    private static Vector2? Corner(RoadNetwork net, RoadNode j)
    {
        var angles = j.Edges.Select(e => { var d = e.LeaveDir(j); return MathF.Atan2(d.Y, d.X); }).OrderBy(a => a).ToList();
        float bestGap = -1f, bestMid = 0f;
        for (int i = 0; i < angles.Count; i++)
        {
            float a = angles[i], b = i + 1 < angles.Count ? angles[i + 1] : angles[0] + MathF.Tau;
            if (b - a > bestGap) { bestGap = b - a; bestMid = (a + b) * 0.5f; }
        }
        var dir = new Vector2(MathF.Cos(bestMid), MathF.Sin(bestMid));
        for (float r = j.HubRadius + 1.2f; r < j.HubRadius + 9f; r += 0.5f)
        {
            var p = j.Pos + dir * r;
            if (net.Distance(p.X, p.Y) < Zone.PathHalf + 0.7f) continue;
            if (GameMap.Current.Sample(p.X, p.Y).Land < 0.9f || Terrain.RiverDistance(p.X, p.Y) < Zone.RiverHalf + 1.5f) return null;
            if (Zone.Reserved(p.X, p.Y, 0.5f)) return null;
            return p;
        }
        return null;
    }
}
