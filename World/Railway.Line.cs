using System.Numerics;

namespace Roads.World;

/// <summary>Un pilone della sopraelevata: dove sta (mondo) e la distanza lungo l'anello.</summary>
public readonly record struct RailPillar(float S, Vector2 Pos);

/// <summary>
/// La linea dell'isola (mappe con "ferrovia: linea"): invece dell'anello attorno alla città, un giro dell'isola che
/// passa accanto a ogni paese (con la sua stazione), attraversa la città su una sopraelevata e scavalca i fiumi sui
/// viadotti. Sulla sopraelevata niente passaggi a livello: le strade passano sotto, tra i piloni.
/// </summary>
public sealed partial class Railway
{
    // ------------------------------------------------------------------ sopraelevata

    public const float DeckLift = 4.6f;     // altezza del piano della sopraelevata sul terreno (in piano)
    public const float Clearance = 3.2f;    // da qui in su sotto si passa (auto e persone)
    public const float RampLength = 55f;    // lunghezza delle rampe (dal terreno al piano pieno)
    public const float DeckHalf = 1.6f;     // mezza larghezza dell'impalcato
    public const float DeckThick = 0.6f;
    public const float PillarHalf = 0.42f;
    private const float PillarStep = 10f;

    /// <summary>Velocità massima del treno su questa ferrovia (la linea dell'isola è più veloce dell'anello).</summary>
    public float TrainSpeed { get; private set; } = 7.5f;
    /// <summary>Quanti treni girano.</summary>
    public int TrainCount { get; private set; } = 1;

    public bool HasViaduct { get; private set; }
    private float[] _deck = [];  // per punto: 0 a terra, 1 sulla sopraelevata (le rampe in mezzo)
    private float[] _bed = [];   // per punto: quota del piano su cui poggia la massicciata
    private float[] _lift = [];  // per punto: quanto quel piano sta sopra il terreno
    public List<RailPillar> Pillars { get; } = new();

    private float Sample(float[] a, float s)
    {
        if (a.Length != Points.Count || a.Length == 0) return 0f;
        s = Wrap(s);
        int i = Segment(s);
        float len = _cum[i + 1] - _cum[i];
        float t = len > 1e-5f ? (s - _cum[i]) / len : 0f;
        return a[i] + (a[(i + 1) % a.Length] - a[i]) * t;
    }

    /// <summary>0 dove il binario sta a terra, 1 sulla sopraelevata (in mezzo sulle rampe).</summary>
    public float Deck(float s) => HasViaduct ? Sample(_deck, s) : 0f;

    /// <summary>Quanto il piano del binario sta sopra il terreno (0 a terra).</summary>
    public float Lift(float s) => HasViaduct ? Sample(_lift, s) : 0f;

    /// <summary>Quota del piano su cui poggia la massicciata: il terreno (<paramref name="ground"/>) o la sopraelevata.</summary>
    public float Bed(float s, float ground) => Deck(s) <= 0f ? ground : Sample(_bed, s);

    /// <summary>Quota del ferro (dove poggiano le ruote) nel punto <paramref name="p"/> del binario, a distanza <paramref name="s"/>.</summary>
    public float TrackY(float s, Vector2 p) => Bed(s, Terrain.Height(p.X, p.Y)) + RailTop;

    /// <summary>
    /// Distanza dal binario a terra: dove il binario è in alto (sopraelevata) risulta lontanissimo, così sotto si fanno
    /// strade, marciapiedi e incroci come se non ci fosse.
    /// </summary>
    public float GroundDistance(float x, float z)
    {
        float d = Distance(x, z, out float along);
        return d < Far && Lift(along) > 0.5f ? Far : d;
    }

