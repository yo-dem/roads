using System.Numerics;
using Roads.Rendering;
using Roads.World;
using Silk.NET.OpenGL;

namespace Roads.Characters;

/// <summary>
/// Automobilina giocattolo low poly. Si guida con WASD o le frecce (e col mouse), Shift per andare piano, spazio per il
/// freno a mano: il posteriore perde aderenza e lo sterzo fa sbandare l'auto (nessun aiuto); con indietro
/// inversione a U (vedi StartUTurn).
/// Guida "da auto": modello cinematico a bicicletta con raggio di sterzata minimo (non gira sul posto),
/// retromarcia, collisione a due cerchi (muso e coda) con scivolamento sugli ostacoli, luci di stop e di retromarcia.
/// Il modello guarda verso +Z locale.
/// </summary>
public sealed class Car : IDisposable
{
    private const float SlowSpeed = 2.6f;
    private const float FastSpeed = 14f;
    private const float ReverseSpeed = 2.4f;
    private const float Accel = 5f;           // unità/s² (retromarcia)
    private const float Brake = 16f;
    private const float Coast = 3f;            // rallentamento senza gas
    private const float Scale = 1.1f;
    private const float WheelBase = 1.0f * Scale; // distanza tra gli assi (ruote a z = ±0.5)
    private const float MaxSteer = 0.6f;          // rad: raggio minimo ≈ WheelBase / tan(MaxSteer) ≈ 1.6
    // Guida da tastiera: i tasti sono tutto-o-niente, quindi lo sterzo dipende dalla velocità.
    // Piano: sterzo pieno e pronto (manovre strette); veloce: poco angolo e ruote che girano con calma.
    private const float TurnRateSlow = 3.2f;      // rad/s: rotazione massima dell'auto a passo d'uomo
    private const float TurnRateFast = 1.1f;      // rad/s: rotazione massima a piena velocità (circa 63°/s)
    private const float SteerRampSlow = 0.15f;    // s: tempo per arrivare a fine corsa da fermi
    private const float SteerRampFast = 0.45f;    // s: tempo per arrivare a fine corsa a piena velocità
    private const float SteerReturn = 0.15f;      // s: rilasciando, le ruote tornano dritte
    private const float HullOffset = 0.46f;       // centri dei due cerchi di collisione, davanti e dietro
    private const float HullRadius = 0.5f;
    private const float WheelRadius = CarModel.WheelRadius;
    private const float WheelX = CarModel.WheelX;

    // Derapata vera: la direzione di marcia (dove va l'auto) è separata dal muso (dove punta). Con aderenza piena
    // coincidono; col freno a mano il posteriore perde aderenza, il muso ruota più in fretta e la marcia lo insegue in
    // ritardo: l'auto scivola di traverso e la si guida con sterzo (anche in controsterzo) e gas. Lasciato il freno a
    // mano l'aderenza torna piano piano. La posizione dell'auto non viene mai spostata dal gioco.
    private const float GripFull = 28f;           // 1/s: con aderenza piena la marcia segue il muso quasi subito
    private const float GripDrift = 1.3f;         // 1/s: col freno a mano tirato
    private const float GripRecover = 2.2f;       // 1/s: rapidità con cui torna l'aderenza (uscita dalla derapata)
    private const float DriftMinSpeed = 2.5f;     // sotto questa velocità il freno a mano frena e basta
    private const float DriftYawBoost = 0.9f;     // quanto ruota in più il muso senza aderenza dietro
    private const float DriftYawMax = 2.3f;       // rad/s: rotazione massima in derapata (oltre sarebbe un testacoda)
    private const float DriftSteer = 0.42f;       // sterzo massimo in derapata (in velocità di solito è molto meno)
    private const float DriftSteerRate = 2.6f;    // rad/s: in derapata si sterza e controsterza più svelti
    private const float MaxDrift = 1.15f;         // rad: angolo massimo tra muso e marcia (oltre si girerebbe su se stessi)
    private const float HandbrakeDecel = 4.5f;    // unità/s²: il freno a mano è un freno: rallenta forte
    private const float DriftScrub = 3.5f;        // unità/s²: attrito delle gomme di traverso (per angolo pieno)

    // Freno a mano: il posteriore perde aderenza e basta (lo sterzo fa sbandare l'auto, nessun aiuto). Solo spazio +
    // indietro, entro DecideWindow dalla pressione, fa l'inversione a U.
    private const float DecideWindow = 0.5f;      // s

    // Inversione a U (spazio + indietro, sempre): l'auto scivola lungo la propria corsia rallentando fino a
    // fermarsi mentre la carrozzeria gira di 180°, poi riparte nell'altro senso
    private const float UTurnSlideMin = 4f;          // spazio di scivolata (cresce con la velocità)
    private const float UTurnSlideMax = 8f;
    private const float UTurnExitSpeed = 2.5f;       // a fine giro riparte già con questa velocità nel nuovo senso

    // Bloccaggio delle ruote: insistendo sul freno in corsa tutte e quattro le ruote si bloccano e l'auto striscia
    // dritta inchiodando. Fermata col freno ancora premuto, dopo un attimo entra la retro.
    private const float BrakeLockTime = 0.3f;        // s di freno tenuto premuto prima del bloccaggio
    private const float BrakeLocked = 19f;           // unità/s²: inchiodata, ancora più decisa della frenata
    private const float LockedSteer = 0.12f;         // quota di sterzo che resta a ruote bloccate

    public Vector3 Position;
    public float Yaw;

    /// <summary>Velocità con segno (negativa in retromarcia).</summary>
    public float Speed => _speed;
    public Vector3 Velocity => Dir(_travelYaw) * _speed + _knock;
    public float MaxSpeed => FastSpeed;
    /// <summary>Fari accesi (tasto F).</summary>
    public bool Headlights;

    /// <summary>Motore acceso: spento quando il personaggio è sceso (niente sbuffi dallo scarico).</summary>
    public bool EngineOn = true;
    private float _idleShake = 1f; // vibrazione del motore al minimo: sfuma a zero quando si spegne

    /// <summary>Posizione di un faro (side = -1 sinistro, +1 destro), sul muso dell'auto.</summary>
    public Vector3 HeadlightPos(float side) => Vector3.Transform(new Vector3(side * 0.29f, 0.41f, 0.86f), RootMatrix);

    /// <summary>Direzione del fascio di un faro: un po' verso il basso e appena divergente verso l'esterno.</summary>
    public Vector3 HeadlightDir(float side) =>
        Vector3.Normalize(Vector3.TransformNormal(Vector3.Normalize(new Vector3(side * 0.07f, -0.13f, 1f)), RootMatrix));

    /// <summary>Quanto si sta dando gas (0..1), per il suono del motore.</summary>
    public float Throttle { get; private set; }

    // ------------------------------------------------------------------ cambio automatico a 4 marce
    // Ogni marcia ha un rapporto (la velocità a cui il motore arriva al limite di giri) e una spinta:
    // la 1ª è corta e potente, la 4ª lunga e "pigra". Dentro ogni marcia la spinta segue una curva di
    // coppia: piena a metà giri, cala verso il limite (l'allungo finisce).
    private static readonly float[] GearTop = { 5.0f, 8.0f, 11.0f, 15.0f };   // velocità al limite di giri (la 4ª è lunga: in crociera non sta al limite)
    private static readonly float[] GearPower = { 3.1f, 2.0f, 1.7f, 1.3f };   // spinta di picco (unità/s²): la 4ª allunga piano fino alla massima
    private const float UpshiftRpm = 0.95f;   // si sale di marcia vicino al limite di giri
    private const float DownshiftRpm = 0.5f;  // si scala quando la marcia inferiore sarebbe a metà giri
    private const float ShiftTime = 0.25f;    // durante la cambiata il motore non spinge
    private const float IdleRpm = 0.22f;

    /// <summary>Marcia inserita: 1..4, oppure -1 in retromarcia.</summary>
    public int Gear { get; private set; } = 1;
    /// <summary>Giri del motore normalizzati (minimo ≈ 0.22, limite = 1), per il suono.</summary>
    public float Rpm { get; private set; } = IdleRpm;
    private float _shiftTimer;

    private float GearRpm(int gear) => MathF.Abs(_speed) / GearTop[gear - 1];

    private static float TorqueCurve(float rpm) => 0.6f + 0.4f * MathF.Sin(MathF.PI * Math.Clamp(rpm, 0f, 1f));

    private void UpdateGearbox(float dt)
    {
        _shiftTimer = MathF.Max(0f, _shiftTimer - dt);
        if (_speed < -0.05f) { Gear = -1; return; }
        if (Gear < 1) Gear = 1;

        if (_shiftTimer <= 0f && Gear < GearTop.Length && GearRpm(Gear) >= UpshiftRpm)
        {
            Gear++;
            _shiftTimer = ShiftTime;
        }
        else if (Gear > 1 && GearRpm(Gear - 1) < DownshiftRpm)
            Gear--;
    }

    private float _speed, _yawRate, _spin, _steer, _time, _accel;
    private float _travelYaw, _smokeTimer, _dirtTimer;
    private float _driftTime, _steerIn, _gasIn, _lineU;
    private DriftLine? _line;
    private Vector3 _lineOffset;
    private float _brakeHold, _steerLatch;
    private bool _brakeToStop; // il freno premuto sta fermando l'auto: niente retro finché non è del tutto ferma
    private float _stopHold;   // da quanto è ferma col freno premuto
    private const float ReverseDelay = 0.25f; // s da fermi, freno premuto, prima che entri la retro

    /// <summary>Ruote bloccate per la frenata insistita: l'auto striscia dritta e quasi non sterza.</summary>
    public bool WheelsLocked { get; private set; }

    // ------------------------------------------------------------------ freno a mano: derapata e inversione a U

    /// <summary>Manovra guidata in corso (la derapata non lo è: la si guida, con al più un aiuto leggero).</summary>
    private enum Manoeuvre { None, UTurn }
    private Manoeuvre _manoeuvre;
    private bool _prevHandbrake;
    private float _decide = -1f;                    // da quanto si è tirato il freno a mano senza aver ancora deciso
    private float _uturnSide, _uturnLength, _uturnDecel, _uturnTime, _uturnSpeed;
    private float _grip = GripFull;                 // aderenza del posteriore (1/s)


