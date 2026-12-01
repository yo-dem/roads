using System.Numerics;
using Roads.Rendering;
using Silk.NET.OpenGL;

namespace Roads.World;

/// <summary>
/// Il trenino dei bagagli dell'aeroporto: il trattorino giallo e tre carrelli carichi di valigie, sempre agganciati.
/// Il trattorino si guida come un'auto lenta (sterzo sulle ruote davanti, che si vedono girare); ogni carrello è un
/// rimorchio col timone agganciato al gancio di chi lo precede: va dove lo tira il timone, come quelli veri. Andando
/// avanti la fila si raddrizza da sola dietro al trattorino; in retro invece i carrelli tendono a piegarsi e a mettersi
/// di traverso (bisogna correggere con lo sterzo), fino a chiudersi a libro contro chi li precede. Fermo, è un ostacolo
/// per tutti; guidato, si ferma contro muri, aerei, auto e persone. Sistema dei modelli: +Z il muso, Y da terra.
/// </summary>
public sealed class BaggageTrain : IDisposable
{
    public const float MaxSpeed = 5f;         // ≈ 36 km/h (una unità ≈ due metri)
    public const float MaxReverse = 1.4f;
    private const float Accel = 2.4f, BrakeDecel = 7f, Rolling = 0.9f;
    private const float Wheelbase = 0.64f, MaxSteer = 0.62f;
    private const float TugHook = -0.76f;     // gancio del trattorino (z del modello)
    private const float Tongue = 0.85f;       // dall'occhione del timone al centro del carrello
    private const float CartAxle = 0.32f;     // l'asse dietro del carrello, dietro al centro: è lui che "segue"
    private const float CartHook = -0.55f;    // gancio dietro ogni carrello
    private const float MaxFold = 1.0f;       // oltre, il carrello tocca chi lo precede: si chiude a libro lì
    // In retro la piega cresce da sola (come coi carrelli veri); le ruote davanti sterzate dal timone la frenano un po'
    private const float ReverseSettle = 0.35f; // per unità percorsa
    private const int CartCount = 3;

    public Vector3 Position;   // il trattorino: a terra, a metà tra le ruote
    public float Yaw;
    public float Speed;        // positiva in avanti
    public float Steer;        // angolo delle ruote davanti (positivo a destra)
    /// <summary>Velocità dell'ultimo urto (0 se nessuno): per il botto.</summary>
    public float Bump { get; private set; }

    private readonly Vector3[] _cartPos = new Vector3[CartCount];
    private readonly float[] _cartYaw = new float[CartCount];
    private readonly Mesh _tug, _glow, _wheel;
    private readonly Mesh[] _carts = new Mesh[CartCount];
    private bool _self; // durante il proprio passo non si fa ostacolo da solo

    public BaggageTrain(GL gl, Vector3 position, float yaw)
    {
        var mb = new MeshBuilder();
        var glow = new MeshBuilder();
        VehicleModels.BaggageTug(mb, glow, steerable: true);
        _tug = mb.Build(gl);
        _glow = glow.Build(gl);
        var wb = new MeshBuilder();
        PlaneModel.Wheel(wb, Vector3.Zero, VehicleModels.TugWheelR, VehicleModels.TugWheelW);
        _wheel = wb.Build(gl);
        for (int k = 0; k < CartCount; k++)
        {
            var cb = new MeshBuilder();
            VehicleModels.BaggageCart(cb, new Random(31 + k)); // (le stesse valigie di quando era fermo sul piazzale)
            _carts[k] = cb.Build(gl);
        }
        Place(position, yaw);
    }

    private static Vector3 Dir(float yaw) => new(MathF.Sin(yaw), 0f, MathF.Cos(yaw));

    /// <summary>Fermo nel punto dato, coi carrelli in fila dritta dietro.</summary>
    public void Place(Vector3 position, float yaw)
    {
        Position = position;
        Yaw = yaw;
        Speed = Steer = 0f;
        Vector3 hitch = position + Dir(yaw) * TugHook;
        for (int k = 0; k < CartCount; k++)
        {
            _cartYaw[k] = yaw;
            _cartPos[k] = hitch - Dir(yaw) * Tongue;
            hitch = _cartPos[k] + Dir(yaw) * CartHook;
        }
    }

