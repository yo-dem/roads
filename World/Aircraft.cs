using System.Numerics;
using Roads.Rendering;
using Silk.NET.OpenGL;

namespace Roads.World;

/// <summary>
/// Un aereo a elica dell'aeroporto che si può pilotare: a terra rulla (sterzo col ruotino), in aria vola con un modello
/// "da gioco" — la potenza dei motori è una leva che resta dove la si lascia, rollio e beccheggio si comandano, la virata
/// viene dall'inclinazione delle ali. Sotto la velocità minima l'aereo perde quota e il muso cade (stallo). Toccando il
/// suolo troppo forte, troppo inclinati o col muso in giù l'atterraggio fallisce: l'aereo si ferma dov'è, in piano.
/// Sistema del modello come <see cref="PlaneModel"/>: +Z il muso, +X la sinistra di chi siede dentro.
/// </summary>
public sealed class Aircraft : IDisposable
{
    // Velocità in unità al secondo (una unità ≈ due metri)
    public const float MaxSpeed = 34f;       // in piano a tutta potenza
    public const float RotateSpeed = 13f;    // da qui si può staccare il muso da terra
    public const float StallSpeed = 11f;     // sotto, in aria, l'aereo non si regge
    private const float Thrust = 15f;        // accelerazione a tutta potenza
    private const float Drag = Thrust / (MaxSpeed * MaxSpeed);
    private const float Gravity = 9.8f;
    private const float MaxRoll = 1.25f, MaxPitch = 0.75f;
    private const float Ceiling = 160f;      // quota massima sul mare

    public readonly bool Twin;
    public Vector3 Position;
    public float Yaw;
    public float Pitch;      // positivo = muso in su
    public float Roll;       // positivo = ala destra in giù
    public float Speed;
    public float Throttle;   // leva della potenza, 0..1
    public bool Airborne { get; private set; }
    /// <summary>Il pilota sta tirando su il muso a terra ma l'aereo è ancora troppo lento per staccarsi.</summary>
    public bool Stalling { get; private set; }
    /// <summary>L'ultimo atterraggio finito male (secondi fa, per l'avviso a schermo).</summary>
    public float SinceCrash { get; private set; } = float.MaxValue;
    public float Height { get; private set; } // dal suolo

    private readonly Mesh _body, _glow;
    private readonly List<(Mesh Mesh, Vector3 At)> _props = new();
    private float _propAngle;
    private float _climb; // velocità verticale (per capire com'è il contatto col suolo)

    public Vector3 Forward => new(MathF.Sin(Yaw) * MathF.Cos(Pitch), MathF.Sin(Pitch), MathF.Cos(Yaw) * MathF.Cos(Pitch));
    public Vector3 Velocity => Airborne ? (Forward * Speed) with { Y = _climb } : new Vector3(MathF.Sin(Yaw), 0f, MathF.Cos(Yaw)) * Speed;

    // Ingombro a terra (modello): mezza larghezza e mezza lunghezza della fusoliera, gondole dei motori del bimotore
    private float HalfLength => Twin ? 3.0f : 2.15f;
    private const float HalfBody = 0.45f;

    public Aircraft(GL gl, Vector3 position, float yaw, bool twin, PlaneModel.Livery livery)
    {
        Twin = twin;
        Position = position;
        Yaw = yaw;
        var mb = new MeshBuilder();
        var glow = new MeshBuilder();
        void Propeller(Vector3 at, float radius, int blades, Vector3 spinner)
        {
            var pm = new MeshBuilder();
            PlaneModel.Propeller(pm, Vector3.Zero, radius, blades, 0f, spinner);
            _props.Add((pm.Build(gl), at));
        }
        if (twin) PlaneModel.LowWingTwin(mb, glow, livery, Propeller);
        else PlaneModel.HighWing(mb, glow, livery, Propeller);
        // Luci di navigazione alle estremità delle ali: rossa a sinistra (+X), verde a destra
        float tipX = twin ? 3.65f : 2.65f, tipY = twin ? 0.95f : 1.4f, tipZ = twin ? 0.2f : 0.5f;
        glow.AddBox(new Vector3(tipX, tipY, tipZ), new Vector3(0.08f, 0.06f, 0.1f), new Vector3(1f, 0.12f, 0.1f));
        glow.AddBox(new Vector3(-tipX, tipY, tipZ), new Vector3(0.08f, 0.06f, 0.1f), new Vector3(0.15f, 1f, 0.3f));
        _body = mb.Build(gl);
        _glow = glow.Build(gl);
    }

