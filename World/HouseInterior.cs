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
/// L'interno di una casa, un ambiente a parte (non dentro i muri visti da fuori), a misura del personaggio (alto 0,78).
/// Dalla porta d'ingresso un corridoio porta al soggiorno (in fondo, largo quanto la casa: divano, poltrona, TV,
/// libreria e il tavolo da pranzo); da un lato del corridoio la cucina e il bagno, dall'altro la camera da letto. Porte
/// interne aperte con gli stipiti e l'anta, finestre che lasciano entrare il sole, lampade in ogni stanza.
/// La pianta cambia da casa a casa (dove corre il corridoio, quanto sono profonde le stanze, la disposizione a
/// specchio), come i colori di ogni stanza e i dettagli: tutto dal seme della porta, la stessa casa è sempre uguale.
/// Coordinate locali: x di lato, z verso la porta d'ingresso (il muro +Z è quello sulla strada), y dal pavimento.
/// La pianta si costruisce sempre con la cucina a sinistra (x minori); lo specchio è nella matrice del modello.
/// </summary>
public sealed class HouseInterior : IDisposable
{
    public const float HalfW = 4f, HalfD = 3.2f, Height = 1.4f;
    private const float WT = 0.06f;            // mezzo muro: ogni stanza ha la sua metà, col suo colore
    /// <summary>Quota del pavimento nel mondo: lontano da tutto, sopra il territorio (l'interno è una scena a parte).</summary>
    public const float FloorY = 600f;

    public readonly HouseDoor Door;
    public readonly Matrix4x4 Model;
    /// <summary>+1 o -1: la pianta è specchiata (cucina a destra invece che a sinistra).</summary>
    public readonly float Mirror;
    /// <summary>Dove ci si ritrova entrando (nel corridoio, qualche passo dentro), rivolti verso il fondo della casa.</summary>
    public readonly Vector2 Spawn;
    private readonly Vector2 _exit;

    private readonly Mesh _mesh, _lamps, _glass, _nightGlass, _screen;
    private readonly List<(float X0, float Z0, float X1, float Z1, float Top)> _blocks = new();
    /// <summary>Posti a sedere (locali): dove sta il sedere e verso dove guarda chi siede.</summary>
    public readonly List<(Vector3 Pos, float Yaw)> Seats = new();
    /// <summary>Le lampade (mondo, e dove stanno nella casa): fanno luce come i lampioni di notte.</summary>
    private readonly List<(Vector3 World, Vector2 Local)> _lights = new();
    private readonly List<Vector3> _lit = new();

    /// <summary>
    /// Le lampade che fanno luce adesso: quelle della stanza in cui si è (la luce non passa i muri; dalle porte le
    /// altre stanze si vedono più in penombra).
    /// </summary>
    public IReadOnlyList<Vector3> LightsAt(Vector2 p)
    {
        Rect? here = null;
        float best = float.MaxValue;
        foreach (var room in _rooms)
        {
            var r = room.R;
            float dx = MathF.Max(MathF.Max(r.X0 - p.X, p.X - r.X1), 0f), dz = MathF.Max(MathF.Max(r.Z0 - p.Y, p.Y - r.Z1), 0f);
            float d = dx * dx + dz * dz;
            if (d < best) { best = d; here = r; }
        }
        _lit.Clear();
        foreach (var (world, local) in _lights)
            if (here is { } h && h.Has(local, -0.01f)) _lit.Add(world);
        return _lit;
    }

    private void AddLight(Vector3 local)
    {
        _lights.Add((World(local), new Vector2(local.X, local.Z)));
    }

    // ------------------------------------------------------------------ pianta

    private readonly record struct Rect(float X0, float Z0, float X1, float Z1)
    {
        public float Cx => (X0 + X1) * 0.5f;
        public float Cz => (Z0 + Z1) * 0.5f;
        public bool Has(Vector2 p, float m) => p.X > X0 + m && p.X < X1 - m && p.Y > Z0 + m && p.Y < Z1 - m;
    }

    private enum Kind { Hall, Living, Kitchen, Bath, Bedroom }
    private sealed record Room(Kind Kind, Rect R, Vector3 Paint);

    private enum HoleKind { Entrance, Door, Arch, Window }

    /// <summary>
    /// Un'apertura in un muro: <see cref="AlongX"/> se il muro corre lungo x (sta a z = <see cref="Line"/>), se no lungo z
    /// (a x = <see cref="Line"/>); da <see cref="From"/> a <see cref="To"/> lungo il muro, tra due quote. Le porte
    /// interne hanno l'anta aperta dalla parte <see cref="Leaf"/> (+1 verso le coordinate maggiori).
    /// </summary>
    private readonly record struct Hole(bool AlongX, float Line, float From, float To, float Bottom, float Top, HoleKind Kind, float Leaf = 0f)
    {
        public float Mid => (From + To) * 0.5f;
    }

    private readonly List<Room> _rooms = new();
    private readonly List<Hole> _holes = new();

    // ------------------------------------------------------------------ colori

    private static readonly Vector3[] Paints =
    [
        new(0.93f, 0.86f, 0.72f), new(0.80f, 0.88f, 0.82f), new(0.86f, 0.82f, 0.92f), new(0.95f, 0.80f, 0.70f),
        new(0.78f, 0.86f, 0.94f), new(0.94f, 0.90f, 0.80f), new(0.90f, 0.78f, 0.78f), new(0.84f, 0.90f, 0.74f),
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
    private static readonly Vector3[] BathTiles =
    [
        new(0.62f, 0.80f, 0.86f), new(0.86f, 0.90f, 0.92f), new(0.70f, 0.84f, 0.72f), new(0.92f, 0.82f, 0.74f),
    ];
    private static readonly Vector3 White = new(0.95f, 0.95f, 0.93f);
    private static readonly Vector3 Steel = new(0.70f, 0.72f, 0.75f);
    private static readonly Vector3 Dark = new(0.14f, 0.14f, 0.16f);
    private static readonly Vector3 Warm = new(1f, 0.86f, 0.58f);

    private readonly Random _rng;
    private readonly Vector3 _wood, _fabric, _cabinet, _accent, _tile;

    public HouseInterior(GL gl, HouseDoor door)
    {
        Door = door;
        _rng = new Random(door.Seed);
        Mirror = _rng.NextSingle() < 0.5f ? 1f : -1f;
        Model = Matrix4x4.CreateScale(Mirror, 1f, 1f) * Matrix4x4.CreateRotationY(door.Yaw)
              * Matrix4x4.CreateTranslation(door.Pos.X, FloorY, door.Pos.Z);
        _wood = Woods[_rng.Next(Woods.Length)];
        _fabric = Fabrics[_rng.Next(Fabrics.Length)];
        _cabinet = Cabinets[_rng.Next(Cabinets.Length)];
        _accent = Fabrics[(_rng.Next(Fabrics.Length - 1) + 1 + Array.IndexOf(Fabrics, _fabric)) % Fabrics.Length];
        _tile = BathTiles[_rng.Next(BathTiles.Length)];

        // La pianta: il corridoio dalla porta verso il fondo (un po' a destra o a sinistra), il soggiorno in fondo,
        // cucina davanti e bagno dietro da un lato, la camera dall'altro
        float cx = 0.15f + _rng.NextSingle() * 0.6f;
        float z0 = -0.6f + _rng.NextSingle() * 0.4f;
        float zs = z0 + 1.45f + _rng.NextSingle() * 0.2f;
        var hall = new Rect(cx - 0.5f, z0, cx + 0.5f, HalfD);
        var living = new Rect(-HalfW, -HalfD, HalfW, z0);
        var kitchen = new Rect(-HalfW, zs, cx - 0.5f, HalfD);
        var bath = new Rect(-HalfW, z0, cx - 0.5f, zs);
        var bedroom = new Rect(cx + 0.5f, z0, HalfW, HalfD);
        var paint = Paints[_rng.Next(Paints.Length)];
        _rooms.Add(new Room(Kind.Hall, hall, paint));
        _rooms.Add(new Room(Kind.Living, living, paint));
        _rooms.Add(new Room(Kind.Kitchen, kitchen, Paints[_rng.Next(Paints.Length)]));
        _rooms.Add(new Room(Kind.Bath, bath, White * 0.98f));
        _rooms.Add(new Room(Kind.Bedroom, bedroom, Paints[_rng.Next(Paints.Length)]));
        Spawn = new Vector2(cx, HalfD - 1.0f);
        _exit = new Vector2(cx, HalfD - 0.3f);

        // Aperture: ingresso, le porte interne (l'anta aperta dentro la stanza), l'arco tra corridoio e soggiorno
        const float DoorH = 1.04f, DoorW = 0.56f;
        _holes.Add(new Hole(true, HalfD, cx - 0.24f, cx + 0.24f, 0f, DoorH, HoleKind.Entrance));
        float kd = zs + 0.2f, bd = z0 + 0.26f, rd = z0 + 0.3f;
        _holes.Add(new Hole(false, cx - 0.5f, kd, kd + DoorW, 0f, DoorH, HoleKind.Door, -1f));
        _holes.Add(new Hole(false, cx - 0.5f, bd, bd + DoorW, 0f, DoorH, HoleKind.Door, -1f));
        _holes.Add(new Hole(false, cx + 0.5f, rd, rd + DoorW, 0f, DoorH, HoleKind.Door, 1f));
        _holes.Add(new Hole(true, z0, cx - 0.5f, cx + 0.5f, 0f, 1.12f, HoleKind.Arch));
        // Finestre: in cucina sopra il lavello e sul fianco, in bagno sopra la vasca, in camera due, in soggiorno tre e
        // una per fianco
        float sinkX = -HalfW + 1.25f;
        Window(true, HalfD, sinkX, 0.7f, 0.66f);
        Window(false, -HalfW, (zs + HalfD) * 0.5f - 0.15f, 0.6f, 0.5f);
        Window(false, -HalfW, z0 + 0.55f, 0.5f, 0.72f);
        float deskX = (bedroom.X0 + HalfW) * 0.5f - 0.15f;
        Window(true, HalfD, deskX, 0.7f, 0.5f);
        Window(false, HalfW, z0 + 0.7f, 0.5f, 0.6f);
        Window(true, -HalfD, -2.4f, 0.7f, 0.5f);
        Window(true, -HalfD, 2.4f, 0.7f, 0.62f);
        Window(false, HalfW, (living.Z0 + z0) * 0.5f - 0.3f, 0.6f, 0.5f);
        Window(false, -HalfW, (living.Z0 + z0) * 0.5f - 0.3f, 0.6f, 0.5f);

        var mb = new MeshBuilder();
        var lamps = new MeshBuilder();
        var glass = new MeshBuilder();
        var nightGlass = new MeshBuilder();
        var screen = new MeshBuilder();
        // Pavimento e soffitto (larghi ben oltre i muri: il bordo delle loro ombre cade fuori)
        mb.AddBox(new Vector3(0, -0.06f, 0), new Vector3(HalfW * 2f + 3f, 0.1f, HalfD * 2f + 3f), _wood * 0.6f);
        mb.AddBox(new Vector3(0, Height + 0.1f, 0), new Vector3(HalfW * 2f + 3f, 0.2f, HalfD * 2f + 3f), White);
        foreach (var room in _rooms)
        {
            Floor(mb, room);
            Walls(mb, glass, nightGlass, room);
        }
        Hall(mb, lamps, hall, (bd + DoorW + kd) * 0.5f);
        Living(mb, lamps, screen, living, cx);
        Kitchen(mb, lamps, kitchen, sinkX);
        Bath(mb, lamps, bath);
        Bedroom(mb, lamps, bedroom, deskX);
        _mesh = mb.Build(gl);
        _lamps = lamps.Build(gl);
        _glass = glass.Build(gl);
        _nightGlass = nightGlass.Build(gl);
        _screen = screen.Build(gl);
    }

    private void Window(bool alongX, float line, float mid, float width, float sill) =>
        _holes.Add(new Hole(alongX, line, mid - width * 0.5f, mid + width * 0.5f, sill, 1.12f, HoleKind.Window));

    // ------------------------------------------------------------------ da locale a mondo

    public Vector3 World(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), Model);
    public Vector3 World(Vector3 p) => Vector3.Transform(p, Model);
    /// <summary>Una direzione locale (yaw) nel mondo (con lo specchio, gira dall'altra parte).</summary>
    public float WorldYaw(float yaw) => Mirror * yaw + Door.Yaw;

