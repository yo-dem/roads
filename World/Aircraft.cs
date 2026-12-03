using System.Numerics;
using Roads.Rendering;
using Silk.NET.OpenGL;

namespace Roads.World;

/// <summary>
/// Un aereo a elica dell'aeroporto che si può pilotare: a terra rulla (sterzo col ruotino), in aria vola con un modello
/// "da gioco" — la potenza dei motori è una leva che resta dove la si lascia, rollio e beccheggio si comandano, la virata
/// viene dall'inclinazione delle ali. In aria l'orientamento è libero (un quaternione): giri della morte, avvitamenti,
/// volo capovolto. Sotto la velocità minima l'aereo perde quota e il muso cade (stallo). Toccando il
/// suolo troppo forte, troppo inclinati o col muso in giù l'atterraggio fallisce: l'aereo si ferma dov'è, in piano.
/// Sistema del modello come <see cref="PlaneModel"/>: +Z il muso, +X la sinistra di chi siede dentro.
/// </summary>
public sealed class Aircraft : IDisposable
{
    // Velocità in unità al secondo (una unità ≈ due metri)
    public const float MaxSpeed = 38f;       // in piano a tutta potenza (≈ 270 km/h)
    public const float RotateSpeed = 16.5f;  // da qui si può staccare il muso da terra (≈ 120 km/h)
    public const float StallSpeed = 12.5f;   // sotto, in aria, l'aereo non si regge (≈ 90 km/h)
    // Spinta come accelerazione a tutta potenza: da fermi alla velocità di decollo servono 8-9 secondi e una buona
    // parte della pista, come per un piccolo aereo vero (prima era quasi un'auto da corsa)
    private const float Thrust = 2.9f;
    private const float Drag = Thrust / (MaxSpeed * MaxSpeed);
    // Resistenza indotta (quella delle ali che reggono l'aereo): forte quando si vola piano, così in avvicinamento a
    // motore ridotto l'aereo non accelera da solo in discesa
    private const float InducedDrag = 200f;
    private const float Rolling = 0.3f;      // attrito delle ruote
    private const float Brakes = 2.6f;       // freni: da 120 km/h a fermi in circa 6 secondi, senza inchiodare
    private const float Gravity = 9.8f;
    private const float RollRate = 2.7f;     // rad/s a comando pieno: un avvitamento completo in poco più di 2 s
    private const float PitchRate = 1.5f;    // rad/s: un giro della morte a tutta velocità in circa 4 s
    private const float Ceiling = 240f;      // quota massima sul mare: sopra ThinAir l'aria si fa sottile (meno spinta e portanza)
    private const float ThinAir = 180f;

    public readonly bool Twin;
    public Vector3 Position;
    public float Yaw;        // direzione del muso sul piano (in volo si ricava dall'orientamento)
    public float Pitch;      // positivo = muso in su
    public float Roll;       // positivo = ala destra in giù (in volo: inclinazione delle ali sull'orizzonte, fino a ±π)
    /// <summary>Orientamento completo (in volo comanda lui; a terra viene da Yaw/Pitch/Roll).</summary>
    public Quaternion Attitude { get; private set; } = Quaternion.Identity;
    public float Speed;
    public float Throttle;   // leva della potenza, 0..1
    public bool Airborne { get; private set; }
    /// <summary>Il pilota sta tirando su il muso a terra ma l'aereo è ancora troppo lento per staccarsi.</summary>
    public bool Stalling { get; private set; }
    public float Height { get; private set; } // dal suolo
    /// <summary>Si è schiantato e non è ancora ricomparso al suo posto: non si vede, non ingombra, non ci si sale.</summary>
    public bool Wrecked { get; private set; }
    /// <summary>Lo schianto appena avvenuto (cosa è successo, dove, a che velocità): lo raccoglie il gioco.</summary>
    public (string Why, Vector3 At, Vector3 Velocity)? Crashed { get; private set; }