    /// <summary>
    /// Il cerchio tocca la sopraelevata? I muri delle rampe (troppo alte per salirci, troppo basse per passarci sotto)
    /// e i piloni. (Sul binario a terra si cammina come prima.)
    /// </summary>
    public bool BlocksStructure(Vector2 p, float r)
    {
        if (!HasViaduct) return false;
        float d = Distance(p.X, p.Y, out float along);
        if (d > DeckHalf + r + 1f) return false;
        float lift = Lift(along);
        if (lift < 0.4f) return false;
        if (lift < Clearance) return d < DeckHalf + 0.2f + r;
        foreach (var pl in Pillars)
            if (MathF.Abs(Ahead(pl.S, along) < Length * 0.5f ? Ahead(pl.S, along) : Ahead(along, pl.S)) < PillarStep
                && Vector2.Distance(pl.Pos, p) < PillarHalf * 1.3f + r) return true;
        return false;
    }

    /// <summary>
    /// Le quote della sopraelevata, a partire dal terreno sotto il binario. Va chiamata dopo aver reso questa la
    /// ferrovia in uso (il terreno lungo il binario dipende dalla ferrovia).
    /// </summary>
    public void ComputeDeck()
    {
        if (!HasViaduct) return;
        int n = Points.Count;
        var ground = new float[n];
        for (int i = 0; i < n; i++) ground[i] = Terrain.Height(Points[i].X, Points[i].Y);
        // Il piano segue il terreno solo a grandi linee (media su un tratto lungo): niente gobbe sui viadotti
        const int W = 30;
        var target = new float[n];
        for (int i = 0; i < n; i++)
        {
            float sum = 0f;
            for (int k = -W; k <= W; k++) sum += MathF.Max(ground[((i + k) % n + n) % n], 0f);
            target[i] = MathF.Max(sum / (2 * W + 1) + DeckLift, ground[i] + Clearance + 0.6f);
        }
        _bed = new float[n];
        for (int i = 0; i < n; i++) _bed[i] = ground[i] + _deck[i] * (target[i] - ground[i]);
        // Qualche passata di media sui tratti sollevati: pendenze dolci
        for (int pass = 0; pass < 4; pass++)
        {
            var next = (float[])_bed.Clone();
            for (int i = 0; i < n; i++)
            {
                if (_deck[i] <= 0f) continue;
                float sum = 0f;
                for (int k = -6; k <= 6; k++) sum += _bed[((i + k) % n + n) % n];
                next[i] = MathF.Max(sum / 13f, ground[i]);
            }
            _bed = next;
        }
        _lift = new float[n];
        for (int i = 0; i < n; i++) _lift[i] = MathF.Max(0f, _bed[i] - ground[i]);

        // Piloni: a passo regolare dove sotto si passa, mai su una strada (lì si spostano un poco o si salta)
        Pillars.Clear();
        for (float s = 0f; s < Length; s += PillarStep)
        {
            foreach (float ds in new[] { 0f, 2f, -2f, 3.5f, -3.5f })
            {
                float sp = Wrap(s + ds);
                if (Lift(sp) < Clearance) break;
                Vector2 p = At(sp);
                if (RoadNetwork.Current.Distance(p.X, p.Y) < Zone.PathHalf + Terrain.WalkWidth + 0.8f) continue;
                Pillars.Add(new RailPillar(sp, p));
                break;
            }
        }
        Console.WriteLine($"  sopraelevata: {Enumerable.Range(0, n).Count(i => _deck[i] >= 1f)} unità in alto, {Pillars.Count} piloni");
    }

    // ------------------------------------------------------------------ linea dell'isola