    /// <summary>Il punto del mondo riportato nella casa (x, z).</summary>
    public Vector2 Local(Vector3 world)
    {
        Matrix4x4.Invert(Model, out var inv);
        var p = Vector3.Transform(world, inv);
        return new Vector2(p.X, p.Z);
    }

    /// <summary>Si è nel passaggio di una porta interna o dell'arco (non quella d'ingresso: lì si esce con E).</summary>
    private bool InPassage(Vector2 p, float r, float depth)
    {
        foreach (var h in _holes)
        {
            if (h.Kind is not (HoleKind.Door or HoleKind.Arch)) continue;
            float along = h.AlongX ? p.X : p.Y, across = h.AlongX ? p.Y : p.X;
            if (MathF.Abs(across - h.Line) < depth && along > h.From + r && along < h.To - r) return true;
        }
        return false;
    }

    /// <summary>Ci si può stare con un cerchio di raggio <paramref name="r"/>? Dentro una stanza (o in una porta), fuori dai mobili.</summary>
    public bool Free(Vector2 p, float r)
    {
        bool inside = false;
        foreach (var room in _rooms)
            if (room.R.Has(p, WT + r)) { inside = true; break; }
        if (!inside && !InPassage(p, r, WT + r + 0.03f)) return false;
        foreach (var (x0, z0, x1, z1, _) in _blocks)
            if (p.X > x0 - r && p.X < x1 + r && p.Y > z0 - r && p.Y < z1 + r) return false;
        return true;
    }

    /// <summary>
    /// La camera può stare in <paramref name="p"/> a quota <paramref name="y"/>? In una stanza (o sotto una porta), fuori
    /// dai mobili alti, tranne quello in cui sta <paramref name="from"/> (il divano o la sedia su cui si è seduti).
    /// </summary>
    public bool CameraFree(Vector2 p, float y, Vector2 from)
    {
        const float m = 0.08f;
        bool inside = false;
        foreach (var room in _rooms)
            if (room.R.Has(p, WT + m)) { inside = true; break; }
        if (!inside && !(y < 1.0f && InPassage(p, 0.06f, WT + m + 0.05f))) return false;
        foreach (var (x0, z0, x1, z1, top) in _blocks)
        {
            if (from.X > x0 - m && from.X < x1 + m && from.Y > z0 - m && from.Y < z1 + m) continue;
            if (y < top + 0.05f && p.X > x0 - m && p.X < x1 + m && p.Y > z0 - m && p.Y < z1 + m) return false;
        }
        return true;
    }

    /// <summary>
    /// (Test) Un punto libero vicino al centro della stanza chiamata <paramref name="name"/> (cucina, bagno, camera,
    /// soggiorno), da cui guardare la stanza; null se non c'è.
    /// </summary>
    public Vector2? RoomSpot(string name)
    {
        var kind = name switch { "cucina" => Kind.Kitchen, "bagno" => Kind.Bath, "camera" => Kind.Bedroom, "soggiorno" => Kind.Living, _ => Kind.Hall };
        var r = _rooms.First(x => x.Kind == kind).R;
        for (float d = 0f; d < 2f; d += 0.1f)
            foreach (var o in new[] { new Vector2(d, 0), new Vector2(-d, 0), new Vector2(0, d), new Vector2(0, -d) })
                if (Free(new Vector2(r.Cx, r.Cz) + o, 0.25f)) return new Vector2(r.Cx, r.Cz) + o;
        return null;
    }

    /// <summary>Davanti alla porta d'ingresso (da dentro): lì E fa uscire.</summary>
    public bool AtExit(Vector2 p) => Vector2.Distance(p, _exit) < 0.5f;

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
    /// Da disegnare: la casa, le lampade accese, i vetri (chiari di giorno: fuori c'è il cielo; blu col buio) e lo
    /// schermo della TV.
    /// </summary>
    public void Collect(List<DrawItem> items, float daylight)
    {
        items.Add(new DrawItem(_mesh, Model));
        items.Add(new DrawItem(_lamps, Model, 1f, CastShadow: false));
        if (daylight > 0.3f) items.Add(new DrawItem(_glass, Model, 0.1f + 0.5f * daylight, CastShadow: false));
        else items.Add(new DrawItem(_nightGlass, Model, 1f, CastShadow: false));
        items.Add(new DrawItem(_screen, Model, 0.85f, CastShadow: false));
    }

    // ------------------------------------------------------------------ costruzione: aiuti

    /// <summary>Un ingombro sul pavimento (locale) alto <paramref name="top"/>: lì non si cammina, e la camera non ci entra.</summary>
    private void Block(float x0, float z0, float x1, float z1, float top = 0.5f) =>
        _blocks.Add((MathF.Min(x0, x1), MathF.Min(z0, z1), MathF.Max(x0, x1), MathF.Max(z0, z1), top));

    /// <summary>Ingombro di un mobile costruito girato: il rettangolo locale (rispetto al suo centro) portato nella casa.</summary>
    private void BlockAt(Vector3 at, float yaw, float hx, float hz, float top = 0.5f)
    {
        float c = MathF.Abs(MathF.Cos(yaw)), s = MathF.Abs(MathF.Sin(yaw));
        float ex = hx * c + hz * s, ez = hx * s + hz * c;
        Block(at.X - ex, at.Z - ez, at.X + ex, at.Z + ez, top);
    }

    private void Seat(MeshBuilder mb, Vector3 local, Vector3 facing)
    {
        var p = Vector3.Transform(local, mb.Transform);
        var f = Vector3.TransformNormal(facing, mb.Transform);
        Seats.Add((p, MathF.Atan2(f.X, f.Z)));
    }


    private Vector3 Vary(Vector3 c, float amount) => c * (1f - amount + 2f * amount * _rng.NextSingle());

    /// <summary>Esegue <paramref name="build"/> con l'origine in <paramref name="at"/>, girato di <paramref name="yaw"/> (il +Z del mobile va lì).</summary>
    private static void At(MeshBuilder mb, Vector3 at, float yaw, Action build)
    {
        var old = mb.Transform;
        mb.Transform = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(at) * old;
        build();
        mb.Transform = old;
    }

    // ------------------------------------------------------------------ pavimenti

    private void Floor(MeshBuilder mb, Room room)
    {
        var r = room.R;
        switch (room.Kind)
        {
            case Kind.Kitchen:
                Tiles(mb, r, 0.3f, Vary(new Vector3(0.90f, 0.88f, 0.84f), 0.03f),
                      _cabinet.X + _cabinet.Y + _cabinet.Z > 2.5f ? new Vector3(0.36f, 0.40f, 0.46f) : _cabinet * 0.8f);
                break;
            case Kind.Bath:
                Tiles(mb, r, 0.18f, _tile * 0.9f, _tile * 0.78f);
                break;
            default:
                Planks(mb, r, room.Kind == Kind.Bedroom ? _wood * 1.08f : _wood);
                break;
        }
        // Soglie sotto le porte interne
        foreach (var h in _holes)
            if (h.Kind == HoleKind.Door)
            {
                var c = h.AlongX ? new Vector3(h.Mid, -0.002f, h.Line) : new Vector3(h.Line, -0.002f, h.Mid);
                var s = h.AlongX ? new Vector3(h.To - h.From, 0.016f, WT * 2f + 0.02f) : new Vector3(WT * 2f + 0.02f, 0.016f, h.To - h.From);
                mb.AddBox(c, s, _wood * 0.8f);
            }
    }

    /// <summary>Listoni di legno sfalsati lungo z.</summary>
    private void Planks(MeshBuilder mb, Rect r, Vector3 wood)
    {
        const float Plank = 0.24f;
        for (float x = r.X0; x < r.X1 - 0.01f; x += Plank)
        {
            float w = MathF.Min(Plank, r.X1 - x);
            float z = r.Z0 - _rng.NextSingle() * 1.2f;
            while (z < r.Z1)
            {
                float len = 1.1f + _rng.NextSingle() * 0.8f;
                float a = MathF.Max(z, r.Z0), b = MathF.Min(z + len, r.Z1);
                if (b - a > 0.02f)
                    mb.AddBox(new Vector3(x + w * 0.5f, -0.005f, (a + b) * 0.5f), new Vector3(w - 0.012f, 0.012f, b - a - 0.012f), Vary(wood, 0.07f));
                z += len;
            }
        }
    }

