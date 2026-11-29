using System.Numerics;

namespace Roads.World;

/// <summary>I luoghi che i cartelli indicano.</summary>
public enum SignKind { Centre, Station, Airport }

/// <summary>Un palo di cartelli a un incrocio: dove sta e le frecce (testo, direzione in cui punta, tipo).</summary>
public sealed class Signpost
{
    public Vector2 Pos;
    public readonly List<(string Text, Vector2 Dir, SignKind Kind)> Blades = new();

    // Misure (le usa anche il disegno, Zone.Signs): lettere, punta, distanza dal palo
    public const float Letter = 0.12f, Tip = 0.12f, Inset = 0.04f, Pad = 0.22f;

    /// <summary>Quanto è lunga la freccia col testo dato, dal palo alla punta.</summary>
    public static float BladeLength(string text) => Inset + Roads.Rendering.HudGeometry.TextWidth(text, Letter) + Pad + Tip;

    /// <summary>I segmenti a terra che il cartello occupa: il palo (un punto) e ogni freccia (dal palo alla punta).</summary>
    public IEnumerable<(Vector2 A, Vector2 B)> Segments()
    {
        yield return (Pos, Pos);
        foreach (var (text, dir, _) in Blades) yield return (Pos, Pos + Vector2.Normalize(dir) * BladeLength(text));
    }

    /// <summary>Distanza dal punto alla parte più vicina del cartello (palo o frecce).</summary>
    public float Distance(Vector2 p) => Segments().Min(s => SegDist(p, s.A, s.B));