    /// <summary>
    /// Spazio + indietro: inversione a U, sempre e ovunque. In strada l'auto scivola lungo la propria corsia (sul viale
    /// nella propria metà; agli incroci dritta), fuori strada dritta; intanto la carrozzeria gira di 180° verso
    /// sinistra, o dal lato dello sterzo se lo si tiene (<paramref name="side"/>), poi riparte nell'altro senso.
    /// </summary>
    private void StartUTurn(float side)
    {
        Vector3 travel = Dir(_travelYaw);
        float length = Math.Clamp(_speed * 0.6f, UTurnSlideMin, UTurnSlideMax);
        var line = DriftLine.AlongRoad(Position, travel, length, anywhere: true) ?? DriftLine.Straight(Position, travel, length);
        float room = line.Length - line.Project(Position);
        length = Math.Clamp(MathF.Min(length, room), 1.5f, UTurnSlideMax); // in fondo a un vicolo la scivolata si accorcia
        _driftTime = 0f;
        _manoeuvre = Manoeuvre.UTurn;
        _line = line;
        _lineU = line.Project(Position);
        _lineOffset = Flat(Position - line.At(_lineU));
        _uturnLength = _lineU + length;
        _uturnDecel = _speed * _speed / (2f * length); // si ferma esattamente a fine scivolata
        _uturnTime = 2f * length / _speed;              // durata della scivolata (velocità che cala costante)
        _uturnSpeed = _speed;
        _uturnSide = side != 0f ? -side : 1f;           // di serie verso sinistra; sterzo a destra = senso orario
    }

    /// <summary>Freno a mano tirato (spazio): in velocità, con lo sterzo, fa partire la derapata.</summary>
    public bool Handbrake;
    /// <summary>Direzione in cui l'auto si muove davvero (diversa dal muso quando derapa).</summary>
    public float TravelYaw => _travelYaw;

    /// <summary>
    /// Dove la camera da dietro deve stare alle spalle: di solito la direzione di marcia; durante l'inversione a U il muso,
    /// così la camera gira insieme all'auto (dalla stessa parte) e a fine manovra è già dietro, senza il giro di 180° di
    /// colpo (che, essendo esattamente mezzo giro, poteva partire da una parte o dall'altra e confondere la visuale).
    /// </summary>
    public float CameraYaw => _manoeuvre == Manoeuvre.UTurn ? Yaw : _travelYaw;
    /// <summary>Angolo di derapata: quanto il muso è girato rispetto alla direzione di marcia (rad).</summary>
    public float DriftAngle => Noise.WrapAngle(Yaw - _travelYaw);
    private float _slopePitch, _slopeRoll, _tilt, _roll;
    private float _exhaustTimer, _blockedTimer;
    private float _brakeGlow, _handbrakeGlow;

    /// <summary>Intensità degli stop: 1 in frenata, fino a 2 col freno a mano tirato (sfuma al rilascio).</summary>
    public float BrakeLight => MathF.Max(_brakeGlow, 2f * _handbrakeGlow);
    /// <summary>Centro dei due stop e direzione verso cui fanno luce (all'indietro).</summary>
    public Vector3 TailLightPos => Vector3.Transform(new Vector3(0f, 0.41f, -0.85f), RootMatrix);
    public Vector3 TailLightDir => -Forward;

    /// <summary>Quanto stridono le gomme (0..1): cresce con l'angolo di derapata e con la velocità.</summary>
    public float Skid { get; private set; }

    private CarModel _model;          // (si rifà dal meccanico: colore e gomme nuove)
    private readonly GL _gl;

    // ------------------------------------------------------------------ modello

    /// <summary>In bolla: niente pendenza del terreno, rollio o beccheggio (sulla pedana del meccanico, anche senza una ruota).</summary>
    public void Straighten() => _slopePitch = _slopeRoll = _tilt = _roll = 0f;

    /// <summary>Mette l'auto nel punto e nella direzione dati, con velocità iniziale facoltativa (test).</summary>
    public void Place(Vector3 position, float yaw, float speed = 0f)
    {
        Position = position;
        Yaw = _travelYaw = yaw;
        _speed = speed;
        _knock = Vector3.Zero;
        _hitSpin = 0f;
    }

    /// <summary>Carrozzeria e colore (l'auto di partenza è l'utilitaria rossa; rubandone una si prende la sua).</summary>
    public BodyStyle Style => _model.Style;
    public Vector3 Paint { get; private set; }
    /// <summary>Mezza larghezza e mezza lunghezza dell'ingombro vero (ruote e paraurti compresi), per gli urti tra veicoli.</summary>
    public float HalfWidth { get; }
    public float HalfLength { get; }
    /// <summary>Velocità massima della carrozzeria (il trattore è lento).</summary>
    private readonly float _topSpeed = FastSpeed;

    /// <summary>L'ingombro dell'auto come rettangolo orientato, nella posa data.</summary>
    public VehicleBox BoxAt(Vector3 p, float yaw) =>
        new(new Vector2(p.X, p.Z), new Vector2(MathF.Sin(yaw), MathF.Cos(yaw)), HalfWidth, HalfLength);
    public VehicleBox Box => BoxAt(Position, Yaw);

    // ------------------------------------------------------------------ danni

    /// <summary>
    /// Vita dell'auto: 1 nuova, 0 da portare in officina. Gli urti la consumano (vedi <see cref="Damage"/>). Da metà in
    /// giù l'auto perde potenza e fuma, sempre di più (poi anche fiammelle); a zero va pianissimo e ogni tanto sterza
    /// da sola. Negli urti violentissimi perde una ruota (al massimo due), che resta per un po' sull'asfalto.
    /// </summary>
    public float Health { get; private set; } = 1f;
    public const float WornFrom = 0.5f;          // da qui in giù si perde potenza e si fuma
    private const float FlamesFrom = 0.2f;       // da qui in giù, col fumo, anche fiammelle dal vano motore
    private const float MinPerformance = 0.12f;  // a vita zero: quota di velocità massima e spinta che resta
    private const float DamageFrom = 1.2f;       // u/s: sotto questa velocità d'impatto niente danni
    private const float DamagePerUnit = 0.04f;   // vita persa per ogni u/s d'impatto oltre DamageFrom
    private const float Movable = 0.6f;          // gli oggetti che si spostano (rocce, cespugli, pali) fanno meno danni
    private const float WheelOffImpact = 8f;     // u/s: un urto così (o più) stacca la ruota più vicina al colpo
    private const int MaxLostWheels = 2;
    private const float LostWheelPerformance = 0.3f; // potenza persa per ogni ruota che manca
    private const float LooseWheelLife = 40f;    // secondi in cui la ruota staccata resta per terra

    /// <summary>Quanta potenza resta: piena fino a metà vita, poi cala linearmente fino a <see cref="MinPerformance"/>; meno ancora senza ruote.</summary>
    public float Performance =>
        (Health >= WornFrom ? 1f : Noise.Lerp(MinPerformance, 1f, Health / WornFrom)) * (1f - LostWheelPerformance * LostWheels);

    /// <summary>Quanto è malridotta oltre la metà (0 a metà vita o più, 1 a vita zero): fumo e perdita di potenza.</summary>
    public float Wear => Health >= WornFrom ? 0f : 1f - Health / WornFrom;

    /// <summary>A vita zero l'auto ha bisogno di manutenzione.</summary>
    public bool NeedsService => Health <= 0.001f;

    /// <summary>Le ruote staccate (stesso ordine delle ruote del modello) e quante sono.</summary>
    private readonly bool[] _missing;
    public int LostWheels { get; private set; }

    /// <summary>Test: vita di partenza.</summary>
    public void SetHealthForTest(float health) => Health = Math.Clamp(health, 0f, 1f);

    /// <summary>
    /// Un urto a velocità <paramref name="impact"/> (u/s): toglie vita, in proporzione (<paramref name="scale"/> per gli
    /// urti più morbidi). Se è violentissimo si stacca la ruota più vicina a <paramref name="at"/> (punto del colpo).
    /// </summary>
    public void Damage(float impact, float scale = 1f, Vector3? at = null)
    {
        float loss = MathF.Max(0f, impact - DamageFrom) * DamagePerUnit * scale;
        if (loss > 0f)
        {
            Health = MathF.Max(0f, Health - loss);
            Mark(at, impact * scale); // graffio o ammaccatura dove ha preso
        }
        if (impact * scale >= WheelOffImpact) LoseWheel(at, impact * scale);
    }

    /// <summary>Una ruota staccata che rotola via, rimbalza, si adagia sull'asfalto e dopo un po' sparisce.</summary>
    private sealed class LooseWheel
    {
        public Mesh Mesh = null!;
        public Vector3 Pos, Vel;
        public float Radius, Yaw, Spin, SpinRate, Lean, Age;
    }
    private readonly List<LooseWheel> _loose = new();

    /// <summary>Stacca la ruota più vicina al colpo (a caso se non si sa dove), se ne mancano meno di due.</summary>
    private void LoseWheel(Vector3? at, float violence)
    {
        if (LostWheels >= MaxLostWheels) return;
        Matrix4x4 root = RootMatrix;
        int pick = -1;
        float best = float.MaxValue;
        for (int i = 0; i < _model.WheelCount; i++)
        {
            if (_missing[i]) continue;
            var w = Vector3.Transform(_model.Wheel(i).At, root);
            float d = at is { } p ? Vector2.DistanceSquared(new Vector2(w.X, w.Z), new Vector2(p.X, p.Z)) : DamageRng.NextSingle();
            if (d < best) { best = d; pick = i; }
        }
        if (pick < 0) return;
        _missing[pick] = true;
        LostWheels++;
        var (mesh, local, radius) = _model.Wheel(pick);
        Vector3 pos = Vector3.Transform(local, root);
        // Schizza via di lato (dalla sua parte), in alto, con un po' della velocità dell'auto
        Vector3 outward = Side * (local.X < 0f ? -1f : 1f);
        float kick = Math.Clamp(violence * 0.25f, 2f, 5f);
        _loose.Add(new LooseWheel
        {
            Mesh = mesh, Pos = pos, Radius = radius * Scale,
            Vel = Velocity * 0.6f + outward * kick + new Vector3(0f, 2.5f + DamageRng.NextSingle() * 1.5f, 0f),
            Yaw = Yaw, SpinRate = 8f + DamageRng.NextSingle() * 10f,
        });
        Console.WriteLine($"Persa una ruota (ne mancano {LostWheels})");
    }