    /// <summary>Piastrelle a scacchi.</summary>
    private static void Tiles(MeshBuilder mb, Rect r, float size, Vector3 a, Vector3 b)
    {
        int ix = 0;
        for (float x = r.X0; x < r.X1 - 0.01f; x += size, ix++)
        {
            int iz = 0;
            float w = MathF.Min(size, r.X1 - x);
            for (float z = r.Z0; z < r.Z1 - 0.01f; z += size, iz++)
            {
                float d = MathF.Min(size, r.Z1 - z);
                mb.AddBox(new Vector3(x + w * 0.5f, -0.003f, z + d * 0.5f), new Vector3(w - 0.01f, 0.014f, d - 0.01f), (ix + iz) % 2 == 0 ? a : b);
            }
        }
    }

    // ------------------------------------------------------------------ muri

    /// <summary>I quattro lati della stanza: la sua metà di muro (col suo colore), le aperture, i loro dettagli.</summary>
    private void Walls(MeshBuilder mb, MeshBuilder glass, MeshBuilder nightGlass, Room room)
    {
        var r = room.R;
        Side(mb, glass, nightGlass, room, true, r.Z0, r.X0, r.X1, 1f);
        Side(mb, glass, nightGlass, room, true, r.Z1, r.X0, r.X1, -1f);
        Side(mb, glass, nightGlass, room, false, r.X0, r.Z0, r.Z1, 1f);
        Side(mb, glass, nightGlass, room, false, r.X1, r.Z0, r.Z1, -1f);
    }

    private void Side(MeshBuilder mb, MeshBuilder glass, MeshBuilder nightGlass, Room room, bool alongX, float line, float from, float to, float inward)
    {
        Vector3 P(float t, float y, float d) => alongX ? new Vector3(t, y, d) : new Vector3(d, y, t);
        Vector3 S(float len, float h, float thick) => alongX ? new Vector3(len, h, thick) : new Vector3(thick, h, len);
        bool exterior = alongX ? MathF.Abs(MathF.Abs(line) - HalfD) < 0.01f : MathF.Abs(MathF.Abs(line) - HalfW) < 0.01f;
        var holes = _holes.Where(h => h.AlongX == alongX && MathF.Abs(h.Line - line) < 0.01f && h.To > from + 0.01f && h.From < to - 0.01f)
                          .OrderBy(h => h.From).ToList();

        // La sua metà di muro (all'esterno anche il resto, che ferma il sole), coi pezzi attorno alle aperture
        void Pieces(float depth, float thick, float extend, float yMax, Vector3 color)
        {
            float cursor = from - extend;
            foreach (var h in holes)
            {
                Piece(cursor, h.From, 0f, yMax);
                Piece(h.From, h.To, 0f, MathF.Min(h.Bottom, yMax));
                if (h.Top < yMax) Piece(h.From, h.To, h.Top, yMax);
                cursor = h.To;
            }
            Piece(cursor, to + extend, 0f, yMax);
            void Piece(float t0, float t1, float y0, float y1)
            {
                if (t1 - t0 < 0.005f || y1 - y0 < 0.005f) return;
                mb.AddBox(P((t0 + t1) * 0.5f, (y0 + y1) * 0.5f, depth), S(t1 - t0, y1 - y0, thick), color);
            }
        }
        Pieces(line + inward * WT * 0.5f, WT, 0f, Height, room.Paint);
        if (exterior) Pieces(line - inward * 0.06f, 0.12f, 0.14f, Height, room.Paint * 0.8f);
        // In bagno le piastrelle fino a mezza parete, con le fughe
        if (room.Kind == Kind.Bath)
        {
            float face = line + inward * (WT + 0.004f);
            Pieces(face, 0.008f, 0f, 0.62f, _tile);
            mb.AddBox(P((from + to) * 0.5f, 0.625f, line + inward * (WT + 0.01f)), S(to - from, 0.025f, 0.02f), _tile * 0.8f);
            for (float t = from + 0.15f; t < to - 0.05f; t += 0.15f)
                if (!holes.Any(h => t > h.From - 0.01f && t < h.To + 0.01f && h.Bottom < 0.62f))
                    mb.AddBox(P(t, 0.31f, line + inward * (WT + 0.009f)), S(0.006f, 0.62f, 0.003f), _tile * 0.85f);
        }

        // Battiscopa, tranne sotto le porte
        float skirt = line + inward * (WT + 0.012f);
        float c0 = from;
        foreach (var h in holes.Where(h => h.Bottom < 0.01f).Append(new Hole(alongX, line, to, to, 0f, 0f, HoleKind.Arch)))
        {
            if (h.From - c0 > 0.01f && room.Kind != Kind.Bath)
                mb.AddBox(P((c0 + MathF.Min(h.From, to)) * 0.5f, 0.035f, skirt), S(MathF.Min(h.From, to) - c0, 0.07f, 0.025f), White * 0.96f);
            c0 = MathF.Max(c0, h.To);
        }

        foreach (var h in holes)
        {
            float mid = h.Mid, w = h.To - h.From;
            switch (h.Kind)
            {
                case HoleKind.Entrance:
                {
                    // Porta d'ingresso chiusa: specchiature, maniglia, spioncino, stipiti
                    var leaf = Vary(_wood, 0.05f) * 0.85f;
                    mb.AddBox(P(mid, h.Top * 0.5f, line - inward * 0.02f), S(w, h.Top, 0.05f), leaf);
                    foreach (float py in new[] { 0.28f, 0.72f })
                        mb.AddBox(P(mid, py, line + inward * 0.006f), S(w * 0.66f, 0.3f, 0.012f), leaf * 1.12f);
                    mb.AddBox(P(mid - w * 0.32f, 0.5f, line + inward * 0.03f), S(0.07f, 0.02f, 0.03f), Steel);
                    mb.AddBox(P(mid - w * 0.32f, 0.5f, line + inward * 0.015f), S(0.03f, 0.06f, 0.012f), Steel);
                    mb.AddBox(P(mid, 0.82f, line + inward * 0.01f), S(0.02f, 0.02f, 0.01f), Steel);
                    Frame(h, 0.045f);
                    break;
                }
                case HoleKind.Door:
                    Frame(h, 0.04f);
                    // L'anta, aperta contro il muro dentro la stanza da quella parte
                    if (MathF.Sign(h.Leaf) == MathF.Sign(inward))
                    {
                        var leaf = Vary(White, 0.02f) * 0.97f;
                        float hinge = h.From + 0.02f;
                        mb.AddBox(P(hinge + 0.012f, h.Top * 0.5f, line + inward * (WT + w * 0.5f)), S(0.03f, h.Top - 0.02f, w - 0.04f), leaf);
                        mb.AddBox(P(hinge + 0.035f, 0.5f, line + inward * (WT + w - 0.08f)), S(0.03f, 0.02f, 0.05f), Steel);
                    }
                    break;
                case HoleKind.Arch:
                    Frame(h, 0.05f);
                    break;
                case HoleKind.Window:
                    if (!exterior) break;
                    WindowDetails(mb, glass, nightGlass, h, line, inward, P, S);
                    break;
            }
        }

        void Frame(Hole h, float t)
        {
            float d = line + inward * (WT + 0.008f);
            float y0 = h.Bottom;
            mb.AddBox(P(h.From + t * 0.5f, (y0 + h.Top) * 0.5f, d), S(t, h.Top - y0 + t, 0.025f), White);
            mb.AddBox(P(h.To - t * 0.5f, (y0 + h.Top) * 0.5f, d), S(t, h.Top - y0 + t, 0.025f), White);
            mb.AddBox(P(h.Mid, h.Top + t * 0.5f, d), S(h.To - h.From + t * 2f, t, 0.025f), White);
        }
    }

    private void WindowDetails(MeshBuilder mb, MeshBuilder glass, MeshBuilder nightGlass, Hole h, float line, float inward,
                               Func<float, float, float, Vector3> P, Func<float, float, float, Vector3> S)
    {
        float mid = h.Mid, w = h.To - h.From, cy = (h.Bottom + h.Top) * 0.5f, hh = h.Top - h.Bottom;
        // Vetro (chiaro di giorno, blu di notte), telaio a croce, cornice, davanzale
        glass.AddBox(P(mid, cy, line - inward * 0.03f), S(w, hh, 0.02f), new Vector3(0.82f, 0.90f, 1f));
        nightGlass.AddBox(P(mid, cy, line - inward * 0.03f), S(w, hh, 0.02f), new Vector3(0.05f, 0.08f, 0.17f));
        mb.AddBox(P(mid, cy, line - inward * 0.015f), S(0.025f, hh, 0.03f), White);
        mb.AddBox(P(mid, h.Bottom + hh * 0.62f, line - inward * 0.015f), S(w, 0.025f, 0.03f), White);
        float d = line + inward * (WT + 0.008f);
        mb.AddBox(P(h.From + 0.0175f, cy, d), S(0.035f, hh + 0.035f, 0.025f), White);
        mb.AddBox(P(h.To - 0.0175f, cy, d), S(0.035f, hh + 0.035f, 0.025f), White);
        mb.AddBox(P(mid, h.Top + 0.0175f, d), S(w + 0.07f, 0.035f, 0.025f), White);
        mb.AddBox(P(mid, h.Bottom - 0.012f, line + inward * 0.08f), S(w + 0.12f, 0.025f, 0.16f), White * 0.97f);
        // Tende ai lati, a pieghe, col bastone
        mb.AddBox(P(mid, h.Top + 0.09f, line + inward * 0.12f), S(w + 0.5f, 0.018f, 0.018f), Dark);
        foreach (float side in new[] { -1f, 1f })
            for (int k = 0; k < 4; k++)
            {
                float t = mid + side * (w * 0.5f + 0.02f + k * 0.045f);
                float depth = line + inward * (0.11f + (k % 2) * 0.025f);
                mb.AddBox(P(t, (h.Top + 0.08f + 0.28f) * 0.5f, depth), S(0.05f, h.Top + 0.08f - 0.28f, 0.02f), _accent * (k % 2 == 0 ? 1f : 0.88f));
            }
        // Termosifone sotto le finestre basse
        if (h.Bottom < 0.55f)
        {
            float rw = w * 0.85f;
            for (int k = 0; k < 7; k++)
                mb.AddBox(P(mid - rw * 0.5f + (k + 0.5f) * rw / 7f, 0.22f, line + inward * (WT + 0.03f)), S(rw / 7f - 0.012f, 0.26f, 0.05f), White * 0.93f);
            mb.AddBox(P(mid, 0.075f, line + inward * (WT + 0.03f)), S(rw, 0.02f, 0.03f), White * 0.85f);
        }
    }

    // ------------------------------------------------------------------ luci

