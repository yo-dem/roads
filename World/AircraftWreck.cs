using System.Numerics;
using Roads.Characters;
using Roads.Rendering;

namespace Roads.World;

/// <summary>
/// Il relitto di un aereo schiantato. Al momento dell'urto l'aereo esplode: palla di fuoco, fumo nero, schegge, e i suoi
/// pezzi veri (ruote, eliche, semiali, piani di coda, deriva, gambe del carrello, la fusoliera spezzata in due) schizzano
/// via girando su se stessi, lasciando una scia di fumo, ricadono, rimbalzano e si fermano; la fusoliera brucia.
/// Poi si alza una nuvola di polvere che copre il punto dello schianto e ogni pezzo: sotto la polvere i pezzi
/// spariscono (e il gioco ci mette il personaggio, illeso), e la polvere si abbassa fino a sparire.
/// </summary>
public sealed class AircraftWreck : IDisposable
{
    public enum Kind { Body, Panel, Wheel, Propeller }

    public const float DustAt = 2.8f;   // la polvere si alza
    public const float ClearAt = 3.5f;  // sotto la polvere i pezzi spariscono: lì compare il personaggio
    public const float EndAt = 7.0f;    // la polvere si è abbassata: si riprende a piedi

    private sealed class Piece
    {
        public required Mesh Mesh;
        public Vector3 Pivot;      // nel sistema del modello: il pezzo gira attorno a questo punto
        public Kind Kind;
        public Vector3 Pos, Vel, Spin;
        public Quaternion Rot;
        public float Rest;         // a terra il perno sta a questa altezza dal suolo
        public bool Grounded;
        public float Puff;         // tempo alla prossima nuvoletta di fumo della scia
    }

    private readonly List<Piece> _pieces = new();
    private readonly Random _rng = new();
    private readonly Vector3 _impact;

    public float Time { get; private set; }
    /// <summary>I pezzi sono spariti sotto la polvere.</summary>
    public bool Cleared { get; private set; }
    public bool Done => Time >= EndAt;
    /// <summary>Il punto da guardare: il pezzo più grande della fusoliera (dove finisce l'aereo).</summary>
    public Vector3 Focus { get; private set; }
    /// <summary>Il punto dello schianto (a terra): lì, finita la polvere, sta il personaggio.</summary>
    public Vector3 Impact => _impact;
    /// <summary>Dove comparirà il personaggio: va deciso prima di <see cref="DustAt"/>, così la polvere copre anche lì.</summary>
    public Vector3? RevealAt;

    private float R(float a, float b) => a + _rng.NextSingle() * (b - a);

    public AircraftWreck(List<(Mesh Mesh, Vector3 Pivot, Kind Kind)> parts, Matrix4x4 pose, Vector3 velocity,
                         WorldMap world, Particles particles)
    {
        _impact = pose.Translation;
        Quaternion rot = Quaternion.CreateFromRotationMatrix(pose with { M41 = 0f, M42 = 0f, M43 = 0f });
        // Il centro dell'aereo (a metà fusoliera): da qui i pezzi si allontanano
        Vector3 center = Vector3.Transform(new Vector3(0f, 0.7f, 0f), pose);
        // Si eredita la corsa in orizzontale (smorzata dall'urto); in verticale lo scoppio li solleva
        Vector3 carry = new Vector3(velocity.X, 0f, velocity.Z) * 0.42f;
        foreach (var (mesh, pivot, kind) in parts)
        {
            Vector3 at = Vector3.Transform(pivot, pose);
            Vector3 away = at - center;
            away = away.LengthSquared() > 1e-4f ? Vector3.Normalize(away) : Vector3.UnitY;
            float blast = kind switch { Kind.Body => R(1f, 2.5f), Kind.Wheel => R(5f, 9f), Kind.Propeller => R(5f, 8f), _ => R(3f, 7f) };
            float lift = kind switch { Kind.Body => R(2.5f, 4f), Kind.Wheel => R(4f, 7f), _ => R(4f, 8f) };
            var axis = Vector3.Normalize(new Vector3(R(-1f, 1f), R(-1f, 1f), R(-1f, 1f)) + new Vector3(0.001f, 0f, 0f));
            _pieces.Add(new Piece
            {
                Mesh = mesh,
                Pivot = pivot,
                Kind = kind,
                Pos = at + new Vector3(0f, 0.2f, 0f),
                Vel = carry * (kind == Kind.Body ? 1.1f : R(0.6f, 1.2f)) + away * blast + new Vector3(0f, lift, 0f),
                Spin = axis * (kind == Kind.Body ? R(1.5f, 3f) : R(4f, 11f)),
                Rot = rot,
                Rest = kind switch { Kind.Body => 0.38f, Kind.Wheel => 0.18f, Kind.Propeller => 0.12f, _ => 0.1f },
                Puff = R(0f, 0.1f),
            });
        }
        Focus = BodyPiece()?.Pos ?? _impact;
        float floor = Floor(world, center);
        particles.Explosion(center, velocity, floor);
    }

    private Piece? BodyPiece() => _pieces.Where(p => p.Kind == Kind.Body).MaxBy(p => p.Pivot.Z);

    private static float Floor(WorldMap world, Vector3 p) => MathF.Max(world.GroundHeight(p), Zone.WaterY);