    /// <summary>Mette l'aereo fermo a terra nel punto e nella direzione dati (test, partenza dalla pista).</summary>
    public void Place(Vector3 position, float yaw)
    {
        Position = position;
        Yaw = yaw;
        Pitch = Roll = Speed = Throttle = _climb = 0f;
        Airborne = false;
    }

    /// <summary>
    /// Un passo di simulazione. <paramref name="roll"/>: +1 a destra (a terra sterza), <paramref name="pitch"/>: +1 muso
    /// in su, <paramref name="throttleChange"/>: +1 aumenta la potenza, -1 la diminuisce (la leva resta dove la si
    /// lascia), <paramref name="brake"/>: freni delle ruote (solo a terra).
    /// </summary>
    public void Update(float dt, float roll, float pitch, float throttleChange, bool brake, WorldMap world,
                       Func<Vector3, float, bool> blocked)
    {
        Throttle = Math.Clamp(Throttle + throttleChange * 0.45f * dt, 0f, 1f);
        _propAngle += (4f + 55f * Throttle + Speed * 0.6f) * dt;
        SinceCrash += dt;
        float ground = Floor(world, Position);

        if (!Airborne) Taxi(dt, roll, pitch, brake, world, blocked, ground);
        else Fly(dt, roll, pitch, world, ground);
        Height = Position.Y - Floor(world, Position);
    }

    private static float Floor(WorldMap world, Vector3 p) => MathF.Max(world.GroundHeight(p), Zone.WaterY);

    private void Taxi(float dt, float steer, float pitch, bool brake, WorldMap world, Func<Vector3, float, bool> blocked, float ground)
    {
        Roll = Noise.Lerp(Roll, 0f, Noise.Damp(6f, dt));
        // Spinta, attrito delle ruote, freni
        float accel = Throttle * Thrust - Drag * Speed * Speed - 0.35f * MathF.Sign(Speed);
        if (brake) accel -= 9f * MathF.Sign(Speed);
        float before = Speed;
        Speed += accel * dt;
        if (Throttle < 0.02f && MathF.Sign(Speed) != MathF.Sign(before)) Speed = 0f; // da fermo non si va indietro
        Speed = MathF.Max(Speed, 0f);
        // Ruotino (e freni differenziali: si gira anche da fermi), poco in velocità
        float grip = MathF.Max(0.45f, Math.Clamp(Speed / 3f, 0f, 1f)) / (1f + Speed / 10f);
        Yaw -= steer * 1.1f * grip * dt;

        // Rotazione: abbastanza veloci e muso in su, l'aereo si stacca
        Stalling = pitch > 0.1f && Speed < RotateSpeed && Speed > 4f;
        if (pitch > 0.1f && Speed >= RotateSpeed) Pitch = MathF.Min(Pitch + pitch * 0.6f * dt, 0.3f);
        else Pitch = Noise.Lerp(Pitch, 0f, Noise.Damp(5f, dt));
        if (Pitch > 0.06f && Speed >= RotateSpeed)
        {
            Airborne = true;
            _climb = 0f;
            Position.Y = ground + 0.05f;
            return;
        }

        // Avanti, se c'è posto: davanti al muso e alle estremità delle ali niente ostacoli, terra asciutta
        Vector3 dir = new(MathF.Sin(Yaw), 0f, MathF.Cos(Yaw));
        Vector3 next = Position + dir * Speed * dt;
        Vector3 nose = next + dir * HalfLength;
        if (Speed > 0.01f && (!world.IsWalkable(nose, 0.4f) || blocked(nose, 0.4f)))
        {
            if (Speed > 9f) Crash("Urto mentre rullava");
            Speed = 0f;
            next = Position;
        }
        Position = next;
        Position.Y = Floor(world, Position);
    }