    /// <summary>Plafoniera a cupola sul soffitto, accesa.</summary>
    private void CeilingLamp(MeshBuilder mb, MeshBuilder lamps, float x, float z)
    {
        mb.AddPrism(new Vector3(x, Height - 0.02f, z), 0.13f, 0.13f, 0.02f, 16, White);
        lamps.AddPrism(new Vector3(x, Height - 0.06f, z), 0.1f, 0.12f, 0.04f, 16, new Vector3(1f, 0.94f, 0.8f));
        AddLight(new Vector3(x, Height - 0.15f, z));
    }

    /// <summary>Lampada a sospensione: filo dal soffitto, paralume, lampadina accesa.</summary>
    private void Pendant(MeshBuilder mb, MeshBuilder lamps, float x, float z)
    {
        var at = new Vector3(x, 0f, z);
        float y = Height - 0.42f;
        mb.AddPrism(at + new Vector3(0, Height - 0.015f, 0), 0.04f, 0.04f, 0.015f, 10, White);
        mb.AddBox(at + new Vector3(0, (y + 0.12f + Height) * 0.5f, 0), new Vector3(0.008f, Height - y - 0.12f, 0.008f), Dark);
        var shade = _rng.NextSingle() < 0.5f ? _accent : Dark * 1.6f;
        mb.AddPrism(at + new Vector3(0, y + 0.02f, 0), 0.16f, 0.04f, 0.1f, 14, shade);
        mb.AddPrism(at + new Vector3(0, y + 0.12f, 0), 0.04f, 0.02f, 0.02f, 10, shade);
        lamps.AddIcosphere(at + new Vector3(0, y + 0.01f, 0), new Vector3(0.045f, 0.045f, 0.045f), 1, Warm);
        AddLight(at + new Vector3(0, y, 0));
    }

    // ------------------------------------------------------------------ corridoio

    private void Hall(MeshBuilder mb, MeshBuilder lamps, Rect r, float betweenDoors)
    {
        // Passatoia lungo il corridoio, con le frange
        float x = r.Cx, len = r.Z1 - r.Z0 - 0.45f, zc = r.Z0 + 0.15f + len * 0.5f;
        mb.AddBox(new Vector3(x, 0.008f, zc), new Vector3(0.5f, 0.012f, len), _accent * 0.8f);
        mb.AddBox(new Vector3(x, 0.011f, zc), new Vector3(0.4f, 0.012f, len - 0.1f), Vary(new Vector3(0.9f, 0.84f, 0.72f), 0.04f));
        for (float z = zc - len * 0.5f + 0.2f; z < zc + len * 0.5f - 0.15f; z += 0.3f)
            mb.AddBox(new Vector3(x, 0.013f, z), new Vector3(0.3f, 0.012f, 0.04f), _accent * 0.8f);
        // Zerbino davanti alla porta
        var mat = new Vector3(0.46f, 0.34f, 0.24f);
        mb.AddBox(new Vector3(x, 0.006f, r.Z1 - 0.22f), new Vector3(0.5f, 0.014f, 0.28f), mat);
        // Panca per le scarpe con gli appendiabiti sopra e lo specchio, contro il muro della camera
        float wx = r.X1 - WT;
        float bz = r.Z1 - 0.75f;
        mb.AddBox(new Vector3(wx - 0.09f, 0.19f, bz), new Vector3(0.18f, 0.025f, 0.6f), _wood);
        foreach (float sz in new[] { -0.27f, 0.27f })
            mb.AddBox(new Vector3(wx - 0.09f, 0.09f, bz + sz), new Vector3(0.16f, 0.18f, 0.025f), _wood * 0.85f);
        mb.AddBox(new Vector3(wx - 0.09f, 0.04f, bz), new Vector3(0.16f, 0.015f, 0.55f), _wood * 0.85f);
        for (int k = 0; k < 2; k++)
        {
            float sz = bz - 0.15f + k * 0.26f;
            mb.AddBox(new Vector3(wx - 0.08f, 0.07f, sz), new Vector3(0.12f, 0.05f, 0.06f), k == 0 ? Dark * 2f : _fabric * 0.6f);
        }
        mb.AddBox(new Vector3(wx - 0.01f, 0.72f, bz), new Vector3(0.02f, 0.05f, 0.62f), _wood * 0.8f);
        for (int k = 0; k < 4; k++)
            mb.AddBox(new Vector3(wx - 0.04f, 0.7f, bz - 0.24f + k * 0.16f), new Vector3(0.05f, 0.015f, 0.015f), Steel);
        mb.AddBox(new Vector3(wx - 0.06f, 0.55f, bz - 0.24f), new Vector3(0.06f, 0.25f, 0.13f), _fabric * 0.75f); // giacca appesa
        mb.AddBox(new Vector3(wx - 0.01f, 1.0f, bz + 0.2f), new Vector3(0.015f, 0.3f, 0.2f), Dark * 2.5f);         // cornice dello specchio
        Block(wx - 0.19f, bz - 0.31f, wx, bz + 0.31f, 0.75f);
        // Portaombrelli nell'angolo dall'altra parte
        var um = new Vector3(r.X0 + WT + 0.09f, 0f, r.Z1 - WT - 0.12f);
        mb.AddPrism(um, 0.06f, 0.06f, 0.22f, 10, Steel * 0.8f);
        mb.AddPrism(um + new Vector3(0.015f, 0.2f, 0f), 0.012f, 0.012f, 0.16f, 6, Dark);
        mb.AddCone(um + new Vector3(-0.02f, 0.16f, 0.01f), 0.03f, 0.2f, 8, new Vector3(0.82f, 0.22f, 0.22f));
        Block(um.X - 0.07f, um.Z - 0.07f, um.X + 0.07f, um.Z + 0.07f);
        // Quadri lungo il corridoio e due plafoniere
        Painting(mb, false, r.X0 + WT, 1f, betweenDoors, 0.85f, 0.26f, 0.2f);
        Painting(mb, false, r.X1 - WT, -1f, r.Z0 + 1.35f, 0.85f, 0.22f, 0.3f);
        CeilingLamp(mb, lamps, x, r.Z1 - 0.9f);
        CeilingLamp(mb, lamps, x, r.Z0 + 0.8f);
    }

    // ------------------------------------------------------------------ soggiorno

    private void Living(MeshBuilder mb, MeshBuilder lamps, MeshBuilder screen, Rect r, float cx)
    {
        float back = r.Z0 + WT, front = r.Z1 - WT;
        // --- Divano, poltrona, tavolino, TV, libreria: dalla parte della camera (x maggiori)
        float sx = 2.4f;
        var rug = new Vector3(sx, 0.012f, back + 0.95f);
        var rugA = Vary(_accent, 0.05f) * 0.9f;
        var rugB = Vary(new Vector3(0.92f, 0.88f, 0.78f), 0.04f);
        mb.AddBox(rug, new Vector3(2.0f, 0.012f, 1.25f), rugA);
        mb.AddBox(rug + new Vector3(0, 0.003f, 0), new Vector3(1.8f, 0.012f, 1.05f), rugB);
        At(mb, rug + new Vector3(0, 0.006f, 0), MathF.PI / 4f, () =>
        {
            mb.AddBox(Vector3.Zero, new Vector3(0.55f, 0.012f, 0.55f), rugA);
            mb.AddBox(new Vector3(0, 0.002f, 0), new Vector3(0.32f, 0.012f, 0.32f), _fabric);
        });
        Sofa(mb, new Vector3(sx, 0f, back + 0.23f), 1.5f, 3);
        Block(sx - 0.77f, back, sx + 0.77f, back + 0.46f);
        var arm = new Vector3(HalfW - 0.42f, 0f, back + 0.75f);
        At(mb, arm, -MathF.PI / 2f - 0.3f, () => Sofa(mb, Vector3.Zero, 0.5f, 1));
        BlockAt(arm, 0f, 0.26f, 0.26f);
        // Tavolino con riviste, tazza e un libro
        var t = new Vector3(sx, 0f, back + 0.85f);
        var tw = Vary(_wood, 0.05f);
        foreach (float ox in new[] { -1f, 1f })
            foreach (float oz in new[] { -1f, 1f })
                mb.AddBox(t + new Vector3(ox * 0.36f, 0.1f, oz * 0.17f), new Vector3(0.035f, 0.2f, 0.035f), tw * 0.8f);
        mb.AddBox(t + new Vector3(0, 0.205f, 0), new Vector3(0.8f, 0.025f, 0.42f), tw);
        mb.AddBox(t + new Vector3(0, 0.06f, 0), new Vector3(0.72f, 0.015f, 0.34f), tw * 0.85f);
        mb.AddBox(t + new Vector3(-0.15f, 0.075f, 0.02f), new Vector3(0.18f, 0.015f, 0.24f), new Vector3(0.9f, 0.3f, 0.3f));
        mb.AddBox(t + new Vector3(0.12f, 0.075f, -0.03f), new Vector3(0.2f, 0.015f, 0.26f), new Vector3(0.3f, 0.5f, 0.8f));
        mb.AddPrism(t + new Vector3(0.2f, 0.218f, 0.05f), 0.025f, 0.025f, 0.045f, 10, White);
        mb.AddBox(t + new Vector3(0.235f, 0.24f, 0.05f), new Vector3(0.015f, 0.025f, 0.006f), White);
        At(mb, t + new Vector3(-0.18f, 0.225f, -0.03f), 0.3f, () =>
        {
            mb.AddBox(Vector3.Zero, new Vector3(0.16f, 0.022f, 0.12f), _accent);
            mb.AddBox(new Vector3(0.005f, 0f, 0f), new Vector3(0.15f, 0.018f, 0.115f), White);
        });
        Block(t.X - 0.41f, t.Z - 0.22f, t.X + 0.41f, t.Z + 0.22f);
        // Mobile TV contro il muro della camera, la TV accesa sopra, le casse
        var tv = new Vector3(sx, 0f, front - 0.13f);
        At(mb, tv, MathF.PI, () => TvUnit(mb, screen));
        Block(tv.X - 0.5f, tv.Z - 0.14f, tv.X + 0.5f, front, 0.8f);
        // Libreria sul fianco, lampada da terra nell'angolo, pianta grande accanto al divano
        float bz = MathF.Min(front - 0.55f, back + 1.6f);
        Bookcase(mb, new Vector3(HalfW - WT - 0.12f, 0f, bz));
        Block(HalfW - WT - 0.24f, bz - 0.5f, HalfW, bz + 0.5f, 1.0f);
        var fl = new Vector3(HalfW - WT - 0.14f, 0f, back + 0.14f);
        FloorLamp(mb, lamps, fl);
        Plant(mb, new Vector3(sx - 1.05f, 0f, back + 0.17f), 1f);
        Block(sx - 1.2f, back, sx - 0.9f, back + 0.32f, 0.9f);
        Pendant(mb, lamps, sx, t.Z);

        // --- Pranzo: dalla parte della cucina
        var c = new Vector3(-2.3f, 0f, (back + front) * 0.5f - 0.05f);
        DiningTable(mb, c, 4);
        Pendant(mb, lamps, c.X, c.Z);
        // Credenza contro il muro del bagno, con le foto, un vaso e la pianta
        float cw = 1.1f;
        var sb = new Vector3(-HalfW + WT + 0.8f, 0f, front - 0.15f);
        var sbc = Vary(_wood, 0.05f) * 0.85f;
        mb.AddBox(sb + new Vector3(0, 0.22f, 0), new Vector3(cw, 0.36f, 0.28f), sbc);
        mb.AddBox(sb + new Vector3(0, 0.41f, 0), new Vector3(cw + 0.03f, 0.02f, 0.3f), sbc * 1.1f);
        for (int k = 0; k < 3; k++)
        {
            mb.AddBox(sb + new Vector3(-cw / 3f + k * cw / 3f, 0.22f, -0.141f), new Vector3(cw / 3f - 0.02f, 0.3f, 0.005f), sbc * 1.06f);
            mb.AddBox(sb + new Vector3(-cw / 3f + k * cw / 3f, 0.3f, -0.15f), new Vector3(0.05f, 0.012f, 0.012f), Steel);
        }
        foreach (float ox in new[] { -0.46f, 0.46f })
            mb.AddBox(sb + new Vector3(ox, 0.02f, 0), new Vector3(0.04f, 0.04f, 0.24f), Dark);
        for (int k = 0; k < 3; k++)
        {
            var ph = sb + new Vector3(-0.35f + k * 0.14f, 0.42f, 0.04f);
            At(mb, ph, MathF.PI + (k - 1) * 0.2f, () =>
            {
                mb.AddBox(new Vector3(0, 0.05f, 0), new Vector3(0.08f, 0.1f, 0.01f), Dark * 2f);
                mb.AddBox(new Vector3(0, 0.05f, -0.006f), new Vector3(0.06f, 0.075f, 0.004f), Fabrics[(k + 1) % Fabrics.Length] * 1.2f);
            });
        }
        mb.AddPrism(sb + new Vector3(0.3f, 0.42f, 0f), 0.04f, 0.03f, 0.14f, 10, _accent);
        Plant(mb, sb + new Vector3(0.12f, 0.42f, 0f), 0.35f);
        Block(sb.X - cw * 0.5f, sb.Z - 0.15f, sb.X + cw * 0.5f, front, 0.6f);
        // Quadri e l'orologio
        Painting(mb, false, -HalfW + WT, 1f, c.Z + 0.6f, 0.82f, 0.4f, 0.3f);
        Clock(mb, new Vector3(sb.X, 1.02f, front - 0.01f));
    }