    public readonly PlaneModel.Livery Livery;
    private readonly Vector3 _homePos;  // il suo posto nell'hangar o sul piazzale: lì ricompare dopo uno schianto
    private readonly float _homeYaw;
    private readonly Vector3[] _contacts; // punti del modello che toccano per primi: muso, coda, deriva, estremità delle ali

    private readonly Mesh _body, _glow;
    private readonly List<(Mesh Mesh, Vector3 At)> _props = new();
    private float _propAngle;
    private float _climb; // velocità verticale (per capire com'è il contatto col suolo)

    public Vector3 Forward => Vector3.Transform(Vector3.UnitZ, Attitude);
    /// <summary>Il "sopra" dell'aereo (verso il tettuccio): capovolti punta in giù.</summary>
    public Vector3 Up => Vector3.Transform(Vector3.UnitY, Attitude);
    private Vector3 Left => Vector3.Transform(Vector3.UnitX, Attitude);
    public Vector3 Velocity => Airborne ? (Forward * Speed) with { Y = _climb } : new Vector3(MathF.Sin(Yaw), 0f, MathF.Cos(Yaw)) * Speed;

    // Ingombro a terra (modello): mezza larghezza e mezza lunghezza della fusoliera, gondole dei motori del bimotore
    private float HalfLength => Twin ? 3.0f : 2.15f;
    private const float HalfBody = 0.45f;

    public Aircraft(GL gl, Vector3 position, float yaw, bool twin, PlaneModel.Livery livery)
    {
        Twin = twin;
        Livery = livery;
        Position = _homePos = position;
        Yaw = _homeYaw = yaw;
        _contacts = twin
            ? [new(0f, 0.86f, 3.05f), new(0f, 1.34f, -3.05f), new(0f, 2.46f, -2.95f), new(3.72f, 0.86f, 0.35f), new(-3.72f, 0.86f, 0.35f),
               new(1.4f, 1.42f, -2.72f), new(-1.4f, 1.42f, -2.72f), new(0f, 0.45f, 1.2f)]
            : [new(0f, 0.62f, 2.1f), new(0f, 0.92f, -2.2f), new(0f, 1.77f, -2.28f), new(2.78f, 1.33f, 0.4f), new(-2.78f, 1.33f, 0.4f),
               new(1.0f, 0.92f, -1.98f), new(-1.0f, 0.92f, -1.98f), new(0f, 1.36f, 0.3f), new(0f, 0.3f, 0.5f)];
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
        SyncAttitude();
    }