    /// <summary>Le ruote staccate: volano, rimbalzano, rotolano piano fino a cadere di piatto; dopo un po' spariscono.</summary>
    private void UpdateLooseWheels(float dt, WorldMap world, Particles fx)
    {
        for (int i = _loose.Count - 1; i >= 0; i--)
        {
            var w = _loose[i];
            w.Age += dt;
            if (w.Age > LooseWheelLife) { _loose.RemoveAt(i); continue; }
            w.Vel.Y -= 12f * dt;
            Vector3 before = w.Pos;
            w.Pos += w.Vel * dt;
            // Contro un muro o un ostacolo rimbalza indietro
            if (!world.IsWalkable(w.Pos with { Y = before.Y }, 0.05f) && world.IsWalkable(before, 0.05f))
            {
                w.Pos.X = before.X;
                w.Pos.Z = before.Z;
                w.Vel.X *= -0.4f;
                w.Vel.Z *= -0.4f;
            }
            float lying = Noise.Smooth(0.4f, 1f, w.Lean / (MathF.PI * 0.5f));
            // A terra: il centro sta a un raggio d'altezza in piedi, a mezza larghezza quando è coricata
            float rest = world.GroundHeight(w.Pos) + Noise.Lerp(w.Radius, 0.07f, lying);
            if (w.Pos.Y < rest)
            {
                w.Pos.Y = rest;
                if (w.Vel.Y < -2f) fx.Dust(w.Pos with { Y = rest - w.Radius * 0.8f }, 2);
                w.Vel.Y = MathF.Abs(w.Vel.Y) * 0.35f;
                if (w.Vel.Y < 0.4f) w.Vel.Y = 0f;
                // Rotolando perde velocità e piano piano si inclina fino a cadere su un fianco
                float slow = MathF.Exp(-1.4f * dt);
                w.Vel.X *= slow;
                w.Vel.Z *= slow;
                w.SpinRate *= slow;
                float rolling = MathF.Min(1f, new Vector2(w.Vel.X, w.Vel.Z).Length() / 4f);
                w.Lean = MathF.Min(MathF.PI * 0.5f, w.Lean + dt * (0.3f + 2.5f * (1f - rolling)));
            }
            w.Spin += w.SpinRate * dt * (1f - lying);
        }
    }

    /// <summary>Le ruote staccate da disegnare (nella stessa scala dell'auto).</summary>
    private void CollectLooseWheels(List<DrawItem> items)
    {
        foreach (var w in _loose)
            items.Add(new DrawItem(w.Mesh, Matrix4x4.CreateScale(Scale) // (la mesh ha il centro nel mozzo)
                                           * Matrix4x4.CreateRotationX(w.Spin)
                                           * Matrix4x4.CreateRotationZ(w.Lean) * Matrix4x4.CreateRotationY(w.Yaw)
                                           * Matrix4x4.CreateTranslation(w.Pos)));
    }

    // ------------------------------------------------------------------ dal meccanico

    /// <summary>Le gomme montate (si cambiano dal meccanico).</summary>
    public TyreType Tyres { get; private set; } = TyreType.Stradali;

    /// <summary>Fondo su cui si viaggia, per le gomme.</summary>
    private enum Ground { Paved, Dirt, Grass, Snow }

    /// <summary>
    /// Velocità massima e tenuta (quanto in fretta la marcia segue il muso: sotto 1 si scivola) per gomme e fondo.
    /// Le stradali sono quelle di sempre (1 dappertutto); le altre guadagnano dove sono fatte per andare e perdono altrove.
    /// </summary>
    private static (float Speed, float Grip) TyreFactors(TyreType t, Ground g) => (t, g) switch
    {
        (TyreType.Sportive, Ground.Paved) => (1.12f, 1.4f),
        (TyreType.Sportive, Ground.Dirt) => (0.85f, 0.4f),
        (TyreType.Sportive, Ground.Grass) => (0.75f, 0.3f),
        (TyreType.Sportive, Ground.Snow) => (0.85f, 0.25f),
        (TyreType.Fuoristrada, Ground.Paved) => (0.92f, 0.9f),
        (TyreType.Fuoristrada, Ground.Dirt) => (1.1f, 1.3f),
        (TyreType.Fuoristrada, Ground.Grass) => (1.15f, 1.3f),
        (TyreType.Fuoristrada, Ground.Snow) => (1.0f, 1.0f),
        (TyreType.Invernali, Ground.Paved) => (0.97f, 0.95f),
        (TyreType.Invernali, Ground.Snow) => (1.1f, 1.5f),
        _ => (1f, 1f),
    };

    private float _tyreSpeed = 1f, _tyreGrip = 1f, _groundTimer;

    /// <summary>Ogni tanto guarda su che fondo si è (asfalto, sterrato, prato, neve) e aggiorna l'effetto delle gomme.</summary>
    private void UpdateTyreGrip(WorldMap world, float dt)
    {
        if ((_groundTimer -= dt) > 0f) return;
        _groundTimer = 0.2f;
        Ground ground;
        if (Terrain.BiomeAt(Position.X, Position.Z) == Biome.Snowy) ground = Ground.Snow; // la neve, dappertutto lassù
        else if (world.BridgeUnder(Position) != null) ground = Ground.Paved;
        else if (Airport.Current?.Paved(new Vector2(Position.X, Position.Z)) == true) ground = Ground.Paved; // piste e piazzale
        else ground = world.SurfaceAt(Position) switch
        {
            RoadKind.Dirt => Ground.Dirt,
            null => Ground.Grass,
            _ => Ground.Paved,
        };
        (_tyreSpeed, _tyreGrip) = TyreFactors(Tyres, ground);
    }

    /// <summary>Il modello si rifà (colore o gomme nuove): le ruote perse tornano tutte al loro posto.</summary>
    private void RebuildModel()
    {
        var style = _model.Style;
        _model.Dispose();
        _model = new CarModel(_gl, Paint, style, tyres: Tyres);
        Array.Clear(_missing);
        LostWheels = 0;
    }

    /// <summary>Dal meccanico: gomme nuove del tipo scelto, su tutte e quattro le ruote (anche quelle che mancavano).</summary>
    public void FitTyres(TyreType tyres)
    {
        Tyres = tyres;
        RebuildModel();
        _groundTimer = 0f;
    }

    /// <summary>Dal meccanico: riparazione completa. Vita piena (via fumo, fiamme e sterzo matto), ruote rimontate.</summary>
    public void Repair()
    {
        Health = 1f;
        _pull = 0f;
        if (LostWheels > 0) RebuildModel();
    }

    /// <summary>Dal meccanico: carrozzeria riverniciata del colore dato.</summary>
    public void Repaint(Vector3 paint)
    {
        Paint = paint;
        int lost = LostWheels;
        var missing = (bool[])_missing.Clone();
        RebuildModel();
        // (riverniciare non rimonta le ruote: restano quelle che mancavano)
        Array.Copy(missing, _missing, missing.Length);
        LostWheels = lost;
        // La vernice nuova copre graffi e ammaccature (la carrozzeria viene sistemata prima di verniciarla)
        _marks.Clear();
        _marksDirty = true;
    }

    // ------------------------------------------------------------------ graffi e ammaccature

    /// <summary>
    /// Un segno sulla carrozzeria: punto sulla superficie (coordinate del modello), normale verso fuori, direzione lungo
    /// la superficie (orizzontale), grandezza, se è un'ammaccatura (macchia scura col metallo graffiato dentro) o solo
    /// graffi, e un seme per la forma.
    /// </summary>
    private readonly record struct BodyMark(Vector3 At, Vector3 Normal, Vector3 Along, float Size, bool Dent, int Seed);

    private readonly List<BodyMark> _marks = new();
    private bool _marksDirty;
    private Mesh? _scratchMesh;
    private float _lastMarkAt = float.MinValue;
    private const int MaxMarks = 40;
    private const float DentFrom = 4f; // u/s: da qui l'urto ammacca, sotto graffia soltanto