    private void TvUnit(MeshBuilder mb, MeshBuilder screen)
    {
        // Rivolto a +Z (la stanza), con il retro a z = -0.13
        mb.AddBox(new Vector3(0, 0.13f, 0), new Vector3(1.0f, 0.24f, 0.26f), _cabinet * 0.75f);
        foreach (float sx in new[] { -0.25f, 0.25f })
            mb.AddBox(new Vector3(sx, 0.13f, 0.132f), new Vector3(0.46f, 0.2f, 0.01f), _cabinet * 0.85f);
        foreach (float sx in new[] { -0.03f, 0.03f })
            mb.AddBox(new Vector3(sx, 0.13f, 0.14f), new Vector3(0.012f, 0.05f, 0.012f), Steel);
        mb.AddBox(new Vector3(0, 0.255f, -0.02f), new Vector3(0.12f, 0.012f, 0.08f), Dark);
        mb.AddBox(new Vector3(0, 0.3f, -0.03f), new Vector3(0.03f, 0.08f, 0.02f), Dark);
        mb.AddBox(new Vector3(0, 0.55f, -0.02f), new Vector3(0.76f, 0.44f, 0.04f), Dark);
        var scr = new Vector3(0, 0.55f, 0.002f);
        var old = screen.Transform;
        screen.Transform = mb.Transform;
        screen.AddBox(scr + new Vector3(0, 0.08f, 0), new Vector3(0.7f, 0.22f, 0.004f), new Vector3(0.45f, 0.70f, 0.95f));
        screen.AddBox(scr + new Vector3(0, -0.11f, 0), new Vector3(0.7f, 0.16f, 0.004f), new Vector3(0.40f, 0.72f, 0.36f));
        screen.AddBox(scr + new Vector3(-0.18f, 0.12f, 0.002f), new Vector3(0.08f, 0.08f, 0.004f), new Vector3(1f, 0.9f, 0.45f));
        screen.Transform = old;
        foreach (float sx in new[] { -0.44f, 0.44f })
        {
            mb.AddBox(new Vector3(sx, 0.36f, 0.0f), new Vector3(0.1f, 0.2f, 0.1f), Dark * 1.3f);
            mb.AddPrism(new Vector3(sx, 0.34f, 0.051f), 0.03f, 0.03f, 0.002f, 10, Dark * 0.6f);
        }
        Plant(mb, new Vector3(-0.32f, 0.25f, -0.02f), 0.35f);
    }

    private void FloorLamp(MeshBuilder mb, MeshBuilder lamps, Vector3 fl)
    {
        mb.AddPrism(fl, 0.09f, 0.09f, 0.02f, 12, Dark);
        mb.AddPrism(fl, 0.012f, 0.012f, 0.82f, 8, Steel * 0.7f);
        mb.AddPrism(fl + new Vector3(0, 0.78f, 0), 0.13f, 0.08f, 0.16f, 14, new Vector3(0.96f, 0.92f, 0.82f));
        lamps.AddIcosphere(fl + new Vector3(0, 0.8f, 0), new Vector3(0.04f, 0.04f, 0.04f), 1, Warm);
        AddLight(fl + new Vector3(0, 0.82f, 0));
        Block(fl.X - 0.1f, fl.Z - 0.1f, fl.X + 0.1f, fl.Z + 0.1f, 0.95f);
    }

    /// <summary>Tavolo da pranzo (lungo x) con tovaglia, fiori, fruttiera e <paramref name="chairs"/> sedie (2 o 4).</summary>
    private void DiningTable(MeshBuilder mb, Vector3 c, int chairs)
    {
        float L = chairs > 2 ? 1.0f : 0.62f, D = 0.62f;
        const float H = 0.40f;
        var wood = Vary(_wood, 0.06f);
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
        if (chairs > 2)
        {
            var bowl = c + new Vector3(0.3f, H + 0.011f, -0.08f);
            mb.AddPrism(bowl, 0.05f, 0.09f, 0.04f, 12, White);
            foreach (var (o, col) in new[] { (new Vector3(0.02f, 0.06f, 0.01f), new Vector3(0.95f, 0.55f, 0.1f)), (new Vector3(-0.03f, 0.055f, -0.02f), new Vector3(0.85f, 0.15f, 0.12f)), (new Vector3(0.0f, 0.06f, 0.035f), new Vector3(0.95f, 0.85f, 0.2f)) })
                mb.AddIcosphere(bowl + o, new Vector3(0.03f, 0.03f, 0.03f), 1, col);
        }
        foreach (float px in chairs > 2 ? new[] { -0.25f, 0.25f } : new[] { 0f })
        {
            mb.AddPrism(c + new Vector3(px, H + 0.011f, -D * 0.5f + 0.1f), 0.07f, 0.075f, 0.008f, 14, White);
            mb.AddPrism(c + new Vector3(px + 0.1f, H + 0.011f, -D * 0.5f + 0.06f), 0.015f, 0.018f, 0.05f, 8, new Vector3(0.75f, 0.85f, 0.9f));
        }
        Block(c.X - L * 0.5f, c.Z - D * 0.5f, c.X + L * 0.5f, c.Z + D * 0.5f, 0.45f);
        var chair = _rng.NextSingle() < 0.5f ? wood : _cabinet * 0.85f;
        foreach (float sz in new[] { -1f, 1f })
            foreach (float px in chairs > 2 ? new[] { -0.25f, 0.25f } : new[] { 0f })
            {
                var at = c + new Vector3(px, 0f, sz * (D * 0.5f + 0.1f));
                At(mb, at, sz > 0f ? MathF.PI : 0f, () => Chair(mb, chair, _fabric));
                Block(at.X - 0.13f, at.Z - 0.12f, at.X + 0.13f, at.Z + 0.12f);
            }
    }

    // ------------------------------------------------------------------ cucina

    private void Kitchen(MeshBuilder mb, MeshBuilder lamps, Rect r, float sinkX)
    {
        // Il piano di lavoro contro il muro sulla strada, dal frigo (all'angolo esterno) fino al muro del corridoio:
        // costruito rivolto a +Z e girato verso la stanza
        float x1 = r.X1 - WT, x0 = r.X0 + WT, wall = r.Z1 - WT, length = x1 - x0;
        At(mb, new Vector3(x1, 0f, wall), MathF.PI, () => KitchenRow(mb, lamps, length, x1 - sinkX, x1 - (sinkX + 1.05f)));
        Block(x0, wall - 0.4f, x1, wall, 1.15f);
        // Tavolino per due contro il fianco, sotto la finestra laterale
        var c = new Vector3(r.X0 + WT + 0.45f, 0f, (r.Z0 + wall - 0.4f) * 0.5f);
        At(mb, c, MathF.PI / 2f, () =>
        {
            const float H = 0.40f;
            var wood = Vary(_wood, 0.06f);
            mb.AddPrism(new Vector3(0, 0, 0), 0.12f, 0.1f, 0.02f, 12, Dark);
            mb.AddPrism(new Vector3(0, 0.02f, 0), 0.025f, 0.025f, H - 0.04f, 8, Dark);
            mb.AddPrism(new Vector3(0, H - 0.025f, 0), 0.26f, 0.26f, 0.025f, 18, wood);
            mb.AddPrism(new Vector3(0.06f, H, 0.02f), 0.06f, 0.065f, 0.008f, 14, White);
            mb.AddPrism(new Vector3(-0.08f, H, -0.04f), 0.03f, 0.035f, 0.05f, 10, _accent);
        });
        Block(c.X - 0.27f, c.Z - 0.27f, c.X + 0.27f, c.Z + 0.27f, 0.45f);
        foreach (float sz in new[] { -1f, 1f })
        {
            var at = c + new Vector3(0.08f, 0f, sz * 0.4f);
            At(mb, at, sz > 0f ? MathF.PI : 0f, () => Chair(mb, Vary(_wood, 0.06f) * 0.9f, _accent));
            Block(at.X - 0.13f, at.Z - 0.12f, at.X + 0.13f, at.Z + 0.12f);
        }
        CeilingLamp(mb, lamps, r.Cx, r.Cz);
        // Calendario e un orologio sul muro del bagno
        float bw = r.Z0 + WT;
        mb.AddBox(new Vector3(r.Cx + 0.4f, 0.85f, bw + 0.008f), new Vector3(0.2f, 0.28f, 0.012f), White);
        mb.AddBox(new Vector3(r.Cx + 0.4f, 0.93f, bw + 0.015f), new Vector3(0.18f, 0.1f, 0.004f), _accent * 1.1f);
        for (int k = 0; k < 4; k++)
            mb.AddBox(new Vector3(r.Cx + 0.4f, 0.8f - k * 0.035f, bw + 0.015f), new Vector3(0.16f, 0.006f, 0.003f), Dark * 3f);
    }