    /// <summary>A terra l'orientamento segue gli angoli (rullaggio, rotazione per il decollo).</summary>
    private void SyncAttitude() =>
        Attitude = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateRotationZ(Roll) * Matrix4x4.CreateRotationX(-Pitch)
                                                       * Matrix4x4.CreateRotationY(Yaw));

    /// <summary>Mette l'aereo fermo a terra nel punto e nella direzione dati (test, partenza dalla pista).</summary>
    public void Place(Vector3 position, float yaw)
    {
        Position = position;
        Yaw = yaw;
        Pitch = Roll = Speed = Throttle = _climb = 0f;
        Airborne = false;
        SyncAttitude();
    }

    /// <summary>
    /// La potenza che serve per volare a <paramref name="speed"/> lungo una traiettoria inclinata di
    /// <paramref name="gamma"/> (radianti, positivo in salita), a quote normali: per il pilota automatico.
    /// </summary>
    public static float ThrottleFor(float speed, float gamma)
    {
        float v = MathF.Max(speed, 6f);
        return (Drag * speed * speed + InducedDrag / (v * v) + Gravity * MathF.Sin(gamma)) / Thrust;
    }

    /// <summary>Mette l'aereo in volo livellato nel punto, nella direzione e alla velocità dati (test).</summary>
    public void PlaceInFlight(Vector3 position, float yaw, float speed)
    {
        Place(position, yaw);
        Speed = speed;
        Throttle = 0.45f;
        Airborne = true;
    }

    /// <summary>Dopo lo schianto: di nuovo intero, fermo al suo posto nell'hangar o sul piazzale.</summary>
    public void Respawn()
    {
        Place(_homePos, _homeYaw);
        Height = 0f;
        Wrecked = false;
        Crashed = null;
    }

    /// <summary>Il gioco ha preso lo schianto: l'aereo sparisce (al suo posto volano i pezzi) finché non ricompare.</summary>
    public void Wreck()
    {
        Wrecked = true;
        Crashed = null;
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
        if (Wrecked || Crashed != null) return;
        _propAngle += (4f + 55f * Throttle + Speed * 0.6f) * dt;
        float ground = Floor(world, Position);

        if (!Airborne) Taxi(dt, roll, pitch, brake, world, blocked, ground);
        else Fly(dt, roll, pitch, world, ground);
        if (!Airborne) SyncAttitude();
        Height = Position.Y - Floor(world, Position);
    }

    private static float Floor(WorldMap world, Vector3 p) => MathF.Max(world.GroundHeight(p), Zone.WaterY);

    private void Taxi(float dt, float steer, float pitch, bool brake, WorldMap world, Func<Vector3, float, bool> blocked, float ground)
    {
        Roll = Noise.Lerp(Roll, 0f, Noise.Damp(6f, dt));
        // Spinta, attrito delle ruote, freni
        float accel = Throttle * Thrust - Drag * Speed * Speed - Rolling * MathF.Sign(Speed);
        if (brake) accel -= Brakes * MathF.Sign(Speed);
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
            SyncAttitude();
            return;
        }

        // Avanti, se c'è posto: davanti al muso e alle estremità delle ali niente ostacoli, terra asciutta
        Vector3 dir = new(MathF.Sin(Yaw), 0f, MathF.Cos(Yaw));
        Vector3 next = Position + dir * Speed * dt;
        Vector3 nose = next + dir * HalfLength;
        var at = Matrix4x4.CreateFromQuaternion(Attitude) * Matrix4x4.CreateTranslation(next);
        bool wingHit = world.InsideSolid(Vector3.Transform(_contacts[3], at), 0.05f) || world.InsideSolid(Vector3.Transform(_contacts[4], at), 0.05f);
        if (Speed > 0.01f && (!world.IsWalkable(nose, 0.4f) || blocked(nose, 0.4f) || wingHit))
        {
            if (Speed > 9f) { Crash("urto mentre rullava"); return; }
            Speed = 0f;
            next = Position;
        }
        Position = next;
        Position.Y = Floor(world, Position);
    }

    private void Fly(float dt, float roll, float pitch, WorldMap world, float ground)
    {
        Stalling = Speed < StallSpeed;
        Vector3 f = Forward, up = Up, left = Left;
        float authority = Math.Clamp(Speed / 15f, 0.25f, 1f); // i comandi rispondono meno quando si va piano
        // Quanto le ali reggono: piena portanza sopra la velocità minima, niente quando si è quasi fermi
        float air = 1f - 0.85f * Noise.Smooth(ThinAir, Ceiling, Position.Y);
        float lift = Noise.Smooth(StallSpeed * 0.55f, StallSpeed * 1.05f, Speed) * (0.4f + 0.6f * air);
        float v = MathF.Max(Speed, 6f);

        // Rollio libero (avvitamenti, volo capovolto); lasciato il comando con le ali quasi dritte, si raddrizza piano
        float bank = MathF.Atan2(left.Y, up.Y);
        float rollRate = roll * RollRate * authority;
        if (MathF.Abs(roll) < 0.05f && up.Y > 0.3f && MathF.Abs(bank) < 0.6f) rollRate -= bank * 1.1f;

        // Beccheggio libero: tenendo tirato si fa il giro della morte
        float pitchRate = pitch * PitchRate * authority;

        // La gravità di traverso fa virare (ala destra in giù: si gira a destra); quella lungo il "sopra" dell'aereo la
        // reggono le ali, finché c'è velocità: in stallo il muso cade
        float yawRate = -Gravity * left.Y / v * 1.05f * lift;
        if (up.Y > 0.3f) pitchRate -= 0.7f * yawRate * left.Y / up.Y; // in virata le ali reggono di più: il muso non affonda
        pitchRate -= (1f - lift) * Gravity * up.Y / v;
        if (f.Y > 0.9f && Speed < 7f) pitchRate -= 1.2f; // in candela senza più velocità l'aereo si rovescia sul ventre
        // Stabilità in velocità, come negli aerei veri: avvicinandosi allo stallo il muso cala da solo verso terra (si
        // riprende velocità invece di cadere); tirando si vince solo finché c'è margine. In cima a un giro della
        // morte, capovolti, la stessa spinta aiuta a chiuderlo
        pitchRate -= 0.22f * MathF.Max(0f, StallSpeed * 1.25f - Speed) * up.Y;
        // Lasciato il comando, dritti e senza assetti estremi, l'aereo si porta sulla salita (o discesa) che la potenza
        // regge alla velocità che ha: non resta impennato a perdere velocità né in picchiata verso terra
        if (MathF.Abs(pitch) < 0.05f && up.Y > 0.5f && MathF.Abs(f.Y) < 0.6f)
        {
            float spare = Throttle * Thrust * air - Drag * Speed * Speed - InducedDrag * lift / (v * v);
            float trim = Math.Clamp(spare / Gravity + 0.03f * (Speed - RotateSpeed - 2f), -0.12f, 0.15f);
            pitchRate += (trim - MathF.Asin(f.Y)) * 0.9f;
        }

        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, rollRate * dt)
                 * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -pitchRate * dt)
                 * Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawRate * dt);
        Attitude = Quaternion.Normalize(Quaternion.Concatenate(turn, Attitude));
        f = Forward;
        up = Up;
        left = Left;
        // Angoli per il pannello e la camera (la direzione si tiene quando il muso è quasi verticale)
        if (new Vector2(f.X, f.Z).LengthSquared() > 0.02f) Yaw = MathF.Atan2(f.X, f.Z);
        Pitch = MathF.Asin(Math.Clamp(f.Y, -1f, 1f));
        Roll = MathF.Atan2(left.Y, up.Y);

        // Velocità: spinta, resistenza, e in salita si rallenta (in discesa si accelera)
        Speed += (Throttle * Thrust * air - Drag * Speed * Speed - InducedDrag * lift / (v * v) - Gravity * f.Y) * dt;
        Speed = MathF.Max(Speed, 2f);
        // Si va dove punta il muso; senza portanza si scende
        float sink = (1f - lift) * 7f;
        _climb = Speed * f.Y - sink;
        Position += new Vector3(f.X, 0f, f.Z) * Speed * dt;
        Position.Y = MathF.Min(Position.Y + _climb * dt, Ceiling);

        // Muso, coda, deriva, estremità delle ali: a terra, in acqua, contro edifici, tetti, alberi, aerei parcheggiati
        var model = Model;
        foreach (var local in _contacts)
        {
            Vector3 p = Vector3.Transform(local, model);
            float under = Floor(world, p);
            if (p.Y < under - 0.08f)
            {
                Crash(world.GroundHeight(p) < Zone.WaterY ? "in acqua" : "a terra");
                return;
            }
            if (p.Y - under < 30f && world.AircraftHit(p) is { } what) { Crash(what); return; }
            if (p.Y - under < 3f && world.AircraftObstacle?.Invoke(p, 0.1f) == true) { Crash("contro un aereo"); return; }
        }

        float floor = Floor(world, Position);
        if (Position.Y > floor) return;
        // Contatto col suolo: piano, ali dritte, non capovolti, discesa dolce = atterraggio; se no lo schianto
        Position.Y = floor;
        if (world.GroundHeight(Position) < Zone.WaterY) { Crash("in acqua"); return; }
        if (_climb < -4.5f || MathF.Abs(Roll) > 0.45f || Pitch < -0.25f || up.Y < 0.8f) { Crash("atterraggio troppo duro"); return; }
        Airborne = false;
        Pitch = Roll = _climb = 0f;
    }

    /// <summary>Lo schianto: l'aereo resta com'è (posizione, assetto, velocità) per il relitto; il gioco lo raccoglie.</summary>
    private void Crash(string why)
    {
        Console.WriteLine($"Aereo distrutto: {why} a {Speed:F0} u/s");
        Crashed = (why, Position, Velocity);
        Throttle = 0f;
    }

    /// <summary>
    /// I pezzi del relitto: l'aereo ricostruito per parti (fusoliera spezzata in due, semiali, piani di coda, deriva,
    /// gambe del carrello, ogni ruota, ogni elica), ognuna col suo perno nel sistema del modello e il suo tipo.
    /// </summary>
    public List<(Mesh Mesh, Vector3 Pivot, AircraftWreck.Kind Kind)> BuildWreckParts(GL gl)
    {
        var builders = new Dictionary<Vector3, MeshBuilder>();
        var parts = new List<(Mesh, Vector3, AircraftWreck.Kind)>();
        MeshBuilder Part(Vector3 center) => builders.TryGetValue(center, out var b) ? b : builders[center] = new MeshBuilder();
        void Propeller(Vector3 at, float radius, int blades, Vector3 spinner)
        {
            var pm = new MeshBuilder { Transform = Matrix4x4.CreateRotationZ(_propAngle) * Matrix4x4.CreateTranslation(at) };
            PlaneModel.Propeller(pm, Vector3.Zero, radius, blades, 0f, spinner);
            parts.Add((pm.Build(gl), at, AircraftWreck.Kind.Propeller));
        }
        var unused = new MeshBuilder();
        if (Twin) PlaneModel.LowWingTwin(unused, new MeshBuilder(), Livery, Propeller, Part);
        else PlaneModel.HighWing(unused, new MeshBuilder(), Livery, Propeller, Part);
        foreach (var (center, b) in builders)
        {
            if (b.IsEmpty) continue;
            // Le ruote stanno in basso, piccole; la fusoliera sull'asse; il resto sono lamiere
            var kind = center.Y < 0.25f ? AircraftWreck.Kind.Wheel
                     : MathF.Abs(center.X) < 0.01f && (center.Z > 0.5f || center.Z < -1f) && center.Y < 1.2f && center.Y > 0.5f ? AircraftWreck.Kind.Body
                     : AircraftWreck.Kind.Panel;
            parts.Add((b.Build(gl), center, kind));
        }
        return parts;
    }

    /// <summary>La matrice del modello in quel momento (il relitto parte da qui).</summary>
    public Matrix4x4 Pose => Model;

    /// <summary>Punto (mondo) accanto alla porta, da quella parte (+1 sinistra, -1 destra): lì si sale e si scende.</summary>
    public Vector3 DoorPoint(float side) => ToWorld(new Vector3(side * (HalfBody + 0.55f), 0f, Twin ? -1.3f : 0.2f));

    /// <summary>Il posto del pilota (mondo): da qui il personaggio salta giù.</summary>
    public Vector3 SeatPoint => ToWorld(new Vector3(0.2f, Twin ? 1.2f : 0.9f, Twin ? 1.4f : 0.4f));

    private Matrix4x4 Model => Matrix4x4.CreateFromQuaternion(Attitude) * Matrix4x4.CreateTranslation(Position);

    private Vector3 ToWorld(Vector3 local) => Vector3.Transform(local, Model);

    /// <summary>Un cerchio a terra tocca l'aereo (fermo a terra)? Fusoliera e, nel bimotore, le gondole sotto l'ala.</summary>
    public bool Blocks(Vector3 p, float r)
    {
        if (Airborne || Wrecked || MathF.Abs(p.Y - Position.Y) > 2.5f) return false;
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
        if (!Wrecked) CollectIntact(items, night);
    }

    private void CollectIntact(List<DrawItem> items, float night)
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