    public void Update(float dt, WorldMap world, Particles particles)
    {
        float before = Time;
        Time += dt;
        if (!Cleared)
            foreach (var p in _pieces) Step(p, dt, world, particles);
        if (BodyPiece() is { } body) Focus = Vector3.Lerp(Focus, body.Pos, Noise.Damp(4f, dt));

        // La polvere: un gran polverone sul punto dove è finito l'aereo e una nuvoletta su ogni pezzo lontano
        if (before < DustAt && Time >= DustAt)
        {
            float hold = ClearAt - DustAt + 0.9f;
            var ground = Focus with { Y = Floor(world, Focus) };
            particles.CrashDust(ground, 3.2f, 30, 2.6f, hold);
            // Dove comparirà il personaggio (lo sceglie il gioco): anche lì un polverone che lo nasconde
            if (RevealAt is { } reveal && Vector2.Distance(new Vector2(reveal.X, reveal.Z), new Vector2(ground.X, ground.Z)) > 2f)
                particles.CrashDust(reveal, 1.6f, 14, 2.2f, hold);
            foreach (var p in _pieces)
            {
                var at = p.Pos with { Y = Floor(world, p.Pos) };
                if (Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(ground.X, ground.Z)) < 2.5f) continue;
                particles.CrashDust(at, 0.7f, p.Kind == Kind.Panel ? 5 : 4, 1.7f, hold);
            }
        }
        if (Time >= ClearAt) Cleared = true;
    }

    private void Step(Piece p, float dt, WorldMap world, Particles particles)
    {
        float floor = world.GroundHeight(p.Pos);
        bool water = floor < Zone.WaterY && p.Pos.Y < Zone.WaterY;
        p.Vel.Y -= 9.8f * dt;
        if (water) p.Vel *= MathF.Exp(-3f * dt); // in acqua si affonda piano
        Vector3 was = p.Pos;
        p.Pos += p.Vel * dt;
        if (world.InsideSolid(p.Pos, 0.05f) && !world.InsideSolid(was, 0.05f))
        {
            // Contro un muro o una recinzione: rimbalza indietro
            p.Pos = was;
            p.Vel = new Vector3(-p.Vel.X * 0.35f, p.Vel.Y, -p.Vel.Z * 0.35f);
            p.Spin = p.Spin * 0.5f + new Vector3(R(-2f, 2f), R(-2f, 2f), R(-2f, 2f));
        }
        float spin = p.Spin.Length();
        if (spin > 1e-3f)
            p.Rot = Quaternion.Normalize(Quaternion.Concatenate(p.Rot, Quaternion.CreateFromAxisAngle(p.Spin / spin, spin * dt)));

        float rest = floor + p.Rest;
        if (p.Pos.Y < rest)
        {
            p.Pos.Y = rest;
            if (p.Vel.Y < -2.5f)
            {
                // Rimbalzo: perde velocità, cambia un po' il verso della rotazione, sbuffo di polvere
                p.Vel = new Vector3(p.Vel.X * 0.6f, -p.Vel.Y * (p.Kind == Kind.Wheel ? 0.45f : 0.3f), p.Vel.Z * 0.6f);
                p.Spin = p.Spin * 0.6f + new Vector3(R(-2f, 2f), R(-2f, 2f), R(-2f, 2f));
                if (!water) particles.Dust(p.Pos with { Y = floor + 0.05f }, 4);
            }
            else
            {
                p.Vel.Y = 0f;
                p.Grounded = true;
                // Le ruote rotolano ancora un po', i pezzi di lamiera strisciano e si fermano
                float friction = p.Kind == Kind.Wheel ? 1.2f : 4f;
                p.Vel.X *= MathF.Exp(-friction * dt);
                p.Vel.Z *= MathF.Exp(-friction * dt);
                p.Spin *= MathF.Exp(-(p.Kind == Kind.Wheel ? 1.5f : 5f) * dt);
            }
        }

        // Fumo: la fusoliera brucia, gli altri pezzi lasciano una scia finché volano
        p.Puff -= dt;
        if (p.Puff > 0f || water) return;
        if (p.Kind == Kind.Body)
        {
            p.Puff = 0.08f;
            particles.Smoke(p.Pos + new Vector3(0f, 0.3f, 0f), p.Vel, R(0.35f, 0.85f));
            if (Time < ClearAt - 0.2f) particles.Flame(p.Pos + new Vector3(R(-0.3f, 0.3f), 0.2f, R(-0.3f, 0.3f)), p.Vel);
        }
        else if (!p.Grounded)
        {
            p.Puff = 0.07f;
            particles.Smoke(p.Pos, p.Vel * 0.5f, R(0.15f, 0.6f));
        }
    }

    public void Collect(List<DrawItem> items)
    {
        if (Cleared) return;
        foreach (var p in _pieces)
            items.Add(new DrawItem(p.Mesh, Matrix4x4.CreateTranslation(-p.Pivot) * Matrix4x4.CreateFromQuaternion(p.Rot)
                                           * Matrix4x4.CreateTranslation(p.Pos)));
    }

    public void Dispose()
    {
        foreach (var p in _pieces) p.Mesh.Dispose();
        _pieces.Clear();
    }
}