    /// <summary>
    /// La fila della cucina, rivolta a +Z con il muro a z = 0, da x = 0 a <paramref name="length"/> (il frigo in fondo):
    /// mobili base, piano, lavello in <paramref name="sink"/> (sotto la finestra), fornelli in <paramref name="stove"/>.
    /// </summary>
    private void KitchenRow(MeshBuilder mb, MeshBuilder lamps, float length, float sink, float stove)
    {
        const float CounterD = 0.33f, CounterH = 0.45f;
        var top = _rng.NextSingle() < 0.5f ? new Vector3(0.22f, 0.22f, 0.24f) : new Vector3(0.86f, 0.84f, 0.80f);
        // Frigo in fondo
        float fx0 = length - 0.42f, fx1 = length;
        var fridge = _rng.NextSingle() < 0.3f ? new Vector3(0.62f, 0.80f, 0.86f) : White;
        mb.AddBox(new Vector3((fx0 + fx1) * 0.5f, 0.49f, 0.19f), new Vector3(fx1 - fx0 - 0.01f, 0.98f, 0.38f), fridge);
        mb.AddBox(new Vector3((fx0 + fx1) * 0.5f, 0.62f, 0.382f), new Vector3(fx1 - fx0 - 0.04f, 0.008f, 0.01f), fridge * 0.8f);
        foreach (float y in new[] { 0.45f, 0.8f })
            mb.AddBox(new Vector3(fx0 + 0.06f, y, 0.39f), new Vector3(0.018f, 0.16f, 0.02f), Steel);
        mb.AddBox(new Vector3(fx1 - 0.15f, 0.78f, 0.387f), new Vector3(0.1f, 0.13f, 0.004f), new Vector3(0.98f, 0.97f, 0.9f));
        mb.AddBox(new Vector3(fx1 - 0.15f, 0.8f, 0.39f), new Vector3(0.06f, 0.03f, 0.004f), _accent);
        // Mobili base con le ante e le maniglie, zoccolo, piano
        float cx0 = 0f, cx1 = fx0 - 0.01f, front = CounterD;
        mb.AddBox(new Vector3((cx0 + cx1) * 0.5f, 0.02f, CounterD * 0.5f - 0.02f), new Vector3(cx1 - cx0, 0.04f, CounterD - 0.04f), Dark);
        mb.AddBox(new Vector3((cx0 + cx1) * 0.5f, (CounterH + 0.04f) * 0.5f, CounterD * 0.5f - 0.01f), new Vector3(cx1 - cx0, CounterH - 0.04f, CounterD - 0.02f), _cabinet * 0.9f);
        int doors = Math.Max(1, (int)((cx1 - cx0) / 0.3f));
        for (int k = 0; k < doors; k++)
        {
            float x = cx0 + (k + 0.5f) * (cx1 - cx0) / doors;
            if (MathF.Abs(x - stove) < 0.15f) continue;
            mb.AddBox(new Vector3(x, 0.25f, front - 0.005f), new Vector3((cx1 - cx0) / doors - 0.015f, 0.36f, 0.01f), _cabinet);
            mb.AddBox(new Vector3(x + ((k % 2) * 2 - 1) * 0.08f, 0.38f, front + 0.005f), new Vector3(0.012f, 0.06f, 0.015f), Steel);
        }
        mb.AddBox(new Vector3((cx0 + cx1) * 0.5f, CounterH + 0.012f, CounterD * 0.5f + 0.005f), new Vector3(cx1 - cx0, 0.025f, CounterD + 0.02f), top);
        // Piastrelline tra il piano e i pensili
        var splash = Vary(new Vector3(0.88f, 0.90f, 0.92f), 0.04f);
        for (float x = cx0; x < cx1 - 0.05f; x += 0.1f)
            for (float y = CounterH + 0.03f; y < 0.64f; y += 0.06f)
                mb.AddBox(new Vector3(x + 0.05f, y + 0.03f, 0.006f), new Vector3(0.094f, 0.054f, 0.01f), ((int)(x * 10f) + (int)(y * 16f)) % 5 == 0 ? _cabinet * 0.9f : splash);
        // Lavello, rubinetto, strofinaccio, piantine sul davanzale
        mb.AddBox(new Vector3(sink, CounterH + 0.02f, 0.17f), new Vector3(0.36f, 0.02f, 0.24f), Steel);
        mb.AddBox(new Vector3(sink, CounterH + 0.012f, 0.17f), new Vector3(0.3f, 0.02f, 0.18f), Steel * 0.6f);
        mb.AddPrism(new Vector3(sink, CounterH + 0.025f, 0.04f), 0.012f, 0.012f, 0.12f, 8, Steel);
        mb.AddBox(new Vector3(sink, CounterH + 0.14f, 0.08f), new Vector3(0.018f, 0.018f, 0.09f), Steel);
        mb.AddBox(new Vector3(sink + 0.3f, 0.36f, front + 0.012f), new Vector3(0.08f, 0.12f, 0.008f), _accent);
        for (int k = 0; k < 3; k++)
        {
            var pot = new Vector3(sink - 0.2f + k * 0.2f, 0.66f, -0.02f);
            mb.AddPrism(pot, 0.035f, 0.045f, 0.06f, 8, new Vector3(0.78f, 0.44f, 0.30f));
            mb.AddIcosphere(pot + new Vector3(0, 0.1f, 0), new Vector3(0.05f, 0.05f, 0.05f), 1, Vary(new Vector3(0.30f, 0.60f, 0.28f), 0.15f), _rng, 0.2f);
        }
        // Fornelli, forno col vetro, cappa con la luce
        mb.AddBox(new Vector3(stove, CounterH + 0.028f, 0.17f), new Vector3(0.38f, 0.01f, 0.26f), Dark);
        foreach (float ox in new[] { -0.09f, 0.09f })
            foreach (float oz in new[] { -0.06f, 0.06f })
            {
                mb.AddPrism(new Vector3(stove + ox, CounterH + 0.032f, 0.17f + oz), 0.045f, 0.045f, 0.008f, 10, new Vector3(0.3f, 0.3f, 0.32f));
                mb.AddPrism(new Vector3(stove + ox, CounterH + 0.036f, 0.17f + oz), 0.022f, 0.022f, 0.006f, 8, Dark);
            }
        mb.AddPrism(new Vector3(stove + 0.09f, CounterH + 0.04f, 0.11f), 0.06f, 0.06f, 0.07f, 12, Steel * 0.95f);
        mb.AddPrism(new Vector3(stove + 0.09f, CounterH + 0.11f, 0.11f), 0.062f, 0.05f, 0.012f, 12, Steel * 0.8f);
        mb.AddBox(new Vector3(stove, 0.24f, front + 0.004f), new Vector3(0.36f, 0.34f, 0.012f), Dark * 1.4f);
        mb.AddBox(new Vector3(stove, 0.22f, front + 0.012f), new Vector3(0.26f, 0.16f, 0.006f), new Vector3(0.12f, 0.1f, 0.08f));
        mb.AddBox(new Vector3(stove, 0.37f, front + 0.02f), new Vector3(0.26f, 0.014f, 0.016f), Steel);
        mb.AddBox(new Vector3(stove, 1.0f, 0.14f), new Vector3(0.42f, 0.08f, 0.28f), Steel);
        mb.AddBox(new Vector3(stove, 1.2f, 0.08f), new Vector3(0.16f, 0.34f, 0.14f), Steel);
        lamps.Transform = mb.Transform;
        lamps.AddBox(new Vector3(stove, 0.955f, 0.16f), new Vector3(0.1f, 0.01f, 0.06f), Warm);
        lamps.Transform = Matrix4x4.Identity;
        // Pensili fino alla finestra e dopo la cappa, con ante e maniglie
        // (niente pensili davanti alla finestra con le tende e dove c'è la cappa)
        var cuts = new[] { (sink - 0.62f, sink + 0.62f), (stove - 0.24f, stove + 0.24f) }.OrderBy(c => c.Item1).ToArray();
        var spans = new List<(float, float)>();
        float cur = cx0;
        foreach (var (c0, c1) in cuts) { spans.Add((cur, c0)); cur = MathF.Max(cur, c1); }
        spans.Add((cur, fx0 - 0.02f));
        foreach (var (a, b) in spans)
        {
            if (b - a < 0.15f) continue;
            mb.AddBox(new Vector3((a + b) * 0.5f, 0.92f, 0.1f), new Vector3(b - a, 0.36f, 0.2f), _cabinet);
            int n = Math.Max(1, (int)((b - a) / 0.3f));
            for (int k = 0; k < n; k++)
            {
                float x = a + (k + 0.5f) * (b - a) / n;
                mb.AddBox(new Vector3(x, 0.92f, 0.202f), new Vector3((b - a) / n - 0.012f, 0.34f, 0.004f), _cabinet * 1.04f);
                mb.AddBox(new Vector3(x, 0.79f, 0.21f), new Vector3(0.05f, 0.012f, 0.012f), Steel);
            }
        }
        // Sul piano: tagliere, bollitore, barattoli
        mb.AddBox(new Vector3(sink + 0.45f, CounterH + 0.032f, 0.18f), new Vector3(0.2f, 0.012f, 0.14f), _wood * 1.1f);
        mb.AddPrism(new Vector3(cx0 + 0.2f, CounterH + 0.025f, 0.15f), 0.05f, 0.04f, 0.1f, 10, _accent);
        mb.AddBox(new Vector3(cx0 + 0.2f, CounterH + 0.13f, 0.15f), new Vector3(0.012f, 0.03f, 0.06f), Dark);
        for (int k = 0; k < 3; k++)
        {
            var jar = new Vector3(cx0 + 0.4f + k * 0.09f, CounterH + 0.025f, 0.07f);
            mb.AddPrism(jar, 0.03f, 0.03f, 0.08f + k * 0.01f, 8, new Vector3(0.85f, 0.88f, 0.86f));
            mb.AddPrism(jar + new Vector3(0, 0.08f + k * 0.01f, 0), 0.032f, 0.032f, 0.015f, 8, Fabrics[(k + 2) % Fabrics.Length]);
        }
    }

