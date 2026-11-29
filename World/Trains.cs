using System.Numerics;
using Roads.Rendering;
using Silk.NET.OpenGL;

namespace Roads.World;

/// <summary>
/// Ciò che sulla ferrovia si muove: il treno (locomotiva e due carrozze) che gira sull'anello e si ferma a ogni
/// stazione, e le sbarre dei passaggi a livello, che si abbassano col treno in arrivo mentre le luci rosse lampeggiano.
/// Treno e sbarre abbassate sono ostacoli: l'auto e il personaggio non li attraversano.
/// </summary>
public sealed class Trains : IDisposable
{
    public static Trains? Current { get; private set; }

    private const float Accel = 1.4f, Decel = 1.6f, Dwell = 9f;
    private const float Headway = 45f;        // spazio minimo tra la coda di un treno e il muso di quello dopo
    private const float LocoLength = 6f, CarLength = 6.6f, Gap = 0.45f;
    private const float HalfWidth = 0.95f;
    private const float WarnAhead = 30f;      // le sbarre si abbassano quando il muso è a questa distanza
    private const float ArmSpeed = 1.3f;      // radianti al secondo

    private readonly Railway _rail;
    private readonly Mesh _loco, _car, _carGlow, _locoGlow, _post, _arm, _lamp, _interior, _interiorGlow, _cab, _cabGlow;
    private readonly float _maxSpeed;

    /// <summary>Un treno: locomotiva e due carrozze. Sulla linea dell'isola ne girano più d'uno, nello stesso verso.</summary>
    private sealed class Consist
    {
        public float Head;          // distanza del muso lungo l'anello
        public float Speed, Dwell;
        public int NextStop;
        public int At = -1;         // stazione dove il treno è fermo (-1 in viaggio)
        public float Stuck;         // dopo uno scontro frontale: secondi in cui resta fermo, bloccato
        public bool Shoved;         // spinto da un tamponamento: torna piano alla sua velocità (non frena di colpo)
    }

    private readonly List<Consist> _consists = new();
    private int _ride;              // il treno su cui si viaggia (o su cui si può salire adesso)
    private Consist Ride => _consists[_ride];

    // ------------------------------------------------------------------ viaggiatori

    /// <summary>La stazione dove il treno (quello su cui si è, o si sale) è fermo con le porte aperte (null mentre viaggia).</summary>
    public RailStation? StoppedAt => _consists.Count > 0 && Ride.At >= 0 && Ride.Dwell > 0.6f ? _rail.Stations[Ride.At] : null;

    /// <summary>Secondi che mancano alla partenza (0 se viaggia).</summary>
    public float DepartsIn => _consists.Count > 0 && Ride.At >= 0 ? MathF.Max(Ride.Dwell, 0f) : 0f;

