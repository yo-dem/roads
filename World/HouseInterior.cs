using System.Numerics;
using Roads.Rendering;
using Silk.NET.OpenGL;

namespace Roads.World;

/// <summary>
/// La porta d'ingresso di un edificio: <see cref="Pos"/> è il punto davanti alla porta (mondo, a terra), <see cref="Yaw"/>
/// la direzione dell'edificio (il suo +Z guarda fuori dalla porta), <see cref="Seed"/> sceglie l'interno.
/// </summary>
public readonly record struct HouseDoor(Vector3 Pos, float Yaw, int Seed, bool City, bool Shop, int Floors);

/// <summary>
/// L'interno di una casa, un ambiente a parte (non dentro i muri visti da fuori): un grande locale a misura del
/// personaggio (alto 0,78) con l'ingresso, il soggiorno (divano, poltrona, tavolino, tappeto, TV, libreria), l'angolo
/// cottura (frigo, lavello, fornelli, cappa, pensili) e il tavolo da pranzo con le sedie. Le finestre lasciano entrare il
/// sole (sul pavimento si vedono le chiazze di luce), le lampade a sospensione fanno luce. Colori e dettagli vengono dal
/// seme della porta: la stessa casa è sempre uguale.
/// Coordinate locali: x di lato, z verso la porta d'ingresso (il muro +Z è quello sulla strada), y dal pavimento.
/// </summary>
public sealed class HouseInterior : IDisposable
{
    public const float HalfW = 3f, HalfD = 2.3f, Height = 1.4f;
    private const float WallT = 0.12f;
    /// <summary>Quota del pavimento nel mondo: lontano da tutto, sopra il territorio (l'interno è una scena a parte).</summary>
    public const float FloorY = 600f;

    /// <summary>La porta d'ingresso vista da dentro (centro sul pavimento).</summary>
    public static readonly Vector2 Entrance = new(2.1f, HalfD);
    /// <summary>Dove ci si ritrova entrando (qualche passo dentro: la camera ci sta, alle spalle), rivolti al fondo della stanza.</summary>
    public static readonly Vector2 Spawn = new(2.1f, HalfD - 1.25f);

    public readonly HouseDoor Door;
    public readonly Matrix4x4 Model;
    private readonly Mesh _mesh, _lamps, _glass, _nightGlass, _screen;
    private readonly List<(float X0, float Z0, float X1, float Z1, float Top)> _blocks = new();
    /// <summary>Posti a sedere (locali): dove sta il sedere e verso dove guarda chi siede.</summary>
    public readonly List<(Vector3 Pos, float Yaw)> Seats = new();
    /// <summary>Le lampade (mondo): fanno luce come i lampioni di notte.</summary>
    public readonly List<Vector3> Lights = new();

    // ------------------------------------------------------------------ colori

    private static readonly Vector3[] Paints =
    [
        new(0.93f, 0.86f, 0.72f), new(0.80f, 0.88f, 0.82f), new(0.86f, 0.82f, 0.92f), new(0.95f, 0.80f, 0.70f),
        new(0.78f, 0.86f, 0.94f), new(0.94f, 0.90f, 0.80f), new(0.90f, 0.78f, 0.78f),
    ];
    private static readonly Vector3[] Woods =
    [
        new(0.62f, 0.44f, 0.28f), new(0.74f, 0.56f, 0.36f), new(0.50f, 0.34f, 0.22f), new(0.80f, 0.66f, 0.46f),
    ];
    private static readonly Vector3[] Fabrics =
    [
        new(0.26f, 0.42f, 0.62f), new(0.70f, 0.30f, 0.26f), new(0.36f, 0.56f, 0.40f), new(0.84f, 0.66f, 0.30f),
        new(0.52f, 0.40f, 0.62f), new(0.48f, 0.50f, 0.54f), new(0.86f, 0.52f, 0.46f),
    ];
    private static readonly Vector3[] Cabinets =
    [
        new(0.92f, 0.92f, 0.90f), new(0.56f, 0.70f, 0.64f), new(0.38f, 0.48f, 0.66f), new(0.90f, 0.84f, 0.70f),
        new(0.80f, 0.54f, 0.42f),
    ];
    private static readonly Vector3 White = new(0.95f, 0.95f, 0.93f);
    private static readonly Vector3 Steel = new(0.70f, 0.72f, 0.75f);
    private static readonly Vector3 Dark = new(0.14f, 0.14f, 0.16f);
    private static readonly Vector3 Warm = new(1f, 0.86f, 0.58f);

    private readonly Random _rng;
    private readonly Vector3 _paint, _wood, _fabric, _cabinet, _accent;

    public HouseInterior(GL gl, HouseDoor door)
    {
        Door = door;
        Model = Matrix4x4.CreateRotationY(door.Yaw) * Matrix4x4.CreateTranslation(door.Pos.X, FloorY, door.Pos.Z);
        _rng = new Random(door.Seed);
        _paint = Paints[_rng.Next(Paints.Length)];
        _wood = Woods[_rng.Next(Woods.Length)];
        _fabric = Fabrics[_rng.Next(Fabrics.Length)];
        _cabinet = Cabinets[_rng.Next(Cabinets.Length)];
        _accent = Fabrics[(_rng.Next(Fabrics.Length - 1) + 1 + Array.IndexOf(Fabrics, _fabric)) % Fabrics.Length];

        var mb = new MeshBuilder();
        var lamps = new MeshBuilder();
        var glass = new MeshBuilder();
        var nightGlass = new MeshBuilder();
        var screen = new MeshBuilder();
        Shell(mb, glass, nightGlass);
        Hall(mb);
        Kitchen(mb, lamps);
        Dining(mb, lamps);
        Living(mb, lamps, screen);
        _mesh = mb.Build(gl);
        _lamps = lamps.Build(gl);
        _glass = glass.Build(gl);
        _nightGlass = nightGlass.Build(gl);
        _screen = screen.Build(gl);
    }

    // ------------------------------------------------------------------ da locale a mondo