    /// <summary>
    /// Traccia la linea: un giro che tocca un punto accanto a ogni paese (dalla parte dell'interno dell'isola) e passa
    /// per il centro della città, con curve ampie. Poi sopraelevata in città e sui fiumi, passaggi a livello altrove,
    /// stazioni in ogni paese, due in città e fermate accanto ai punti di riferimento.
    /// </summary>
    public static Railway BuildLine(RoadNetwork net, GameMap map)
    {
        var rail = new Railway { TrainSpeed = 12f, TrainCount = 3 };
        var city = net.Settlements.FirstOrDefault(s => s.City);
        var towns = net.Settlements.Where(s => !s.City).ToList();
        if (towns.Count + (city != null ? 1 : 0) < 3) return Build(net, map);

        // Le tappe in ordine di angolo attorno al baricentro; la città tra i due paesi consecutivi per cui la
        // deviazione è più breve
        Vector2 mid = Vector2.Zero;
        foreach (var t in towns) mid += t.Pos;
        mid /= towns.Count;
        towns.Sort((a, b) => MathF.Atan2(a.Pos.Y - mid.Y, a.Pos.X - mid.X).CompareTo(MathF.Atan2(b.Pos.Y - mid.Y, b.Pos.X - mid.X)));
        var stops = towns.Select(t => (Pos: TownWaypoint(t, city?.Pos ?? mid, map), Town: (Settlement?)t)).ToList();
        if (city != null)
        {
            int best = 0;
            float bestDetour = float.MaxValue;
            for (int i = 0; i < stops.Count; i++)
            {
                Vector2 a = stops[i].Pos, b = stops[(i + 1) % stops.Count].Pos;
                float detour = Vector2.Distance(a, city.Pos) + Vector2.Distance(city.Pos, b) - Vector2.Distance(a, b);
                if (detour < bestDetour) { bestDetour = detour; best = i; }
            }
            stops.Insert(best + 1, (city.Pos, null));
        }

        var grid = new LineGrid(net, map, city, towns);
        var path = grid.Loop(stops.Select(s => s.Pos).ToList());
        if (path == null)
        {
            Console.WriteLine("Ferrovia: nessun tracciato per la linea dell'isola, si fa l'anello attorno alla città");
            return Build(net, map);
        }

        // Spezzata chiusa, arrotondata (Chaikin) e ricampionata ogni unità
        var pts = path;
        for (int it = 0; it < 4; it++)
        {
            var next = new List<Vector2>(pts.Count * 2);
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 p = pts[i], q = pts[(i + 1) % pts.Count];
                next.Add(Vector2.Lerp(p, q, 0.25f));
                next.Add(Vector2.Lerp(p, q, 0.75f));
            }
            pts = next;
        }
        rail.Points.AddRange(pts);
        rail.Index();
        int n2 = (int)MathF.Round(rail.Length);
        var even = Enumerable.Range(0, n2).Select(i => rail.At(i * rail.Length / n2)).ToList();
        rail.Points.Clear();
        rail.Points.AddRange(even);
        rail.Index();