    public static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = ab.LengthSquared() > 1e-8f ? Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
        return Vector2.Distance(p, a + ab * t);
    }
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
        _grid = new();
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
            if (Corner(net, j, post) is not { } at) continue;
            post.Pos = at;
            All.Add(post);
        }
        Index();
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

    /// <summary>
    /// Il posto del palo: si provano gli angoli dell'incrocio dal più largo, a distanze crescenti dalla carreggiata, e si
    /// prende il primo dove tutto il cartello (palo e frecce) sta lontano da semafori, officine, punti di riferimento,
    /// ferrovia, aeroporto e acqua. Tutto ciò che nasce dopo (case, alberi, lampioni, arredi) gli sta lontano da sé
    /// (vedi <see cref="Near"/>).
    /// </summary>
    private static Vector2? Corner(RoadNetwork net, RoadNode j, Signpost post)
    {
        var angles = j.Edges.Select(e => { var d = e.LeaveDir(j); return MathF.Atan2(d.Y, d.X); }).OrderBy(a => a).ToList();
        var gaps = new List<(float Gap, float Mid)>();
        for (int i = 0; i < angles.Count; i++)
        {
            float a = angles[i], b = i + 1 < angles.Count ? angles[i + 1] : angles[0] + MathF.Tau;
            gaps.Add((b - a, (a + b) * 0.5f));
        }
        // I pali dei semafori dell'incrocio (stessa regola di Zone.TrafficSignals)
        var signals = new List<Vector2>();
        if (TrafficLights.Has(j))
            foreach (var e in j.Edges)
            {
                int incoming = e.A == j ? -1 : 1;
                float s = e.ToS(j, j.TrimFor(e) + 0.6f);
                if (s <= 0f || s >= e.Length) continue;
                Vector2 t = e.Tangent(s);
                signals.Add(e.At(s) + new Vector2(-t.Y, t.X) * (incoming * (e.HalfWidth + Terrain.WalkWidth * 0.6f)));
            }
        foreach (var (_, mid) in gaps.OrderByDescending(g => g.Gap))
        {
            var dir = new Vector2(MathF.Cos(mid), MathF.Sin(mid));
            for (float r = j.HubRadius + 1.2f; r < j.HubRadius + 9f; r += 0.5f)
            {
                var p = dir * r + j.Pos;
                if (net.Distance(p.X, p.Y) < Zone.PathHalf + 0.7f) continue;
                post.Pos = p;
                if (Clear(post, signals)) return p;
            }
        }
        return null;
    }

    /// <summary>Tutto il cartello (campionato lungo palo e frecce) sta lontano da ciò che c'è già?</summary>
    private static bool Clear(Signpost post, List<Vector2> signals)
    {
        foreach (var (a, b) in post.Segments())
        {
            float len = Vector2.Distance(a, b);
            for (float t = 0f; t <= len + 0.01f; t += 0.3f)
            {
                var p = len > 0f ? Vector2.Lerp(a, b, t / len) : a;
                if (GameMap.Current.Sample(p.X, p.Y).Land < 0.9f || Terrain.RiverDistance(p.X, p.Y) < Zone.RiverHalf + 1.5f) return false;
                if (Railway.Current.Keepout(p.X, p.Y, 0.5f) || Airport.Keepout(p.X, p.Y, 0.5f)) return false;
                if (signals.Any(s => Vector2.Distance(s, p) < 0.9f)) return false;
                if (GameMap.Current.Landmarks.Any(l => l.Hits(p, 1f) || Vector2.Distance(l.Pos, p) < l.Radius + 1f)) return false;
                foreach (var g in Garages.Sites)
                    if (Footprint.Box(g.Center, new Vector2(GarageSite.Width * 0.5f + 1f, GarageSite.Depth * 0.5f + 2.6f), g.Yaw).Hits(p, 0.5f)) return false;
                if (All.Any(o => o.Distance(p) < 1.5f)) return false; // (altri cartelli)
            }
        }
        return true;
    }

    // ------------------------------------------------------------------ per chi piazza le cose dopo

    /// <summary>Margine attorno a palo e frecce: per chi nasce dopo (le chiome degli alberi sono ben più larghe di quanto
    /// dichiarano), e più stretto per gli edifici (le loro piante sono esatte).</summary>
    public const float Clearance = 2f, BuildingClearance = 0.6f;
    private static Dictionary<(int, int), List<Signpost>> _grid = new();
    private const float Cell = 16f;

    /// <summary>Un oggetto di raggio <paramref name="r"/> nel punto toccherebbe un cartello (palo o frecce)?</summary>
    public static bool Near(float x, float z, float r)
    {
        var p = new Vector2(x, z);
        int ci = (int)MathF.Floor(x / Cell), cj = (int)MathF.Floor(z / Cell);
        for (int i = ci - 1; i <= ci + 1; i++)
            for (int j = cj - 1; j <= cj + 1; j++)
                if (_grid.TryGetValue((i, j), out var list))
                    foreach (var s in list)
                        if (s.Distance(p) < r + Clearance) return true;
        return false;
    }

    /// <summary>Un rettangolo (edificio) toccherebbe un cartello? Si guarda ogni punto delle frecce dentro di lui.</summary>
    public static bool Hits(Footprint worldFoot)
    {
        int ci = (int)MathF.Floor(worldFoot.Center.X / Cell), cj = (int)MathF.Floor(worldFoot.Center.Y / Cell);
        int reach = (int)MathF.Ceiling(worldFoot.Reach / Cell) + 1;
        for (int i = ci - reach; i <= ci + reach; i++)
            for (int j = cj - reach; j <= cj + reach; j++)
                if (_grid.TryGetValue((i, j), out var list))
                    foreach (var s in list)
                        foreach (var (a, b) in s.Segments())
                        {
                            float len = Vector2.Distance(a, b);
                            for (float t = 0f; t <= len + 0.01f; t += 0.25f)
                                if (worldFoot.Hits(len > 0f ? Vector2.Lerp(a, b, t / len) : a, BuildingClearance)) return true;
                        }
        return false;
    }

    private static void Index()
    {
        _grid = new();
        foreach (var s in All)
        {
            var (i, j) = ((int)MathF.Floor(s.Pos.X / Cell), (int)MathF.Floor(s.Pos.Y / Cell));
            if (!_grid.TryGetValue((i, j), out var list)) _grid[(i, j)] = list = new();
            list.Add(s);
        }
    }
}