    public Vector3 World(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), Model);
    public Vector3 World(Vector3 p) => Vector3.Transform(p, Model);
    /// <summary>Una direzione locale (yaw) nel mondo.</summary>
    public float WorldYaw(float yaw) => yaw + Door.Yaw;

    /// <summary>Il punto del mondo riportato nella stanza (x, z).</summary>
    public Vector2 Local(Vector3 world)
    {
        Matrix4x4.Invert(Model, out var inv);
        var p = Vector3.Transform(world, inv);
        return new Vector2(p.X, p.Z);
    }

    /// <summary>Ci si può stare con un cerchio di raggio <paramref name="r"/>? Dentro i muri e fuori dai mobili.</summary>
    public bool Free(Vector2 p, float r)
    {
        if (MathF.Abs(p.X) > HalfW - r || MathF.Abs(p.Y) > HalfD - r) return false;
        foreach (var (x0, z0, x1, z1, _) in _blocks)
            if (p.X > x0 - r && p.X < x1 + r && p.Y > z0 - r && p.Y < z1 + r) return false;
        return true;
    }

    /// <summary>
    /// La camera può stare in <paramref name="p"/> a quota <paramref name="y"/>? Dentro i muri, fuori dai mobili alti
    /// (tranne quello in cui sta <paramref name="from"/>: il divano o la sedia su cui si è seduti).
    /// </summary>
    public bool CameraFree(Vector2 p, float y, Vector2 from)
    {
        const float m = 0.08f;
        if (MathF.Abs(p.X) > HalfW - m || MathF.Abs(p.Y) > HalfD - m) return false;
        foreach (var (x0, z0, x1, z1, top) in _blocks)
        {
            if (from.X > x0 - m && from.X < x1 + m && from.Y > z0 - m && from.Y < z1 + m) continue;
            if (y < top + 0.05f && p.X > x0 - m && p.X < x1 + m && p.Y > z0 - m && p.Y < z1 + m) return false;
        }
        return true;
    }

    /// <summary>Davanti alla porta d'ingresso (da dentro): lì E fa uscire.</summary>
    public static bool AtExit(Vector2 p) => Vector2.Distance(p, new Vector2(Entrance.X, Entrance.Y - 0.3f)) < 0.55f;

    /// <summary>Il posto a sedere più vicino a <paramref name="p"/> (locale) entro <paramref name="reach"/>, -1 se nessuno.</summary>
    public int NearestSeat(Vector2 p, float reach)
    {
        int best = -1;
        for (int i = 0; i < Seats.Count; i++)
        {
            float d = Vector2.Distance(p, new Vector2(Seats[i].Pos.X, Seats[i].Pos.Z));
            if (d < reach) { reach = d; best = i; }
        }
        return best;
    }

    /// <summary>
    /// Da disegnare: la stanza, le lampade accese, i vetri (luminosi di giorno: fuori c'è il cielo) e lo schermo della TV.
    /// </summary>
    public void Collect(List<DrawItem> items, float daylight)
    {
        items.Add(new DrawItem(_mesh, Model));
        items.Add(new DrawItem(_lamps, Model, 1f, CastShadow: false));
        // Di giorno i vetri sono chiari di cielo; col buio blu notte (non li schiarisce la luce delle lampade)
        if (daylight > 0.3f) items.Add(new DrawItem(_glass, Model, 0.1f + 0.5f * daylight, CastShadow: false));
        else items.Add(new DrawItem(_nightGlass, Model, 1f, CastShadow: false));
        items.Add(new DrawItem(_screen, Model, 0.85f, CastShadow: false));
    }

    // ------------------------------------------------------------------ costruzione: aiuti

    /// <summary>Un ingombro sul pavimento (locale) alto <paramref name="top"/>: lì non si cammina, e la camera non ci entra.</summary>
    private void Block(float x0, float z0, float x1, float z1, float top = 0.5f) =>
        _blocks.Add((MathF.Min(x0, x1), MathF.Min(z0, z1), MathF.Max(x0, x1), MathF.Max(z0, z1), top));

    private void Seat(MeshBuilder mb, Vector3 local, Vector3 facing)
    {
        var p = Vector3.Transform(local, mb.Transform);
        var f = Vector3.TransformNormal(facing, mb.Transform);
        Seats.Add((p, MathF.Atan2(f.X, f.Z)));
    }

    private Vector3 Vary(Vector3 c, float amount) => c * (1f - amount + 2f * amount * _rng.NextSingle());

    /// <summary>Esegue <paramref name="build"/> con l'origine in <paramref name="at"/>, girato di <paramref name="yaw"/>.</summary>
    private static void At(MeshBuilder mb, Vector3 at, float yaw, Action build)
    {
        var old = mb.Transform;
        mb.Transform = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(at) * old;
        build();
        mb.Transform = old;
    }

    // ------------------------------------------------------------------ muri, pavimento, soffitto, finestre

    private readonly record struct Opening(float From, float To, float Bottom, float Top);

    private void Shell(MeshBuilder mb, MeshBuilder glass, MeshBuilder nightGlass)
    {
        // Pavimento: listoni di legno sfalsati (in cucina, piastrelle)
        mb.AddBox(new Vector3(0, -0.06f, 0), new Vector3(HalfW * 2f + 3f, 0.1f, HalfD * 2f + 3f), _wood * 0.6f);
        const float Plank = 0.24f;
        for (float x = -HalfW; x < HalfW - 0.01f; x += Plank)
        {
            float z = -HalfD - _rng.NextSingle() * 1.2f;
            while (z < HalfD)
            {
                float len = 1.1f + _rng.NextSingle() * 0.8f;
                float z0 = MathF.Max(z, -HalfD), z1 = MathF.Min(z + len, HalfD);
                float cx = x + Plank * 0.5f;
                bool kitchen = cx < -0.3f && (z0 + z1) * 0.5f < -1.1f;
                if (!kitchen && z1 - z0 > 0.02f)
                    mb.AddBox(new Vector3(cx, -0.005f, (z0 + z1) * 0.5f), new Vector3(Plank - 0.012f, 0.012f, z1 - z0 - 0.012f), Vary(_wood, 0.07f));
                z += len;
            }
        }
        // Piastrelle della cucina, a scacchi
        var tileA = Vary(new Vector3(0.90f, 0.88f, 0.84f), 0.03f);
        var tileB = _cabinet.X + _cabinet.Y + _cabinet.Z > 2.5f ? new Vector3(0.36f, 0.40f, 0.46f) : _cabinet * 0.8f;
        const float Tile = 0.3f;
        int ix = 0;
        for (float x = -HalfW; x < -0.3f - 0.01f; x += Tile, ix++)
        {
            int iz = 0;
            for (float z = -HalfD; z < -1.1f - 0.01f; z += Tile, iz++)
                mb.AddBox(new Vector3(x + Tile * 0.5f, -0.003f, z + Tile * 0.5f), new Vector3(Tile - 0.01f, 0.014f, Tile - 0.01f),
                          (ix + iz) % 2 == 0 ? tileA : tileB);
        }

        // Soffitto
        // (largo ben oltre i muri: il bordo della sua ombra cade fuori, non sulla cima dei muri)
        mb.AddBox(new Vector3(0, Height + 0.1f, 0), new Vector3(HalfW * 2f + 3f, 0.2f, HalfD * 2f + 3f), White);

        // Muri con le aperture: porta e finestre
        var front = new List<Opening> { new(Entrance.X - 0.24f, Entrance.X + 0.24f, 0f, 1.04f), new(-1.65f, -0.95f, 0.45f, 1.12f) };
        var back = new List<Opening> { new(-2.25f, -1.55f, 0.66f, 1.12f), new(1.25f, 1.95f, 0.62f, 1.12f) };
        var right = new List<Opening> { new(-0.95f, -0.25f, 0.45f, 1.12f) };   // x = +HalfW, lungo z
        var left = new List<Opening> { new(1.05f, 1.75f, 0.45f, 1.12f) };     // x = -HalfW, lungo z
        Wall(mb, glass, nightGlass, true, HalfD, HalfW, front);
        Wall(mb, glass, nightGlass, true, -HalfD, HalfW, back);
        Wall(mb, glass, nightGlass, false, HalfW, HalfD, right);
        Wall(mb, glass, nightGlass, false, -HalfW, HalfD, left);
    }

    /// <summary>
    /// Un muro dritto: <paramref name="alongX"/> se corre lungo x (sta a z = <paramref name="at"/>), se no lungo z (a x =
    /// <paramref name="at"/>). Pezzi pieni attorno alle aperture; per ogni finestra telaio, davanzale, vetro, tende e
    /// termosifone; lungo il muro il battiscopa.
    /// </summary>
    private void Wall(MeshBuilder mb, MeshBuilder glass, MeshBuilder nightGlass, bool alongX, float at, float half, List<Opening> holes)
    {
        float inward = -MathF.Sign(at); // verso il centro della stanza
        float wallCenter = at - inward * WallT * 0.5f;
        Vector3 P(float t, float y, float d) => alongX ? new Vector3(t, y, d) : new Vector3(d, y, t);
        Vector3 S(float len, float h, float thick) => alongX ? new Vector3(len, h, thick) : new Vector3(thick, h, len);
        void Piece(float t0, float t1, float y0, float y1)
        {
            if (t1 - t0 < 0.005f || y1 - y0 < 0.005f) return;
            mb.AddBox(P((t0 + t1) * 0.5f, (y0 + y1) * 0.5f, wallCenter), S(t1 - t0, y1 - y0, WallT), _paint);
        }
        holes.Sort((a, b) => a.From.CompareTo(b.From));
        float span = half + WallT;
        float cursor = -span;
        foreach (var h in holes)
        {
            Piece(cursor, h.From, 0f, Height);
            Piece(h.From, h.To, 0f, h.Bottom);
            Piece(h.From, h.To, h.Top, Height);
            cursor = h.To;
        }
        Piece(cursor, span, 0f, Height);

        // Battiscopa (non davanti alla porta)
        float skirt = at + inward * 0.012f;
        cursor = -half;
        foreach (var h in holes.Where(h => h.Bottom < 0.01f).Append(new Opening(half, half, 0f, 0f)))
        {
            if (h.From - cursor > 0.01f)
                mb.AddBox(P((cursor + h.From) * 0.5f, 0.035f, skirt), S(h.From - cursor, 0.07f, 0.025f), White * 0.96f);
            cursor = h.To;
        }

        foreach (var h in holes)
        {
            float mid = (h.From + h.To) * 0.5f, w = h.To - h.From;
            if (h.Bottom < 0.01f)
            {
                // Porta d'ingresso: anta chiusa con le specchiature, maniglia, stipiti
                var leaf = Vary(_wood, 0.05f) * 0.85f;
                mb.AddBox(P(mid, h.Top * 0.5f, at - inward * 0.02f), S(w, h.Top, 0.05f), leaf);
                foreach (float py in new[] { 0.28f, 0.72f })
                    mb.AddBox(P(mid, py, at + inward * 0.006f), S(w * 0.66f, 0.3f, 0.012f), leaf * 1.12f);
                mb.AddBox(P(mid - w * 0.32f, 0.5f, at + inward * 0.03f), S(0.07f, 0.02f, 0.03f), Steel);
                mb.AddBox(P(mid - w * 0.32f, 0.5f, at + inward * 0.015f), S(0.03f, 0.06f, 0.012f), Steel);
                Frame(h, 0.045f);
                continue;
            }
            // Finestra: vetro luminoso (fuori c'è il giorno), telaio a croce, davanzale
            glass.AddBox(P(mid, (h.Bottom + h.Top) * 0.5f, wallCenter), S(w, h.Top - h.Bottom, 0.02f), new Vector3(0.82f, 0.90f, 1f));
            nightGlass.AddBox(P(mid, (h.Bottom + h.Top) * 0.5f, wallCenter), S(w, h.Top - h.Bottom, 0.02f), new Vector3(0.05f, 0.08f, 0.17f));
            Frame(h, 0.035f);
            mb.AddBox(P(mid, (h.Bottom + h.Top) * 0.5f, wallCenter + inward * 0.012f), S(0.025f, h.Top - h.Bottom, 0.03f), White);
            mb.AddBox(P(mid, h.Bottom + (h.Top - h.Bottom) * 0.62f, wallCenter + inward * 0.012f), S(w, 0.025f, 0.03f), White);
            mb.AddBox(P(mid, h.Bottom - 0.012f, at + inward * 0.06f), S(w + 0.12f, 0.025f, 0.12f), White * 0.97f);
            // Tende ai lati, a pieghe, col bastone
            var curtain = _accent;
            mb.AddBox(P(mid, h.Top + 0.09f, at + inward * 0.07f), S(w + 0.5f, 0.018f, 0.018f), Dark);
            foreach (float side in new[] { -1f, 1f })
                for (int k = 0; k < 4; k++)
                {
                    float t = mid + side * (w * 0.5f + 0.02f + k * 0.045f);
                    float depth = at + inward * (0.07f + (k % 2) * 0.025f);
                    mb.AddBox(P(t, (h.Top + 0.08f + 0.28f) * 0.5f, depth), S(0.05f, h.Top + 0.08f - 0.28f, 0.02f), curtain * (k % 2 == 0 ? 1f : 0.88f));
                }
            // Termosifone sotto le finestre basse
            if (h.Bottom < 0.5f)
            {
                float rw = w * 0.85f;
                for (int k = 0; k < 7; k++)
                    mb.AddBox(P(mid - rw * 0.5f + (k + 0.5f) * rw / 7f, 0.22f, at + inward * 0.045f), S(rw / 7f - 0.012f, 0.26f, 0.05f), White * 0.93f);
                mb.AddBox(P(mid, 0.075f, at + inward * 0.045f), S(rw, 0.02f, 0.03f), White * 0.85f);
            }
        }

        void Frame(Opening h, float t)
        {
            float mid = (h.From + h.To) * 0.5f, w = h.To - h.From, d = at + inward * 0.012f;
            mb.AddBox(P(h.From - t * 0.5f, (h.Bottom + h.Top) * 0.5f, d), S(t, h.Top - h.Bottom + t, 0.05f), White);
            mb.AddBox(P(h.To + t * 0.5f, (h.Bottom + h.Top) * 0.5f, d), S(t, h.Top - h.Bottom + t, 0.05f), White);
            mb.AddBox(P(mid, h.Top + t * 0.5f, d), S(w + t * 2f, t, 0.05f), White);
        }
    }

    // ------------------------------------------------------------------ ingresso

    private void Hall(MeshBuilder mb)
    {
        // Zerbino con il bordo
        var mat = new Vector3(0.46f, 0.34f, 0.24f);
        mb.AddBox(new Vector3(Entrance.X, 0.006f, HalfD - 0.22f), new Vector3(0.52f, 0.012f, 0.3f), mat * 0.7f);
        mb.AddBox(new Vector3(Entrance.X, 0.009f, HalfD - 0.22f), new Vector3(0.46f, 0.012f, 0.24f), mat);
        // Appendiabiti nell'angolo: piede, asta, pomelli, un cappotto e un cappello
        var at = new Vector3(2.75f, 0f, 2.05f);
        mb.AddPrism(at, 0.09f, 0.07f, 0.03f, 10, _wood * 0.6f);
        mb.AddPrism(at, 0.018f, 0.018f, 0.95f, 8, _wood * 0.6f);
        for (int k = 0; k < 4; k++)
        {
            float a = k * MathF.PI / 2f + 0.4f;
            mb.AddBox(at + new Vector3(MathF.Cos(a) * 0.05f, 0.9f, MathF.Sin(a) * 0.05f), new Vector3(0.03f, 0.02f, 0.03f), _wood * 0.5f);
        }
        mb.AddBox(at + new Vector3(0.05f, 0.66f, 0.0f), new Vector3(0.05f, 0.42f, 0.18f), _fabric * 0.7f);   // cappotto
        mb.AddPrism(at + new Vector3(-0.02f, 0.95f, 0f), 0.07f, 0.06f, 0.05f, 10, _accent * 0.6f);        // cappello
        mb.AddPrism(at + new Vector3(-0.02f, 0.94f, 0f), 0.11f, 0.11f, 0.012f, 12, _accent * 0.6f);
        // Portaombrelli con due ombrelli
        var um = new Vector3(2.8f, 0f, 1.7f);
        mb.AddPrism(um, 0.06f, 0.06f, 0.22f, 10, Steel * 0.8f);
        mb.AddPrism(um + new Vector3(0.015f, 0.2f, 0f), 0.012f, 0.012f, 0.16f, 6, Dark);
        mb.AddCone(um + new Vector3(-0.02f, 0.16f, 0.01f), 0.03f, 0.2f, 8, new Vector3(0.82f, 0.22f, 0.22f));
        Block(2.6f, 1.6f, 3f, 2.3f, 1.0f);
    }

    // ------------------------------------------------------------------ cucina

    private void Kitchen(MeshBuilder mb, MeshBuilder lamps)
    {
        const float Back = -HalfD, CounterD = 0.33f, CounterH = 0.45f;
        float front = Back + CounterD;
        var top = _rng.NextSingle() < 0.5f ? new Vector3(0.22f, 0.22f, 0.24f) : new Vector3(0.86f, 0.84f, 0.80f);

        // Frigorifero alto con due ante e le maniglie
        float fx0 = -HalfW, fx1 = -HalfW + 0.42f, fh = 0.98f;
        var fridge = _rng.NextSingle() < 0.3f ? new Vector3(0.62f, 0.80f, 0.86f) : White;
        mb.AddBox(new Vector3((fx0 + fx1) * 0.5f, fh * 0.5f, Back + 0.19f), new Vector3(fx1 - fx0 - 0.01f, fh, 0.38f), fridge);
        mb.AddBox(new Vector3((fx0 + fx1) * 0.5f, 0.62f, Back + 0.382f), new Vector3(fx1 - fx0 - 0.04f, 0.008f, 0.01f), fridge * 0.8f);
        foreach (float y in new[] { 0.45f, 0.8f })
            mb.AddBox(new Vector3(fx1 - 0.06f, y, Back + 0.39f), new Vector3(0.018f, 0.16f, 0.02f), Steel);
        // Calamite e un disegno sul frigo
        mb.AddBox(new Vector3(fx0 + 0.15f, 0.78f, Back + 0.387f), new Vector3(0.1f, 0.13f, 0.004f), new Vector3(0.98f, 0.97f, 0.9f));
        mb.AddBox(new Vector3(fx0 + 0.15f, 0.8f, Back + 0.39f), new Vector3(0.06f, 0.03f, 0.004f), _accent);
        Block(fx0, Back, fx1, Back + 0.4f, 1.0f);

        // Mobile base: ante con le maniglie, zoccolo, piano di lavoro
        float cx0 = fx1 + 0.01f, cx1 = -0.45f;
        mb.AddBox(new Vector3((cx0 + cx1) * 0.5f, 0.02f, Back + CounterD * 0.5f - 0.02f), new Vector3(cx1 - cx0, 0.04f, CounterD - 0.04f), Dark);
        mb.AddBox(new Vector3((cx0 + cx1) * 0.5f, (CounterH + 0.04f) * 0.5f, Back + CounterD * 0.5f - 0.01f), new Vector3(cx1 - cx0, CounterH - 0.04f, CounterD - 0.02f), _cabinet * 0.9f);
        int doors = (int)((cx1 - cx0) / 0.3f);
        for (int k = 0; k < doors; k++)
        {
            float x = cx0 + (k + 0.5f) * (cx1 - cx0) / doors;
            mb.AddBox(new Vector3(x, 0.25f, front - 0.005f), new Vector3((cx1 - cx0) / doors - 0.015f, 0.36f, 0.01f), _cabinet);
            mb.AddBox(new Vector3(x + ((k % 2) * 2 - 1) * 0.08f, 0.38f, front + 0.005f), new Vector3(0.012f, 0.06f, 0.015f), Steel);
        }
        mb.AddBox(new Vector3((cx0 + cx1) * 0.5f - 0.01f, CounterH + 0.012f, Back + CounterD * 0.5f + 0.005f), new Vector3(cx1 - cx0 + 0.02f, 0.025f, CounterD + 0.02f), top);
        Block(cx0, Back, cx1, front + 0.02f, 1.15f); // (coi pensili sopra)
        // Rivestimento a piastrelline tra piano e pensili
        var splash = Vary(new Vector3(0.88f, 0.90f, 0.92f), 0.04f);
        for (float x = cx0; x < cx1 - 0.01f; x += 0.1f)
            for (float y = CounterH + 0.03f; y < 0.64f; y += 0.06f)
                if (x + 0.1f < -2.25f || x > -1.55f || y < 0.64f)
                    mb.AddBox(new Vector3(x + 0.05f, y + 0.03f, Back + 0.006f), new Vector3(0.094f, 0.054f, 0.01f), ((int)(x * 10f) + (int)(y * 16f)) % 5 == 0 ? _cabinet * 0.9f : splash);

        // Lavello sotto la finestra: vasca, rubinetto, uno strofinaccio
        float sx = -1.9f;
        mb.AddBox(new Vector3(sx, CounterH + 0.02f, Back + 0.17f), new Vector3(0.36f, 0.02f, 0.24f), Steel);
        mb.AddBox(new Vector3(sx, CounterH + 0.012f, Back + 0.17f), new Vector3(0.3f, 0.02f, 0.18f), Steel * 0.6f);
        mb.AddPrism(new Vector3(sx, CounterH + 0.025f, Back + 0.04f), 0.012f, 0.012f, 0.12f, 8, Steel);
        mb.AddBox(new Vector3(sx, CounterH + 0.14f, Back + 0.08f), new Vector3(0.018f, 0.018f, 0.09f), Steel);
        mb.AddBox(new Vector3(sx + 0.3f, 0.36f, front + 0.012f), new Vector3(0.08f, 0.12f, 0.008f), _accent);
        // Piante aromatiche sul davanzale della cucina
        for (int k = 0; k < 3; k++)
        {
            var pot = new Vector3(sx - 0.2f + k * 0.2f, 0.66f, Back + 0.04f);
            mb.AddPrism(pot, 0.035f, 0.045f, 0.06f, 8, new Vector3(0.78f, 0.44f, 0.30f));
            mb.AddIcosphere(pot + new Vector3(0, 0.1f, 0), new Vector3(0.05f, 0.05f, 0.05f), 1, Vary(new Vector3(0.30f, 0.60f, 0.28f), 0.15f), _rng, 0.2f);
        }

        // Piano cottura con quattro fuochi, forno sotto con il vetro, cappa sopra
        float stove = -0.95f;
        mb.AddBox(new Vector3(stove, CounterH + 0.028f, Back + 0.17f), new Vector3(0.38f, 0.01f, 0.26f), Dark);
        foreach (float ox in new[] { -0.09f, 0.09f })
            foreach (float oz in new[] { -0.06f, 0.06f })
            {
                mb.AddPrism(new Vector3(stove + ox, CounterH + 0.032f, Back + 0.17f + oz), 0.045f, 0.045f, 0.008f, 10, new Vector3(0.3f, 0.3f, 0.32f));
                mb.AddPrism(new Vector3(stove + ox, CounterH + 0.036f, Back + 0.17f + oz), 0.022f, 0.022f, 0.006f, 8, Dark);
            }
        // Una pentola su un fuoco
        mb.AddPrism(new Vector3(stove + 0.09f, CounterH + 0.04f, Back + 0.11f), 0.06f, 0.06f, 0.07f, 12, Steel * 0.95f);
        mb.AddPrism(new Vector3(stove + 0.09f, CounterH + 0.11f, Back + 0.11f), 0.062f, 0.05f, 0.012f, 12, Steel * 0.8f);
        mb.AddBox(new Vector3(stove, 0.24f, front + 0.004f), new Vector3(0.36f, 0.34f, 0.012f), Dark * 1.4f);
        mb.AddBox(new Vector3(stove, 0.22f, front + 0.012f), new Vector3(0.26f, 0.16f, 0.006f), new Vector3(0.12f, 0.1f, 0.08f));
        mb.AddBox(new Vector3(stove, 0.37f, front + 0.02f), new Vector3(0.26f, 0.014f, 0.016f), Steel);
        for (int k = 0; k < 4; k++)
            mb.AddPrism(new Vector3(stove - 0.12f + k * 0.08f, 0.4f, front + 0.008f), 0.012f, 0.012f, 0.012f, 8, Steel, 0f);
        mb.AddBox(new Vector3(stove, 1.0f, Back + 0.14f), new Vector3(0.42f, 0.08f, 0.28f), Steel);
        mb.AddBox(new Vector3(stove, 1.2f, Back + 0.08f), new Vector3(0.16f, 0.34f, 0.14f), Steel);
        lamps.AddBox(new Vector3(stove, 0.955f, Back + 0.16f), new Vector3(0.1f, 0.01f, 0.06f), Warm);

        // Pensili ai lati della finestra, con ante e maniglie
        foreach (var (x0, x1) in new[] { (cx0, -2.3f), (-1.5f, -1.18f) })
        {
            if (x1 - x0 < 0.1f) continue;
            mb.AddBox(new Vector3((x0 + x1) * 0.5f, 0.92f, Back + 0.1f), new Vector3(x1 - x0, 0.36f, 0.2f), _cabinet);
            mb.AddBox(new Vector3((x0 + x1) * 0.5f, 0.92f, Back + 0.202f), new Vector3(0.006f, 0.34f, 0.004f), _cabinet * 0.8f);
            mb.AddBox(new Vector3((x0 + x1) * 0.5f - 0.03f, 0.79f, Back + 0.21f), new Vector3(0.012f, 0.05f, 0.012f), Steel);
            mb.AddBox(new Vector3((x0 + x1) * 0.5f + 0.03f, 0.79f, Back + 0.21f), new Vector3(0.012f, 0.05f, 0.012f), Steel);
        }
        // Mensola con i barattoli tra la cappa e il frigo... e sul piano: tagliere, bollitore, fruttiera
        mb.AddBox(new Vector3(-0.62f, 0.82f, Back + 0.08f), new Vector3(0.28f, 0.02f, 0.15f), _wood);
        for (int k = 0; k < 3; k++)
        {
            var jar = new Vector3(-0.72f + k * 0.1f, 0.83f, Back + 0.08f);
            mb.AddPrism(jar, 0.03f, 0.03f, 0.08f + k * 0.01f, 8, new Vector3(0.85f, 0.88f, 0.86f));
            mb.AddPrism(jar + new Vector3(0, 0.08f + k * 0.01f, 0), 0.032f, 0.032f, 0.015f, 8, Fabrics[(k + 2) % Fabrics.Length]);
        }
        mb.AddBox(new Vector3(-1.45f, CounterH + 0.032f, Back + 0.18f), new Vector3(0.2f, 0.012f, 0.14f), _wood * 1.1f);
        mb.AddPrism(new Vector3(-2.45f, CounterH + 0.025f, Back + 0.15f), 0.05f, 0.04f, 0.1f, 10, _accent);
        mb.AddBox(new Vector3(-2.45f, CounterH + 0.13f, Back + 0.15f), new Vector3(0.012f, 0.03f, 0.06f), Dark);
    }

    // ------------------------------------------------------------------ zona pranzo

    private void Dining(MeshBuilder mb, MeshBuilder lamps)
    {
        var c = new Vector3(-1.5f, 0f, 0.55f);
        const float L = 1.0f, D = 0.62f, H = 0.40f;
        var wood = Vary(_wood, 0.06f);
        // Tavolo: gambe, fascia, piano; tovaglia a metà, vaso coi fiori, fruttiera
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                mb.AddBox(c + new Vector3(sx * (L * 0.5f - 0.05f), H * 0.5f, sz * (D * 0.5f - 0.05f)), new Vector3(0.04f, H, 0.04f), wood * 0.85f);
        mb.AddBox(c + new Vector3(0, H - 0.04f, 0), new Vector3(L - 0.06f, 0.05f, D - 0.06f), wood * 0.85f);
        mb.AddBox(c + new Vector3(0, H - 0.005f, 0), new Vector3(L, 0.025f, D), wood);
        mb.AddBox(c + new Vector3(0, H + 0.009f, 0), new Vector3(0.28f, 0.004f, D + 0.02f), _accent * 1.05f);
        mb.AddPrism(c + new Vector3(0, H + 0.011f, 0), 0.035f, 0.025f, 0.11f, 8, new Vector3(0.88f, 0.9f, 0.92f));
        for (int k = 0; k < 5; k++)
        {
            float a = k * 1.26f;
            var stem = c + new Vector3(MathF.Cos(a) * 0.025f, H + 0.17f, MathF.Sin(a) * 0.025f);
            mb.AddBox(stem - new Vector3(0, 0.04f, 0), new Vector3(0.006f, 0.08f, 0.006f), new Vector3(0.3f, 0.55f, 0.25f));
            mb.AddIcosphere(stem + new Vector3(0, 0.01f, 0), new Vector3(0.025f, 0.02f, 0.025f), 0, Fabrics[(k * 3 + _rng.Next(3)) % Fabrics.Length] * 1.2f);
        }
        var bowl = c + new Vector3(0.3f, H + 0.011f, -0.08f);
        mb.AddPrism(bowl, 0.05f, 0.09f, 0.04f, 12, White);
        foreach (var (o, col) in new[] { (new Vector3(0.02f, 0.06f, 0.01f), new Vector3(0.95f, 0.55f, 0.1f)), (new Vector3(-0.03f, 0.055f, -0.02f), new Vector3(0.85f, 0.15f, 0.12f)), (new Vector3(0.0f, 0.06f, 0.035f), new Vector3(0.95f, 0.85f, 0.2f)) })
            mb.AddIcosphere(bowl + o, new Vector3(0.03f, 0.03f, 0.03f), 1, col);
        // Piatti e bicchieri davanti a due posti
        foreach (float px in new[] { -0.25f, 0.25f })
        {
            mb.AddPrism(c + new Vector3(px, H + 0.011f, -D * 0.5f + 0.1f), 0.07f, 0.075f, 0.008f, 14, White);
            mb.AddPrism(c + new Vector3(px + 0.1f, H + 0.011f, -D * 0.5f + 0.06f), 0.015f, 0.018f, 0.05f, 8, new Vector3(0.75f, 0.85f, 0.9f));
        }
        Block(c.X - L * 0.5f, c.Z - D * 0.5f, c.X + L * 0.5f, c.Z + D * 0.5f);

        // Quattro sedie, due per lato lungo, rivolte al tavolo
        var chair = _rng.NextSingle() < 0.5f ? wood : _cabinet * 0.85f;
        foreach (float sz in new[] { -1f, 1f })
            foreach (float px in new[] { -0.25f, 0.25f })
            {
                var at = c + new Vector3(px, 0f, sz * (D * 0.5f + 0.1f));
                At(mb, at, sz > 0f ? MathF.PI : 0f, () => Chair(mb, chair, _fabric));
                Block(at.X - 0.13f, at.Z - 0.12f, at.X + 0.13f, at.Z + 0.12f);
            }

        Pendant(mb, lamps, new Vector3(c.X, 0f, c.Z));
    }

    /// <summary>Una sedia di legno col cuscino (chi siede guarda +Z).</summary>
    private void Chair(MeshBuilder mb, Vector3 wood, Vector3 cushion)
    {
        const float S = Zone.SeatHeight, W = 0.25f, D = 0.23f;
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                mb.AddBox(new Vector3(sx * (W * 0.5f - 0.02f), S * 0.5f, sz * (D * 0.5f - 0.02f)), new Vector3(0.028f, S, 0.028f), wood * 0.9f);
        mb.AddBox(new Vector3(0, S - 0.01f, 0), new Vector3(W, 0.025f, D), wood);
        mb.AddBox(new Vector3(0, S + 0.014f, 0.005f), new Vector3(W - 0.04f, 0.022f, D - 0.04f), cushion);
        foreach (float sx in new[] { -1f, 1f })
            mb.AddBox(new Vector3(sx * (W * 0.5f - 0.02f), S + 0.14f, -D * 0.5f + 0.015f), new Vector3(0.028f, 0.28f, 0.028f), wood * 0.9f);
        foreach (float y in new[] { 0.18f, 0.26f })
            mb.AddBox(new Vector3(0, S + y, -D * 0.5f + 0.015f), new Vector3(W - 0.03f, 0.04f, 0.02f), wood);
        Seat(mb, new Vector3(0f, S + 0.02f, -0.01f), Vector3.UnitZ);
    }

    /// <summary>Lampada a sospensione: filo dal soffitto, paralume, lampadina accesa (e la luce della scena).</summary>
    private void Pendant(MeshBuilder mb, MeshBuilder lamps, Vector3 at)
    {
        float y = Height - 0.42f;
        mb.AddPrism(at + new Vector3(0, Height - 0.015f, 0), 0.04f, 0.04f, 0.015f, 10, White);
        mb.AddBox(at + new Vector3(0, (y + 0.12f + Height) * 0.5f, 0), new Vector3(0.008f, Height - y - 0.12f, 0.008f), Dark);
        var shade = _rng.NextSingle() < 0.5f ? _accent : Dark * 1.6f;
        mb.AddPrism(at + new Vector3(0, y + 0.02f, 0), 0.16f, 0.04f, 0.1f, 14, shade);
        mb.AddPrism(at + new Vector3(0, y + 0.12f, 0), 0.04f, 0.02f, 0.02f, 10, shade);
        lamps.AddIcosphere(at + new Vector3(0, y + 0.01f, 0), new Vector3(0.045f, 0.045f, 0.045f), 1, Warm);
        Lights.Add(World(at + new Vector3(0, y, 0)));
    }

    // ------------------------------------------------------------------ soggiorno

    private void Living(MeshBuilder mb, MeshBuilder lamps, MeshBuilder screen)
    {
        // Tappeto con la bordatura e un motivo a rombi
        var rug = new Vector3(1.6f, 0.012f, -1.0f);
        var rugA = Vary(_accent, 0.05f) * 0.9f;
        var rugB = Vary(new Vector3(0.92f, 0.88f, 0.78f), 0.04f);
        mb.AddBox(rug, new Vector3(2.0f, 0.012f, 1.45f), rugA);
        mb.AddBox(rug + new Vector3(0, 0.003f, 0), new Vector3(1.8f, 0.012f, 1.25f), rugB);
        At(mb, rug + new Vector3(0, 0.006f, 0), MathF.PI / 4f, () =>
        {
            mb.AddBox(Vector3.Zero, new Vector3(0.6f, 0.012f, 0.6f), rugA);
            mb.AddBox(new Vector3(0, 0.002f, 0), new Vector3(0.36f, 0.012f, 0.36f), _fabric);
        });
        foreach (float sx in new[] { -0.65f, 0.65f })
            At(mb, rug + new Vector3(sx, 0.006f, 0), MathF.PI / 4f, () => mb.AddBox(Vector3.Zero, new Vector3(0.2f, 0.012f, 0.2f), rugA));

        // Divano a tre posti contro il muro di fondo, rivolto alla TV
        Sofa(mb, new Vector3(1.6f, 0f, -HalfD + 0.24f), 1.5f, 3);
        Block(0.82f, -HalfD, 2.38f, -HalfD + 0.46f);
        // Poltrona vicino alla finestra, girata verso il tavolino
        At(mb, new Vector3(2.62f, 0f, -0.75f), -MathF.PI / 2f - 0.35f, () => Sofa(mb, Vector3.Zero, 0.5f, 1));
        Block(2.38f, -1.0f, 2.9f, -0.5f);

        // Tavolino: piano, ripiano sotto con le riviste, una tazza, un libro
        var t = new Vector3(1.6f, 0f, -1.15f);
        var tw = Vary(_wood, 0.05f);
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                mb.AddBox(t + new Vector3(sx * 0.36f, 0.1f, sz * 0.18f), new Vector3(0.035f, 0.2f, 0.035f), tw * 0.8f);
        mb.AddBox(t + new Vector3(0, 0.205f, 0), new Vector3(0.8f, 0.025f, 0.44f), tw);
        mb.AddBox(t + new Vector3(0, 0.06f, 0), new Vector3(0.72f, 0.015f, 0.36f), tw * 0.85f);
        mb.AddBox(t + new Vector3(-0.15f, 0.075f, 0.02f), new Vector3(0.18f, 0.015f, 0.24f), new Vector3(0.9f, 0.3f, 0.3f));
        mb.AddBox(t + new Vector3(0.12f, 0.075f, -0.03f), new Vector3(0.2f, 0.015f, 0.26f), new Vector3(0.3f, 0.5f, 0.8f));
        mb.AddPrism(t + new Vector3(0.2f, 0.218f, 0.05f), 0.025f, 0.025f, 0.045f, 10, White);
        mb.AddBox(t + new Vector3(0.235f, 0.24f, 0.05f), new Vector3(0.015f, 0.025f, 0.006f), White);
        At(mb, t + new Vector3(-0.18f, 0.225f, -0.03f), 0.3f, () =>
        {
            mb.AddBox(Vector3.Zero, new Vector3(0.16f, 0.022f, 0.12f), _accent);
            mb.AddBox(new Vector3(0.005f, 0f, 0f), new Vector3(0.15f, 0.018f, 0.115f), White);
        });
        Block(t.X - 0.41f, t.Z - 0.23f, t.X + 0.41f, t.Z + 0.23f);

        // Mobile TV contro il muro sulla strada, con la TV accesa sopra e le casse
        var tv = new Vector3(0.5f, 0f, HalfD - 0.14f);
        mb.AddBox(tv + new Vector3(0, 0.13f, 0), new Vector3(1.0f, 0.24f, 0.26f), _cabinet * 0.75f);
        foreach (float sx in new[] { -0.25f, 0.25f })
            mb.AddBox(tv + new Vector3(sx, 0.13f, -0.132f), new Vector3(0.46f, 0.2f, 0.01f), _cabinet * 0.85f);
        foreach (float sx in new[] { -0.03f, 0.03f })
            mb.AddBox(tv + new Vector3(sx, 0.13f, -0.14f), new Vector3(0.012f, 0.05f, 0.012f), Steel);
        mb.AddBox(tv + new Vector3(0, 0.255f, 0.02f), new Vector3(0.12f, 0.012f, 0.08f), Dark);
        mb.AddBox(tv + new Vector3(0, 0.3f, 0.03f), new Vector3(0.03f, 0.08f, 0.02f), Dark);
        mb.AddBox(tv + new Vector3(0, 0.55f, 0.02f), new Vector3(0.76f, 0.44f, 0.04f), Dark);
        // Sullo schermo un paesaggio: cielo, colline, sole
        var scr = tv + new Vector3(0, 0.55f, -0.002f);
        screen.AddBox(scr + new Vector3(0, 0.08f, 0), new Vector3(0.7f, 0.22f, 0.004f), new Vector3(0.45f, 0.70f, 0.95f));
        screen.AddBox(scr + new Vector3(0, -0.11f, 0), new Vector3(0.7f, 0.16f, 0.004f), new Vector3(0.40f, 0.72f, 0.36f));
        screen.AddBox(scr + new Vector3(0.18f, 0.12f, -0.002f), new Vector3(0.08f, 0.08f, 0.004f), new Vector3(1f, 0.9f, 0.45f));
        foreach (float sx in new[] { -0.44f, 0.44f })
        {
            mb.AddBox(tv + new Vector3(sx, 0.36f, 0.0f), new Vector3(0.1f, 0.2f, 0.1f), Dark * 1.3f);
            mb.AddPrism(tv + new Vector3(sx, 0.34f, -0.051f), 0.03f, 0.03f, 0.002f, 10, Dark * 0.6f);
        }
        Block(tv.X - 0.5f, tv.Z - 0.13f, tv.X + 0.5f, HalfD, 0.8f);

        // Libreria contro il muro di destra, piena di libri colorati e soprammobili
        Bookcase(mb, new Vector3(HalfW - 0.12f, 0f, 0.95f));
        Block(HalfW - 0.24f, 0.45f, HalfW, 1.45f, 1.0f);

        // Lampada da terra nell'angolo dietro la poltrona
        var fl = new Vector3(2.78f, 0f, -2.08f);
        mb.AddPrism(fl, 0.09f, 0.09f, 0.02f, 12, Dark);
        mb.AddPrism(fl, 0.012f, 0.012f, 0.82f, 8, Steel * 0.7f);
        mb.AddPrism(fl + new Vector3(0, 0.78f, 0), 0.13f, 0.08f, 0.16f, 14, new Vector3(0.96f, 0.92f, 0.82f));
        lamps.AddIcosphere(fl + new Vector3(0, 0.8f, 0), new Vector3(0.04f, 0.04f, 0.04f), 1, Warm);
        Lights.Add(World(fl + new Vector3(0, 0.82f, 0)));
        Block(fl.X - 0.1f, fl.Z - 0.1f, fl.X + 0.1f, fl.Z + 0.1f, 0.95f);

        // Pianta grande nell'angolo tra la cucina e il divano
        Plant(mb, new Vector3(0.25f, 0f, -2.02f), 1f);
        Block(0.1f, -HalfD, 0.42f, -1.85f, 0.9f);
        // E una più piccola sul mobile TV
        Plant(mb, tv + new Vector3(-0.38f, 0.25f, 0.02f), 0.4f);

        Pendant(mb, lamps, new Vector3(1.6f, 0f, -1.15f));

        // Quadri: due sul muro della zona pranzo, uno sopra la libreria... e l'orologio sul muro della strada
        Painting(mb, false, -HalfW, -0.8f, 0.85f, 0.5f, 0.38f);
        Painting(mb, false, -HalfW, 0.25f, 0.8f, 0.34f, 0.46f);
        Painting(mb, true, -HalfD, -0.62f, 1.06f, 0.24f, 0.16f);
        Clock(mb, new Vector3(-0.35f, 1.08f, HalfD - 0.02f));
    }

    /// <summary>Un divano (o una poltrona con un posto) di <paramref name="length"/>, rivolto a +Z, coi cuscini.</summary>
    private void Sofa(MeshBuilder mb, Vector3 at, float length, int seats)
    {
        const float D = 0.46f, S = Zone.SeatHeight;
        var f = _fabric;
        float inner = length - 0.2f;
        // Piedini, base, braccioli, schienale
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                mb.AddBox(at + new Vector3(sx * (length * 0.5f - 0.05f), 0.02f, sz * (D * 0.5f - 0.05f)), new Vector3(0.03f, 0.04f, 0.03f), _wood * 0.5f);
        mb.AddBox(at + new Vector3(0, 0.1f, 0), new Vector3(length, 0.12f, D), f * 0.85f);
        foreach (float sx in new[] { -1f, 1f })
            mb.AddBox(at + new Vector3(sx * (length * 0.5f - 0.05f), 0.2f, 0.01f), new Vector3(0.1f, 0.32f, D - 0.02f), f * 0.92f);
        mb.AddBox(at + new Vector3(0, 0.3f, -D * 0.5f + 0.06f), new Vector3(length, 0.4f, 0.12f), f * 0.88f);
        // Cuscini della seduta e dello schienale, uno per posto, con un cuscino decorativo
        for (int i = 0; i < seats; i++)
        {
            float x = -inner * 0.5f + (i + 0.5f) * inner / seats;
            mb.AddBox(at + new Vector3(x, S - 0.01f, 0.04f), new Vector3(inner / seats - 0.015f, 0.07f, D - 0.14f), f);
            mb.AddBox(at + new Vector3(x, 0.33f, -D * 0.5f + 0.14f), new Vector3(inner / seats - 0.02f, 0.22f, 0.06f), f * 1.04f);
            Seat(mb, at + new Vector3(x, S + 0.03f, 0.03f), Vector3.UnitZ);
        }
        if (seats > 1)
            At(mb, at + new Vector3(-inner * 0.5f + 0.1f, S + 0.08f, -0.1f), 0.3f, () =>
            {
                var old = mb.Transform;
                mb.Transform = Matrix4x4.CreateRotationZ(0.3f) * old;
                mb.AddBox(Vector3.Zero, new Vector3(0.14f, 0.14f, 0.05f), _accent * 1.1f);
                mb.Transform = old;
            });
    }

    private void Bookcase(MeshBuilder mb, Vector3 at)
    {
        // Contro il muro di destra: il fronte guarda -X; lungo z largo 0,95
        const float W = 0.95f, H = 1.0f, D = 0.22f;
        var wood = Vary(_wood, 0.05f) * 0.9f;
        mb.AddBox(at + new Vector3(0, H * 0.5f, -W * 0.5f), new Vector3(D, H, 0.025f), wood);
        mb.AddBox(at + new Vector3(0, H * 0.5f, W * 0.5f), new Vector3(D, H, 0.025f), wood);
        mb.AddBox(at + new Vector3(D * 0.5f - 0.01f, H * 0.5f, 0), new Vector3(0.015f, H, W), wood * 0.85f);
        for (int s = 0; s <= 4; s++)
        {
            float y = 0.03f + s * (H - 0.05f) / 4f;
            mb.AddBox(at + new Vector3(0, y, 0), new Vector3(D, 0.022f, W), wood);
            if (s == 4) break;
            // Libri: altezze e colori a caso, qualcuno inclinato; ogni tanto un soprammobile
            float z = -W * 0.5f + 0.03f, shelfTop = y + 0.012f, room = (H - 0.05f) / 4f - 0.04f;
            while (z < W * 0.5f - 0.06f)
            {
                if (_rng.NextSingle() < 0.08f)
                {
                    mb.AddIcosphere(at + new Vector3(0, shelfTop + 0.05f, z + 0.05f), new Vector3(0.045f, 0.05f, 0.045f), 1, Fabrics[_rng.Next(Fabrics.Length)] * 1.1f);
                    z += 0.12f;
                    continue;
                }
                float thick = 0.025f + _rng.NextSingle() * 0.025f, bh = room * (0.6f + _rng.NextSingle() * 0.38f);
                var col = Vary(Fabrics[_rng.Next(Fabrics.Length)], 0.15f);
                mb.AddBox(at + new Vector3(0.01f, shelfTop + bh * 0.5f, z + thick * 0.5f), new Vector3(D - 0.05f, bh, thick), col);
                mb.AddBox(at + new Vector3(-D * 0.5f + 0.024f, shelfTop + bh * 0.75f, z + thick * 0.5f), new Vector3(0.002f, 0.02f, thick * 0.7f), White * 0.9f);
                z += thick + 0.003f;
            }
        }
    }

    /// <summary>Una pianta in vaso: foglie a ciuffi sopra lo stelo (<paramref name="size"/> 1 = alta come un bambino).</summary>
    private void Plant(MeshBuilder mb, Vector3 at, float size)
    {
        var pot = _rng.NextSingle() < 0.5f ? new Vector3(0.80f, 0.46f, 0.32f) : White * 0.92f;
        mb.AddPrism(at, 0.1f * size, 0.13f * size, 0.2f * size, 12, pot);
        mb.AddPrism(at + new Vector3(0, 0.19f * size, 0), 0.115f * size, 0.115f * size, 0.01f, 12, new Vector3(0.3f, 0.2f, 0.14f));
        mb.AddPrism(at + new Vector3(0, 0.2f * size, 0), 0.015f * size, 0.012f * size, 0.45f * size, 6, new Vector3(0.35f, 0.26f, 0.16f));
        var leaf = new Vector3(0.24f, 0.52f, 0.26f);
        for (int k = 0; k < 7; k++)
        {
            float a = k * 2.4f, r = (0.06f + 0.05f * (k % 3)) * size, y = (0.4f + 0.06f * k) * size;
            mb.AddIcosphere(at + new Vector3(MathF.Cos(a) * r, y, MathF.Sin(a) * r), new Vector3(0.1f, 0.07f, 0.1f) * size, 1, Vary(leaf, 0.18f), _rng, 0.25f);
        }
    }

    /// <summary>Un quadro sul muro: cornice, e dentro un paesaggio semplice (cielo, colline, il sole) o un astratto.</summary>
    private void Painting(MeshBuilder mb, bool alongX, float wall, float t, float y, float w, float h)
    {
        float inward = -MathF.Sign(wall);
        Vector3 P(float tt, float yy, float d) => alongX ? new Vector3(tt, yy, wall + inward * d) : new Vector3(wall + inward * d, yy, tt);
        Vector3 S(float a, float b, float c) => alongX ? new Vector3(a, b, c) : new Vector3(c, b, a);
        var frame = _rng.NextSingle() < 0.5f ? Dark * 1.5f : new Vector3(0.78f, 0.62f, 0.3f);
        mb.AddBox(P(t, y, 0.012f), S(w + 0.05f, h + 0.05f, 0.025f), frame);
        if (_rng.NextSingle() < 0.6f)
        {
            mb.AddBox(P(t, y + h * 0.15f, 0.026f), S(w, h * 0.7f, 0.004f), Vary(new Vector3(0.55f, 0.75f, 0.92f), 0.1f));
            mb.AddBox(P(t, y - h * 0.3f, 0.027f), S(w, h * 0.4f, 0.004f), Vary(new Vector3(0.42f, 0.66f, 0.34f), 0.15f));
            mb.AddBox(P(t - w * 0.2f, y - h * 0.1f, 0.028f), S(w * 0.5f, h * 0.2f, 0.004f), Vary(new Vector3(0.32f, 0.54f, 0.3f), 0.1f));
            mb.AddBox(P(t + w * 0.25f, y + h * 0.25f, 0.029f), S(w * 0.12f, w * 0.12f, 0.004f), new Vector3(1f, 0.82f, 0.35f));
        }
        else
        {
            mb.AddBox(P(t, y, 0.026f), S(w, h, 0.004f), White * 0.96f);
            for (int k = 0; k < 4; k++)
                mb.AddBox(P(t + (_rng.NextSingle() - 0.5f) * w * 0.6f, y + (_rng.NextSingle() - 0.5f) * h * 0.6f, 0.028f + k * 0.001f),
                          S(w * (0.15f + _rng.NextSingle() * 0.3f), h * (0.15f + _rng.NextSingle() * 0.3f), 0.004f), Fabrics[_rng.Next(Fabrics.Length)] * 1.1f);
        }
    }

    private void Clock(MeshBuilder mb, Vector3 at)
    {
        At(mb, at, 0f, () =>
        {
            var old = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationX(MathF.PI / 2f) * old;
            mb.AddPrism(new Vector3(0, -0.02f, 0), 0.11f, 0.11f, 0.02f, 18, Dark * 1.5f);
            mb.AddPrism(new Vector3(0, -0.024f, 0), 0.095f, 0.095f, 0.006f, 18, White);
            mb.Transform = old;
            for (int k = 0; k < 12; k++)
            {
                float a = k * MathF.PI / 6f;
                mb.AddBox(new Vector3(MathF.Sin(a) * 0.08f, MathF.Cos(a) * 0.08f, -0.026f), new Vector3(0.008f, 0.008f, 0.003f), Dark);
            }
            mb.AddBox(new Vector3(0.02f, 0.012f, -0.028f), new Vector3(0.045f, 0.008f, 0.003f), Dark);
            mb.AddBox(new Vector3(0f, 0.03f, -0.029f), new Vector3(0.006f, 0.065f, 0.003f), Dark);
        });
    }

    public void Dispose()
    {
        _mesh.Dispose();
        _lamps.Dispose();
        _glass.Dispose();
        _nightGlass.Dispose();
        _screen.Dispose();
    }
}