    /// <summary>Test: <paramref name="count"/> segni a caso sulla carrozzeria (metà graffi, metà ammaccature).</summary>
    public void AddTestMarks(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _lastMarkAt = float.MinValue;
            Mark(null, i % 2 == 0 ? 2.5f + i * 0.3f : DentFrom + i * 0.4f);
        }
    }

    /// <summary>Quanti graffi e ammaccature ha la carrozzeria.</summary>
    public int Marks => _marks.Count;

    /// <summary>
    /// Un urto a velocità <paramref name="impact"/> lascia un segno sul lato della carrozzeria preso (davanti, dietro, a
    /// destra o a sinistra, vicino al punto <paramref name="at"/>; a caso se non si sa): graffi col metallo che si vede,
    /// e dai colpi più forti un'ammaccatura. Più forte l'urto, più grande il segno.
    /// </summary>
    private void Mark(Vector3? at, float impact)
    {
        if (_time - _lastMarkAt < 0.12f) return; // (un urto solo, non un segno per ogni fotogramma di contatto)
        _lastMarkAt = _time;
        var (y0, y1, bot, top, zc) = _model.Shell;
        var rng = DamageRng;
        // Il punto dell'urto nel sistema del modello
        Vector3 local;
        if (at is { } p && Matrix4x4.Invert(RootMatrix, out var inv)) local = Vector3.Transform(p, inv);
        else local = new Vector3(rng.NextSingle() * 2f - 1f, 0f, (rng.NextSingle() * 2f - 1f) * 2f) * new Vector3(bot.X, 0f, bot.Y);
        float y = Noise.Lerp(y0 + 0.07f, y1 - 0.05f, rng.NextSingle());
        float t = (y - y0) / (y1 - y0);
        float hx = Noise.Lerp(bot.X, top.X, t), hz = Noise.Lerp(bot.Y, top.Y, t);
        float dz = local.Z - zc;
        BodyMark mark;
        float size = Math.Clamp(0.06f + impact * 0.022f, 0.07f, 0.3f);
        bool dent = impact >= DentFrom;
        if (MathF.Abs(local.X) / hx >= MathF.Abs(dz) / hz)
        {
            // Su un fianco
            float sx = local.X >= 0f ? 1f : -1f;
            float z = zc + Math.Clamp(dz, -hz + size * 0.6f, hz - size * 0.6f);
            float lean = (bot.X - top.X) / (y1 - y0); // il fianco rientra salendo: la normale guarda un po' in su
            mark = new BodyMark(new Vector3(sx * (hx + 0.004f), y, z), Vector3.Normalize(new Vector3(sx, lean, 0f)), Vector3.UnitZ, size, dent, rng.Next());
        }
        else
        {
            // Davanti o dietro (sopra il paraurti)
            float sz = dz >= 0f ? 1f : -1f;
            float yy = MathF.Max(y, y0 + 0.14f);
            float x = Math.Clamp(local.X, -hx + size * 0.6f, hx - size * 0.6f);
            float tt = (yy - y0) / (y1 - y0), hzz = Noise.Lerp(bot.Y, top.Y, tt), lean = (bot.Y - top.Y) / (y1 - y0);
            mark = new BodyMark(new Vector3(x, yy, zc + sz * (hzz + 0.004f)), Vector3.Normalize(new Vector3(0f, lean, sz)), Vector3.UnitX, size, dent, rng.Next());
        }
        if (_marks.Count >= MaxMarks) _marks.RemoveAt(0);
        _marks.Add(mark);
        _marksDirty = true;
    }

    /// <summary>I segni sulla carrozzeria, nella posa della scocca (si rifà la mesh quando cambiano).</summary>
    private void CollectScratches(List<DrawItem> items, Matrix4x4 body)
    {
        if (_marksDirty)
        {
            _marksDirty = false;
            _scratchMesh?.Dispose();
            _scratchMesh = _marks.Count > 0 ? BuildScratches() : null;
        }
        if (_scratchMesh != null) items.Add(new DrawItem(_scratchMesh, body, CastShadow: false));
    }

    private Mesh BuildScratches()
    {
        var mb = new MeshBuilder();
        var metal = new Vector3(0.74f, 0.75f, 0.78f);
        var bare = new Vector3(0.56f, 0.57f, 0.60f);
        foreach (var m in _marks)
        {
            var rng = new Random(m.Seed);
            Vector3 n = m.Normal, u = m.Along, v = Vector3.Cross(n, u);
            if (v.Y < 0f) v = -v; // (v verso l'alto)
            // Quadrilatero nel piano del segno, girato verso fuori qualunque sia l'ordine
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 col)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f) (b, d) = (d, b);
                mb.AddQuad(a, b, c, d, col);
            }
            if (m.Dent)
            {
                // L'ammaccatura: una macchia di vernice più scura, irregolare (sei lati di raggio diverso)
                var center = m.At + n * 0.002f;
                var dark = Paint * 0.5f;
                var rim = new Vector3[6];
                for (int i = 0; i < 6; i++)
                {
                    float a = i * MathF.Tau / 6f + rng.NextSingle() * 0.4f;
                    float r = m.Size * (0.38f + rng.NextSingle() * 0.22f);
                    rim[i] = center + (u * MathF.Cos(a) * 1.3f + v * MathF.Sin(a) * 0.8f) * r;
                }
                for (int i = 0; i < 6; i++)
                {
                    var a = center; var b = rim[i]; var c = rim[(i + 1) % 6];
                    if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f) (b, c) = (c, b);
                    mb.AddTriangle(a, b, c, dark);
                }
            }
            // I graffi: righe sottili di metallo che si vede, quasi orizzontali (strisciate)
            int lines = m.Dent ? 3 + rng.Next(3) : 2 + rng.Next(3);
            for (int i = 0; i < lines; i++)
            {
                float ang = (rng.NextSingle() - 0.5f) * 0.6f;
                Vector3 dir = u * MathF.Cos(ang) + v * MathF.Sin(ang), side = Vector3.Normalize(Vector3.Cross(n, dir));
                float len = m.Size * (0.5f + rng.NextSingle() * 0.7f), wid = 0.008f + rng.NextSingle() * 0.012f;
                var c0 = m.At + n * 0.005f + u * ((rng.NextSingle() - 0.5f) * m.Size * 0.5f) + v * ((rng.NextSingle() - 0.5f) * m.Size * 0.4f);
                var a0 = c0 - dir * len * 0.5f; var a1 = c0 + dir * len * 0.5f;
                Quad(a0 - side * wid, a1 - side * wid * 0.4f, a1 + side * wid * 0.4f, a0 + side * wid, i % 2 == 0 ? metal : bare);
            }
        }
        return mb.Build(_gl);
    }

    // ------------------------------------------------------------------ salto dal ponticello

    private const float JumpSpeed = 7f;    // u/s: passando il colmo di un ponte più forte di così si stacca da terra
    private const float JumpLead = 0.18f;   // ci si stacca quando al colmo manca questa quota della lunghezza del ponte
    private const float JumpLift = 0.55f;  // spinta verso l'alto per ogni u/s oltre JumpSpeed
    private const float Gravity = 14f;     // un po' più della vera: salto breve e deciso, da gioco
    private bool _airborne;
    private float _vy;                     // velocità verticale in volo
    private Bridge? _onBridge;             // il ponte su cui si era al passo prima, e dove lungo il ponte
    private float _bridgeAlong;

    /// <summary>In volo, staccata da terra (salto dal ponticello).</summary>
    public bool Airborne => _airborne;

    /// <summary>
    /// Quota dell'auto: di solito segue il terreno (morbida). Arrivando al colmo di un ponticello in velocità si stacca
    /// da terra poco prima del punto più alto, con una spinta verso l'alto che cresce con la velocità, vola, e riatterra con un tonfo (polvere, un
    /// rimbalzino se cade forte, e un po' di danno se cade da alto).
    /// </summary>
    private void UpdateHeight(float dt, WorldMap world, Particles fx)
    {
        float ground = world.GroundHeight(Position);
        var bridge = world.BridgeUnder(Position);
        if (!_airborne && bridge != null && bridge == _onBridge)
        {
            // Lo stacco avviene poco prima del colmo (mentre la rampa sale ancora), in qualunque verso si attraversi:
            // quando la distanza dal colmo, davanti, scende sotto JumpLead
            float along = bridge.Along(Position);
            float pace = MathF.Abs(_speed);
            float travel = MathF.Sign(along - _bridgeAlong);
            float lead = MathF.Max(0.9f, bridge.Span * JumpLead);
            float aheadNow = -along * travel, aheadBefore = -_bridgeAlong * travel; // distanza dal colmo davanti a sé
            if (pace > JumpSpeed && travel != 0f && aheadBefore > lead && aheadNow <= lead && aheadNow > -lead)
            {
                _airborne = true;
                _vy = 1.2f + (pace - JumpSpeed) * JumpLift;
            }
        }
        _onBridge = bridge;
        _bridgeAlong = bridge?.Along(Position) ?? 0f;

        if (!_airborne)
        {
            Position.Y = Noise.Lerp(Position.Y, ground, Noise.Damp(25f, dt));
            return;
        }
        _vy -= Gravity * dt;
        Position.Y += _vy * dt;
        if (Position.Y > ground) return;
        // Atterraggio
        Position.Y = ground;
        float fall = -_vy;
        foreach (float sx in new[] { -0.42f, 0.42f })
            foreach (float sz in new[] { -0.5f, 0.5f })
                fx.Dust(Vector3.Transform(new Vector3(sx, 0.05f, sz), RootMatrix), fall > 4f ? 2 : 1);
        if (fall > 5f) Damage(fall, 0.5f); // tonfo da alto: qualche danno
        if (fall > 3.5f) _vy = fall * 0.22f; // rimbalzino
        else { _airborne = false; _vy = 0f; }
    }

    private static readonly Random DamageRng = new();
    private float _pull, _pullTimer = 2f; // a vita zero: sterzata non comandata (verso e durata) e attesa della prossima
    private float _engineSmoke; // attesa del prossimo sbuffo di fumo (davanti in basso e dietro)
    private float _flameTimer;  // attesa della prossima fiammella
    private float _sparkTimer;  // attesa delle prossime scintille dei mozzi senza ruota

    /// <summary>Spinta ricevuta da un urto (velocità sul piano): si somma al rimbalzo e si smorza da sola.</summary>
    public void Shove(Vector2 velocity)
    {
        _knock += new Vector3(velocity.X, 0f, velocity.Y);
        if (_knock.Length() > BounceMax) _knock = Vector3.Normalize(_knock) * BounceMax;
    }

    // Il treno in corsa che prende l'auto la sbalza via: quasi alla sua velocità in avanti più una buona parte di lato
    // (così esce dal binario invece di farsi spingere a lungo), e la fa girare tanto più quanto è presa lontano dal centro
    public const float TrainThrow = 1.12f;         // quota della velocità del treno, in avanti
    public const float TrainSide = 0.7f;           // quota della velocità del treno, di lato
    public const float TrainSpinMax = 7f;          // rad/s

    /// <summary>
    /// Presa dal muso del treno (direzione <paramref name="dir"/>, velocità <paramref name="speed"/>) nel punto
    /// <paramref name="at"/>, verso il lato <paramref name="away"/>. Restituisce la violenza dell'urto (0..1).
    /// </summary>
    public float TrainStrike(Vector2 dir, float speed, Vector2 at, Vector2 away, Particles fx)
    {
        Vector2 before = new(Velocity.X, Velocity.Z);
        Vector2 v = dir * (speed * TrainThrow) + away * (speed * TrainSide);
        _knock = new Vector3(v.X, 0f, v.Y);
        _speed = 0f;
        _travelYaw = Yaw;
        _stun = 1f;
        float trainHit = Math.Clamp((v - before).Length() / 9f, 0f, 1f);
        Health = MathF.Max(0f, Health - 0.2f - 0.45f * trainHit); // preso dal treno
        if (trainHit > 0.35f) LoseWheel(new Vector3(at.X, Position.Y, at.Y), 20f);
        if (trainHit > 0.8f) LoseWheel(new Vector3(at.X, Position.Y, at.Y), 20f);
        Vector2 hit = v - before;
        // La rotazione viene dalla spinta in avanti del muso (quella di lato è l'auto che scivola via)
        SpinFrom(at, dir * (speed * TrainThrow * CarMass), TrainSpinMax);
        var where = new Vector3(at.X, Position.Y + 0.6f, at.Y);
        fx.Shards(where, v, v.Length());
        fx.Dust(where with { Y = Position.Y + 0.2f }, 6);
        return Math.Clamp(hit.Length() / 9f, 0f, 1f);
    }

    /// <summary>Spostamento immediato (per uscire dall'ingombro di chi la urta), solo se lì c'è posto.</summary>
    public bool Nudge(WorldMap world, Vector2 by)
    {
        var to = Position + new Vector3(by.X, 0f, by.Y);
        if (!Fits(world, to, Yaw)) return false;
        Position = to;
        return true;
    }

    public Car(GL gl, Vector3 position, float yaw, Vector3? paint = null, BodyStyle style = BodyStyle.Hatch)
    {
        Position = position;
        Yaw = yaw;
        _travelYaw = yaw;

        Paint = paint ?? new Vector3(0.92f, 0.26f, 0.22f);
        _gl = gl;
        _model = new CarModel(gl, Paint, style);
        _missing = new bool[_model.WheelCount];
        (HalfWidth, HalfLength) = VehicleBox.Size(style);
        _topSpeed = style == BodyStyle.Tractor ? 4.5f : style == BodyStyle.Sport ? 16f : FastSpeed;
    }

    // ------------------------------------------------------------------ guida

    private static Vector3 Flat(Vector3 v) => new(v.X, 0, v.Z);
    /// <summary>
    /// Angolo massimo delle ruote nella guida da tastiera: tale che l'auto ruoti al più di una velocità
    /// angolare che cala con la velocità (2.6 rad/s a passo d'uomo, 0.75 a piena velocità). Da fermi
    /// o quasi resta lo sterzo pieno, quindi le manovre lente sono strette e pronte.
    /// </summary>
    private float ManualSteerLimit
    {
        get
        {
            float v = MathF.Abs(_speed);
            if (v < 0.5f) return MaxSteer;
            float turnRate = Noise.Lerp(TurnRateSlow, TurnRateFast, MathF.Pow(MathF.Min(v / FastSpeed, 1f), 0.7f));
            return MathF.Min(MaxSteer, MathF.Atan(WheelBase * turnRate / v));
        }
    }

    // ------------------------------------------------------------------ spinta degli oggetti
    // Rocce e cespugli non fermano l'auto di colpo: vengono spinti via secondo la loro massa (la roccia pesa in
    // proporzione al volume, il cespuglio poco) e l'auto perde la velocità che cede all'oggetto.
    private const float CarMass = 1.5f;

    // ------------------------------------------------------------------ rimbalzo negli urti
    // Contro un ostacolo fisso (albero, muro, treno, riva) o molto pesante (una grossa roccia) l'auto rimbalza via
    // con una velocità proporzionale a quella d'impatto (la parte diretta contro l'ostacolo). Il rimbalzo è una
    // velocità a parte (_knock) che si somma alla marcia e si smorza da sola, come gomme che strisciano.
    private const float BounceRestitution = 0.7f;  // quota della velocità d'impatto restituita
    private const float BounceMinImpact = 1.5f;    // sotto questa velocità d'impatto niente rimbalzo (appoggiarsi non fa saltellare)
    private const float BounceMax = 9f;            // tetto della velocità di rimbalzo
    private const float KnockFriction = 4f;        // unità/s²: rallentamento del rimbalzo
    private Vector3 _knock;
    private float _stun; // dopo un urto, per un attimo il gas non spinge (altrimenti rimanderebbe subito l'auto contro il muro)

    // Rotazione negli urti: un colpo lontano dal centro (uno spigolo del muso, la coda) fa girare l'auto su se stessa,
    // momento dell'impulso sul momento d'inerzia; un frontale pieno resta dritto. La rotazione si smorza da sola
    // (gomme che strisciano) e intanto l'aderenza cala, così l'auto gira davvero invece di cambiare strada.
    private const float SpinGain = 0.55f;          // quota del momento che diventa rotazione (il resto va in attrito)
    private const float SpinMax = 5f;              // rad/s
    private const float SpinFriction = 3.5f;       // rad/s²
    private const float SpinDamp = 1.2f;           // 1/s: più gira, più si frena
    private float _hitSpin;
    private static float Inertia => CarMass * ((2f * (HullOffset + HullRadius)) * (2f * (HullOffset + HullRadius)) + 4f * HullRadius * HullRadius) / 12f;

    /// <summary>Un impulso (massa × velocità, sul piano) ricevuto nel punto <paramref name="at"/>: ne viene la rotazione.</summary>
    private void SpinFrom(Vector2 at, Vector2 impulse, float max = SpinMax)
    {
        Vector2 arm = at - new Vector2(Position.X, Position.Z);
        float torque = arm.X * impulse.Y - arm.Y * impulse.X;
        float add = -torque / Inertia * SpinGain;
        if (MathF.Abs(add) < 0.15f) return;
        _hitSpin = Math.Clamp(_hitSpin + add, -max, max);
        // Girando su se stessa l'auto non tiene la strada: l'aderenza cala in proporzione e poi torna piano
        _grip = MathF.Min(_grip, Noise.Lerp(GripFull, GripDrift, Math.Clamp(MathF.Abs(_hitSpin) / 2.5f, 0f, 1f)));
    }

    /// <summary>Il cerchio della carrozzeria in <paramref name="c"/> sta su terreno libero?</summary>
    private static bool Free(WorldMap world, Vector3 c) =>
        world.IsWalkable(c, HullRadius) && !Railway.Current.OnPlatform(new Vector2(c.X, c.Z), HullRadius);

    /// <summary>
    /// Normale (orizzontale, verso l'esterno) dell'ostacolo che blocca l'auto nella posa tentata: per ogni cerchio
    /// bloccato si cercano tutt'intorno le direzioni libere e se ne fa la media. Qualunque sia l'ostacolo (cerchio,
    /// muro ruotato, treno, acqua) la media punta dalla parte in cui c'è posto. Null se non la si trova.
    /// </summary>
    private static Vector3? ObstacleNormal(WorldMap world, Vector3 pos, float yaw)
    {
        Vector3 f = Dir(yaw) * HullOffset, sum = Vector3.Zero;
        foreach (var c in new[] { pos + f, pos - f })
        {
            if (Free(world, c)) continue;
            foreach (float reach in new[] { 0.25f, 0.5f })
            {
                Vector3 local = Vector3.Zero;
                for (int i = 0; i < 16; i++)
                {
                    float a = i * MathF.Tau / 16f;
                    Vector3 d = new(MathF.Sin(a), 0f, MathF.Cos(a));
                    if (Free(world, c + d * reach)) local += d;
                }
                if (local.LengthSquared() > 1e-4f) { sum += Vector3.Normalize(local); break; }
            }
        }
        return sum.LengthSquared() > 1e-4f ? Vector3.Normalize(sum) : null;
    }

    /// <summary>Rimbalzo contro un ostacolo fisso: <paramref name="velocity"/> è la velocità con cui ci si è andati contro.</summary>
    private bool Bounce(WorldMap world, Particles fx, Vector3 tried, float yaw, Vector3 velocity)
    {
        if (ObstacleNormal(world, tried, yaw) is not { } n) return false;
        float impact = -Vector3.Dot(velocity, n); // quanto si andava dritti contro l'ostacolo
        if (impact < BounceMinImpact) return false;
        Damage(impact, 1f, Position - n * (HullOffset + HullRadius));
        // La marcia perde la parte diretta contro l'ostacolo (tutta se lo si prende in pieno, poca di striscio),
        // altrimenti continuerebbe a spingere l'auto contro il muro annullando il rimbalzo
        Vector3 drive = Dir(_travelYaw) * MathF.Sign(_speed);
        float into = MathF.Max(0f, -Vector3.Dot(drive, n));
        _speed *= (1f - into) * (1f - into);
        _stun = Math.Clamp(impact * 0.05f, 0.15f, 0.5f);
        // Del rimbalzo precedente resta solo la parte lungo il muro; quella nuova è proporzionale all'impatto
        _knock = _knock - n * Vector3.Dot(_knock, n) + n * MathF.Min(impact * BounceRestitution, BounceMax);
        // Il colpo arriva nel cerchio che tocca: preso di spigolo fa girare l'auto
        Vector3 f = Dir(yaw) * HullOffset, at = Vector3.Zero;
        int touching = 0;
        foreach (var c in new[] { tried + f, tried - f })
            if (!Free(world, c)) { at += c - n * HullRadius; touching++; }
        if (touching > 0)
        {
            at = at / touching - (tried - Position); // riportato sulla posa attuale
            SpinFrom(new Vector2(at.X, at.Z), new Vector2(n.X, n.Z) * (impact * (1f + BounceRestitution) * CarMass));
        }
        fx.Dust(Position - n * (HullOffset + HullRadius) * 0.8f + new Vector3(0f, 0.3f, 0f), impact > 6f ? 5 : 3);
        return true;
    }

    private Vector3 PushObstacles(WorldMap world, Particles fx, Vector3 step, float newYaw, float dt)
    {
        float len = step.Length();
        if (len < 1e-5f || dt <= 0f) return step;
        Vector2 velocity = new Vector2(step.X, step.Z) / dt;
        Vector3 next = Position + step, f = Dir(newYaw) * HullOffset;
        float hardest = 0f;
        Vector3 where = default;
        // Sbarre del passaggio a livello: prese abbastanza forte si spezzano (l'auto perde un po' di velocità)
        if (Trains.Current is { } trains)
            foreach (var c in new[] { next + f, next - f })
                if (trains.BreakArms(new Vector2(c.X, c.Z), HullRadius, velocity, out var at))
                {
                    fx.Shards(at, velocity, velocity.Length());
                    velocity *= 0.85f;
                    Damage(4f, 0.5f); // sbarra spezzata: un colpetto
                    hardest = MathF.Max(hardest, 1.5f);
                    where = at;
                }
        foreach (var c in new[] { next + f, next - f })
        {
            Vector2 before = velocity;
            float hit = world.PushMovables(c, HullRadius, ref velocity, CarMass, out var contact);
            if (hit > hardest) { hardest = hit; where = contact; }
            if (hit > 0f) { SpinFrom(new Vector2(contact.X, contact.Z), (velocity - before) * CarMass); Damage(hit, Movable, contact); } // rocce, cespugli, pali: più morbidi
        }
        // Gli altri veicoli (traffico e auto parcheggiate): si spostano o rimbalzano secondo la loro massa (un trattore
        // quasi non si muove); l'urto si calcola tra i rettangoli veri delle carrozzerie
        if (Traffic.Current is { } traffic)
        {
            Vector2 before = velocity;
            float hit = traffic.PushBox(this, BoxAt(next, newYaw), ref velocity, CarMass, world, out var contact);
            if (hit > hardest) { hardest = hit; where = contact; }
            if (hit > 0f) { SpinFrom(new Vector2(contact.X, contact.Z), (velocity - before) * CarMass); Damage(hit, 1f, contact); } // contro un altro veicolo
            // Come contro un muro: per un attimo il gas non spinge, altrimenti annullerebbe subito il rimbalzo
            if (hit > BounceMinImpact) _stun = MathF.Max(_stun, Math.Clamp(hit * 0.07f, 0.25f, 0.7f));
        }
        if (hardest > 0f && hardest > 1f) fx.Dust(where, hardest > 4f ? 4 : 2); // sbuffo di polvere nell'urto
        foreach (var (at, hitVel, speed) in world.TakeBroken()) fx.Shards(at, hitVel, speed); // palo abbattuto: schegge

        // La velocità ceduta all'oggetto si perde: il passo si accorcia (mai all'indietro)
        Vector2 dir = new Vector2(step.X, step.Z) / len;
        float along = Vector2.Dot(velocity, dir), kept = MathF.Max(0f, along) * dt;
        if (kept < len)
        {
            _speed *= kept / len;
            _knock *= kept / len;
            step *= kept / len;
        }
        // Un oggetto molto più pesante dell'auto la respinge: la velocità che torna indietro diventa rimbalzo
        if (along < 0f && velocity.Length() > BounceMinImpact * BounceRestitution)
        {
            _knock += new Vector3(velocity.X, 0f, velocity.Y);
            if (_knock.Length() > BounceMax) _knock = Vector3.Normalize(_knock) * BounceMax;
        }
        return step;
    }

    /// <summary>Sta scivolando di traverso in modo visibile.</summary>
    public bool Sliding => MathF.Abs(DriftAngle) > 0.15f;

    private static Vector3 Dir(float yaw) => new(MathF.Sin(yaw), 0, MathF.Cos(yaw));
    private Vector3 Forward => Dir(Yaw);
    private Vector3 Side => new(MathF.Cos(Yaw), 0, -MathF.Sin(Yaw)); // +X locale

    private static float MoveTowards(float v, float target, float maxDelta) =>
        MathF.Abs(target - v) <= maxDelta ? target : v + MathF.Sign(target - v) * maxDelta;

    // ------------------------------------------------------------------ portiere e ingombro (per chi va a piedi)

    /// <summary>Punto nell'abitacolo, dalla parte della portiera (<paramref name="side"/> +1 = sinistra, -1 = destra).</summary>
    public Vector3 SeatPoint(float side) => Position + Side * (side * 0.22f) + new Vector3(0, 0.12f, 0);

    /// <summary>Punto a terra fuori dalla portiera, dove scende il personaggio.</summary>
    public Vector3 DoorPoint(float side) => Position + Side * (side * 0.9f) + Forward * 0.05f;

    /// <summary>Un cerchio di raggio <paramref name="r"/> nel punto tocca la carrozzeria (il rettangolo vero)?</summary>
    public bool Blocks(Vector3 p, float r) => Box.CircleDepth(new Vector2(p.X, p.Z), r, out _) > 0f;

    /// <summary>L'auto (due cerchi, muso e coda) sta tutta su terreno libero in questa posa?</summary>
    private bool Fits(WorldMap world, Vector3 p, float yaw)
    {
        Vector3 f = Dir(yaw) * HullOffset;
        return world.IsWalkable(p + f, HullRadius) && world.IsWalkable(p - f, HullRadius)
            // mai dentro un altro veicolo (rettangoli veri: i cerchi lascerebbero sporgere gli angoli)
            && !(Traffic.Current?.Overlaps(BoxAt(p, yaw), this) ?? false)
            // sulle banchine delle stazioni si va solo a piedi
            && !Railway.Current.OnPlatform(new Vector2(p.X + f.X, p.Z + f.Z), HullRadius)
            && !Railway.Current.OnPlatform(new Vector2(p.X - f.X, p.Z - f.Z), HullRadius);
    }

    /// <summary>
    /// Sposta l'auto. Se la mossa è bloccata prova senza ruotare, poi devia il passo di angoli crescenti
    /// (proiettandolo) per scivolare lungo l'ostacolo qualunque sia la sua forma. Restituisce lo spostamento fatto.
    /// </summary>
    private float Move(WorldMap world, Vector3 step, float newYaw)
    {
        // Già incastrata (non dovrebbe succedere): si libera con un controllo più permissivo
        if (!Fits(world, Position, Yaw))
        {
            if (!world.IsWalkable(Position + step, 0.3f)) return 0f;
            // Dentro un altro veicolo ci si può solo allontanare, mai entrare di più
            if (Traffic.Current is { } t && t.Depth(BoxAt(Position + step, newYaw), this) > t.Depth(Box, this) + 1e-4f) return 0f;
            Position += step;
            Yaw = newYaw;
            return step.Length();
        }

        if (Fits(world, Position + step, newYaw)) { Position += step; Yaw = newYaw; return step.Length(); }
        if (Fits(world, Position + step, Yaw)) { Position += step; return step.Length(); }

        foreach (float a in new[] { 0.35f, 0.7f, 1.05f, 1.4f })
            foreach (float sign in new[] { 1f, -1f })
            {
                float c = MathF.Cos(a * sign), s = MathF.Sin(a * sign);
                var d = new Vector3(step.X * c + step.Z * s, 0, -step.X * s + step.Z * c) * MathF.Cos(a);
                if (Fits(world, Position + d, Yaw)) { Position += d; return d.Length(); }
            }
        return 0f;
    }

    /// <param name="drive">
    /// Guida "da gioco di auto": X = sterzo (-1 sinistra, +1 destra), Y = gas (+1) / freno e retro (-1).
    /// </param>
    public void Update(float dt, Vector2 drive, bool slow, WorldMap world, Particles fx)
    {
        _time += dt;
        _idleShake = Noise.Lerp(_idleShake, EngineOn ? 1f : 0f, Noise.Damp(6f, dt));
        UpdateTyreGrip(world, dt);
        float maxSpeed = (slow ? MathF.Min(SlowSpeed, _topSpeed) : _topSpeed) * Performance * _tyreSpeed; // malridotta, va più piano; e le gomme

        // --- Comandi: sterzo e gas. Niente aiuti: l'auto va dove la si guida.
        float wantSpeed = 0f;
        bool coasting = false;
        // Dopo l'inversione a U lo sterzo tenuto per farla non conta finché non lo si rilascia (altrimenti l'auto,
        // finito il giro, continuerebbe a girare)
        if (_steerLatch != 0f && MathF.Sign(drive.X) != _steerLatch) _steerLatch = 0f;
        if (_steerLatch != 0f) drive.X = 0f;
        _steerIn = Math.Clamp(drive.X, -1f, 1f);
        // A vita zero, in marcia, ogni tanto lo sterzo tira da una parte da solo per un attimo (lo sterzo è da rifare)
        if (NeedsService && MathF.Abs(_speed) > 0.3f)
        {
            _pullTimer -= dt;
            if (_pullTimer <= 0f)
            {
                bool start = _pull == 0f;
                _pull = start ? (DamageRng.Next(2) == 0 ? -1f : 1f) * (0.5f + 0.4f * DamageRng.NextSingle()) : 0f;
                _pullTimer = start ? 0.35f + 0.5f * DamageRng.NextSingle() : 2f + 3f * DamageRng.NextSingle();
            }
            _steerIn = Math.Clamp(_steerIn + _pull, -1f, 1f);
        }
        else _pull = 0f;
        // Senza una ruota l'auto tira dalla parte che manca (il mozzo striscia e frena quel lato): +X locale è a sinistra
        if (LostWheels > 0 && MathF.Abs(_speed) > 0.3f)
        {
            float drag = 0f;
            for (int i = 0; i < _missing.Length; i++)
                if (_missing[i]) drag -= MathF.Sign(_model.Wheel(i).At.X) * 0.14f;
            _steerIn = Math.Clamp(_steerIn + drag * MathF.Sign(_speed), -1f, 1f);
        }
        _gasIn = Math.Clamp(drive.Y, -1f, 1f);
        bool handbrake = Handbrake;
        // In derapata si sterza (e controsterza) di più: è così che la si guida
        float limit = ManualSteerLimit;
        if (handbrake || Sliding) limit = MathF.Max(limit, DriftSteer);
        float wantSteer = -_steerIn * limit; // sterzo a destra = rotazione oraria = yaw che diminuisce
        if (_gasIn > 0.1f)
        {
            // Gas dosabile (grilletto del controller; i tasti danno sempre tutto gas): a metà corsa, metà velocità.
            // Oltre quella velocità si rallenta da soli, senza frenare.
            wantSpeed = maxSpeed * Math.Clamp((_gasIn - 0.1f) / 0.8f, 0f, 1f);
            if (_speed > wantSpeed) coasting = true;
        }
        else if (_gasIn < -0.1f)
        {
            // Prima frena; a veicolo del tutto fermo, tenendo premuto, entra da sola la retro
            if (_speed > 0.3f) { _brakeToStop = true; _stopHold = 0f; }
            if (_brakeToStop && MathF.Abs(_speed) < 0.05f && (_stopHold += dt) >= ReverseDelay) _brakeToStop = false;
            wantSpeed = _speed > 0.05f || _brakeToStop ? 0f : -ReverseSpeed;
        }
        else coasting = true; // senza gas l'auto rallenta da sola, senza accendere gli stop
        if (_gasIn >= -0.1f) _brakeToStop = false;
        if (handbrake) { wantSpeed = 0f; coasting = true; }
        if (_stun > 0f) { _stun -= dt; wantSpeed = 0f; coasting = true; } // appena rimbalzati: il motore non spinge

        // --- Ruote che sterzano progressivamente, accelerazione e frenata lineari
        // Le ruote arrivano a fine corsa in un tempo che cresce con la velocità: pronte da fermi, calme in velocità
        bool turningIn = MathF.Abs(wantSteer) > MathF.Abs(_steer) && wantSteer * _steer >= 0f;
        float ramp = Noise.Lerp(SteerRampSlow, SteerRampFast, MathF.Min(MathF.Abs(_speed) / FastSpeed, 1f));
        float steerRate = turningIn ? ManualSteerLimit / ramp : MathF.Max(MathF.Abs(_steer), ManualSteerLimit) / SteerReturn;
        if (handbrake || Sliding) steerRate = MathF.Max(steerRate, DriftSteerRate);
        _steer = MoveTowards(_steer, wantSteer, steerRate * dt);
        bool braking = MathF.Abs(wantSpeed) < MathF.Abs(_speed) - 0.05f || wantSpeed * _speed < 0f;
        float prevSpeed = _speed;
        // In avanti la spinta viene dal cambio: marcia, curva di coppia e pausa durante la cambiata
        float push = Accel;
        if (!braking && !coasting && wantSpeed > 0f && _speed >= -0.05f)
            push = _shiftTimer > 0f ? 0f : GearPower[Gear - 1] * TorqueCurve(GearRpm(Gear)) * Performance;
        // Freno tenuto premuto in corsa (in avanti): dopo un attimo le ruote si bloccano
        bool brakePedal = _gasIn < -0.1f && _speed > 0.3f;
        _brakeHold = brakePedal ? _brakeHold + dt : 0f;
        WheelsLocked = brakePedal && _brakeHold > BrakeLockTime && _speed > 1f;
        if (_manoeuvre == Manoeuvre.None)
        {
            _speed = MoveTowards(_speed, wantSpeed, (coasting ? Coast : braking ? (WheelsLocked ? BrakeLocked : Brake) : push) * dt);
            if (handbrake) _speed = MoveTowards(_speed, 0f, HandbrakeDecel * dt);
            // Di traverso le gomme strisciano e frenano, tanto più quanto è ampio l'angolo
            _speed = MoveTowards(_speed, 0f, MathF.Abs(MathF.Sin(DriftAngle)) * DriftScrub * dt);
        }
        UpdateGearbox(dt);
        _accel = (_speed - prevSpeed) / MathF.Max(dt, 1e-4f);
        // Contro un ostacolo il motore non "tira": il suono resta al minimo, legato alla velocità vera
        bool onGas = !braking && wantSpeed != 0f && _shiftTimer <= 0f && _blockedTimer <= 0f && _manoeuvre == Manoeuvre.None;
        Throttle = Noise.Lerp(Throttle, onGas ? 1f : 0f, Noise.Damp(onGas ? 6f : 18f, dt));
        if (_blockedTimer > 0f) Throttle = 0f;
        // Giri: dalla velocità nella marcia inserita; in partenza col gas il motore sale un po' (convertitore)
        float rpm = Gear < 0 ? MathF.Abs(_speed) / ReverseSpeed * 0.8f : GearRpm(Gear);
        Rpm = MathF.Max(rpm, IdleRpm + (_blockedTimer > 0f ? 0f : 0.2f * Throttle));

        // --- Freno a mano: il posteriore perde aderenza subito (vedi la fisica qui sotto). Se entro mezzo secondo si
        // preme anche indietro: inversione a U.
        if (handbrake && !_prevHandbrake && _manoeuvre == Manoeuvre.None && _speed > DriftMinSpeed) _decide = 0f;
        _prevHandbrake = handbrake;
        if (_decide >= 0f)
        {
            _decide += dt;
            float side = MathF.Abs(_steerIn) > 0.3f ? MathF.Sign(_steerIn) : 0f;
            if (!handbrake || _speed <= DriftMinSpeed || _decide > DecideWindow) _decide = -1f;
            else if (_gasIn < -0.3f)
            {
                _decide = -1f;
                StartUTurn(side);
            }
        }

        float yawRate, newYaw;
        Vector3? railStep = null;
        if (_manoeuvre == Manoeuvre.UTurn && _line == null) _manoeuvre = Manoeuvre.None;
        if (_manoeuvre == Manoeuvre.UTurn && _line != null)
        {
            var line = _line;
            // Scivolata lungo la corsia con frenata costante: si ferma esattamente a fine tratto
            _speed = _uturnSpeed = MathF.Max(0f, _uturnSpeed - _uturnDecel * dt);
            _lineU = MathF.Min(_lineU + _speed * dt, _uturnLength);
            _lineOffset *= MathF.Exp(-4f * dt);
            railStep = Flat(line.At(_lineU) + _lineOffset - Position);
            float heading = line.Heading(_lineU);
            _travelYaw = heading;

            // Rotazione di 180° distribuita sulla durata della scivolata (parte e finisce morbida)
            _driftTime += dt;
            float progress = Math.Clamp(_driftTime / _uturnTime, 0f, 1f);
            newYaw = Noise.WrapAngle(heading + _uturnSide * MathF.PI * Noise.Smooth(0f, 1f, progress));
            yawRate = Noise.WrapAngle(newYaw - Yaw) / MathF.Max(dt, 1e-4f);
            _steer = MoveTowards(_steer, -_uturnSide * MaxSteer, 5f * dt); // ruote in controsterzo
            _grip = GripFull;

            if (progress >= 1f || _speed <= 0.05f || _blockedTimer > 0f)
            {
                // Fine giro: muso e marcia nel senso opposto, si riparte subito (se un urto l'ha interrotto, si resta così)
                bool clean = _blockedTimer <= 0f;
                _manoeuvre = Manoeuvre.None;
                _line = null;
                if (clean || progress > 0.85f) newYaw = Noise.WrapAngle(heading + _uturnSide * MathF.PI);
                yawRate = 0f;
                _travelYaw = newYaw;
                _steer = 0f;
                _speed = clean ? UTurnExitSpeed : 0f;
                Gear = 1;
                _steerLatch = -_uturnSide; // il segno dello sterzo che ha avviato il giro
            }
        }
        else
        {
            // Guida (e derapata): modello a bicicletta, la rotazione dipende dalla velocità (niente rotazioni sul posto).
            // Aderenza: crolla col freno a mano in velocità, poi torna piano (uscita morbida dalla derapata)
            float gripTarget = handbrake && _speed > DriftMinSpeed ? GripDrift : GripFull * _tyreGrip; // (le gomme e il fondo)
            if (MathF.Abs(_speed) < 1f) gripTarget = GripFull;
            _grip = Noise.Lerp(_grip, gripTarget, Noise.Damp(gripTarget < _grip ? 12f : GripRecover, dt));
            float slip = Math.Clamp((GripFull - _grip) / (GripFull - GripDrift), 0f, 1f);
            // A ruote bloccate le anteriori non direzionano: lo sterzo quasi non conta
            float gripYawRate = _speed * MathF.Tan(_steer) / WheelBase * (WheelsLocked ? LockedSteer : 1f);
            yawRate = gripYawRate * (1f + DriftYawBoost * slip);
            // Senza aderenza la rotazione in più ha un tetto: si va di traverso senza girarsi su se stessi
            float yawCap = MathF.Max(MathF.Abs(gripYawRate), DriftYawMax);
            yawRate = Math.Clamp(yawRate, -yawCap, yawCap);
            newYaw = Noise.WrapAngle(Yaw + (yawRate + _hitSpin) * dt); // più la rotazione dell'urto
            // La direzione di marcia insegue il muso con la rapidità data dall'aderenza
            _travelYaw = Noise.WrapAngle(_travelYaw + Noise.WrapAngle(newYaw - _travelYaw) * (1f - MathF.Exp(-_grip * dt)));
            // Traverso massimo: oltre, la marcia viene trascinata dal muso
            float drift = Noise.WrapAngle(newYaw - _travelYaw);
            if (MathF.Abs(drift) > MaxDrift) _travelYaw = Noise.WrapAngle(newYaw - MathF.Sign(drift) * MaxDrift);
            yawRate = Noise.WrapAngle(newYaw - Yaw) / MathF.Max(dt, 1e-4f);
        }
        // Il rimbalzo di un urto si somma alla marcia e si smorza da solo
        float knock = _knock.Length();
        _knock = knock > KnockFriction * dt ? _knock * ((knock - KnockFriction * dt) / knock) : Vector3.Zero;
        Vector3 step = (railStep ?? Dir(_travelYaw) * (_speed * dt)) + _knock * dt;
        step = PushObstacles(world, fx, step, newYaw, dt);
        Vector3 from = Position;
        float moved = step.LengthSquared() > 0f ? Move(world, step, newYaw) : 0f;
        if (step.LengthSquared() <= 0f && newYaw != Yaw && Fits(world, Position, newYaw)) Yaw = newYaw; // gira da ferma
        // Rotazione dell'urto: si smorza; se la carrozzeria non ha potuto girare (contro un muro) finisce lì
        if (_hitSpin != 0f)
        {
            if (MathF.Abs(Noise.WrapAngle(Yaw - newYaw)) > 1e-4f) _hitSpin = 0f;
            _hitSpin = MoveTowards(_hitSpin * MathF.Exp(-SpinDamp * dt), 0f, SpinFriction * dt);
        }
        _yawRate = Noise.Lerp(_yawRate, yawRate, Noise.Damp(10f, dt));

        // Urti: la velocità diventa quella davvero percorsa. Contro un albero preso in pieno si azzera; strisciando
        // lungo un ostacolo resta solo la parte che si è mossa. (Prima si scalava solo tenendo il gas: lasciandolo,
        // l'auto restava ferma con la velocità di prima "in memoria" e, appena libera, ripartiva da sola.)
        float expected = step.Length(); // il passo tentato (già ridotto da eventuali oggetti spinti)
        if (expected > 1e-6f && moved < expected * 0.999f)
        {
            _speed *= moved / expected;
            _knock *= moved / expected;
            // Urto forte contro un ostacolo fisso: l'auto rimbalza via (e un'inversione a U in corso finisce lì)
            if (dt > 0f && Bounce(world, fx, from + step, newYaw, step / dt) && _manoeuvre == Manoeuvre.UTurn)
            {
                _manoeuvre = Manoeuvre.None;
                _line = null;
                _speed = 0f;
                _travelYaw = Yaw;
            }
        }

        // Bloccata mentre vuole muoversi (motore al minimo, fine delle manovre assistite)
        bool pushing = MathF.Abs(wantSpeed) > 0.1f;
        if (pushing && moved < expected * 0.3f) _blockedTimer += dt;
        else _blockedTimer = MathF.Max(0f, _blockedTimer - dt);

        UpdateHeight(dt, world, fx);

        // Luci: stop accesi in frenata (e in retro), con un breve strascico per non sfarfallare
        bool stopLights = (braking && !coasting && MathF.Abs(_speed) > 0.3f) || _speed < -0.05f;
        _brakeGlow = stopLights ? 1f : MathF.Max(0f, _brakeGlow - dt * 4f);
        _handbrakeGlow = Handbrake ? 1f : MathF.Max(0f, _handbrakeGlow - dt * 4f);
        float skid = Math.Clamp((MathF.Abs(DriftAngle) - 0.08f) / 0.45f, 0f, 1f) * Math.Clamp((MathF.Abs(_speed) - 0.8f) / 3f, 0f, 1f);
        if (WheelsLocked) skid = MathF.Max(skid, Math.Clamp(_speed / 6f, 0.45f, 1f)); // gomme che strisciano
        Skid = Noise.Lerp(Skid, skid, Noise.Damp(skid > Skid ? 20f : 30f, dt)); // si spegne subito se l'auto si ferma

        // Assetto: segue il terreno (ponti ad arco, pendii) e si inclina in curva e in frenata
        float hF = world.GroundHeight(Position + Forward * 0.6f), hB = world.GroundHeight(Position - Forward * 0.6f);
        float hR = world.GroundHeight(Position + Side * 0.4f), hL = world.GroundHeight(Position - Side * 0.4f);
        // Senza una ruota la scocca si abbassa da quell'angolo (pende di lato e di muso o di coda)
        float leanPitch = 0f, leanRoll = 0f;
        for (int i = 0; i < _missing.Length; i++)
            if (_missing[i])
            {
                var at = _model.Wheel(i).At;
                leanRoll -= MathF.Sign(at.X) * 0.09f;
                leanPitch += MathF.Sign(at.Z) * 0.07f;
            }
        // In volo (salto dal ponticello) il muso segue la traiettoria: su salendo, giù scendendo
        float pitchTo = _airborne ? Math.Clamp(-_vy * 0.05f, -0.3f, 0.3f) : Math.Clamp(MathF.Atan2(hB - hF, 1.2f), -0.4f, 0.4f);
        _slopePitch = Noise.Lerp(_slopePitch, pitchTo + leanPitch, Noise.Damp(_airborne ? 4f : 12f, dt));
        _slopeRoll = Noise.Lerp(_slopeRoll, (_airborne ? 0f : Math.Clamp(MathF.Atan2(hR - hL, 0.8f), -0.3f, 0.3f)) + leanRoll, Noise.Damp(12f, dt));
        _tilt = Noise.Lerp(_tilt, Math.Clamp(_accel * 0.012f, -0.09f, 0.09f), Noise.Damp(8f, dt));
        _roll = Noise.Lerp(_roll, Math.Clamp(_yawRate * _speed * 0.012f, -0.12f, 0.12f), Noise.Damp(8f, dt));

        if (!WheelsLocked) _spin += _speed * dt / (WheelRadius * Scale); // bloccate: le ruote non girano

        // Fumo dalle gomme posteriori mentre derapa
        _smokeTimer -= dt;
        if (Sliding && MathF.Abs(_speed) > 2f && _smokeTimer <= 0f)
        {
            _smokeTimer = 0.045f;
            foreach (float sx in new[] { -0.42f, 0.42f })
                fx.Dust(Vector3.Transform(new Vector3(sx, 0.05f, -0.5f), RootMatrix), 1);
        }
        else if (WheelsLocked && _speed > 1.5f && _smokeTimer <= 0f)
        {
            // Ruote bloccate: fumo da tutte e quattro le gomme
            _smokeTimer = 0.06f;
            foreach (float sx in new[] { -0.42f, 0.42f })
                foreach (float sz in new[] { -0.5f, 0.5f })
                    fx.Dust(Vector3.Transform(new Vector3(sx, 0.05f, sz), RootMatrix), 1);
        }

        // Malridotta (da metà vita in giù) fuma: dal muso in basso (il motore) e da dietro (lo scarico), a sbuffi
        // alterni sempre più fitti e scuri quanto più è rovinata
        if (Wear > 0f)
        {
            _engineSmoke -= dt;
            if (_engineSmoke <= 0f)
            {
                _engineSmoke = Noise.Lerp(0.5f, 0.035f, Wear) * (0.7f + 0.6f * DamageRng.NextSingle());
                bool front = DamageRng.Next(3) != 0; // più dal motore che dallo scarico
                var local = front ? new Vector3((DamageRng.NextSingle() - 0.5f) * 0.4f, 0.16f, 0.62f)
                                  : new Vector3(-0.22f, 0.13f, -0.64f);
                fx.Smoke(Vector3.Transform(local, RootMatrix), Velocity, MathF.Min(1f, 0.35f + Wear));
            }
        }
        // Messa malissimo: col fumo anche fiammelle dal vano motore, sempre più frequenti fino a vita zero
        if (Health < FlamesFrom)
        {
            _flameTimer -= dt;
            if (_flameTimer <= 0f)
            {
                float fire = 1f - Health / FlamesFrom;
                _flameTimer = Noise.Lerp(0.25f, 0.03f, fire) * (0.6f + 0.8f * DamageRng.NextSingle());
                var local = new Vector3((DamageRng.NextSingle() - 0.5f) * 0.45f, 0.22f + DamageRng.NextSingle() * 0.1f, 0.58f);
                fx.Flame(Vector3.Transform(local, RootMatrix), Velocity);
            }
        }
        // Senza una ruota il mozzo striscia sull'asfalto: scintille all'indietro, tante quanto si va veloci
        if (LostWheels > 0 && MathF.Abs(_speed) > 1f)
        {
            _sparkTimer -= dt;
            if (_sparkTimer <= 0f)
            {
                _sparkTimer = Noise.Lerp(0.08f, 0.02f, Math.Clamp(MathF.Abs(_speed) / FastSpeed, 0f, 1f));
                for (int i = 0; i < _missing.Length; i++)
                    if (_missing[i])
                    {
                        var at = _model.Wheel(i).At;
                        fx.Sparks(Vector3.Transform(new Vector3(at.X, 0.02f, at.Z), RootMatrix), -Forward * MathF.Sign(_speed), 2);
                    }
            }
        }
        UpdateLooseWheels(dt, world, fx);

        // Sullo sterrato le gomme posteriori alzano polvere: più fitta e lunga con la velocità e in derapata
        _dirtTimer -= dt;
        float pace = MathF.Abs(_speed);
        if (pace > 1.2f && _dirtTimer <= 0f && world.SurfaceAt(Position) == RoadKind.Dirt)
        {
            float strength = Math.Clamp(pace / 9f, 0.2f, 1f) * (Sliding ? 1.4f : 1f);
            _dirtTimer = Noise.Lerp(0.16f, 0.06f, Math.Clamp(pace / 9f, 0f, 1f));
            Vector3 back = -Forward * MathF.Sign(_speed);
            foreach (float sx in new[] { -0.42f, 0.42f })
                fx.RoadDust(Vector3.Transform(new Vector3(sx, 0.05f, -0.5f), RootMatrix), back, strength);
        }

        // Sbuffi dallo scarico, più fitti in accelerazione
        _exhaustTimer -= dt;
        if (EngineOn && _exhaustTimer <= 0f)
        {
            _exhaustTimer = _accel > 1f ? 0.07f : MathF.Abs(_speed) > 0.5f ? 0.16f : 0.45f;
            fx.Dust(Vector3.Transform(new Vector3(0.28f, 0.2f, -0.95f), RootMatrix), _accel > 1f ? 2 : 1);
        }
    }

    /// <summary>
    /// Quali gomme lasciano il segno sull'asfalto, solo per i freni premuti dal giocatore: 4 = tutte (frenata
    /// insistita con freccia giù), 2 = le posteriori (freno a mano tirato in velocità), 0 = nessuna.
    /// Le manovre assistite (derapata guidata, inversione a U) non segnano da sole: conta solo il tasto premuto.
    /// </summary>
    public int MarkingWheels =>
        _brakeHold > 0.12f && _speed > 1.5f ? 4
        : Handbrake && MathF.Abs(_speed) > 1.5f ? 2
        : 0;

    /// <summary>Intensità dei segni (0..1): cresce con la pressione del freno e con la velocità.</summary>
    public float MarkStrength => MarkingWheels == 4
        ? Noise.Smooth(0.12f, BrakeLockTime + 0.25f, _brakeHold) * Math.Clamp(_speed / 6f, 0.5f, 1f)
        : MarkingWheels == 2 ? Math.Clamp(MathF.Abs(_speed) / 7f, 0.4f, 1f) : 0f;

    /// <summary>Punto di contatto a terra della ruota (<paramref name="sx"/> ±1 lato, <paramref name="sz"/> +1 davanti, -1 dietro).</summary>
    public Vector3 WheelContact(float sx, float sz) => Vector3.Transform(new Vector3(sx * WheelX, 0f, sz * 0.5f), RootMatrix);

    /// <summary>Direzione del muso (orizzontale).</summary>
    public Vector3 Heading => Forward;

    private Matrix4x4 RootMatrix =>
        Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateRotationZ(_slopeRoll) * Matrix4x4.CreateRotationX(_slopePitch)
        * Matrix4x4.CreateRotationY(Yaw) * Matrix4x4.CreateTranslation(Position);

    public void Collect(List<DrawItem> items)
    {
        Matrix4x4 root = RootMatrix;
        // Motore al minimo: leggera vibrazione; in movimento piccoli sobbalzi
        float bounce = MathF.Sin(_time * 38f) * 0.006f * _idleShake // a motore spento l'auto sta ferma
                       + MathF.Abs(MathF.Sin(_spin * 0.7f)) * 0.012f * MathF.Min(MathF.Abs(_speed) / FastSpeed, 1f);
        Matrix4x4 body = Matrix4x4.CreateRotationZ(_roll) * Matrix4x4.CreateRotationX(-_tilt)
                         * Matrix4x4.CreateTranslation(0, bounce, 0) * root;
        _model.Collect(items, root, body, _spin, _steer, Headlights, BrakeLight, _speed < -0.05f, _missing);
        CollectLooseWheels(items);
        CollectScratches(items, body);
    }

    public void Dispose()
    {
        _model.Dispose();
        _scratchMesh?.Dispose();
    }
}
