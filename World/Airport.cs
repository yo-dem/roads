using System.Numerics;

namespace Roads.World;

/// <summary>
/// L'aeroporto, alla periferia della città: lo sceglie il gioco su qualsiasi mappa (prima delle strade, così le strade di
/// campagna e la ferrovia gli girano attorno), su terra piana e libera (niente mare, fiumi, paesi o punti di riferimento).
/// Coordinate locali: X lungo le due piste parallele, Z di traverso; il lato -Z (hangar, terminal, parcheggio e
/// cancello) guarda verso la città. Tre piste: due parallele e una che le incrocia di sbieco; una via di rullaggio
/// lungo la prima pista, il piazzale degli aerei davanti agli hangar, il terminal con la torre di controllo e il
/// parcheggio; tutto recintato, col cancello verso la strada d'accesso.
/// </summary>
public sealed class Airport
{
    public static Airport? Current { get; private set; }

    public Vector2 Center;
    /// <summary>Rotazione: il lato -Z locale guarda la città.</summary>
    public float Yaw;
    /// <summary>Quota del terreno spianato.</summary>
    public float BaseY;
    public required string Name { get; init; }

    // ------------------------------------------------------------------ pianta (coordinate locali)

    public const float MinX = -74f, MaxX = 74f, MinZ = -64f, MaxZ = 62f; // recinzione
    /// <summary>Le piste: centro, direzione (angolo da +X), lunghezza e larghezza.</summary>
    public static readonly (Vector2 Center, float Angle, float Length, float Width)[] Runways =
    [
        (new Vector2(0f, 8f), 0f, 132f, 7f),
        (new Vector2(0f, 34f), 0f, 132f, 7f),
        (new Vector2(6f, 27f), 0.66f, 88f, 6.5f), // (di traverso: finisce sulla via di rullaggio, non nel piazzale)
    ];
    /// <summary>Via di rullaggio lungo la prima pista e i raccordi che la collegano.</summary>
    public const float TaxiZ = -2f, TaxiHalf = 2.2f, TaxiFrom = -62f, TaxiTo = 62f;
    public static readonly float[] TaxiLinks = [-60f, -20f, 20f, 60f];
    /// <summary>Piazzale degli aerei davanti agli hangar.</summary>
    public static readonly (Vector2 Min, Vector2 Max) Apron = (new(-64f, -31.5f), new(34f, -4f)); // (fino agli hangar)
    /// <summary>Hangar: centro (locale) e mezze misure; l'apertura guarda +Z (il piazzale).</summary>
    public static readonly (Vector2 Center, Vector2 Half)[] Hangars =
    [
        (new Vector2(-52f, -38f), new Vector2(7.5f, 6.5f)),
        (new Vector2(-34f, -38f), new Vector2(7.5f, 6.5f)),
        (new Vector2(-16f, -38f), new Vector2(7.5f, 6.5f)),
    ];
    public const float HangarHeight = 5.2f;
    /// <summary>Terminal e torre di controllo.</summary>
    public static readonly (Vector2 Center, Vector2 Half) Terminal = (new(14f, -40f), new(10f, 4.5f));
    public static readonly Vector2 Tower = new(32f, -40f);
    /// <summary>Parcheggio delle auto, tra il terminal e la recinzione.</summary>
    public static readonly (Vector2 Min, Vector2 Max) Parking = (new(2f, -60f), new(44f, -48f));
    /// <summary>Cancello: al centro del lato -Z, sopra il parcheggio; largo quanto una strada.</summary>
    public const float GateX = 23f, GateHalf = 4f;
    /// <summary>La via interna dal cancello al parcheggio e da lì al piazzale.</summary>
    public static readonly (Vector2 Min, Vector2 Max)[] Lanes =
    [
        (new(GateX - 3f, MinZ - 0.5f), new(GateX + 3f, -48f)),
        (new(36f, -48f), new(42f, -4f)),
    ];

    /// <summary>Dove aspetta il trenino dei bagagli (locale) e verso dove guarda il trattorino (angolo da +X): sul piazzale.</summary>
    public static readonly (Vector2 At, float Angle) BaggageSpot = (new Vector2(10f, -27f), MathF.PI);

    /// <summary>Gli aerei: dove (locale), verso dove guarda il muso (angolo da +X) e se è un bimotore.</summary>
    public readonly record struct PlaneSpot(Vector2 At, float Angle, bool Twin, int Seed);
    public readonly List<PlaneSpot> Planes = new();

    // ------------------------------------------------------------------ da locale a mondo

    public Vector2 World(Vector2 local) => Footprint.ToWorld(Center, Yaw, local);
    public Vector2 World(float x, float z) => World(new Vector2(x, z));