    private void Fly(float dt, float roll, float pitch, WorldMap world, float ground)
    {
        Stalling = Speed < StallSpeed;
        float authority = Math.Clamp(Speed / 15f, 0.25f, 1f); // i comandi rispondono meno quando si va piano
        // Rollio: col comando si inclina, lasciato torna piano in piano
        if (MathF.Abs(roll) > 0.05f) Roll += roll * 1.7f * authority * dt;
        else Roll = Noise.Lerp(Roll, 0f, Noise.Damp(0.9f, dt));
        Roll = Math.Clamp(Roll, -MaxRoll, MaxRoll);
        // Beccheggio; in virata stretta il muso tende a scendere, in stallo cade
        Pitch += pitch * 0.85f * authority * dt;
        Pitch -= (1f - MathF.Cos(Roll)) * 0.25f * dt;
        if (Stalling) Pitch -= (StallSpeed - Speed) / StallSpeed * 0.9f * dt;
        Pitch = Math.Clamp(Pitch, -MaxPitch, MaxPitch);
        // La virata viene dall'inclinazione delle ali (ala destra in giù = si gira a destra, lo yaw cala)
        Yaw -= Gravity * MathF.Tan(Roll) / MathF.Max(Speed, 10f) * 0.65f * dt;

        // Velocità: spinta, resistenza, e in salita si rallenta (in discesa si accelera)
        Speed += (Throttle * Thrust - Drag * Speed * Speed - Gravity * MathF.Sin(Pitch) * 0.7f) * dt;
        Speed = MathF.Max(Speed, 2f);
        // Quota: lungo il muso, meno portanza in virata, e sotto la velocità minima si scende
        float sink = Stalling ? (StallSpeed - Speed) / StallSpeed * 7f : 0f;
        _climb = Speed * MathF.Sin(Pitch) * MathF.Cos(Roll) - sink;
        float flat = Speed * MathF.Cos(Pitch);
        Position += new Vector3(MathF.Sin(Yaw) * flat, 0f, MathF.Cos(Yaw) * flat) * dt;
        Position.Y = MathF.Min(Position.Y + _climb * dt, Ceiling);

        float floor = Floor(world, Position);
        if (Position.Y > floor) return;
        // Contatto col suolo: piano, ali dritte, discesa dolce = atterraggio
        Position.Y = floor;
        bool water = world.GroundHeight(Position) < Zone.WaterY;
        if (water) Crash("Ammaraggio");
        else if (_climb < -4.5f || MathF.Abs(Roll) > 0.45f || Pitch < -0.25f) Crash("Atterraggio troppo duro");
        Airborne = false;
        Pitch = Roll = _climb = 0f;
        if (water) Speed = 0f;
    }

    private void Crash(string why)
    {
        Console.WriteLine($"Aereo: {why.ToLowerInvariant()} a {Speed:F0} u/s");
        Speed = Throttle = 0f;
        Pitch = Roll = _climb = 0f;
        Airborne = false;
        SinceCrash = 0f;
    }

    /// <summary>Punto (mondo) accanto alla porta, da quella parte (+1 sinistra, -1 destra): lì si sale e si scende.</summary>
    public Vector3 DoorPoint(float side) => ToWorld(new Vector3(side * (HalfBody + 0.55f), 0f, Twin ? -1.3f : 0.2f));

    /// <summary>Il posto del pilota (mondo): da qui il personaggio salta giù.</summary>
    public Vector3 SeatPoint => ToWorld(new Vector3(0.2f, Twin ? 1.2f : 0.9f, Twin ? 1.4f : 0.4f));

    private Matrix4x4 Model => Matrix4x4.CreateRotationZ(Roll) * Matrix4x4.CreateRotationX(-Pitch)
                               * Matrix4x4.CreateRotationY(Yaw) * Matrix4x4.CreateTranslation(Position);

    private Vector3 ToWorld(Vector3 local) => Vector3.Transform(local, Model);

    /// <summary>Un cerchio a terra tocca l'aereo (fermo a terra)? Fusoliera e, nel bimotore, le gondole sotto l'ala.</summary>
    public bool Blocks(Vector3 p, float r)
    {
        if (Airborne || MathF.Abs(p.Y - Position.Y) > 2.5f) return false;
        Vector2 d = new(p.X - Position.X, p.Z - Position.Z);
        if (d.LengthSquared() > 25f) return false;
        float c = MathF.Cos(Yaw), s = MathF.Sin(Yaw);
        float x = d.X * c - d.Y * s, z = d.X * s + d.Y * c; // x: verso la sinistra del pilota, z: verso il muso
        if (MathF.Abs(x) < HalfBody + r && MathF.Abs(z) < HalfLength + r) return true;
        if (Twin)
            foreach (float side in new[] { -1.55f, 1.55f })
                if (MathF.Abs(x - side) < 0.3f + r && MathF.Abs(z - 0.6f) < 1.2f + r) return true;
        return false;
    }

    public void Collect(List<DrawItem> items, float night)
    {
        var model = Model;
        items.Add(new DrawItem(_body, model));
        items.Add(new DrawItem(_glow, model, 0.25f + 0.75f * night));
        foreach (var (mesh, at) in _props)
            items.Add(new DrawItem(mesh, Matrix4x4.CreateRotationZ(_propAngle) * Matrix4x4.CreateTranslation(at) * model));
    }

    public void Dispose()
    {
        _body.Dispose();
        _glow.Dispose();
        foreach (var (mesh, _) in _props) mesh.Dispose();
    }
}