    // ------------------------------------------------------------------ bagno

    private void Bath(MeshBuilder mb, MeshBuilder lamps, Rect r)
    {
        float west = r.X0 + WT, back = r.Z0 + WT, front = r.Z1 - WT;
        // Vasca lungo il fianco (sotto la finestra), con il rubinetto, la tenda e il tappetino
        float tz0 = back, tz1 = back + 1.0f;
        var tub = White * 0.98f;
        mb.AddBox(new Vector3(west + 0.22f, 0.13f, (tz0 + tz1) * 0.5f), new Vector3(0.44f, 0.26f, tz1 - tz0), tub);
        mb.AddBox(new Vector3(west + 0.22f, 0.255f, (tz0 + tz1) * 0.5f), new Vector3(0.36f, 0.012f, tz1 - tz0 - 0.08f), new Vector3(0.62f, 0.8f, 0.92f));
        mb.AddBox(new Vector3(west + 0.22f, 0.32f, tz0 + 0.03f), new Vector3(0.02f, 0.1f, 0.06f), Steel);
        mb.AddBox(new Vector3(west + 0.22f, 0.36f, tz0 + 0.06f), new Vector3(0.02f, 0.02f, 0.07f), Steel);
        mb.AddBox(new Vector3(west + 0.45f, 1.18f, (tz0 + tz1) * 0.5f), new Vector3(0.015f, 0.015f, tz1 - tz0), Steel);
        for (int k = 0; k < 4; k++)
            mb.AddBox(new Vector3(west + 0.45f + (k % 2) * 0.02f, 0.85f, tz1 - 0.08f - k * 0.045f), new Vector3(0.02f, 0.65f, 0.05f), _accent * (k % 2 == 0 ? 1.1f : 0.95f));
        mb.AddPrism(new Vector3(west + 0.08f, 0.26f, tz1 - 0.12f), 0.025f, 0.025f, 0.08f, 8, new Vector3(0.95f, 0.75f, 0.2f)); // flaconi
        mb.AddPrism(new Vector3(west + 0.08f, 0.26f, tz1 - 0.2f), 0.02f, 0.02f, 0.1f, 8, new Vector3(0.3f, 0.6f, 0.9f));
        Block(west, tz0, west + 0.45f, tz1, 0.3f);
        mb.AddBox(new Vector3(west + 0.68f, 0.008f, (tz0 + tz1) * 0.5f), new Vector3(0.36f, 0.014f, 0.5f), _accent * 1.05f);

        // Water contro il muro del soggiorno, rivolto alla stanza (ci si può sedere)
        var wc = new Vector3(west + 1.0f, 0f, back + 0.2f);
        At(mb, wc, 0f, () =>
        {
            mb.AddPrism(new Vector3(0, 0, 0.02f), 0.08f, 0.1f, 0.17f, 12, White);
            mb.AddPrism(new Vector3(0, 0.17f, 0.04f), 0.12f, 0.12f, 0.03f, 16, White * 0.97f);
            mb.AddPrism(new Vector3(0, 0.2f, 0.04f), 0.11f, 0.11f, 0.012f, 16, White);
            mb.AddBox(new Vector3(0, 0.3f, -0.1f), new Vector3(0.24f, 0.24f, 0.1f), White);
            mb.AddBox(new Vector3(0, 0.43f, -0.1f), new Vector3(0.05f, 0.012f, 0.03f), Steel);
            Seat(mb, new Vector3(0f, 0.21f, 0.04f), Vector3.UnitZ);
        });
        Block(wc.X - 0.13f, back, wc.X + 0.13f, wc.Z + 0.17f, 0.45f);
        // Rotolo di carta accanto
        mb.AddBox(new Vector3(wc.X + 0.22f, 0.3f, back + 0.02f), new Vector3(0.02f, 0.02f, 0.04f), Steel);
        mb.AddPrism(new Vector3(wc.X + 0.19f, 0.25f, back + 0.05f), 0.035f, 0.035f, 0.06f, 10, White, 0f);

        // Lavabo col mobile, lo specchio con la luce sopra, i bicchieri con gli spazzolini
        var sink = new Vector3(west + 1.65f, 0f, back + 0.16f);
        mb.AddBox(sink + new Vector3(0, 0.19f, 0), new Vector3(0.44f, 0.34f, 0.3f), Vary(_wood, 0.05f));
        mb.AddBox(sink + new Vector3(0, 0.19f, 0.152f), new Vector3(0.006f, 0.3f, 0.004f), _wood * 0.7f);
        mb.AddBox(sink + new Vector3(0, 0.37f, 0.01f), new Vector3(0.48f, 0.03f, 0.32f), White);
        mb.AddBox(sink + new Vector3(0, 0.38f, 0.03f), new Vector3(0.3f, 0.02f, 0.2f), White * 0.85f);
        mb.AddPrism(sink + new Vector3(0, 0.385f, -0.1f), 0.012f, 0.012f, 0.09f, 8, Steel);
        mb.AddBox(sink + new Vector3(0, 0.47f, -0.07f), new Vector3(0.015f, 0.015f, 0.07f), Steel);
        mb.AddBox(sink + new Vector3(0, 0.82f, -0.148f), new Vector3(0.44f, 0.5f, 0.012f), Dark * 2f);
        mb.AddBox(sink + new Vector3(0, 0.82f, -0.14f), new Vector3(0.4f, 0.46f, 0.008f), new Vector3(0.72f, 0.84f, 0.9f));
        lamps.AddBox(sink + new Vector3(0, 1.1f, -0.12f), new Vector3(0.3f, 0.03f, 0.04f), Warm);
        AddLight(sink + new Vector3(0, 1.08f, -0.05f));
        mb.AddPrism(sink + new Vector3(0.17f, 0.385f, -0.08f), 0.022f, 0.02f, 0.06f, 8, _accent);
        mb.AddBox(sink + new Vector3(0.165f, 0.47f, -0.08f), new Vector3(0.006f, 0.06f, 0.006f), new Vector3(0.3f, 0.7f, 0.9f));
        mb.AddBox(sink + new Vector3(0.178f, 0.47f, -0.08f), new Vector3(0.006f, 0.06f, 0.006f), new Vector3(0.95f, 0.4f, 0.4f));
        Block(sink.X - 0.25f, back, sink.X + 0.25f, sink.Z + 0.17f, 0.45f);

        // Lavatrice contro il muro della cucina, con l'oblò
        if (r.X1 - WT - (west + 2.1f) > 0.5f)
        {
            var wm = new Vector3(r.X1 - WT - 0.62f, 0f, front - 0.17f);
            if (wm.X > sink.X + 0.45f)
            {
                mb.AddBox(wm + new Vector3(0, 0.2f, 0), new Vector3(0.36f, 0.4f, 0.32f), White);
                mb.AddPrism(wm + new Vector3(0, 0.18f, -0.16f), 0.11f, 0.11f, 0.01f, 18, Steel, 0f);
                At(mb, wm + new Vector3(0, 0.18f, -0.165f), 0f, () =>
                {
                    var old = mb.Transform;
                    mb.Transform = Matrix4x4.CreateRotationX(MathF.PI / 2f) * old;
                    mb.AddPrism(Vector3.Zero, 0.1f, 0.1f, 0.012f, 18, Steel * 0.9f);
                    mb.AddPrism(new Vector3(0, 0.005f, 0), 0.075f, 0.075f, 0.012f, 18, new Vector3(0.3f, 0.36f, 0.42f));
                    mb.Transform = old;
                });
                mb.AddBox(wm + new Vector3(0, 0.37f, -0.161f), new Vector3(0.32f, 0.04f, 0.004f), Steel * 0.8f);
                mb.AddBox(wm + new Vector3(0.1f, 0.37f, -0.164f), new Vector3(0.04f, 0.02f, 0.004f), Dark);
                Block(wm.X - 0.19f, wm.Z - 0.17f, wm.X + 0.19f, front, 0.45f);
            }
        }
        // Portasciugamani con gli asciugamani
        float tx = r.X1 - WT - 0.2f;
        mb.AddBox(new Vector3(tx, 0.75f, back + 0.04f), new Vector3(0.3f, 0.015f, 0.015f), Steel);
        mb.AddBox(new Vector3(tx, 0.62f, back + 0.05f), new Vector3(0.24f, 0.26f, 0.02f), _accent * 1.1f);
        CeilingLamp(mb, lamps, r.Cx, r.Cz);
    }

    // ------------------------------------------------------------------ camera da letto