    /// <summary>
    /// Un passo di guida. <paramref name="steer"/>: +1 a destra; <paramref name="throttle"/>: +1 avanti, -1 frena e poi
    /// va in retro; <paramref name="brake"/>: freno. Contro un ostacolo (anche coi carrelli) il trenino si ferma lì.
    /// </summary>
    public void Update(float dt, float steer, float throttle, bool brake, WorldMap world, Func<Vector3, float, bool> blocked)
    {
        _self = true;
        Bump = 0f;
        // Sterzo: le ruote girano con calma, un po' meno quando si va forte
        float want = steer * MaxSteer * (1f - 0.6f * Math.Clamp(MathF.Abs(Speed) / MaxSpeed, 0f, 1f));
        Steer += Math.Clamp(want - Steer, -2.2f * dt, 2.2f * dt);

        // Gas, freno, retro (come in auto: indietro prima frena, poi da fermo fa retromarcia)
        float before = Speed;
        if (brake) Speed -= MathF.Sign(Speed) * BrakeDecel * dt;
        else if (throttle > 0.05f) Speed += (Speed < -0.05f ? BrakeDecel : Accel * (1f - Speed * Speed / (MaxSpeed * MaxSpeed))) * throttle * dt;
        else if (throttle < -0.05f) Speed += (Speed > 0.05f ? -BrakeDecel : -Accel * 0.7f * (1f + Speed / MaxReverse)) * -throttle * dt;
        else Speed -= MathF.Sign(Speed) * Rolling * dt;
        bool braking = brake || MathF.Abs(throttle) <= 0.05f || MathF.Sign(throttle) != MathF.Sign(before);
        if (braking && before != 0f && MathF.Sign(Speed) != MathF.Sign(before)) Speed = 0f; // frenando ci si ferma, non si riparte
        Speed = Math.Clamp(Speed, -MaxReverse, MaxSpeed);

        // Si muove (bicicletta: gira attorno al punto a metà delle ruote, quanto più sterza e corre)
        var (oldPos, oldYaw) = (Position, Yaw);
        bool wasHit = MathF.Abs(Speed) > 0.001f && Hits(world, blocked); // (già incastrato: lo si lascia uscire)
        var oldCartPos = (Vector3[])_cartPos.Clone();
        var oldCartYaw = (float[])_cartYaw.Clone();
        Yaw -= Speed * MathF.Tan(Steer) / Wheelbase * dt;
        Position += Dir(Yaw) * Speed * dt;
        Position.Y = world.GroundHeight(Position);
        Follow(world, Speed * dt);

        if (MathF.Abs(Speed) > 0.001f && Hits(world, blocked) && !wasHit)
        {
            Position = oldPos;
            Yaw = oldYaw;
            oldCartPos.CopyTo(_cartPos, 0);
            oldCartYaw.CopyTo(_cartYaw, 0);
            Bump = MathF.Abs(Speed);
            Speed = 0f;
        }
        _self = false;
    }

    /// <summary>
    /// I carrelli vanno dove li tira il timone: l'asse dietro di ognuno si sposta verso il gancio di chi lo precede
    /// restando alla stessa distanza (in avanti la fila si allinea, in retro si piega). Oltre la piega massima si chiude
    /// lì. <paramref name="travel"/>: lo spazio percorso in questo passo (negativo in retro).
    /// </summary>
    private void Follow(WorldMap world, float travel)
    {
        Vector3 hitch = Position + Dir(Yaw) * TugHook;
        float leader = Yaw;
        for (int k = 0; k < CartCount; k++)
        {
            var axle = _cartPos[k] - Dir(_cartYaw[k]) * CartAxle;
            var d = new Vector2(hitch.X - axle.X, hitch.Z - axle.Z);
            float yaw = d.LengthSquared() > 1e-8f ? MathF.Atan2(d.X, d.Y) : _cartYaw[k];
            float fold = Noise.WrapAngle(yaw - leader);
            if (travel < 0f) fold -= fold * MathF.Min(ReverseSettle * -travel, 1f);
            yaw = leader + Math.Clamp(fold, -MaxFold, MaxFold);
            _cartYaw[k] = yaw;
            var c = hitch - Dir(yaw) * Tongue;
            c.Y = world.GroundHeight(c);
            _cartPos[k] = c;
            hitch = c + Dir(yaw) * CartHook;
            leader = yaw;
        }
    }