    public Vector2 Local(Vector2 p)
    {
        Vector2 d = p - Center;
        float c = MathF.Cos(Yaw), s = MathF.Sin(Yaw);
        return new Vector2(d.X * c - d.Y * s, d.X * s + d.Y * c);
    }

    /// <summary>Distanza (fuori) dalla recinzione allargata di <paramref name="margin"/>: 0 o meno dentro.</summary>
    public float Outside(Vector2 p, float margin = 0f)
    {
        Vector2 l = Local(p);
        float dx = MathF.Max(MathF.Max(MinX - margin - l.X, l.X - MaxX - margin), 0f);
        float dz = MathF.Max(MathF.Max(MinZ - margin - l.Y, l.Y - MaxZ - margin), 0f);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Il punto è nell'aeroporto (o entro <paramref name="margin"/>)? Lì non nascono case, alberi, strade.</summary>
    public bool Inside(Vector2 p, float margin = 0f)
    {
        Vector2 l = Local(p);
        return l.X >= MinX - margin && l.X <= MaxX + margin && l.Y >= MinZ - margin && l.Y <= MaxZ + margin;
    }

    /// <summary>Il punto (locale) è su una pista?</summary>
    public static bool OnRunway(Vector2 l, float margin = 0f)
    {
        foreach (var (c, a, len, w) in Runways)
        {
            Vector2 d = l - c, u = new(MathF.Cos(a), MathF.Sin(a));
            float along = Vector2.Dot(d, u), across = Vector2.Dot(d, new Vector2(-u.Y, u.X));
            if (MathF.Abs(along) <= len * 0.5f + margin && MathF.Abs(across) <= w * 0.5f + margin) return true;
        }
        return false;
    }

    private static bool InRect(Vector2 l, (Vector2 Min, Vector2 Max) r, float m = 0f) =>
        l.X >= r.Min.X - m && l.X <= r.Max.X + m && l.Y >= r.Min.Y - m && l.Y <= r.Max.Y + m;

    /// <summary>Il punto (mondo) è su asfalto o cemento dell'aeroporto (piste, rullaggio, piazzale, parcheggio, vie)?</summary>
    public bool Paved(Vector2 p)
    {
        if (!Inside(p)) return false;
        Vector2 l = Local(p);
        if (OnRunway(l) || InRect(l, Apron) || InRect(l, Parking)) return true;
        if (l.X >= TaxiFrom && l.X <= TaxiTo && MathF.Abs(l.Y - TaxiZ) <= TaxiHalf) return true;
        foreach (float x in TaxiLinks)
            if (MathF.Abs(l.X - x) <= TaxiHalf && l.Y >= TaxiZ && l.Y <= Runways[0].Center.Y) return true;
        foreach (var lane in Lanes) if (InRect(l, lane)) return true;
        foreach (var (c, h) in Hangars) if (InRect(l, (c - h, c + h))) return true;
        return false;
    }

    // ------------------------------------------------------------------ scelta del posto

    /// <summary>
    /// Sceglie il posto (alla creazione del mondo, dopo centri abitati e punti di riferimento, prima delle strade):
    /// attorno alla città, appena fuori, il più vicino possibile, provando orientamenti diversi (il lato degli hangar
    /// e del cancello verso la città). Nessun aeroporto se la mappa non ha una città o non c'è terra abbastanza.
    /// </summary>
    public static void Place(RoadNetwork net, GameMap map)
    {
        Current = null;
        var city = net.Settlements.FirstOrDefault(s => s.City);
        if (city == null) { Console.WriteLine("Aeroporto: nessuna città"); return; }
        float half = MathF.Sqrt(MaxX * MaxX + MaxZ * MaxZ);
        for (float d = city.Radius * 1.05f + 60f; d < city.Radius * 1.05f + 420f; d += 12f)
        {
            Airport? best = null;
            float bestScore = float.MaxValue;
            for (int k = 0; k < 32; k++)
            {
                float a = k * MathF.Tau / 32f;
                var c = city.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * d;
                // Il lato -Z guarda la città, con qualche variante di sbieco
                Vector2 toCity = Vector2.Normalize(city.Pos - c);
                foreach (float twist in new[] { 0f, 0.35f, -0.35f, 0.7f, -0.7f })
                {
                    float ang = MathF.Atan2(toCity.Y, toCity.X) + twist;
                    // ToWorld porta (0,-1) locale in (-sin, -cos): vogliamo che sia la direzione verso la città
                    float yaw = MathF.Atan2(-MathF.Cos(ang), -MathF.Sin(ang));
                    var ap = new Airport { Name = $"Aeroporto di {city.Name}", Center = c, Yaw = yaw };
                    if (!ap.Fits(net, map, city)) continue;
                    float score = MathF.Abs(twist) * 10f + k * 0.01f;
                    if (score < bestScore) { bestScore = score; best = ap; }
                }
            }
            if (best != null)
            {
                best.BaseY = Terrain.Height(best.Center.X, best.Center.Y); // (prima di diventare Current: quota naturale)
                best.PlacePlanes();
                Current = best;
                Console.WriteLine($"{best.Name} a {best.Center.X:F0}, {best.Center.Y:F0} ({d - city.Radius:F0} unità fuori città)");
                return;
            }
        }
        Console.WriteLine("Aeroporto: nessun posto libero attorno alla città");
    }

    /// <summary>Tutta la recinzione (allargata) su terra, lontana da fiumi, città, paesi e punti di riferimento?</summary>
    private bool Fits(RoadNetwork net, GameMap map, Settlement city)
    {
        const float Margin = 10f;
        for (float x = MinX - Margin; x <= MaxX + Margin; x += 8f)
            for (float z = MinZ - Margin; z <= MaxZ + Margin; z += 8f)
            {
                var p = World(x, z);
                if (map.Sample(p.X, p.Y).Land < 0.97f) return false;
                if (Terrain.RiverDistance(p.X, p.Y) < Zone.RiverHalf + 8f) return false;
                if (Vector2.Distance(p, city.Pos) < city.Radius * 1.05f) return false;
                foreach (var s in net.Settlements)
                    if (!s.City && Vector2.Distance(p, s.Pos) < s.Radius + 25f) return false;
                foreach (var l in map.Landmarks)
                    if (Vector2.Distance(p, l.Pos) < l.Radius + 12f) return false;
            }
        // E il cancello deve guardare una terra raggiungibile (non il mare)
        var gate = World(GateX, MinZ - 14f);
        return map.Sample(gate.X, gate.Y).Land >= 0.97f;
    }

    /// <summary>Gli aerei: uno per hangar (il primo bimotore) e una fila sul piazzale, col muso verso le piste.</summary>
    private void PlacePlanes()
    {
        int seed = (int)(Center.X * 7f + Center.Y * 13f);
        for (int i = 0; i < Hangars.Length; i++)
            Planes.Add(new PlaneSpot(Hangars[i].Center + new Vector2(0f, 0.5f), MathF.PI / 2f, i == 0, seed + i));
        float[] xs = [-56f, -44f, -30f, -16f, -2f, 14f, 26f];
        for (int i = 0; i < xs.Length; i++)
        {
            if (Noise.Hash01(seed, i, 77) < 0.25f) continue; // qualche posto vuoto
            bool twin = Noise.Hash01(seed, i, 78) < 0.4f;
            Planes.Add(new PlaneSpot(new Vector2(xs[i], -16f), MathF.PI / 2f, twin, seed + 10 + i));
        }
    }

    /// <summary>
    /// Gli stalli occupati del parcheggio (un po' più della metà, sempre gli stessi per questo aeroporto): posizione nel
    /// mondo e direzione del muso (verso la corsia in mezzo). Lì il gioco mette auto vere, che si possono prendere.
    /// </summary>
    public List<(Vector3 Pos, float Yaw)> ParkedCars()
    {
        var list = new List<(Vector3, float)>();
        var (pmin, pmax) = Parking;
        float mid = (pmin.Y + pmax.Y) * 0.5f;
        foreach (float z in new[] { pmin.Y + 2.6f, pmax.Y - 2.6f })
            for (float x = pmin.X + 4.5f; x < pmax.X - 1f; x += 3f)
            {
                if (Noise.Hash01((int)(x * 3f), (int)(z * 3f), (int)Center.X) < 0.45f) continue;
                Vector2 at = World(x, z + (z < mid ? -0.2f : 0.2f));
                // Muso verso la corsia centrale del parcheggio
                Vector2 toward = World(x, mid) - at;
                list.Add((new Vector3(at.X, BaseY, at.Y), MathF.Atan2(toward.X, toward.Y)));
            }
        return list;
    }

    // ------------------------------------------------------------------ servizi per il resto del mondo

    /// <summary>Il punto è riservato all'aeroporto (con un margine)? Vale come la fascia della ferrovia.</summary>
    public static bool Keepout(float x, float z, float margin = 0f) => Current?.Inside(new Vector2(x, z), margin + 2f) == true;

    /// <summary>Quota del terreno: dentro l'aeroporto spianata, che sfuma nel terreno attorno in 10 unità.</summary>
    public static float Flatten(float x, float z, float h)
    {
        if (Current is not { } a) return h;
        float out_ = a.Outside(new Vector2(x, z), 1f);
        return out_ >= 10f ? h : Noise.Lerp(a.BaseY, h, Noise.Smooth(0f, 10f, out_));
    }
}