    private void Bedroom(MeshBuilder mb, MeshBuilder lamps, Rect r, float deskX)
    {
        float east = r.X1 - WT, back = r.Z0 + WT, front = r.Z1 - WT;
        // Letto matrimoniale con la testiera contro il fianco esterno, rivolto alla stanza
        float bz = (back + front) * 0.5f + 0.15f;
        var bed = new Vector3(east, 0f, bz);
        var bedding = Vary(Fabrics[_rng.Next(Fabrics.Length)], 0.05f);
        At(mb, bed, -MathF.PI / 2f, () =>
        {
            // In locale: la testiera a z = 0, il letto verso +Z (lungo 1,1), largo 0,85
            var frame = Vary(_wood, 0.05f) * 0.9f;
            mb.AddBox(new Vector3(0, 0.33f, 0.03f), new Vector3(0.92f, 0.66f, 0.06f), frame);
            mb.AddBox(new Vector3(0, 0.42f, 0.065f), new Vector3(0.8f, 0.3f, 0.015f), frame * 1.15f);
            mb.AddBox(new Vector3(0, 0.1f, 0.6f), new Vector3(0.9f, 0.12f, 1.08f), frame);
            mb.AddBox(new Vector3(0, 0.19f, 1.12f), new Vector3(0.92f, 0.22f, 0.05f), frame);
            mb.AddBox(new Vector3(0, 0.2f, 0.6f), new Vector3(0.84f, 0.08f, 1.02f), White);
            mb.AddBox(new Vector3(0, 0.25f, 0.72f), new Vector3(0.88f, 0.05f, 0.78f), bedding);
            mb.AddBox(new Vector3(0, 0.236f, 0.72f), new Vector3(0.9f, 0.04f, 0.8f), bedding * 0.9f);
            mb.AddBox(new Vector3(0, 0.28f, 0.36f), new Vector3(0.88f, 0.04f, 0.08f), White * 0.98f); // risvolto del lenzuolo
            foreach (float ox in new[] { -0.2f, 0.2f })
                mb.AddBox(new Vector3(ox, 0.27f, 0.17f), new Vector3(0.34f, 0.07f, 0.17f), White);
            mb.AddBox(new Vector3(0.05f, 0.3f, 0.26f), new Vector3(0.18f, 0.12f, 0.05f), _accent);
            mb.AddBox(new Vector3(0, 0.272f, 0.98f), new Vector3(0.9f, 0.02f, 0.22f), _accent * 0.9f); // coperta ai piedi
            // Si siede sul bordo del letto, dalla parte della porta
            foreach (float z in new[] { 0.55f, 0.85f })
                Seat(mb, new Vector3(-0.38f, 0.25f, z), -Vector3.UnitX);
        });
        Block(east - 1.15f, bz - 0.47f, east, bz + 0.47f, 0.7f);
        // Comodini con le abat-jour (accese)
        foreach (float side in new[] { -1f, 1f })
        {
            var ns = new Vector3(east - 0.13f, 0f, bz + side * 0.62f);
            var wood = Vary(_wood, 0.05f);
            mb.AddBox(ns + new Vector3(0, 0.15f, 0), new Vector3(0.24f, 0.28f, 0.24f), wood);
            mb.AddBox(ns + new Vector3(-0.121f, 0.2f, 0), new Vector3(0.005f, 0.1f, 0.2f), wood * 1.1f);
            mb.AddBox(ns + new Vector3(-0.126f, 0.2f, 0), new Vector3(0.012f, 0.012f, 0.05f), Steel);
            mb.AddPrism(ns + new Vector3(0.02f, 0.29f, 0), 0.04f, 0.035f, 0.02f, 10, _accent);
            mb.AddPrism(ns + new Vector3(0.02f, 0.31f, 0), 0.01f, 0.01f, 0.1f, 6, Steel);
            mb.AddPrism(ns + new Vector3(0.02f, 0.4f, 0), 0.08f, 0.05f, 0.09f, 14, new Vector3(0.98f, 0.94f, 0.84f));
            lamps.AddIcosphere(ns + new Vector3(0.02f, 0.42f, 0), new Vector3(0.03f, 0.03f, 0.03f), 1, Warm);
            AddLight(ns + new Vector3(0.02f, 0.45f, 0));
            if (side > 0) mb.AddBox(ns + new Vector3(-0.05f, 0.3f, 0.04f), new Vector3(0.08f, 0.02f, 0.11f), Fabrics[_rng.Next(Fabrics.Length)]); // un libro
            Block(ns.X - 0.12f, ns.Z - 0.12f, east, ns.Z + 0.12f, 0.55f);
        }
        // Quadro sopra la testiera
        Painting(mb, false, east, -1f, bz, 1.05f, 0.5f, 0.28f);
        // Armadio contro il muro del soggiorno, con le ante, le maniglie e una scatola sopra
        float ww = MathF.Min(1.1f, r.X1 - r.X0 - 1.1f);
        var wd = new Vector3(east - ww * 0.5f - 0.05f, 0f, back + 0.17f);
        {
            var wc = Vary(_cabinet, 0.04f);
            mb.AddBox(wd + new Vector3(0, 0.55f, 0), new Vector3(ww, 1.1f, 0.34f), wc * 0.92f);
            int n = Math.Max(2, (int)(ww / 0.35f));
            for (int k = 0; k < n; k++)
            {
                float x = wd.X - ww * 0.5f + (k + 0.5f) * ww / n;
                mb.AddBox(new Vector3(x, 0.56f, wd.Z + 0.171f), new Vector3(ww / n - 0.012f, 1.04f, 0.006f), wc);
                mb.AddBox(new Vector3(x + (k % 2 == 0 ? 1 : -1) * (ww / n * 0.5f - 0.04f), 0.58f, wd.Z + 0.18f), new Vector3(0.012f, 0.12f, 0.012f), Steel);
            }
            mb.AddBox(wd + new Vector3(0.15f, 1.17f, 0), new Vector3(0.3f, 0.14f, 0.24f), new Vector3(0.78f, 0.62f, 0.42f));
            Block(wd.X - ww * 0.5f, back, wd.X + ww * 0.5f, back + 0.35f, 1.3f);
        }
        // Scrivania sotto la finestra sulla strada, con la sedia, la lampada, un portatile e i quaderni
        var desk = new Vector3(deskX, 0f, front - 0.2f);
        var dw = Vary(_wood, 0.05f);
        mb.AddBox(desk + new Vector3(0, 0.4f, 0), new Vector3(0.8f, 0.025f, 0.38f), dw);
        foreach (float ox in new[] { -0.37f, 0.37f })
            mb.AddBox(desk + new Vector3(ox, 0.2f, 0), new Vector3(0.03f, 0.39f, 0.36f), dw * 0.85f);
        mb.AddBox(desk + new Vector3(0.22f, 0.3f, 0.02f), new Vector3(0.3f, 0.16f, 0.34f), dw * 0.9f);
        mb.AddBox(desk + new Vector3(0.22f, 0.3f, -0.15f), new Vector3(0.1f, 0.012f, 0.012f), Steel);
        At(mb, desk + new Vector3(-0.05f, 0.413f, -0.02f), MathF.PI + 0.15f, () =>
        {
            mb.AddBox(new Vector3(0, 0.006f, 0), new Vector3(0.26f, 0.012f, 0.18f), new Vector3(0.6f, 0.62f, 0.66f));
            mb.AddBox(new Vector3(0, 0.09f, 0.09f), new Vector3(0.26f, 0.17f, 0.01f), new Vector3(0.6f, 0.62f, 0.66f));
            mb.AddBox(new Vector3(0, 0.09f, 0.084f), new Vector3(0.23f, 0.14f, 0.004f), new Vector3(0.2f, 0.35f, 0.55f));
        });
        mb.AddBox(desk + new Vector3(0.25f, 0.42f, 0.0f), new Vector3(0.14f, 0.02f, 0.18f), _accent);
        mb.AddBox(desk + new Vector3(0.26f, 0.435f, 0.01f), new Vector3(0.13f, 0.015f, 0.17f), Fabrics[_rng.Next(Fabrics.Length)]);
        mb.AddPrism(desk + new Vector3(-0.32f, 0.413f, 0.08f), 0.05f, 0.05f, 0.01f, 10, Dark);
        mb.AddBox(desk + new Vector3(-0.32f, 0.5f, 0.08f), new Vector3(0.012f, 0.18f, 0.012f), Dark);
        mb.AddPrism(desk + new Vector3(-0.3f, 0.56f, 0.04f), 0.05f, 0.02f, 0.06f, 10, Dark * 2f);
        Block(desk.X - 0.4f, desk.Z - 0.19f, desk.X + 0.4f, front, 0.5f);
        var dc = desk + new Vector3(-0.05f, 0f, -0.36f);
        At(mb, dc, MathF.PI, () => Chair(mb, Dark * 2.2f, _fabric));
        Block(dc.X - 0.13f, dc.Z - 0.12f, dc.X + 0.13f, dc.Z + 0.12f);
        // Tappeto accanto al letto, una pianta, la plafoniera
        mb.AddBox(new Vector3(east - 0.6f, 0.01f, bz - 0.72f), new Vector3(0.9f, 0.014f, 0.32f), Vary(_accent, 0.05f) * 1.05f);
        mb.AddBox(new Vector3(east - 0.6f, 0.013f, bz - 0.72f), new Vector3(0.8f, 0.014f, 0.24f), White * 0.92f);
        var pl = new Vector3(wd.X - ww * 0.5f - 0.2f, 0f, back + 0.17f);
        Plant(mb, pl, 0.85f);
        Block(pl.X - 0.16f, back, pl.X + 0.16f, back + 0.32f, 0.85f);
        CeilingLamp(mb, lamps, r.Cx, r.Cz);
    }

    // ------------------------------------------------------------------ mobili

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

    /// <summary>Un divano (o una poltrona con un posto) lungo <paramref name="length"/>, rivolto a +Z, coi cuscini.</summary>
    private void Sofa(MeshBuilder mb, Vector3 at, float length, int seats)
    {
        const float D = 0.46f, S = Zone.SeatHeight;
        var f = _fabric;
        float inner = length - 0.2f;
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                mb.AddBox(at + new Vector3(sx * (length * 0.5f - 0.05f), 0.02f, sz * (D * 0.5f - 0.05f)), new Vector3(0.03f, 0.04f, 0.03f), _wood * 0.5f);
        mb.AddBox(at + new Vector3(0, 0.1f, 0), new Vector3(length, 0.12f, D), f * 0.85f);
        foreach (float sx in new[] { -1f, 1f })
            mb.AddBox(at + new Vector3(sx * (length * 0.5f - 0.05f), 0.2f, 0.01f), new Vector3(0.1f, 0.32f, D - 0.02f), f * 0.92f);
        mb.AddBox(at + new Vector3(0, 0.3f, -D * 0.5f + 0.06f), new Vector3(length, 0.4f, 0.12f), f * 0.88f);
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

    /// <summary>Libreria contro un muro di fianco (x maggiori): il fronte guarda -X, larga 0,95 lungo z.</summary>
    private void Bookcase(MeshBuilder mb, Vector3 at)
    {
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

    /// <summary>
    /// Un quadro appeso alla faccia del muro <paramref name="face"/> (che guarda verso <paramref name="inward"/>): un
    /// paesaggio semplice (cielo, colline, il sole) o un astratto, nella cornice.
    /// </summary>
    private void Painting(MeshBuilder mb, bool alongX, float face, float inward, float t, float y, float w, float h)
    {
        Vector3 P(float tt, float yy, float d) => alongX ? new Vector3(tt, yy, face + inward * d) : new Vector3(face + inward * d, yy, tt);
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

    /// <summary>Orologio da muro su una parete che guarda -Z (il quadrante verso la stanza).</summary>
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