    // Ingombri (cerchi a terra): due per il trattorino, due per ogni carrello
    private IEnumerable<(Vector3 At, float R)> Circles()
    {
        foreach (float z in new[] { 0.28f, -0.28f }) yield return (Position + Dir(Yaw) * z, 0.36f);
        for (int k = 0; k < CartCount; k++)
            foreach (float z in new[] { 0.22f, -0.22f }) yield return (_cartPos[k] + Dir(_cartYaw[k]) * z, 0.32f);
    }

    private bool Hits(WorldMap world, Func<Vector3, float, bool> blocked)
    {
        foreach (var (at, r) in Circles())
            if (!world.IsWalkable(at, r) || blocked(at, r)) return true;
        return false;
    }

    /// <summary>Un cerchio a terra tocca il trattorino o un carrello? (Non durante il suo stesso passo di guida.)</summary>
    public bool Blocks(Vector3 p, float r)
    {
        if (_self) return false;
        if (Vector2.DistanceSquared(new(p.X, p.Z), new(Position.X, Position.Z)) > 49f) return false;
        foreach (var (at, cr) in Circles())
            if (MathF.Abs(p.Y - at.Y) < 1.5f && Vector2.Distance(new(p.X, p.Z), new(at.X, at.Z)) < r + cr) return true;
        return false;
    }

    public Vector3 Velocity => Dir(Yaw) * Speed;

    /// <summary>Le pieghe tra un pezzo e il successivo, in gradi (per i test).</summary>
    public string FoldInfo()
    {
        var parts = new List<string>();
        float leader = Yaw;
        for (int k = 0; k < CartCount; k++)
        {
            parts.Add($"{Noise.WrapAngle(_cartYaw[k] - leader) * 57.3f:F0}");
            leader = _cartYaw[k];
        }
        return string.Join("/", parts);
    }

    private Matrix4x4 Model => Matrix4x4.CreateRotationY(Yaw) * Matrix4x4.CreateTranslation(Position);

    /// <summary>Il sedile (mondo): lì sta seduto chi guida.</summary>
    public Vector3 SeatPoint => Vector3.Transform(new Vector3(0f, 0.47f, -0.3f), Model);

    /// <summary>Accanto al sedile, da quella parte (+1 sinistra, -1 destra): lì si sale e si scende.</summary>
    public Vector3 DoorPoint(float side) => Vector3.Transform(new Vector3(side * 0.72f, 0f, -0.3f), Model);

    public void Collect(List<DrawItem> items, float night)
    {
        var model = Model;
        items.Add(new DrawItem(_tug, model));
        items.Add(new DrawItem(_glow, model, 0.25f + 0.75f * night));
        foreach (float s in new[] { -1f, 1f })
            items.Add(new DrawItem(_wheel, Matrix4x4.CreateRotationY(-Steer)
                * Matrix4x4.CreateTranslation(s * VehicleModels.TugWheelX, VehicleModels.TugWheelR, VehicleModels.TugFrontZ) * model));
        for (int k = 0; k < CartCount; k++)
            items.Add(new DrawItem(_carts[k], Matrix4x4.CreateRotationY(_cartYaw[k]) * Matrix4x4.CreateTranslation(_cartPos[k])));
    }

    public void Dispose()
    {
        _tug.Dispose();
        _glow.Dispose();
        _wheel.Dispose();
        foreach (var m in _carts) m.Dispose();
    }
}