        rail.FindCrossings(net);
        rail.PlanViaduct(city);
        rail.PlaceLineStations(net, map, city, towns);
        Console.WriteLine($"Ferrovia: linea dell'isola di {rail.Length:F0} unità, {rail.Crossings.Count} passaggi a livello, "
                          + $"{rail.Stations.Count} stazioni, {rail.TrainCount} treni");
        foreach (var st in rail.Stations)
            Console.WriteLine($"  {st.Name} a {rail.At(st.S).X:F0}, {rail.At(st.S).Y:F0}");
        return rail;
    }

    /// <summary>Il punto per cui passa la linea vicino al paese: appena fuori dalle case, verso la città.</summary>
    private static Vector2 TownWaypoint(Settlement t, Vector2 toward, GameMap map)
    {
        Vector2 dir = toward - t.Pos;
        dir = dir.LengthSquared() > 1f ? Vector2.Normalize(dir) : Vector2.UnitX;
        // Di fianco alla via principale (che punta verso la città), non sopra
        Vector2 side = new(-dir.Y, dir.X);
        foreach (float a in new[] { 0.5f, -0.5f, 0.8f, -0.8f, 0.2f, -0.2f, 1.2f, -1.2f })
        {
            Vector2 d = Vector2.Normalize(dir * MathF.Cos(a) + side * MathF.Sin(a));
            Vector2 p = t.Pos + d * (t.Radius + 12f);
            if (map.Sample(p.X, p.Y).Land > 0.97f && Terrain.RiverDistance(p.X, p.Y) > Zone.RiverHalf + 10f) return p;
        }
        return t.Pos + dir * (t.Radius + 12f);
    }

    /// <summary>
    /// Dove la linea va in alto: in città (fino a poco più di metà raggio) e sopra fiumi e acqua; le rampe si
    /// allungano finché nessuna strada passa dove il binario è troppo basso per passarci sotto. Le strade sotto la
    /// sopraelevata non hanno passaggio a livello.
    /// </summary>
    private void PlanViaduct(Settlement? city)
    {
        int n = Points.Count;
        var want = new bool[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 p = Points[i];
            if (city != null && Vector2.Distance(p, city.Pos) < city.Radius * 0.58f) want[i] = true;
            if (Terrain.RiverDistance(p.X, p.Y) < Zone.RiverHalf + 7f) want[i] = true;
            if (GameMap.Current.Sample(p.X, p.Y).Land < 0.97f) want[i] = true;
        }
        if (!want.Any(w => w)) return;
        HasViaduct = true;
        // Un po' di margine attorno, e i tratti a terra troppo corti tra due sopraelevate si alzano anche loro
        Dilate(want, 8);
        FillGaps(want, (int)(RampLength * 2.6f));

        for (int iter = 0; iter < 40; iter++)
        {
            Profile(want);
            bool changed = false;
            foreach (var c in Crossings)
            {
                int i = (int)MathF.Round(c.S) % n;
                // Sotto la sopraelevata si passa solo dove è alta del tutto (anche un po' prima e dopo)
                if (_deck[i] <= 0f || (_deck[(i + 25) % n] >= 1f && _deck[(i - 25 + n) % n] >= 1f && _deck[i] >= 1f)) continue;
                // La strada passerebbe sotto una rampa troppo bassa: la sopraelevata si allunga fin oltre la strada
                int dir = NearestWant(want, i, out int at);
                for (int k = at; k != (i + dir * 10 + n) % n; k = (k + dir + n) % n) want[k] = true;
                changed = true;
            }
            if (!changed) break;
        }
        Profile(want);
        Crossings.RemoveAll(c => _deck[(int)MathF.Round(c.S) % n] > 0f);
    }

    /// <summary>Profilo 0..1 dai tratti in alto: rampe dolci lunghe <see cref="RampLength"/> prima e dopo.</summary>
    private void Profile(bool[] want)
    {
        int n = want.Length;
        var dist = new float[n];
        for (int i = 0; i < n; i++) dist[i] = want[i] ? 0f : float.MaxValue;
        // Distanza (in punti, uno per unità) dal tratto in alto più vicino, avanti e indietro lungo l'anello
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < 2 * n; i++)
            {
                int k = i % n, prev = (k - 1 + n) % n;
                if (dist[prev] + 1f < dist[k]) dist[k] = dist[prev] + 1f;
            }
        for (int pass = 0; pass < 2; pass++)
            for (int i = 2 * n - 1; i >= 0; i--)
            {
                int k = i % n, next = (k + 1) % n;
                if (dist[next] + 1f < dist[k]) dist[k] = dist[next] + 1f;
            }
        _deck = new float[n];
        for (int i = 0; i < n; i++) _deck[i] = dist[i] >= RampLength ? 0f : Noise.Smooth(0f, 1f, 1f - dist[i] / RampLength);
    }

    private static void Dilate(bool[] want, int r)
    {
        int n = want.Length;
        var src = (bool[])want.Clone();
        for (int i = 0; i < n; i++)
            if (src[i])
                for (int k = -r; k <= r; k++) want[((i + k) % n + n) % n] = true;
    }

    /// <summary>Tratti a terra più corti di <paramref name="min"/> tra due tratti in alto: si alzano.</summary>
    private static void FillGaps(bool[] want, int min)
    {
        int n = want.Length;
        int start = Array.IndexOf(want, true);
        if (start < 0) return;
        int i = start;
        do
        {
            int j = (i + 1) % n;
            if (want[i] && !want[j])
            {
                int len = 0, k = j;
                while (!want[k] && len <= n) { k = (k + 1) % n; len++; }
                if (len < min)
                    for (int m = j; m != k; m = (m + 1) % n) want[m] = true;
            }
            i = j;
        } while (i != start);
    }

    /// <summary>Il tratto in alto più vicino al punto i: verso (-1 o +1) in cui allungarlo e da dove.</summary>
    private static int NearestWant(bool[] want, int i, out int at)
    {
        int n = want.Length;
        for (int d = 1; d < n; d++)
        {
            if (want[(i - d + n) % n]) { at = (i - d + n) % n; return 1; }
            if (want[(i + d) % n]) { at = (i + d) % n; return -1; }
        }
        at = i;
        return 1;
    }

    /// <summary>
    /// Le stazioni della linea: una per paese (sul tratto più vicino, dalla parte del paese), due in città appena la
    /// linea scende dalla sopraelevata, e una fermata accanto a ogni punto di riferimento vicino alla linea. Sempre a
    /// terra, mai su un passaggio a livello e con la banchina lontana dalle strade.
    /// </summary>
    private void PlaceLineStations(RoadNetwork net, GameMap map, Settlement? city, List<Settlement> towns)
    {
        float Gap(float a, float b) => MathF.Min(Ahead(a, b), Ahead(b, a));

        RailStation? TryAt(float s0, float range, string name, Vector2? toward, float minGap)
        {
            foreach (float half in new[] { 10.5f, 6.5f })
                for (int k = 0; k < (int)(range / 2f) * 2; k++)
                {
                    float s = Wrap(s0 + (k % 2 == 0 ? 1 : -1) * (k / 2) * 2f);
                    if (Crossings.Any(c => Gap(c.S, s) < half + 1.8f)) continue;
                    if (Stations.Any(st => Gap(st.S, s) < minGap)) continue;
                    bool ground = true;
                    for (float d = -half - 14f; d <= half + 14f && ground; d += 2f)
                        if (Deck(s + d) > 0f) ground = false;
                    if (!ground) continue;
                    var sides = new List<float> { 1f, -1f };
                    if (toward is { } tw)
                    {
                        Vector2 right = new(-Tangent(s).Y, Tangent(s).X);
                        if (Vector2.Dot(tw - At(s), right) < 0f) sides.Reverse();
                    }
                    foreach (float side in sides)
                    {
                        bool ok = true;
                        for (float d = -half - 2f; d <= half + 2f && ok; d += 2f)
                        {
                            Vector2 c = At(s + d), right = new(-Tangent(s + d).Y, Tangent(s + d).X);
                            foreach (float off in new[] { BallastHalf + 0.5f, BallastHalf + PlatformWidth + 1.2f })
                            {
                                var p = c + right * side * off;
                                if (net.Distance(p.X, p.Y) < Zone.PathHalf + 1.2f) ok = false;
                                if (map.Sample(p.X, p.Y).Land < 0.97f || Terrain.RiverDistance(p.X, p.Y) < Zone.RiverHalf + 3f) ok = false;
                            }
                        }
                        if (!ok) continue;
                        return new RailStation
                        {
                            S = s, Side = side, HalfLength = half,
                            Name = (half > 8f ? "Stazione di " : "Fermata di ") + name,
                        };
                    }
                }
            return null;
        }

        // Una per paese
        foreach (var t in towns)
        {
            float s0 = NearestS(t.Pos);
            if (TryAt(s0, 120f, t.Name, t.Pos, 40f) is { } st) Stations.Add(st);
            else Console.WriteLine($"  {t.Name}: nessun posto per la stazione");
        }
        // In città: dove la linea scende dalla sopraelevata, ai due capi, verso il centro
        if (city != null)
        {
            int n = Points.Count;
            var ends = new List<float>();
            for (int i = 0; i < n; i++)
            {
                bool inCity = Vector2.Distance(Points[i], city.Pos) < city.Radius * 1.25f;
                if (!inCity) continue;
                if (_deck.Length == n && _deck[i] > 0f && _deck[(i + 1) % n] <= 0f) ends.Add(i + 1f);
                if (_deck.Length == n && _deck[i] <= 0f && _deck[(i + 1) % n] > 0f) ends.Add(i);
            }
            if (ends.Count == 0) ends.Add(NearestS(city.Pos));
            foreach (float e in ends.Take(4))
            {
                // Ci si allontana dalla rampa (dalla parte a terra)
                float dir = Deck(e + 3f) > 0f ? -1f : 1f;
                float s0 = Wrap(e + dir * 24f);
                Vector2 rel = At(s0) - city.Pos;
                string where = MathF.Abs(rel.X) > MathF.Abs(rel.Y) ? (rel.X > 0f ? "Est" : "Ovest") : (rel.Y > 0f ? "Sud" : "Nord");
                if (TryAt(s0, 70f, $"{city.Name} {where}", city.Pos, 60f) is { } st) Stations.Add(st);
            }
        }
        // Fermate ai punti di riferimento vicini alla linea
        foreach (var l in map.Landmarks)
        {
            float s0 = NearestS(l.Pos);
            if (Vector2.Distance(At(s0), l.Pos) > 90f) continue;
            if (TryAt(s0, 60f, l.Name, l.Pos, 70f) is { } st)
            {
                st.Name = "Fermata " + l.Name;
                Stations.Add(st);
            }
        }
        Stations.Sort((x, y) => x.S.CompareTo(y.S));
    }

    /// <summary>La distanza lungo l'anello del punto del binario più vicino a <paramref name="p"/> (anche lontano).</summary>
    private float NearestS(Vector2 p)
    {
        float best = float.MaxValue, bestS = 0f;
        for (int i = 0; i < Points.Count; i++)
        {
            float d = Vector2.DistanceSquared(Points[i], p);
            if (d < best) { best = d; bestS = _cum[i]; }
        }
        return bestS;
    }

    // ------------------------------------------------------------------ ricerca del tracciato

    /// <summary>
    /// Griglia per cercare il tracciato: ogni cella ha un costo (strade da tagliare in fretta, incroci da evitare,
    /// paesi da costeggiare, fiumi da scavalcare corti) e chi la attraversa ha una direzione: si gira di 45° alla volta
    /// e solo dopo qualche cella dritta, così le curve vengono larghe come quelle di una ferrovia.
    /// </summary>
    private sealed class LineGrid
    {
        private const float G = 8f;          // lato della cella
        private const int StraightAfterTurn = 3;
        private const float TurnCost = 6f;
        private readonly int _w, _h;
        private readonly Vector2 _origin;
        private readonly float[] _cost;      // costo per unità percorsa (infinito: vietato)
        private readonly bool[] _used;       // celle già prese dalla linea (non ci si ripassa accanto)
        private static readonly (int dx, int dy)[] Dirs = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)];

        public LineGrid(RoadNetwork net, GameMap map, Settlement? city, List<Settlement> towns)
        {
            const float C = Terrain.ChunkSize;
            _origin = new Vector2((map.MinI - 0.5f) * C, (map.MinJ - 0.5f) * C);
            _w = (int)MathF.Ceiling((map.MaxI - map.MinI + 1) * C / G);
            _h = (int)MathF.Ceiling((map.MaxJ - map.MinJ + 1) * C / G);
            _cost = new float[_w * _h];
            _used = new bool[_w * _h];
            var hubs = net.Nodes.Where(nd => nd.Degree > 0 && (nd.Junction || nd.IsHub)).ToList();
            Parallel.For(0, _h, j =>
            {
                for (int i = 0; i < _w; i++)
                {
                    Vector2 p = Center(i, j);
                    float c = 1f;
                    var s = map.Sample(p.X, p.Y);
                    float river = Terrain.RiverDistance(p.X, p.Y);
                    bool inCity = city != null && Vector2.Distance(p, city.Pos) < city.Radius * 0.58f;
                    if (s.Land < 0.95f && river > Zone.RiverHalf + 6f) c = float.PositiveInfinity; // il mare no
                    else if (s.Land < 0.99f) c += 4f;                                                // la costa poco
                    if (river < Zone.RiverHalf + 8f) c += 6f; // il fiume si scavalca, ma di traverso e una volta
                    foreach (var l in map.Landmarks)
                        if (Vector2.Distance(p, l.Pos) < l.Radius + 12f) c = float.PositiveInfinity;
                    if (Airport.Keepout(p.X, p.Y, 10f)) c = float.PositiveInfinity; // mai attraverso l'aeroporto
                    foreach (var t in towns)
                    {
                        float d = Vector2.Distance(p, t.Pos);
                        if (d < t.Radius * 0.75f) c += 300f;         // tra le case no
                        else if (d < t.Radius + 6f) c += 8f;
                    }
                    if (city != null && !inCity)
                    {
                        float d = Vector2.Distance(p, city.Pos);
                        if (d < city.Radius * 1.05f) c += 3f; // fuori dal centro, in città, a terra: meglio poco
                    }
                    if (!inCity)
                    {
                        // A terra: le strade si tagliano (non ci si corre accanto) e mai negli incroci
                        if (net.Distance(p.X, p.Y) < Zone.PathHalf + 5f) c += 5f;
                        foreach (var nd in hubs)
                            if (Vector2.DistanceSquared(p, nd.Pos) < (nd.HubRadius + 9f) * (nd.HubRadius + 9f)) { c += 200f; break; }
                    }
                    _cost[j * _w + i] = c;
                }
            });
        }

        private Vector2 Center(int i, int j) => _origin + new Vector2((i + 0.5f) * G, (j + 0.5f) * G);

        private (int, int) CellOf(Vector2 p) => (Math.Clamp((int)((p.X - _origin.X) / G), 0, _w - 1), Math.Clamp((int)((p.Y - _origin.Y) / G), 0, _h - 1));

        /// <summary>La cella libera più vicina al punto (se ci cade sopra qualcosa di vietato).</summary>
        private (int, int) FreeCell(Vector2 p)
        {
            var (ci, cj) = CellOf(p);
            for (int r = 0; r < 12; r++)
                for (int dj = -r; dj <= r; dj++)
                    for (int di = -r; di <= r; di++)
                    {
                        if (Math.Max(Math.Abs(di), Math.Abs(dj)) != r) continue;
                        int i = ci + di, j = cj + dj;
                        if (i < 0 || j < 0 || i >= _w || j >= _h) continue;
                        if (float.IsFinite(_cost[j * _w + i]) && _cost[j * _w + i] < 100f) return (i, j);
                    }
            return (ci, cj);
        }

        /// <summary>Il giro completo per le tappe, in ordine; null se non si trova.</summary>
        public List<Vector2>? Loop(List<Vector2> stops)
        {
            var cells = stops.Select(FreeCell).ToList();
            var all = new List<(int I, int J)>();
            int startDir = -1, dir = -1;
            for (int k = 0; k < cells.Count; k++)
            {
                bool last = k == cells.Count - 1;
                var leg = Search(cells[k], cells[(k + 1) % cells.Count], dir, last ? startDir : -1, out int endDir, out int firstDir);
                if (leg == null)
                {
                    Console.WriteLine($"  ferrovia: nessun tracciato tra la tappa {k} e la {(k + 1) % cells.Count}");
                    return null;
                }
                if (k == 0) startDir = firstDir;
                dir = endDir;
                // Le celle prese (e quelle accanto) non si riusano; vicino alla partenza del giro sì, per chiuderlo
                for (int m = 0; m < leg.Count; m++)
                {
                    var (i, j) = leg[m];
                    bool nearStart = k == 0 && m < 4;
                    for (int dj = -1; dj <= 1; dj++)
                        for (int di = -1; di <= 1; di++)
                        {
                            if (nearStart && (di != 0 || dj != 0)) continue;
                            int x = i + di, y = j + dj;
                            if (x >= 0 && y >= 0 && x < _w && y < _h) _used[y * _w + x] = true;
                        }
                }
                // (l'ultima cella è la prima della tappa seguente)
                all.AddRange(leg.Take(leg.Count - 1));
            }
            return all.Select(c => Center(c.I, c.J)).ToList();
        }

        /// <summary>
        /// A* sugli stati (cella, direzione, celle dritte dall'ultima curva). <paramref name="inDir"/> = direzione con cui
        /// si arriva alla partenza (-1: qualunque), <paramref name="outDir"/> = direzione con cui arrivare (±45°; -1: qualunque).
        /// </summary>
        private List<(int, int)>? Search((int I, int J) from, (int I, int J) to, int inDir, int outDir, out int endDir, out int firstDir)
        {
            endDir = firstDir = -1;
            const int R = StraightAfterTurn + 1;
            int S(int i, int j, int d, int r) => ((j * _w + i) * 8 + d) * R + r;
            int total = _w * _h * 8 * R;
            var g = new float[total];
            var prev = new int[total];
            Array.Fill(g, float.PositiveInfinity);
            var open = new PriorityQueue<int, float>();
            Vector2 goal = Center(to.I, to.J);
            float H(int i, int j) => Vector2.Distance(Center(i, j), goal);
            for (int d = 0; d < 8; d++)
            {
                if (inDir >= 0 && d != inDir) continue;
                int st = S(from.I, from.J, d, inDir >= 0 ? 0 : R - 1);
                g[st] = 0f;
                prev[st] = -1;
                open.Enqueue(st, H(from.I, from.J));
            }
            int found = -1;
            while (open.TryDequeue(out int cur, out float f))
            {
                int r = cur % R, d = cur / R % 8, cell = cur / R / 8;
                int i = cell % _w, j = cell / _w;
                if (f - H(i, j) > g[cur] + 1e-3f) continue;
                int turnIn = ((d - outDir) % 8 + 8) % 8; // arrivando così, per ripartire basta girare di 45° al più
                if (i == to.I && j == to.J && (outDir < 0 || turnIn <= 1 || turnIn >= 7))
                {
                    found = cur;
                    break;
                }
                foreach (int turn in new[] { 0, -1, 1 })
                {
                    if (turn != 0 && r < StraightAfterTurn) continue;
                    int nd = (d + turn + 8) % 8;
                    var (dx, dy) = Dirs[nd];
                    int ni = i + dx, nj = j + dy;
                    if (ni < 0 || nj < 0 || ni >= _w || nj >= _h) continue;
                    int nc = nj * _w + ni;
                    bool atGoal = ni == to.I && nj == to.J;
                    if (_used[nc] && !atGoal && Math.Abs(ni - from.I) + Math.Abs(nj - from.J) > 2) continue;
                    float c = _cost[nc];
                    if (!float.IsFinite(c)) continue;
                    float step = (dx != 0 && dy != 0 ? 1.4142f : 1f) * G * c + (turn != 0 ? TurnCost * G : 0f);
                    int nr = turn != 0 ? 0 : Math.Min(r + 1, R - 1);
                    int ns = S(ni, nj, nd, nr);
                    float ng = g[cur] + step;
                    if (ng >= g[ns]) continue;
                    g[ns] = ng;
                    prev[ns] = cur;
                    open.Enqueue(ns, ng + H(ni, nj));
                }
            }
            if (found < 0) return null;
            var list = new List<(int, int)>();
            int at = found, first = found;
            while (at >= 0)
            {
                int cell = at / R / 8;
                list.Add((cell % _w, cell / _w));
                first = at;
                at = prev[at];
            }
            list.Reverse();
            endDir = found / R % 8;
            // La direzione della prima mossa (quella dello stato dopo la partenza)
            firstDir = list.Count > 1 ? DirOf(list[0], list[1]) : endDir;
            return list;
        }

        private static int DirOf((int I, int J) a, (int I, int J) b)
        {
            int dx = Math.Sign(b.I - a.I), dy = Math.Sign(b.J - a.J);
            return Array.IndexOf(Dirs, (dx, dy));
        }
    }
}