    /// <summary>
    /// Chi sta in <paramref name="p"/> può salire? Un treno è fermo in stazione e il punto è accanto a una sua carrozza
    /// (non alla locomotiva), dalla parte della banchina. Restituisce il punto della porta (e quel treno diventa quello
    /// su cui si sale).
    /// </summary>
    public bool CanBoard(Vector2 p, out Vector3 door)
    {
        door = default;
        for (int k = 0; k < _consists.Count; k++)
        {
            var t = _consists[k];
            if (t.At < 0 || t.Dwell <= 0.6f) continue;
            var st = _rail.Stations[t.At];
            int carIndex = -1;
            foreach (var (c, d, len, loco, s) in Cars(t))
            {
                carIndex++;
                if (loco) continue;
                Vector2 side = new(-d.Y, d.X), rel = p - c;
                float along = Vector2.Dot(rel, d), across = Vector2.Dot(rel, side) * st.Side;
                if (MathF.Abs(along) > len * 0.5f - 0.3f || across < HalfWidth - 0.1f || across > HalfWidth + 1.8f) continue;
                Vector2 at = c + d * along + side * st.Side * HalfWidth;
                door = new Vector3(at.X, _rail.TrackY(s, at) + 0.9f, at.Y);
                if (!Inside) { _ride = k; RideCar = carIndex; }
                return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ dentro la carrozza

    /// <summary>Chi viaggia è dentro la prima carrozza: la si disegna dall'interno (senza le pareti esterne).</summary>
    public bool Inside;

    /// <summary>Quota del pavimento della carrozza (locale, sopra il ferro).</summary>
    public const float Floor = 0.62f;

    // L'interno è costruito a misura di chi viaggia rimpicciolito (InsideScale): nella stessa carrozza stanno così
    // posti a coppie coi tavolini, cappelliere, toilette, distributore, banco del caffè, posto bici, come in un treno vero.
    // (Da dentro la cassa esterna non si vede: l'interno può avere le sue proporzioni.)

    /// <summary>Quanto è grande il personaggio dentro la carrozza rispetto a fuori.</summary>
    public const float InsideScale = 0.6f;
    /// <summary>Altezza del soffitto sopra il pavimento (per il personaggio rimpicciolito: circa due volte lui).</summary>
    public const float CeilingHeight = 0.95f;
    public static float Top => Floor + CeilingHeight;
    /// <summary>Fin dove si cammina: di lato (pareti) e in lungo (pareti di fondo).</summary>
    public const float WalkX = 0.86f;
    public static float CabinEnd => CarLength * 0.5f - 0.14f;
    /// <summary>Le porte per scendere stanno nel vestibolo davanti, verso la locomotiva (+Z), sui due fianchi.</summary>
    public static float DoorZ => CarLength * 0.5f - 0.42f;
    /// <summary>Mezza larghezza del corridoio tra i posti.</summary>
    public const float AisleHalf = 0.25f;

    /// <summary>Le file di posti: ognuna è una coppia di sedili affacciati con il tavolino in mezzo, per lato.</summary>
    private static readonly float[] Bays = [-1.9f, -0.95f, 0f, 0.95f];
    private const float BayHalf = 0.47f;

    /// <summary>Un posto: centro del sedile, lato del finestrino (+1 destra della marcia) e verso cui guarda (+1 la marcia).</summary>
    public readonly record struct TrainSeat(float X, float Z, float Side, float Facing);

    public static readonly TrainSeat[] Seats =
        Bays.SelectMany(b => new[] { 1f, -1f }.SelectMany(side => new[] { 0.42f, 0.7f }.SelectMany(x => new[]
        {
            new TrainSeat(side * x, b - 0.3f, side, 1f),   // guarda avanti, schienale verso la coda
            new TrainSeat(side * x, b + 0.3f, side, -1f),  // di fronte, guarda indietro
        }))).ToArray();

    /// <summary>Gli ingombri sul pavimento (locale: x0, z0, x1, z1) dove non si cammina: posti, mobili, bici, pali.</summary>
    public static readonly (float X0, float Z0, float X1, float Z1)[] Furniture = BuildFurniture();

    private static (float, float, float, float)[] BuildFurniture()
    {
        var list = new List<(float, float, float, float)>();
        foreach (float b in Bays)
        {
            list.Add((AisleHalf, b - BayHalf, 0.93f, b + BayHalf));
            list.Add((-0.93f, b - BayHalf, -AisleHalf, b + BayHalf));
        }
        float back = -CarLength * 0.5f;
        list.Add((0.38f, back, 0.93f, back + 0.72f));          // toilette
        list.Add((-0.93f, back, -0.5f, back + 0.5f));           // scaffale dei bagagli
        list.Add((-0.36f, back, -0.2f, back + 0.16f));          // cestino
        list.Add((-0.93f, 1.6f, -0.6f, 1.95f));                 // distributore
        list.Add((-0.93f, 2.05f, -0.6f, 2.5f));                 // banco del caffè
        list.Add((0.62f, 1.58f, 0.93f, 2.42f));                 // posto bici
        foreach (float x in new[] { -0.3f, 0.3f })
            list.Add((x - 0.035f, 2.6f - 0.035f, x + 0.035f, 2.6f + 0.035f)); // corrimano verticali
        return list.ToArray();
    }

    // ------------------------------------------------------------------ da un vagone all'altro

    /// <summary>
    /// In quale vagone del treno si è: 0 la locomotiva (corridoio e cabina di guida), 1 e 2 le carrozze. Si passa dall'uno
    /// all'altro camminando contro la porta d'intercomunicazione in fondo (vedi Game.RideTrain).
    /// </summary>
    public int RideCar = 1;
    public bool InLoco => RideCar == 0;
    public static int CarCount => Lengths.Length;

    /// <summary>Fin dove si cammina in lungo, nel vagone (locomotiva o carrozza).</summary>
    public static float EndOf(bool loco) => (loco ? LocoLength : CarLength) * 0.5f - 0.14f;

    /// <summary>Mezza larghezza della porta d'intercomunicazione, al centro delle pareti di fondo.</summary>
    public const float PassHalf = 0.2f;

    /// <summary>
    /// Nella locomotiva (locale, +Z verso il muso): dalla porta in coda un vestibolo, poi il corridoio a destra lungo
    /// l'armadio dei macchinari, la parete della cabina con la sua porta, il sedile del macchinista e il banco di guida
    /// sotto il parabrezza.
    /// </summary>
    public const float CabWall = 0.78f, DeskZ = 2.3f, CabDoorX0 = 0.2f, CabDoorX1 = 0.76f;
    public static readonly Vector2 DriverSeat = new(-0.4f, 1.85f);

    private static readonly (float X0, float Z0, float X1, float Z1)[] CabFurniture =
    [
        (-0.93f, -2.4f, 0.08f, CabWall),                  // armadio dei macchinari
        (-0.93f, CabWall - 0.04f, CabDoorX0, CabWall + 0.04f), // parete della cabina, a sinistra della porta
        (CabDoorX1, CabWall - 0.04f, 0.93f, CabWall + 0.04f),  // e a destra
        (-0.93f, DeskZ, 0.93f, 3.0f),                     // banco di guida
        (DriverSeat.X - 0.17f, DriverSeat.Y - 0.15f, DriverSeat.X + 0.17f, DriverSeat.Y + 0.15f), // sedile
    ];

    /// <summary>
    /// Nella locomotiva, il punto (locale) è dentro una parete alta fino al soffitto, l'armadio dei macchinari o la
    /// parete della cabina? Lì la camera non va: si ferma prima, tra quella e il personaggio.
    /// </summary>
    public static bool CameraBlocked(Vector2 p, bool loco)
    {
        if (!loco) return false;
        for (int i = 0; i < 3; i++)
        {
            var (x0, z0, x1, z1) = CabFurniture[i];
            if (p.X > x0 - 0.04f && p.X < x1 + 0.04f && p.Y > z0 - 0.04f && p.Y < z1 + 0.04f) return true;
        }
        return false;
    }

    /// <summary>Un cerchio di raggio <paramref name="r"/> (locale) sta sul pavimento libero della carrozza?</summary>
    public static bool FreeInside(Vector2 p, float r, bool loco = false)
    {
        if (MathF.Abs(p.X) > WalkX - r + 0.07f || MathF.Abs(p.Y) > EndOf(loco) - r + 0.1f) return false;
        foreach (var (x0, z0, x1, z1) in loco ? CabFurniture : Furniture)
        {
            float cx = Math.Clamp(p.X, x0, x1), cz = Math.Clamp(p.Y, z0, z1);
            if ((p.X - cx) * (p.X - cx) + (p.Y - cz) * (p.Y - cz) < r * r) return false;
        }
        return true;
    }

    /// <summary>Trasformazione della prima carrozza (locale → mondo): +Z verso la marcia, y = 0 sul ferro.</summary>
    public Matrix4x4 RideMatrix
    {
        get
        {
            var (c, d, len, _, s) = Cars(Ride).ElementAt(RideCar);
            return CarMatrix(c, d, len, s);
        }
    }

    /// <summary>
    /// Per la visuale da fuori: il centro del treno su cui si viaggia (a metà convoglio, all'altezza del tetto), la
    /// direzione di marcia lì e la velocità.
    /// </summary>
    public (Vector3 Center, Vector2 Dir, float Speed) RideView
    {
        get
        {
            var t = Ride;
            float mid = _rail.Wrap(t.Head - TrainLength * 0.5f);
            Vector2 c = _rail.At(mid), d = _rail.Tangent(mid);
            return (new Vector3(c.X, _rail.TrackY(mid, c) + 1.2f, c.Y), d, t.Speed);
        }
    }

    /// <summary>
    /// Fari del treno su cui si viaggia: li accende e spegne il giocatore (tasto F, come in auto) finché è a bordo
    /// (<see cref="Aboard"/>). Gli altri treni li accendono da soli quando fa buio.
    /// </summary>
    public bool Headlights;
    /// <summary>Il giocatore è a bordo del treno <c>_ride</c> (lo dice il gioco a ogni fotogramma).</summary>
    public bool Aboard;

    /// <summary>I due fari del muso del treno su cui si viaggia (mondo): posizione e direzione del fascio.</summary>
    public (Vector3 PosL, Vector3 PosR, Vector3 DirL, Vector3 DirR) RideHeadlights
    {
        get
        {
            var (c, d, len, _, s) = Cars(Ride).First();
            var m = CarMatrix(c, d, len, s);
            Vector3 P(float side) => Vector3.Transform(new Vector3(side * 0.58f, 1.05f, LocoLength * 0.5f + 0.05f), m);
            Vector3 D(float side) => Vector3.Normalize(Vector3.TransformNormal(Vector3.Normalize(new Vector3(side * 0.05f, -0.09f, 1f)), m));
            return (P(-1f), P(1f), D(-1f), D(1f));
        }
    }

    /// <summary>Lato della banchina rispetto alla carrozza (+1 destra della marcia), se il treno è fermo.</summary>
    public float PlatformSide => StoppedAt?.Side ?? 1f;

    /// <summary>Dove sta chi viaggia: in mezzo alla prima carrozza, e la direzione di marcia (yaw).</summary>
    public (Vector3 Pos, float Yaw) Seat
    {
        get
        {
            var (c, d, _, _, s) = Cars(Ride).ElementAt(RideCar);
            return (new Vector3(c.X, _rail.TrackY(s, c) + 0.6f, c.Y), MathF.Atan2(d.X, d.Y));
        }
    }

    /// <summary>
    /// Dove si scende, se il treno è fermo in stazione: sulla banchina accanto alla prima carrozza, con lo sguardo
    /// rivolto fuori dai binari.
    /// </summary>
    public bool AlightPoint(out Vector3 spot, out float yaw)
    {
        spot = default;
        yaw = 0f;
        if (StoppedAt is not { } st) return false;
        var (c, d, _, _, _) = Cars(Ride).ElementAt(RideCar);
        Vector2 out2 = new Vector2(-d.Y, d.X) * st.Side;
        Vector2 at = c + out2 * (HalfWidth + 0.9f);
        spot = new Vector3(at.X, Terrain.Height(at.X, at.Y) + Railway.PlatformHeight, at.Y);
        yaw = MathF.Atan2(out2.X, out2.Y);
        return true;
    }
    private readonly float[] _armAngle; // per passaggio a livello: 0 = abbassata, 1 = alzata
    private readonly bool[] _closed;
    private float _time;

    // Sbarre abbattibili: prese con l'auto abbastanza forte si spezzano e volano via (come i pali). Tornano buone
    // dopo un po', ma solo quando il giocatore si è allontanato (non ricompaiono sotto gli occhi).
    private const float ArmBreakSpeed = 2f;   // u/s: sotto, l'auto si ferma contro la sbarra
    private const float ArmRegrow = 25f;      // s prima che una sbarra rotta torni
    private const float ArmRegrowAway = 45f;  // e il giocatore dev'essere almeno a questa distanza
    private const float ArmFlyTime = 1.3f;
    private readonly float[] _brokenAt;       // per sbarra (passaggio × 2): quando si è rotta, NaN se intera
    private readonly float[] _forceClosed;    // test: passaggio chiuso fino a questo istante
    private readonly List<(Vector3 Pos, Vector3 Vel, float Yaw, float Len, Vector3 Axis, float Spin, float Age)> _flyingArms = new();

    private static readonly float[] Lengths = [LocoLength, CarLength, CarLength];
    private static float TrainLength => LocoLength + 2f * (CarLength + Gap);

    public Trains(GL gl, Railway rail)
    {
        _rail = rail;
        _armAngle = Enumerable.Repeat(1f, rail.Crossings.Count).ToArray();
        _closed = new bool[rail.Crossings.Count];
        _brokenAt = Enumerable.Repeat(float.NaN, rail.Crossings.Count * 2).ToArray();
        _forceClosed = new float[rail.Crossings.Count];
        (_loco, _locoGlow) = BuildLoco(gl);
        (_car, _carGlow) = BuildCarriage(gl);
        (_interior, _interiorGlow) = BuildInterior(gl);
        (_cab, _cabGlow) = BuildCabInterior(gl);
        _post = BuildPost(gl);
        _arm = BuildArm(gl);
        var lb = new MeshBuilder();
        lb.AddBox(Vector3.Zero, new Vector3(0.13f, 0.13f, 0.05f), new Vector3(1f, 0.15f, 0.1f));
        _lamp = lb.Build(gl);
        _maxSpeed = rail.TrainSpeed;
        // Si parte fermi in stazione (con tutto il tempo per salire), i treni sparsi lungo la linea
        int count = rail.Stations.Count == 0 ? 1 : Math.Clamp(rail.TrainCount, 1, Math.Max(1, rail.Stations.Count / 2));
        for (int k = 0; k < count; k++)
        {
            var t = new Consist();
            if (rail.Stations.Count > 0)
            {
                int at = k * rail.Stations.Count / count;
                t.Head = rail.Wrap(rail.Stations[at].S + TrainLength * 0.5f);
                t.At = at;
                t.Dwell = Dwell;
                t.NextStop = (at + 1) % rail.Stations.Count;
            }
            _consists.Add(t);
        }
        Current = this;
    }

    // ------------------------------------------------------------------ movimento

    // ------------------------------------------------------------------ alla guida

    /// <summary>Il giocatore guida il treno su cui viaggia (seduto al posto del macchinista).</summary>
    public bool Driving { get; private set; }

    /// <summary>Comando del macchinista: +1 accelera, -1 frena, 0 il treno va per inerzia (rallenta appena).</summary>
    public float DriveInput;

    private const float DriveAccel = 1.5f, DriveBrake = 2.8f, Coast = 0.06f;
    /// <summary>Alla guida si può andare un po' più forte del servizio normale.</summary>
    public float MaxDriveSpeed => _maxSpeed * 1.4f;
    /// <summary>Entro questa distanza dal punto di fermata, fermi, le porte si aprono.</summary>
    private const float DoorWindow = 4f;

    /// <summary>Retromarcia: piano (circa 25 km/h al massimo) e con un'accelerazione dolce.</summary>
    private const float ReverseAccel = 0.8f;
    public const float MaxReverseSpeed = 3.5f;
    /// <summary>Secondi in cui i due treni restano fermi dopo uno scontro frontale.</summary>
    private const float StuckTime = 6f;
    /// <summary>Spinto oltre la sua velocità di servizio, un treno torna a quella piano (unità/s²).</summary>
    private const float ShoveDecay = 1.1f;

    /// <summary>
    /// Il treno preso viene spinto: va alla velocità <paramref name="speed"/> (anche all'indietro, se lo si spinge
    /// in retromarcia), lasciando la stazione se era fermo lì; poi torna da solo alla sua velocità normale.
    /// </summary>
    private static void Shove(Consist t, float speed)
    {
        t.Speed = speed;
        t.Shoved = true;
        EndDwell(t);
    }

    /// <summary>Un treno fermo in stazione che viene urtato riparte: porte chiuse, la sosta è finita.</summary>
    private static void EndDwell(Consist t)
    {
        if (t.Dwell <= 0f) return;
        t.Dwell = 0f;
        t.At = -1;
    }

    private (Vector2 At, Vector2 Dir, float Strength)? _crash;

    /// <summary>
    /// Il treno guidato ha appena preso quello davanti: dove (punto del binario, direzione di marcia) e quanto forte
    /// (velocità di avvicinamento). Lo si legge una volta: per scintille, botta e scossone.
    /// </summary>
    public bool TakeCrash(out Vector2 at, out Vector2 dir, out float strength)
    {
        (at, dir, strength) = _crash ?? default;
        bool any = _crash != null;
        _crash = null;
        return any;
    }

    /// <summary>Test: il treno davanti a quello su cui si viaggia si mette fermo <paramref name="dist"/> unità avanti.</summary>
    public void PlaceAheadForTest(float dist, float wait)
    {
        if (_consists.Count < 2) return;
        var ahead = _consists[(_ride + 1) % _consists.Count];
        ahead.Head = _rail.Wrap(Ride.Head + dist + TrainLength);
        ahead.Speed = 0f;
        ahead.At = -1;
        ahead.Dwell = wait;
    }

    /// <summary>Test: il treno dietro a quello su cui si viaggia arriva lanciato, col muso a <paramref name="dist"/> unità dalla coda.</summary>
    public void PlaceBehindForTest(float dist)
    {
        if (_consists.Count < 2) return;
        var behind = _consists[(_ride + _consists.Count - 1) % _consists.Count];
        behind.Head = _rail.Wrap(Ride.Head - TrainLength - dist);
        behind.Speed = _maxSpeed;
        behind.At = -1;
        behind.Dwell = 0f;
    }

    /// <summary>Il treno su cui si viaggia è bloccato dopo uno schianto (secondi che mancano, 0 se no).</summary>
    public float RideStuck => _consists.Count > 0 ? MathF.Max(Ride.Stuck, 0f) : 0f;

    /// <summary>Velocità del treno su cui si viaggia (unità al secondo).</summary>
    public float RideSpeed => _consists.Count > 0 ? Ride.Speed : 0f;

    /// <summary>Ci si mette ai comandi: da qui il treno lo muove <see cref="DriveInput"/>.</summary>
    public void TakeControl()
    {
        if (_consists.Count == 0) return;
        Driving = true;
        DriveInput = 0f;
    }

    /// <summary>
    /// Ci si alza dal posto del macchinista: il treno torna a fare servizio da solo verso la prossima stazione (se è
    /// fermo in stazione con le porte aperte, riparte dopo la solita sosta).
    /// </summary>
    public void ReleaseControl()
    {
        if (!Driving) return;
        Driving = false;
        DriveInput = 0f;
        var t = Ride;
        if (t.At >= 0) t.Dwell = Dwell;
        else t.Dwell = 0f;
        t.NextStop = NextStationAhead(t.Head, t.At >= 0 ? 1f : 0.5f);
    }

    /// <summary>La prima stazione davanti al muso (il suo punto di fermata più avanti di <paramref name="margin"/>).</summary>
    private int NextStationAhead(float head, float margin)
    {
        int best = 0;
        float bestD = float.MaxValue;
        for (int i = 0; i < _rail.Stations.Count; i++)
        {
            float d = _rail.Ahead(head, _rail.Wrap(_rail.Stations[i].S + TrainLength * 0.5f));
            if (d < margin) d += _rail.Length;
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    /// <summary>
    /// Il treno guidato dal giocatore: accelera, frena o va per inerzia, senza superare la velocità massima; fermo,
    /// tenendo il freno va in retromarcia (piano), come un'auto. Non lo ferma nessuno: le stazioni no, e il treno
    /// davanti (o, in retromarcia, quello dietro) si tampona e lo si spinge via; ci si ferma solo in uno scontro
    /// frontale. Fermo accanto a una banchina, le porte si aprono e restano aperte finché non si riparte.
    /// </summary>
    private void DriveConsist(int k, float dt)
    {
        var t = _consists[k];
        float v = t.Speed;
        if (t.Stuck > 0f)
        {
            // Dopo lo scontro frontale si resta bloccati un po', qualunque comando si dia
            t.Stuck -= dt;
            v = 0f;
        }
        else if (DriveInput > 0.1f)
            v += (v < -0.05f ? DriveBrake : DriveAccel) * DriveInput * dt;         // avanti (o frena la retromarcia)
        else if (DriveInput < -0.1f)
            v -= (v > 0.05f ? DriveBrake : ReverseAccel) * -DriveInput * dt;       // frena (fermi: retromarcia)
        else
            v = v > 0f ? MathF.Max(0f, v - Coast * dt) : MathF.Min(0f, v + Coast * dt);
        v = Math.Clamp(v, -MaxReverseSpeed, MaxDriveSpeed);

        if (_consists.Count > 1)
        {
            // Avanti: si tampona il treno davanti. Gli si imprime una spinta (prende la nostra velocità e un po' di
            // più, poi torna piano alla sua) e si prosegue appena più lenti: nessuno si ferma
            var ahead = _consists[(k + 1) % _consists.Count];
            float gap = _rail.Ahead(t.Head, _rail.Wrap(ahead.Head - TrainLength));
            if (v > 0f && gap < v * dt + 0.3f)
            {
                float closing = v - ahead.Speed;
                if (closing > 0.05f)
                {
                    Shove(ahead, ahead.Speed + closing * 1.15f);
                    v -= closing * 0.35f;
                    if (closing > 0.6f) _crash = (_rail.At(t.Head), _rail.Tangent(t.Head), closing * 0.6f);
                }
                float touch = _rail.Ahead(_rail.Wrap(t.Head + v * dt), _rail.Wrap(ahead.Head - TrainLength));
                if (touch < 0.3f || touch > _rail.Length - 1f)
                    ahead.Head = _rail.Wrap(t.Head + v * dt + 0.3f + TrainLength);
            }

            // Indietro: la nostra coda contro il muso del treno dietro. Se quello viene avanti è uno scontro frontale
            // (botta forte, entrambi fermi e bloccati); se è fermo o quasi, lo si spinge indietro e si prosegue
            var behind = _consists[(k + _consists.Count - 1) % _consists.Count];
            float back = _rail.Ahead(behind.Head, _rail.Wrap(t.Head - TrainLength));
            if (back < (MathF.Max(-v, 0f) + MathF.Max(behind.Speed, 0f)) * dt + 0.3f)
            {
                float closing = behind.Speed - v;
                if (v >= -0.05f)
                {
                    // Fermi o in avanti, è il treno dietro a tamponare noi: la spinta la prendiamo noi, lui prosegue
                    if (closing > 0.05f)
                    {
                        v += closing * 1.15f;
                        behind.Speed -= closing * 0.35f;
                        behind.Shoved = true;
                        if (closing > 0.6f) _crash = (_rail.At(_rail.Wrap(t.Head - TrainLength)), _rail.Tangent(t.Head), closing * 0.6f);
                    }
                }
                else if (behind.Speed > 0.3f && closing > 0.05f)
                {
                    v = 0f;
                    behind.Speed = 0f;
                    t.Stuck = behind.Stuck = StuckTime;
                    EndDwell(behind);
                    _crash = (_rail.At(_rail.Wrap(t.Head - TrainLength)), -_rail.Tangent(t.Head), closing);
                }
                else if (closing > 0.05f)
                {
                    Shove(behind, behind.Speed - closing * 1.15f);
                    v += closing * 0.35f;
                    if (closing > 0.6f) _crash = (_rail.At(_rail.Wrap(t.Head - TrainLength)), -_rail.Tangent(t.Head), closing * 0.6f);
                }
                float touch = _rail.Ahead(behind.Head, _rail.Wrap(t.Head + v * dt - TrainLength));
                if (touch < 0.3f || touch > _rail.Length - 1f)
                    behind.Head = _rail.Wrap(t.Head + v * dt - TrainLength - 0.3f);
            }
        }
        t.Speed = v;
        t.Head = _rail.Wrap(t.Head + v * dt);

        // Porte: fermi (senza comandi) accanto a una banchina si aprono, ripartendo in un senso o nell'altro si chiudono
        if (MathF.Abs(v) < 0.05f && MathF.Abs(DriveInput) <= 0.1f)
        {
            if (t.At < 0)
                for (int i = 0; i < _rail.Stations.Count; i++)
                {
                    float stop = _rail.Wrap(_rail.Stations[i].S + TrainLength * 0.5f);
                    if (MathF.Min(_rail.Ahead(t.Head, stop), _rail.Ahead(stop, t.Head)) < DoorWindow)
                    {
                        t.At = i;
                        t.Dwell = float.MaxValue;
                        break;
                    }
                }
        }
        else if (t.At >= 0)
        {
            t.At = -1;
            t.Dwell = 0f;
        }
        t.NextStop = NextStationAhead(t.Head, 0.5f);
    }

    public void Update(float dt, Vector2 focus)
    {
        _time += dt;
        if (!_rail.Exists) return;

        for (int k = 0; k < _consists.Count; k++)
        {
            var t = _consists[k];
            if (Driving && k == _ride)
            {
                DriveConsist(k, dt);
                continue;
            }
            if (t.Stuck > 0f)
            {
                // Preso dal treno guidato dal giocatore: resta fermo un po' prima di ripartire
                t.Stuck -= dt;
                t.Speed = 0f;
                continue;
            }
            if (t.Dwell > 0f)
            {
                t.Dwell -= dt;
                if (t.Dwell <= 0f) t.At = -1; // si riparte
                continue;
            }
            // Frenata dolce fino alla prossima stazione: il treno si ferma con la sua metà davanti alla banchina
            float allowed = _maxSpeed;
            if (_rail.Stations.Count > 0)
            {
                var st = _rail.Stations[t.NextStop];
                float stop = _rail.Wrap(st.S + TrainLength * 0.5f);
                float d = _rail.Ahead(t.Head, stop);
                if (d < 0.08f && t.Speed < 0.6f)
                {
                    t.Speed = 0f;
                    t.Dwell = Dwell;
                    t.At = t.NextStop;
                    t.NextStop = (t.NextStop + 1) % _rail.Stations.Count;
                    continue;
                }
                allowed = MathF.Min(allowed, MathF.Sqrt(2f * Decel * MathF.Max(d - 0.05f, 0f)) + 0.3f);
            }
            // Mai addosso al treno davanti: si rallenta per tenere la distanza (stesso verso, stesso binario)
            if (_consists.Count > 1)
            {
                var ahead = _consists[(k + 1) % _consists.Count];
                float gap = _rail.Ahead(t.Head, _rail.Wrap(ahead.Head - TrainLength)) - Headway;
                allowed = MathF.Min(allowed, MathF.Sqrt(2f * Decel * MathF.Max(gap, 0f)));
            }
            // Più veloce del consentito: se è la spinta di un tamponamento e la strada è libera torna piano alla sua
            // velocità; se deve fermarsi (stazione, treno davanti) frena deciso. Spinto all'indietro riparte in avanti
            float target = MathF.Min(t.Speed + Accel * dt, allowed);
            float brake = t.Shoved && allowed >= _maxSpeed - 0.01f ? ShoveDecay : DriveBrake;
            t.Speed = target >= t.Speed ? target : MathF.Max(target, t.Speed - brake * dt);
            if (t.Shoved && t.Speed <= allowed + 0.01f && t.Speed >= 0f) t.Shoved = false;
            t.Head = _rail.Wrap(t.Head + t.Speed * dt);
        }

        // Passaggi a livello: chiusi se un treno arriva o li sta ancora occupando
        for (int i = 0; i < _rail.Crossings.Count; i++)
        {
            float s = _rail.Crossings[i].S;
            _closed[i] = _time < _forceClosed[i];
            foreach (var t in _consists)
                if (_rail.Ahead(t.Head, s) < WarnAhead + t.Speed * 2f || _rail.Ahead(s, t.Head) < TrainLength + 4f
                    || (t.Speed < -0.05f && _rail.Ahead(s, t.Head) < TrainLength + WarnAhead * 0.5f - t.Speed * 2f)) // (in retromarcia: la coda)
                    _closed[i] = true;
            _armAngle[i] = MathF.Max(0f, MathF.Min(1f, _armAngle[i] + (_closed[i] ? -1f : 1f) * ArmSpeed * dt / 1.4f));
            // Sbarre rotte: tornano dopo un po', quando il giocatore è lontano
            for (int k = 0; k < 2; k++)
                if (!float.IsNaN(_brokenAt[i * 2 + k]) && _time - _brokenAt[i * 2 + k] > ArmRegrow
                    && Vector2.Distance(focus, _rail.Crossings[i].Point) > ArmRegrowAway)
                    _brokenAt[i * 2 + k] = float.NaN;
        }

        // Pezzi di sbarra in volo: cadono ruotando, poi spariscono (restano le schegge)
        for (int i = _flyingArms.Count - 1; i >= 0; i--)
        {
            var f = _flyingArms[i];
            f.Age += dt;
            if (f.Age > ArmFlyTime) { _flyingArms.RemoveAt(i); continue; }
            f.Vel.Y -= 9.8f * dt;
            f.Pos += f.Vel * dt;
            float ground = Terrain.Height(f.Pos.X, f.Pos.Z) + 0.05f;
            if (f.Pos.Y < ground) { f.Pos.Y = ground; f.Vel *= 0.4f; f.Vel.Y = MathF.Abs(f.Vel.Y) * 0.3f; f.Spin *= 0.5f; }
            _flyingArms[i] = f;
        }
    }

    /// <summary>
    /// L'auto (cerchio in <paramref name="p"/>, raggio <paramref name="r"/>, che va a <paramref name="velocity"/>)
    /// prende una sbarra abbassata: se va abbastanza forte la spezza e la sbarra vola via. Vero se ne ha rotta una.
    /// </summary>
    public bool BreakArms(Vector2 p, float r, Vector2 velocity, out Vector3 at)
    {
        at = default;
        if (!_rail.Exists || velocity.Length() < ArmBreakSpeed) return false;
        for (int i = 0; i < _rail.Crossings.Count; i++)
        {
            if (_armAngle[i] > 0.35f) continue;
            var c = _rail.Crossings[i];
            if (Vector2.DistanceSquared(p, c.Point) > 225f) continue;
            int k = 0;
            foreach (var (pivot, dir, len) in Arms(c))
            {
                int id = i * 2 + k++;
                if (!float.IsNaN(_brokenAt[id])) continue;
                float t = Math.Clamp(Vector2.Dot(p - pivot, dir), 0f, len);
                Vector2 hit = pivot + dir * t;
                if (Vector2.Distance(p, hit) >= r + 0.2f) continue;
                _brokenAt[id] = _time;
                float y = Terrain.Height(pivot.X, pivot.Y) + Zone.PathRaise + Terrain.WalkRaise + 0.85f;
                at = new Vector3(hit.X, y, hit.Y);
                // Il pezzo vola nel senso dell'auto, un po' in alto, ruotando su se stesso
                float speed = velocity.Length();
                Vector2 d = velocity / speed;
                Vector2 mid = pivot + dir * (0.3f + (len - 0.3f) * 0.5f); // il pezzo staccato (resta il moncone)
                var pos = new Vector3(mid.X, y, mid.Y);
                var vel = new Vector3(d.X * speed * 0.8f, 2.5f + speed * 0.2f, d.Y * speed * 0.8f);
                var axis = Vector3.Normalize(new Vector3(d.Y, 0.4f, -d.X));
                _flyingArms.Add((pos, vel, MathF.Atan2(-dir.Y, dir.X), len, axis, 6f + speed, 0f));
                return true;
            }
        }
        return false;
    }

    /// <summary>Per le mappe: dove sta ogni treno (metà del convoglio) e la direzione in cui va.</summary>
    public IEnumerable<(Vector2 Pos, Vector2 Dir)> MapMarkers()
    {
        if (!_rail.Exists) yield break;
        float half = (LocoLength + 2f * (CarLength + Gap)) * 0.5f;
        foreach (var t in _consists)
        {
            Vector2 a = _rail.At(t.Head - half), b = _rail.At(t.Head - half + 2f);
            Vector2 d = b - a;
            yield return (a, d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : new Vector2(0, 1));
        }
    }

    /// <summary>Test: col treno lanciato, il punto del binario <paramref name="dist"/> unità davanti al muso e la direzione.</summary>
    public Vector2? AheadOfNose(float dist, out Vector2 dir)
    {
        dir = Vector2.Zero;
        var t = _consists[0];
        if (!_rail.Exists || t.Speed < _maxSpeed - 0.5f) return null;
        Vector2 a = _rail.At(t.Head + dist), b = _rail.At(t.Head + dist + 1f);
        dir = Vector2.Normalize(b - a);
        return a;
    }

    /// <summary>Test: il passaggio a livello più vicino si chiude (come col treno in arrivo) per tot secondi.</summary>
    public Vector2? CloseNearest(Vector2 near, float seconds, out Vector2 roadDir)
    {
        roadDir = default;
        if (_rail.Crossings.Count == 0) return null;
        int i = Enumerable.Range(0, _rail.Crossings.Count).MinBy(j => Vector2.DistanceSquared(_rail.Crossings[j].Point, near));
        _forceClosed[i] = _time + seconds;
        roadDir = _rail.Crossings[i].RoadDir;
        return _rail.Crossings[i].Point;
    }

    /// <summary>Posa di ogni vagone del treno: centro (sul piano), direzione, lunghezza e distanza lungo l'anello del centro.</summary>
    private IEnumerable<(Vector2 Center, Vector2 Dir, float Length, bool Loco, float S)> Cars(Consist t)
    {
        float s = t.Head;
        for (int i = 0; i < Lengths.Length; i++)
        {
            float len = Lengths[i];
            Vector2 front = _rail.At(s), back = _rail.At(s - len);
            Vector2 dir = front - back;
            dir = dir.LengthSquared() > 1e-6f ? Vector2.Normalize(dir) : Vector2.UnitX;
            yield return ((front + back) * 0.5f, dir, len, i == 0, _rail.Wrap(s - len * 0.5f));
            s -= len + Gap;
        }
    }

    /// <summary>I vagoni di tutti i treni che stanno a terra (quelli sulla sopraelevata non toccano chi passa sotto).</summary>
    private IEnumerable<(Vector2 Center, Vector2 Dir, float Length, bool Loco, float S)> GroundCars()
    {
        foreach (var t in _consists)
            foreach (var car in Cars(t))
                if (_rail.Lift(car.S) < 1.2f) yield return car;
    }

    /// <summary>Locale → mondo per un vagone: sul ferro, inclinato come il binario (sulle rampe della sopraelevata).</summary>
    private Matrix4x4 CarMatrix(Vector2 c, Vector2 d, float len, float s)
    {
        float y = _rail.TrackY(s, c);
        float pitch = 0f;
        if (_rail.HasViaduct)
        {
            Vector2 f = _rail.At(s + len * 0.5f), b = _rail.At(s - len * 0.5f);
            pitch = MathF.Atan2(_rail.TrackY(s + len * 0.5f, f) - _rail.TrackY(s - len * 0.5f, b), len);
        }
        return Matrix4x4.CreateRotationX(-pitch) * Matrix4x4.CreateRotationY(MathF.Atan2(d.X, d.Y)) * Matrix4x4.CreateTranslation(c.X, y, c.Y);
    }

    // ------------------------------------------------------------------ ostacoli

    /// <summary>
    /// Un cerchio nel punto tocca il treno o una sbarra abbassata? Con <paramref name="signal"/> conta anche la sbarra
    /// rotta (per il traffico, che al passaggio chiuso si ferma comunque).
    /// </summary>
    public bool Blocks(Vector2 p, float r, bool signal = false)
    {
        if (!_rail.Exists) return false;
        foreach (var (c, d, len, _, _) in GroundCars())
        {
            Vector2 rel = p - c;
            if (rel.LengthSquared() > (len * 0.5f + 2f) * (len * 0.5f + 2f)) continue;
            float along = Vector2.Dot(rel, d), across = Vector2.Dot(rel, new Vector2(-d.Y, d.X));
            float ex = MathF.Abs(along) - len * 0.5f, ez = MathF.Abs(across) - HalfWidth;
            float ox = MathF.Max(ex, 0f), oz = MathF.Max(ez, 0f);
            if (ox * ox + oz * oz < r * r) return true;
        }
        for (int i = 0; i < _rail.Crossings.Count; i++)
        {
            if (_armAngle[i] > 0.35f) continue; // alzata (o quasi): si passa
            var c = _rail.Crossings[i];
            if (Vector2.DistanceSquared(p, c.Point) > 225f) continue;
            int k = 0;
            foreach (var (pivot, dir, len) in Arms(c))
            {
                if (!signal && !float.IsNaN(_brokenAt[i * 2 + k++])) continue; // rotta: si passa
                Vector2 rel = p - pivot;
                float t = Math.Clamp(Vector2.Dot(rel, dir), 0f, len);
                if (Vector2.Distance(p, pivot + dir * t) < r + 0.12f) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Il muso della locomotiva in corsa prende il veicolo <paramref name="box"/> (che va a <paramref name="carVel"/>)?
    /// Se sì: direzione e velocità del treno, il punto dell'auto colpito (la media della parte che sta davanti al muso:
    /// un'auto messa di traverso al centro del binario è presa in pieno, una che sporge appena è presa di spigolo) e
    /// il lato verso cui va sbalzata (quello dove sta il suo centro).
    /// </summary>
    public bool Strike(in Roads.Characters.VehicleBox box, Vector2 carVel, out Vector2 dir, out float speed, out Vector2 at, out Vector2 away)
    {
        dir = away = at = Vector2.Zero;
        speed = 0f;
        if (!_rail.Exists) return false;
        foreach (var t in _consists)
            if (t.Speed >= StrikeMinSpeed && Strike(t, box, carVel, out dir, out at, out away))
            {
                speed = t.Speed;
                return true;
            }
        return false;
    }

    private bool Strike(Consist t, in Roads.Characters.VehicleBox box, Vector2 carVel, out Vector2 dir, out Vector2 at, out Vector2 away)
    {
        dir = away = at = Vector2.Zero;
        var (c, d, len, _, s) = Cars(t).First();
        if (_rail.Lift(s) >= 1.2f) return false; // sulla sopraelevata: sotto non si tocca niente
        if (t.Speed - Vector2.Dot(carVel, d) < 1f) return false; // l'auto scappa davanti al treno: non la raggiunge
        Vector2 nose = c + d * (len * 0.5f), side = new(-d.Y, d.X);
        Vector2 sum = Vector2.Zero;
        int inside = 0;
        for (int i = 0; i <= 4; i++)
            for (int j = 0; j <= 2; j++)
            {
                Vector2 p = box.C + box.F * (box.L * (i / 2f - 1f)) + box.R * (box.W * (j - 1f));
                Vector2 rel = p - nose;
                float along = Vector2.Dot(rel, d), across = Vector2.Dot(rel, side);
                if (along > StrikeAhead || along < -StrikeDepth || MathF.Abs(across) > HalfWidth) continue;
                sum += p;
                inside++;
            }
        if (inside == 0) return false;
        at = sum / inside;
        float sideOf = Vector2.Dot(box.C - nose, side);
        if (MathF.Abs(sideOf) < 0.05f) sideOf = Vector2.Dot(box.F, side); // centrata: esce dalla parte del muso
        away = side * (sideOf >= 0f ? 1f : -1f);
        dir = d;
        return true;
    }

    private const float StrikeMinSpeed = 1f;   // u/s: sotto, il treno (quasi fermo) sposta solo di lato
    private const float StrikeDepth = 1.6f;    // quanto dietro il muso si cerca l'auto (in un passo il treno avanza poco)
    private const float StrikeAhead = 0.6f;    // e quanto davanti: lo scostamento di PushOut scatta già prima del contatto

    /// <summary>Se il treno è finito addosso a qualcosa (raggio <paramref name="r"/>), lo spinge fuori di fianco.</summary>
    public bool PushOut(ref Vector3 pos, float r)
    {
        bool moved = false;
        foreach (var (c, d, len, _, _) in GroundCars())
        {
            var p = new Vector2(pos.X, pos.Z);
            Vector2 side = new(-d.Y, d.X), rel = p - c;
            float along = Vector2.Dot(rel, d), across = Vector2.Dot(rel, side);
            if (MathF.Abs(along) > len * 0.5f + r || MathF.Abs(across) > HalfWidth + r) continue;
            float sign = across >= 0f ? 1f : -1f;
            Vector2 target = c + d * along + side * sign * (HalfWidth + r + 0.05f);
            pos.X = target.X;
            pos.Z = target.Y;
            moved = true;
        }
        return moved;
    }

    /// <summary>Le due sbarre di un passaggio a livello: perno (sul bordo destro per chi arriva), direzione e lunghezza.</summary>
    private static IEnumerable<(Vector2 Pivot, Vector2 Dir, float Length)> Arms(RailCrossing c)
    {
        foreach (float side in new[] { 1f, -1f })
        {
            // Chi arriva da questo lato viaggia verso il binario: -side * RoadDir
            Vector2 travel = -side * c.RoadDir, right = new(-travel.Y, travel.X);
            Vector2 pivot = c.Point + c.RoadDir * side * c.Setback + right * (c.RoadHalfWidth + 0.45f);
            yield return (pivot, -right, c.RoadHalfWidth * 2f + 0.25f);
        }
    }

    // ------------------------------------------------------------------ disegno

    public void Collect(List<DrawItem> items, float night, Func<Vector2, bool> visible)
    {
        if (!_rail.Exists) return;
        for (int k = 0; k < _consists.Count; k++)
        {
        int index = 0;
        foreach (var (c, d, len, loco, s) in Cars(_consists[k]))
        {
            bool inside = Inside && k == _ride && index == RideCar;
            index++;
            if (!visible(c) && !inside) continue;
            var m = CarMatrix(c, d, len, s);
            var area = new Vector4(c.X - len, c.Y - len, c.X + len, c.Y + len);
            if (inside)
            {
                // Vista da dentro: interno con i finestrini aperti (le pareti esterne coprirebbero tutto)
                items.Add(new DrawItem(loco ? _cab : _interior, m));
                items.Add(new DrawItem(loco ? _cabGlow : _interiorGlow, m, 0.35f + 0.9f * night, CastShadow: false));
                continue;
            }
            items.Add(new DrawItem(loco ? _loco : _car, m, Area: area));
            // Fanali della locomotiva: quelli del treno su cui si viaggia li comanda il giocatore, gli altri si accendono col buio
            float glowLevel = loco && Aboard && k == _ride ? (Headlights ? 0.6f + 1.2f * night : 0.05f) : 0.2f + 1.0f * night;
            items.Add(new DrawItem(loco ? _locoGlow : _carGlow, m, glowLevel, CastShadow: false, Area: area));
        }
        }

        bool blink = (_time * 2.2f) % 1f < 0.5f;
        for (int i = 0; i < _rail.Crossings.Count; i++)
        {
            var c = _rail.Crossings[i];
            if (!visible(c.Point)) continue;
            int k = 0;
            foreach (var (pivot, dir, len) in Arms(c))
            {
                float y = Terrain.Height(pivot.X, pivot.Y) + Zone.PathRaise + Terrain.WalkRaise;
                // Il lato dipinto del palo (-Z) guarda chi arriva: +Z locale va verso il binario
                Vector2 face = c.RoadDir * (k == 0 ? -1f : 1f);
                var post = Matrix4x4.CreateRotationY(MathF.Atan2(face.X, face.Y)) * Matrix4x4.CreateTranslation(pivot.X, y, pivot.Y);
                items.Add(new DrawItem(_post, post));
                // Luci rosse alternate, accese solo a sbarre in movimento o abbassate
                if (_closed[i] || _armAngle[i] < 0.99f)
                    foreach (float lx in new[] { -0.13f, 0.13f })
                    {
                        bool on = (lx < 0f) == blink;
                        if (!on) continue;
                        items.Add(new DrawItem(_lamp, Matrix4x4.CreateTranslation(lx, 1.12f, -0.05f) * post, 1.6f, CastShadow: false));
                    }
                // Sbarra: ruota attorno al perno, da verticale (alzata) a orizzontale attraverso la strada
                float lift = _armAngle[i] * 1.45f;
                float yawArm = MathF.Atan2(-dir.Y, dir.X);
                // (rotta: ne resta un moncone attaccato al palo)
                bool broken = !float.IsNaN(_brokenAt[i * 2 + k]);
                var arm = Matrix4x4.CreateScale(broken ? 0.3f : len, 1f, 1f) * Matrix4x4.CreateRotationZ(lift) * Matrix4x4.CreateRotationY(yawArm)
                          * Matrix4x4.CreateTranslation(pivot.X, y + 0.85f, pivot.Y);
                items.Add(new DrawItem(_arm, arm));
                k++;
            }
        }
        // Pezzi di sbarra in volo (la posizione è il centro del pezzo)
        foreach (var f in _flyingArms)
        {
            var m = Matrix4x4.CreateScale(f.Len - 0.3f, 1f, 1f) * Matrix4x4.CreateTranslation(-(f.Len - 0.3f) * 0.5f, 0f, 0f)
                    * Matrix4x4.CreateRotationY(f.Yaw) * Matrix4x4.CreateFromAxisAngle(f.Axis, f.Spin * f.Age)
                    * Matrix4x4.CreateTranslation(f.Pos);
            items.Add(new DrawItem(_arm, m));
        }
    }

    // ------------------------------------------------------------------ modelli (+Z = avanti, base sul ferro)

    private static readonly Vector3 Dark = new(0.16f, 0.16f, 0.18f);
    private static readonly Vector3 GlassC = new(0.25f, 0.33f, 0.42f);
    private static readonly Vector3 Lit = new(1f, 0.86f, 0.55f);

    private static void Bogies(MeshBuilder mb, float len)
    {
        mb.AddBox(new Vector3(0, 0.32f, 0), new Vector3(1.5f, 0.22f, len - 0.4f), Dark); // telaio
        foreach (float z in new[] { -len * 0.32f, len * 0.32f })
            foreach (float x in new[] { -0.62f, 0.62f })
                foreach (float dz in new[] { -0.45f, 0.45f })
                    mb.AddBox(new Vector3(x, 0.2f, z + dz), new Vector3(0.12f, 0.4f, 0.4f), Dark);
    }

    // Treno regionale moderno: cassa bianca, fascia color petrolio, finestrini a nastro, gonne sui carrelli
    private static readonly Vector3 BodyWhite = new(0.93f, 0.94f, 0.95f);
    private static readonly Vector3 Teal = new(0.06f, 0.50f, 0.56f);
    private static readonly Vector3 Skirt = new(0.30f, 0.32f, 0.35f);
    private static readonly Vector3 RoofGrey = new(0.62f, 0.65f, 0.68f);
    private static readonly Vector3 Ribbon = new(0.14f, 0.18f, 0.24f);

    /// <summary>Triangolo con la faccia rivolta verso <paramref name="outward"/>, qualunque sia l'ordine dei vertici.</summary>
    private static void Tri(MeshBuilder mb, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Vector3 color)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) (b, c) = (c, b);
        mb.AddTriangle(a, b, c, color);
    }

    /// <summary>
    /// Solido ottenuto estrudendo un profilo laterale convesso (punti (z, y), in giro) tra x = -w e x = +w:
    /// fianchi pieni e una faccia per ogni lato del profilo, colorata da <paramref name="faceColor"/>.
    /// </summary>
    private static void Extrude(MeshBuilder mb, Vector2[] profile, float w, Vector3 side, Func<int, Vector3> faceColor)
    {
        Vector2 mid = profile.Aggregate(Vector2.Zero, (acc, p) => acc + p) / profile.Length;
        for (int i = 1; i + 1 < profile.Length; i++)
            foreach (float sx in new[] { -1f, 1f })
                Tri(mb, new Vector3(sx * w, profile[0].Y, profile[0].X), new Vector3(sx * w, profile[i].Y, profile[i].X),
                    new Vector3(sx * w, profile[i + 1].Y, profile[i + 1].X), new Vector3(sx, 0, 0), side);
        for (int i = 0; i < profile.Length; i++)
        {
            Vector2 p = profile[i], q = profile[(i + 1) % profile.Length];
            Vector2 m = (p + q) * 0.5f - mid;
            var outward = new Vector3(0, m.Y, m.X);
            var a = new Vector3(-w, p.Y, p.X); var b = new Vector3(w, p.Y, p.X);
            var c = new Vector3(w, q.Y, q.X); var d = new Vector3(-w, q.Y, q.X);
            Tri(mb, a, b, c, outward, faceColor(i));
            Tri(mb, a, c, d, outward, faceColor(i));
        }
    }

    /// <summary>Gonne sotto la cassa (coprono quasi tutto il carrello) e mantice d'intercomunicazione sul davanti.</summary>
    private static void Underframe(MeshBuilder mb, float len, bool bellowsFront)
    {
        Bogies(mb, len);
        mb.AddBox(new Vector3(0, 0.46f, 0), new Vector3(1.9f, 0.26f, len - 0.5f), Skirt);
        if (bellowsFront) mb.AddBox(new Vector3(0, 1.45f, len * 0.5f + 0.15f), new Vector3(1.5f, 1.75f, 0.42f), Dark);
    }

    /// <summary>Pantografo a "Z" sul tetto, con gli isolatori.</summary>
    private static void Pantograph(MeshBuilder mb, float z, float roof)
    {
        foreach (float x in new[] { -0.45f, 0.45f })
            mb.AddPrism(new Vector3(x, roof, z), 0.06f, 0.05f, 0.14f, 6, new Vector3(0.75f, 0.35f, 0.25f)); // isolatori
        mb.AddBox(new Vector3(0, roof + 0.16f, z), new Vector3(1.0f, 0.05f, 0.5f), Dark);
        Matrix4x4 old = mb.Transform;
        mb.Transform = Matrix4x4.CreateRotationX(0.75f) * Matrix4x4.CreateTranslation(0, roof + 0.36f, z + 0.12f) * old;
        mb.AddBox(Vector3.Zero, new Vector3(0.06f, 0.05f, 0.62f), Dark);
        mb.Transform = Matrix4x4.CreateRotationX(-0.75f) * Matrix4x4.CreateTranslation(0, roof + 0.6f, z - 0.05f) * old;
        mb.AddBox(Vector3.Zero, new Vector3(0.06f, 0.05f, 0.5f), Dark);
        mb.Transform = old;
        mb.AddBox(new Vector3(0, roof + 0.78f, z - 0.2f), new Vector3(1.1f, 0.04f, 0.08f), Dark); // strisciante
    }

    /// <summary>
    /// Carrozza di testa di un treno regionale moderno: muso aerodinamico inclinato con un grande parabrezza scuro
    /// avvolgente, fanali sottili, cassa bianca con la fascia color petrolio, finestrini a nastro e pantografo.
    /// </summary>
    private static (Mesh, Mesh) BuildLoco(GL gl)
    {
        var mb = new MeshBuilder();
        var glow = new MeshBuilder();
        const float L = LocoLength, W = 0.95f, Bottom = 0.56f, Roof = 2.42f;
        float back = -L * 0.5f + 0.05f, front = L * 0.5f;
        Underframe(mb, L, bellowsFront: false);
        // Profilo laterale: retro, tetto, muso che scende inclinato, punta arrotondata, fondo
        Vector2[] profile =
        [
            new(back, Bottom), new(front - 0.05f, Bottom), new(front, 0.85f), new(front - 0.12f, 1.2f),
            new(front - 0.75f, 1.95f), new(front - 1.35f, Roof - 0.04f), new(front - 1.7f, Roof), new(back, Roof),
        ];
        // Faccia 0 il fondo, 1-2 la punta (fascia colorata), 3 il parabrezza, 4 la fronte del tetto
        Extrude(mb, profile, W, BodyWhite, i => i switch { 0 => Skirt, 1 or 2 => Teal, 3 => Ribbon, 4 => RoofGrey, 5 or 6 => RoofGrey, _ => BodyWhite });
        // Fascia petrolio sui fianchi, finestrini a nastro, porte
        foreach (float sx in new[] { -1f, 1f })
        {
            float x = sx * (W + 0.012f);
            mb.AddBox(new Vector3(x, 0.98f, -0.4f), new Vector3(0.02f, 0.2f, L - 1.0f), Teal);
            mb.AddBox(new Vector3(x, 1.68f, -0.55f), new Vector3(0.02f, 0.62f, L - 2.4f), Ribbon);
            mb.AddBox(new Vector3(x, 1.75f, front - 1.15f), new Vector3(0.02f, 0.4f, 0.55f), Ribbon); // finestrino del macchinista
            mb.AddBox(new Vector3(sx * (W + 0.02f), 1.3f, -L * 0.5f + 0.7f), new Vector3(0.02f, 1.35f, 0.6f), Teal); // porta
            mb.AddBox(new Vector3(sx * (W + 0.03f), 1.3f, -L * 0.5f + 0.7f), new Vector3(0.01f, 1.25f, 0.04f), Skirt);
        }
        // Tetto: tettuccio dei condizionatori e pantografo
        mb.AddBox(new Vector3(0, Roof + 0.08f, -1.2f), new Vector3(1.3f, 0.16f, 1.6f), RoofGrey);
        Pantograph(mb, 0.1f, Roof);
        // Fanali sottili ai lati della punta, sotto il parabrezza (accesi: mesh luminosa)
        foreach (float sx in new[] { -1f, 1f })
            glow.AddBox(new Vector3(sx * 0.58f, 1.05f, front - 0.04f), new Vector3(0.36f, 0.09f, 0.05f), Lit);
        glow.AddBox(new Vector3(0, 2.18f, front - 1.05f), new Vector3(0.3f, 0.07f, 0.05f), Lit); // fanale alto
        return (mb.Build(gl), glow.Build(gl));
    }

    private static (Mesh, Mesh) BuildCarriage(GL gl)
    {
        var mb = new MeshBuilder();
        var glow = new MeshBuilder();
        const float L = CarLength, W = 0.95f, Bottom = 0.56f, Roof = 2.42f;
        Underframe(mb, L, bellowsFront: true);
        // Cassa con gli spigoli del tetto smussati
        float h = L * 0.5f - 0.07f;
        Vector2[] profile = [new(-h, Bottom), new(h, Bottom), new(h, Roof), new(-h, Roof)];
        Extrude(mb, profile, W, BodyWhite, i => i == 0 ? Skirt : i == 2 ? RoofGrey : BodyWhite);
        foreach (float sx in new[] { -1f, 1f })
        {
            Matrix4x4 old = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationZ(sx * 0.6f) * Matrix4x4.CreateTranslation(sx * (W - 0.1f), Roof - 0.02f, 0) * old;
            mb.AddBox(Vector3.Zero, new Vector3(0.32f, 0.1f, L - 0.14f), RoofGrey);
            mb.Transform = old;
        }
        mb.AddBox(new Vector3(0, Roof + 0.08f, 0), new Vector3(1.4f, 0.14f, L - 0.6f), RoofGrey);
        foreach (float x in new[] { -1f, 1f })
        {
            float xs = x * (W + 0.012f);
            mb.AddBox(new Vector3(xs, 0.98f, 0), new Vector3(0.02f, 0.2f, L - 0.3f), Teal);                     // fascia
            mb.AddBox(new Vector3(xs, 1.66f, -0.3f), new Vector3(0.02f, 0.72f, L - 1.4f), Ribbon);              // nastro
            for (int w = 0; w < 4; w++)
            {
                float z = -CarLength * 0.5f + 0.9f + w * 1.55f;
                if (z > CarLength * 0.5f - 1.0f) continue;
                (w % 2 == 0 ? glow : mb).AddBox(new Vector3(x * (W + 0.022f), 1.66f, z), new Vector3(0.02f, 0.62f, 1.1f),
                                                w % 2 == 0 ? Lit : GlassC);
            }
            // Porta scorrevole color petrolio con la sua finestrella
            mb.AddBox(new Vector3(x * (W + 0.02f), 1.3f, CarLength * 0.5f - 0.5f), new Vector3(0.02f, 1.35f, 0.62f), Teal);
            mb.AddBox(new Vector3(x * (W + 0.03f), 1.62f, CarLength * 0.5f - 0.5f), new Vector3(0.01f, 0.45f, 0.42f), GlassC);
        }
        return (mb.Build(gl), glow.Build(gl));
    }

    /// <summary>
    /// L'interno della carrozza, a misura del personaggio rimpicciolito: pavimento col tappeto nel corridoio, soffitto
    /// con le plafoniere, pareti coi finestrini APERTI (si vede fuori) sopra le file di posti, cappelliere con le
    /// valigie; in coda la toilette, lo scaffale dei bagagli e il cestino; davanti il distributore, il banco del caffè,
    /// il posto bici, i corrimano, le porte sui fianchi e il tabellone. Sotto, carrello e telaio come fuori.
    /// </summary>
    private static (Mesh, Mesh) BuildInterior(GL gl)
    {
        var mb = new MeshBuilder();
        var glow = new MeshBuilder();
        var rng = new Random(17);
        var wall = new Vector3(0.90f, 0.87f, 0.78f);
        var floor = new Vector3(0.40f, 0.38f, 0.36f);
        var carpet = new Vector3(0.22f, 0.30f, 0.42f);
        var seatC = new Vector3(0.20f, 0.36f, 0.62f);
        var head = new Vector3(0.92f, 0.92f, 0.9f);
        var green = new Vector3(0.18f, 0.46f, 0.32f);
        var metal = new Vector3(0.62f, 0.64f, 0.68f);
        var wood = new Vector3(0.55f, 0.38f, 0.24f);
        var yellow = new Vector3(0.95f, 0.78f, 0.15f);
        const float L = CarLength, X = 0.93f, T = 0.04f;
        float top = Top, back = -L * 0.5f, front = L * 0.5f;
        const float Sill = 0.3f, Lintel = 0.72f; // finestrini, sopra il pavimento
        Bogies(mb, L);

        // Pavimento, tappeto del corridoio, striscia gialla davanti alle porte
        mb.AddBox(new Vector3(0, Floor - 0.06f, 0), new Vector3(X * 2f, 0.12f, L - 0.1f), floor);
        mb.AddBox(new Vector3(0, Floor + 0.002f, -0.47f), new Vector3(AisleHalf * 2f, 0.004f, 3.9f), carpet);
        mb.AddBox(new Vector3(0, Floor + 0.003f, DoorZ - 0.2f), new Vector3(X * 2f - 0.1f, 0.004f, 0.06f), yellow);
        // Soffitto e tetto sopra (da fuori dei finestrini si vede il tetto, non il vuoto)
        mb.AddBox(new Vector3(0, top + 0.02f, 0), new Vector3(X * 2f + T, 0.04f, L), wall * 0.96f);
        mb.AddBox(new Vector3(0, top + 0.08f, 0), new Vector3(X * 2f + 0.1f, 0.06f, L + 0.05f), new Vector3(0.45f, 0.47f, 0.5f));
        // Pareti di fondo: in coda la porta d'intercomunicazione (chiusa, con l'oblò), davanti il tabellone
        foreach (float z in new[] { back + T * 0.5f, front - T * 0.5f })
        {
            foreach (float sx in new[] { -1f, 1f })
                mb.AddBox(new Vector3(sx * (X + 0.22f) * 0.5f, Floor + CeilingHeight * 0.5f, z), new Vector3(X - 0.22f, CeilingHeight, T), wall);
            mb.AddBox(new Vector3(0, Floor + 0.82f, z), new Vector3(0.44f, 0.26f, T), wall);
            float dz = z < 0f ? 0.012f : -0.012f;
            mb.AddBox(new Vector3(0, Floor + 0.35f, z + dz), new Vector3(0.42f, 0.7f, T), green);
            mb.AddBox(new Vector3(0, Floor + 0.5f, z + dz * 2f), new Vector3(0.16f, 0.16f, T * 0.5f), Glass());
        }
        // Tabellone sopra la porta davanti (si accende) e mappa della linea in coda
        mb.AddBox(new Vector3(0, Floor + 0.82f, front - 0.06f), new Vector3(0.5f, 0.12f, 0.05f), Dark);
        glow.AddBox(new Vector3(0, Floor + 0.82f, front - 0.09f), new Vector3(0.44f, 0.07f, 0.01f), new Vector3(1f, 0.55f, 0.1f));
        mb.AddBox(new Vector3(-0.3f, Floor + 0.6f, back + 0.52f), new Vector3(0.36f, 0.22f, 0.01f), new Vector3(0.95f, 0.95f, 0.9f));
        mb.AddBox(new Vector3(-0.3f, Floor + 0.6f, back + 0.525f), new Vector3(0.3f, 0.012f, 0.01f), Teal);

        // Pareti laterali: zoccolo e fascia alta pieni; in mezzo i finestrini sopra ogni fila di posti, pieno altrove
        foreach (float sd in new[] { -1f, 1f })
        {
            float x = sd * X;
            mb.AddBox(new Vector3(x, Floor + Sill * 0.5f, 0), new Vector3(T, Sill, L), wall);
            mb.AddBox(new Vector3(x - sd * 0.01f, Floor + 0.1f, 0), new Vector3(T, 0.2f, L), green);
            mb.AddBox(new Vector3(x, (Floor + Lintel + top) * 0.5f, 0), new Vector3(T, top - Floor - Lintel, L), wall);
            float z0 = back;
            foreach (float b in Bays.Append(front + 0.3f))
            {
                float a = z0, e = b - 0.3f;
                // Le porte del vestibolo (verso cui si scende) al posto del muro, davanti
                if (e > a + 0.01f)
                    mb.AddBox(new Vector3(x, Floor + (Sill + Lintel) * 0.5f, (a + e) * 0.5f), new Vector3(T, Lintel - Sill, e - a), wall);
                if (b < front)
                {
                    mb.AddBox(new Vector3(x, Floor + Sill, b), new Vector3(T * 3f, 0.025f, 0.6f), Dark);
                    mb.AddBox(new Vector3(x, Floor + Lintel, b), new Vector3(T * 3f, 0.025f, 0.6f), Dark);
                }
                z0 = b + 0.3f;
            }
            // Porta scorrevole del vestibolo, con la sua finestrella e il pulsante
            mb.AddBox(new Vector3(x - sd * 0.015f, Floor + 0.4f, DoorZ), new Vector3(T, 0.8f, 0.42f), Teal);
            mb.AddBox(new Vector3(x - sd * 0.03f, Floor + 0.55f, DoorZ), new Vector3(T * 0.5f, 0.24f, 0.26f), Glass());
            glow.AddBox(new Vector3(x - sd * 0.035f, Floor + 0.36f, DoorZ + 0.26f), new Vector3(0.01f, 0.04f, 0.04f), new Vector3(0.3f, 1f, 0.4f));
            // Cappelliera lungo i finestrini, con le valigie sopra
            mb.AddBox(new Vector3(sd * 0.82f, Floor + 0.8f, -0.47f), new Vector3(0.22f, 0.02f, 3.8f), metal);
            for (float z = -2.25f; z < 1.3f; z += 0.32f + rng.NextSingle() * 0.25f)
            {
                var bag = new Vector3(0.2f + rng.NextSingle() * 0.6f, 0.2f + rng.NextSingle() * 0.4f, 0.25f + rng.NextSingle() * 0.4f);
                float w = 0.1f + rng.NextSingle() * 0.08f, h = 0.05f + rng.NextSingle() * 0.05f;
                mb.AddBox(new Vector3(sd * 0.83f, Floor + 0.81f + h * 0.5f, z), new Vector3(0.14f, h, w), bag);
            }
        }

        // Posti: cuscino, base, schienale con il poggiatesta bianco, bracciolo sul corridoio; tavolino in mezzo alla coppia
        foreach (var st in Seats)
        {
            float sx = st.X, sz = st.Z, f = st.Facing;
            mb.AddBox(new Vector3(sx, Floor + 0.17f, sz), new Vector3(0.26f, 0.06f, 0.22f), seatC);
            mb.AddBox(new Vector3(sx, Floor + 0.07f, sz), new Vector3(0.2f, 0.14f, 0.16f), Dark);
            mb.AddBox(new Vector3(sx, Floor + 0.36f, sz - f * 0.13f), new Vector3(0.26f, 0.36f, 0.05f), seatC * 0.9f);
            mb.AddBox(new Vector3(sx, Floor + 0.5f, sz - f * 0.105f), new Vector3(0.2f, 0.07f, 0.012f), head);
            if (MathF.Abs(sx) < 0.5f)
                mb.AddBox(new Vector3(sx - st.Side * 0.14f, Floor + 0.25f, sz), new Vector3(0.025f, 0.05f, 0.2f), Dark);
        }
        foreach (float b in Bays)
            foreach (float sd in new[] { -1f, 1f })
            {
                mb.AddBox(new Vector3(sd * 0.6f, Floor + 0.29f, b), new Vector3(0.56f, 0.025f, 0.16f), wood);
                mb.AddBox(new Vector3(sd * 0.86f, Floor + 0.14f, b), new Vector3(0.04f, 0.28f, 0.04f), Dark);
                // Qualcosa sui tavolini: una tazza, un libro
                if (rng.NextSingle() < 0.6f)
                    mb.AddPrism(new Vector3(sd * (0.45f + rng.NextSingle() * 0.3f), Floor + 0.303f, b + 0.03f), 0.018f, 0.016f, 0.04f, 6, head);
                if (rng.NextSingle() < 0.5f)
                    mb.AddBox(new Vector3(sd * (0.5f + rng.NextSingle() * 0.3f), Floor + 0.31f, b - 0.03f), new Vector3(0.08f, 0.015f, 0.06f),
                              new Vector3(0.6f + rng.NextSingle() * 0.4f, 0.3f, 0.2f + rng.NextSingle() * 0.5f));
            }

        // Plafoniere: una per fila e due nei vestiboli
        foreach (float z in Bays.Append(back + 0.45f).Append(2.1f))
            glow.AddBox(new Vector3(0, top - 0.005f, z), new Vector3(0.3f, 0.01f, 0.4f), Lit);

        // --- In coda: toilette (cabina con la porta sul corridoio e l'insegna), scaffale dei bagagli, cestino
        mb.AddBox(new Vector3(0.655f, Floor + CeilingHeight * 0.5f, back + 0.36f), new Vector3(0.55f, CeilingHeight, 0.72f), wall * 0.92f);
        mb.AddBox(new Vector3(0.375f, Floor + 0.38f, back + 0.36f), new Vector3(0.012f, 0.74f, 0.36f), new Vector3(0.75f, 0.72f, 0.68f));
        mb.AddBox(new Vector3(0.37f, Floor + 0.38f, back + 0.5f), new Vector3(0.012f, 0.03f, 0.03f), Dark); // maniglia
        glow.AddBox(new Vector3(0.368f, Floor + 0.8f, back + 0.36f), new Vector3(0.005f, 0.07f, 0.12f), new Vector3(0.25f, 0.55f, 1f)); // WC
        for (int level = 0; level < 3; level++)
        {
            float y = Floor + 0.02f + level * 0.28f;
            mb.AddBox(new Vector3(-0.715f, y, back + 0.25f), new Vector3(0.43f, 0.02f, 0.48f), metal);
            for (int k = 0; k < 2; k++)
            {
                var bag = new Vector3(0.2f + rng.NextSingle() * 0.7f, 0.15f + rng.NextSingle() * 0.4f, 0.2f + rng.NextSingle() * 0.5f);
                float hgt = 0.12f + rng.NextSingle() * 0.1f;
                mb.AddBox(new Vector3(-0.82f + k * 0.2f, y + 0.01f + hgt * 0.5f, back + 0.25f), new Vector3(0.17f, hgt, 0.3f), bag);
            }
        }
        foreach (float sx in new[] { -0.93f, -0.5f })
            mb.AddBox(new Vector3(sx, Floor + 0.42f, back + 0.25f), new Vector3(0.025f, 0.84f, 0.48f), metal);
        mb.AddPrism(new Vector3(-0.28f, Floor, back + 0.08f), 0.07f, 0.075f, 0.24f, 8, metal * 0.8f);

        // --- Davanti: distributore (vetrina accesa con le file di prodotti), banco del caffè, posto bici, corrimano
        mb.AddBox(new Vector3(-0.765f, Floor + 0.33f, 1.775f), new Vector3(0.33f, 0.66f, 0.35f), new Vector3(0.7f, 0.12f, 0.12f));
        glow.AddBox(new Vector3(-0.596f, Floor + 0.42f, 1.775f), new Vector3(0.008f, 0.36f, 0.26f), new Vector3(0.75f, 0.85f, 0.95f));
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 3; c++)
                mb.AddBox(new Vector3(-0.59f, Floor + 0.28f + r * 0.085f, 1.69f + c * 0.085f), new Vector3(0.01f, 0.05f, 0.05f),
                          new Vector3(0.3f + rng.NextSingle() * 0.7f, 0.3f + rng.NextSingle() * 0.6f, 0.2f + rng.NextSingle() * 0.6f));
        mb.AddBox(new Vector3(-0.765f, Floor + 0.15f, 2.275f), new Vector3(0.33f, 0.3f, 0.45f), wood);
        mb.AddBox(new Vector3(-0.765f, Floor + 0.31f, 2.275f), new Vector3(0.36f, 0.02f, 0.48f), metal);
        mb.AddBox(new Vector3(-0.82f, Floor + 0.4f, 2.2f), new Vector3(0.12f, 0.16f, 0.12f), Dark); // macchina del caffè
        glow.AddBox(new Vector3(-0.755f, Floor + 0.45f, 2.2f), new Vector3(0.004f, 0.02f, 0.02f), new Vector3(1f, 0.2f, 0.1f));
        foreach (float cz in new[] { 2.38f, 2.44f })
            mb.AddPrism(new Vector3(-0.68f, Floor + 0.32f, cz), 0.018f, 0.016f, 0.035f, 6, head);
        // Bici appoggiata alla parete, lungo la carrozza
        var bike = new Vector3(0.85f, 0.2f, 0.18f);
        foreach (float wz in new[] { 1.75f, 2.25f })
        {
            mb.Transform = Matrix4x4.CreateRotationZ(MathF.PI / 2f) * Matrix4x4.CreateTranslation(0.8f, Floor + 0.14f, wz);
            mb.AddPrism(new Vector3(0, -0.012f, 0), 0.14f, 0.14f, 0.024f, 12, Dark);
            mb.AddPrism(new Vector3(0, -0.014f, 0), 0.04f, 0.04f, 0.028f, 6, metal);
            mb.Transform = Matrix4x4.Identity;
        }
        mb.AddBox(new Vector3(0.8f, Floor + 0.22f, 2.0f), new Vector3(0.02f, 0.02f, 0.4f), bike);
        mb.Transform = Matrix4x4.CreateRotationX(0.6f) * Matrix4x4.CreateTranslation(0.8f, Floor + 0.22f, 1.88f);
        mb.AddBox(Vector3.Zero, new Vector3(0.02f, 0.22f, 0.02f), bike);
        mb.Transform = Matrix4x4.CreateRotationX(-0.5f) * Matrix4x4.CreateTranslation(0.8f, Floor + 0.26f, 2.14f);
        mb.AddBox(Vector3.Zero, new Vector3(0.02f, 0.2f, 0.02f), bike);
        mb.Transform = Matrix4x4.Identity;
        mb.AddBox(new Vector3(0.8f, Floor + 0.36f, 2.2f), new Vector3(0.12f, 0.015f, 0.015f), Dark);  // manubrio
        mb.AddBox(new Vector3(0.8f, Floor + 0.33f, 1.86f), new Vector3(0.05f, 0.015f, 0.08f), Dark);  // sella
        mb.AddBox(new Vector3(0.9f, Floor + 0.4f, 2.0f), new Vector3(0.01f, 0.2f, 0.2f), new Vector3(0.25f, 0.45f, 0.85f)); // cartello bici
        foreach (float x in new[] { -0.3f, 0.3f })
            mb.AddPrism(new Vector3(x, Floor, 2.6f), 0.022f, 0.022f, CeilingHeight, 8, yellow);

        return (mb.Build(gl), glow.Build(gl));
    }

    /// <summary>
    /// L'interno della locomotiva, alla stessa scala delle carrozze: in coda la porta d'intercomunicazione e un
    /// vestibolo, poi il corridoio lungo l'armadio dei macchinari (pannelli con le spie), la parete della cabina con la
    /// porta e, davanti, la cabina di guida: sedile del macchinista, banco con tachimetro, spie e leve, e il parabrezza
    /// aperto (si vede il binario davanti). Finestrini aperti anche sui fianchi della cabina.
    /// </summary>
    private static (Mesh, Mesh) BuildCabInterior(GL gl)
    {
        var mb = new MeshBuilder();
        var glow = new MeshBuilder();
        var wall = new Vector3(0.86f, 0.86f, 0.82f);
        var floor = new Vector3(0.36f, 0.36f, 0.38f);
        var green = new Vector3(0.18f, 0.46f, 0.32f);
        var metal = new Vector3(0.62f, 0.64f, 0.68f);
        var cabinet = new Vector3(0.55f, 0.58f, 0.6f);
        var seatC = new Vector3(0.20f, 0.20f, 0.24f);
        var desk = new Vector3(0.28f, 0.30f, 0.34f);
        const float L = LocoLength, X = 0.93f, T = 0.04f;
        float top = Top, back = -L * 0.5f, front = DeskZ + 0.62f;
        const float Sill = 0.3f, Lintel = 0.72f;
        Bogies(mb, L);

        // Pavimento, soffitto e tetto
        mb.AddBox(new Vector3(0, Floor - 0.06f, 0), new Vector3(X * 2f, 0.12f, L - 0.1f), floor);
        mb.AddBox(new Vector3(0, top + 0.02f, (back + front) * 0.5f), new Vector3(X * 2f + T, 0.04f, front - back), wall * 0.96f);
        mb.AddBox(new Vector3(0, top + 0.08f, (back + front) * 0.5f), new Vector3(X * 2f + 0.1f, 0.06f, front - back + 0.05f),
                  new Vector3(0.45f, 0.47f, 0.5f));

        // Parete di coda con la porta d'intercomunicazione (come nelle carrozze)
        {
            float z = back + T * 0.5f;
            foreach (float sx in new[] { -1f, 1f })
                mb.AddBox(new Vector3(sx * (X + 0.22f) * 0.5f, Floor + CeilingHeight * 0.5f, z), new Vector3(X - 0.22f, CeilingHeight, T), wall);
            mb.AddBox(new Vector3(0, Floor + 0.82f, z), new Vector3(0.44f, 0.26f, T), wall);
            mb.AddBox(new Vector3(0, Floor + 0.35f, z + 0.012f), new Vector3(0.42f, 0.7f, T), green);
            mb.AddBox(new Vector3(0, Floor + 0.5f, z + 0.024f), new Vector3(0.16f, 0.16f, T * 0.5f), GlassC);
        }

        // Fianchi: pieni lungo la sala macchine, coi finestrini aperti nella cabina
        foreach (float sd in new[] { -1f, 1f })
        {
            float x = sd * X;
            mb.AddBox(new Vector3(x, Floor + Sill * 0.5f, (back + front) * 0.5f), new Vector3(T, Sill, front - back), wall);
            mb.AddBox(new Vector3(x - sd * 0.01f, Floor + 0.1f, (back + front) * 0.5f), new Vector3(T, 0.2f, front - back), green);
            mb.AddBox(new Vector3(x, (Floor + Lintel + top) * 0.5f, (back + front) * 0.5f), new Vector3(T, top - Floor - Lintel, front - back), wall);
            mb.AddBox(new Vector3(x, Floor + (Sill + Lintel) * 0.5f, (back + CabWall) * 0.5f), new Vector3(T, Lintel - Sill, CabWall - back), wall);
            mb.AddBox(new Vector3(x, Floor + (Sill + Lintel) * 0.5f, CabWall + 0.2f), new Vector3(T, Lintel - Sill, 0.4f), wall);
            mb.AddBox(new Vector3(x, Floor + Sill, 1.65f), new Vector3(T * 3f, 0.025f, 1.3f), Dark);
            mb.AddBox(new Vector3(x, Floor + Lintel, 1.65f), new Vector3(T * 3f, 0.025f, 1.3f), Dark);
        }

        // Armadio dei macchinari lungo il lato sinistro, con i pannelli e le spie
        mb.AddBox(new Vector3((-X + 0.08f) * 0.5f, Floor + 0.42f, (-2.4f + CabWall) * 0.5f), new Vector3(X + 0.08f, 0.84f, CabWall + 2.4f), cabinet);
        for (float z = -2.2f; z < CabWall - 0.2f; z += 0.55f)
        {
            mb.AddBox(new Vector3(0.085f, Floor + 0.45f, z + 0.25f), new Vector3(0.01f, 0.6f, 0.46f), cabinet * 0.85f);
            mb.AddBox(new Vector3(0.09f, Floor + 0.45f, z + 0.46f), new Vector3(0.012f, 0.1f, 0.02f), Dark); // maniglia
            glow.AddBox(new Vector3(0.092f, Floor + 0.68f, z + 0.12f), new Vector3(0.005f, 0.025f, 0.025f),
                        ((int)(z * 10f) & 1) == 0 ? new Vector3(0.3f, 1f, 0.4f) : new Vector3(1f, 0.6f, 0.1f));
        }
        // Plafoniere del corridoio e della cabina
        foreach (float z in new[] { -2.0f, -0.6f, 1.5f })
            glow.AddBox(new Vector3(z < 1f ? 0.45f : 0f, top - 0.005f, z), new Vector3(0.25f, 0.01f, 0.35f), Lit);

        // Parete della cabina, con la porta aperta sul corridoio
        mb.AddBox(new Vector3((-X + CabDoorX0) * 0.5f, Floor + CeilingHeight * 0.5f, CabWall), new Vector3(X + CabDoorX0, CeilingHeight, T), wall);
        mb.AddBox(new Vector3((CabDoorX1 + X) * 0.5f, Floor + CeilingHeight * 0.5f, CabWall), new Vector3(X - CabDoorX1, CeilingHeight, T), wall);
        mb.AddBox(new Vector3((CabDoorX0 + CabDoorX1) * 0.5f, (Floor + 0.8f + top) * 0.5f, CabWall),
                  new Vector3(CabDoorX1 - CabDoorX0, top - Floor - 0.8f, T), wall);

        // Sedile del macchinista, rivolto al parabrezza
        var ds = DriverSeat;
        mb.AddPrism(new Vector3(ds.X, Floor, ds.Y), 0.03f, 0.03f, 0.15f, 6, metal);
        mb.AddBox(new Vector3(ds.X, Floor + 0.18f, ds.Y), new Vector3(0.28f, 0.06f, 0.26f), seatC);
        mb.AddBox(new Vector3(ds.X, Floor + 0.4f, ds.Y - 0.14f), new Vector3(0.28f, 0.4f, 0.05f), seatC * 1.1f);
        mb.AddBox(new Vector3(ds.X, Floor + 0.55f, ds.Y - 0.12f), new Vector3(0.2f, 0.08f, 0.012f), new Vector3(0.85f, 0.85f, 0.82f));

        // Banco di guida: corpo, piano inclinato coi quadranti e le spie, leve davanti al macchinista
        mb.AddBox(new Vector3(0, Floor + 0.17f, (DeskZ + front) * 0.5f), new Vector3(X * 2f, 0.34f, front - DeskZ), desk);
        Matrix4x4 keep = mb.Transform, keepGlow = glow.Transform;
        mb.Transform = glow.Transform = Matrix4x4.CreateRotationX(-0.45f) * Matrix4x4.CreateTranslation(0, Floor + 0.38f, DeskZ + 0.18f);
        mb.AddBox(Vector3.Zero, new Vector3(X * 2f, 0.03f, 0.4f), Dark);
        foreach (float gx in new[] { -0.55f, -0.25f })   // tachimetro e manometro davanti al macchinista
        {
            glow.AddPrism(new Vector3(gx, 0.015f, 0f), 0.08f, 0.08f, 0.006f, 16, new Vector3(0.85f, 0.95f, 1f));
            mb.AddBox(new Vector3(gx + 0.02f, 0.024f, -0.02f), new Vector3(0.012f, 0.004f, 0.07f), new Vector3(0.9f, 0.15f, 0.1f));
        }
        for (int i = 0; i < 6; i++)                      // spie
            glow.AddBox(new Vector3(0.1f + i * 0.1f, 0.018f, 0.08f), new Vector3(0.04f, 0.004f, 0.03f),
                        i % 3 == 0 ? new Vector3(1f, 0.25f, 0.15f) : i % 3 == 1 ? new Vector3(0.3f, 1f, 0.4f) : new Vector3(1f, 0.8f, 0.2f));
        glow.AddBox(new Vector3(0.4f, 0.018f, -0.1f), new Vector3(0.3f, 0.004f, 0.12f), new Vector3(0.3f, 0.6f, 0.9f)); // schermo
        mb.Transform = keep;
        glow.Transform = keepGlow;
        foreach (var (lx, c) in new[] { (-0.7f, new Vector3(0.85f, 0.15f, 0.1f)), (-0.1f, new Vector3(0.15f, 0.25f, 0.8f)) })
        {
            mb.AddBox(new Vector3(lx, Floor + 0.44f, DeskZ + 0.12f), new Vector3(0.02f, 0.14f, 0.02f), metal);  // manetta e freno
            mb.AddBox(new Vector3(lx, Floor + 0.52f, DeskZ + 0.12f), new Vector3(0.05f, 0.04f, 0.05f), c);
        }

        // Davanti: parapetto sotto il parabrezza, montanti e fascia alta; il parabrezza è aperto
        mb.AddBox(new Vector3(0, Floor + 0.2f, front + T * 0.5f), new Vector3(X * 2f, 0.4f, T), wall * 0.8f);
        mb.AddBox(new Vector3(0, (Floor + 0.88f + top) * 0.5f, front + T * 0.5f), new Vector3(X * 2f, top - Floor - 0.88f, T), wall * 0.8f);
        foreach (float px in new[] { -X, 0f, X })
            mb.AddBox(new Vector3(px, Floor + 0.64f, front + T * 0.5f), new Vector3(0.05f, 0.5f, T * 1.5f), Dark);

        return (mb.Build(gl), glow.Build(gl));
    }

    private static Vector3 Glass() => GlassC;

    /// <summary>Palo del passaggio a livello: croce di Sant'Andrea, due luci, base della sbarra. Guarda verso -Z.</summary>
    private static Mesh BuildPost(GL gl)
    {
        var mb = new MeshBuilder();
        var white = new Vector3(0.95f, 0.95f, 0.95f);
        var red = new Vector3(0.82f, 0.12f, 0.12f);
        mb.AddPrism(Vector3.Zero, 0.04f, 0.035f, 1.55f, 6, new Vector3(0.85f, 0.85f, 0.85f));
        mb.AddBox(new Vector3(0, 1.12f, 0f), new Vector3(0.45f, 0.2f, 0.04f), Dark);                // supporto luci
        foreach (float sign in new[] { 1f, -1f })
        {
            Matrix4x4 old = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationZ(sign * 0.6f) * Matrix4x4.CreateTranslation(0, 1.42f, -0.05f) * old;
            mb.AddBox(Vector3.Zero, new Vector3(0.6f, 0.08f, 0.02f), white);
            mb.AddBox(new Vector3(0, 0, -0.012f), new Vector3(0.58f, 0.03f, 0.01f), red);
            mb.Transform = old;
        }
        mb.AddBox(new Vector3(0, 0.85f, 0), new Vector3(0.16f, 0.16f, 0.16f), Dark);              // perno
        return mb.Build(gl);
    }

    /// <summary>Sbarra a strisce bianche e rosse, lunga 1 lungo +X (si scala alla larghezza della strada).</summary>
    private static Mesh BuildArm(GL gl)
    {
        var mb = new MeshBuilder();
        const int stripes = 7;
        for (int i = 0; i < stripes; i++)
            mb.AddBox(new Vector3((i + 0.5f) / stripes, 0, 0), new Vector3(1f / stripes, 0.07f, 0.07f),
                      i % 2 == 0 ? new Vector3(0.85f, 0.12f, 0.12f) : new Vector3(0.96f, 0.96f, 0.96f));
        return mb.Build(gl);
    }

    public void Dispose()
    {
        _loco.Dispose(); _locoGlow.Dispose(); _car.Dispose(); _carGlow.Dispose();
        _post.Dispose(); _arm.Dispose(); _lamp.Dispose(); _interior.Dispose(); _interiorGlow.Dispose(); _cab.Dispose(); _cabGlow.Dispose();
        if (Current == this) Current = null;
    }
}
