using System.Numerics;
using Roads.Audio;
using Roads.Characters;
using Roads.Rendering;
using Roads.World;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Shader = Roads.Rendering.Shader;

namespace Roads;

/// <summary>Opzioni per test automatici: camminata simulata e screenshot a tempi prefissati.</summary>
public sealed class DebugOptions
{
    public List<(string Path, float Time)> Shots { get; } = new();
    public Vector3? Walk;
    public float WalkUntil = float.MaxValue;
    /// <summary>Guida manuale simulata, a tratti in sequenza: X = sterzo, Y = gas, fino all'istante Until.</summary>
    public List<(Vector2 Drive, float Until)> Drives { get; } = new();
    public float HandbrakeFrom = float.MaxValue, HandbrakeUntil = float.MaxValue; // freno a mano simulato (test)
    public bool Slow;
    public bool Mute;
    public string? Character; // personaggio di partenza (test)
    public List<float> Toggles { get; } = new(); // istanti in cui premere E (test)
    public Vector2? Start;         // punto di partenza (test): x e riga della strada est-ovest
    public float? Hour;            // ora di partenza (test)
    public bool Lights;            // fari accesi da subito (test)
    public float? Zoom;            // distanza della visuale lontana (test; la rotella va da 8 a 32)
    public bool Far;               // parte con la visuale lontana
    public int PreSpawn;
    public string? Map;            // file della mappa (di serie Assets/Maps/isola.txt)
    public bool BigMap;            // parte con la mappa grande aperta (test)
    public Vector2? Waypoint;      // punto da raggiungere già scelto (test)
    public bool VerifyRoads;       // controlla tutte le strade e esce (test)
    public float PilotUntil;       // fino a questo istante lo sterzo tiene l'auto in corsia (test)
    public bool FollowTraffic;     // la camera segue un'auto del traffico (test)
    public bool Reckless;          // il traffico ignora semafori e precedenze: incastri negli incroci (test)
    public bool Profile;
    public int? Msaa;              // campioni di antialiasing (di serie 4)           // misura i tempi di ogni fase del fotogramma
    public bool HitTest;           // l'auto parte puntata contro il passante più vicino (test)
    public bool StealTest;         // scende e ruba un'auto del traffico (test)
    public bool RamTraffic;        // l'auto parte di fianco a un'auto del traffico, puntata contro (test)
    public float? RearEnd;         // l'auto parte 6 unità dietro un'auto del traffico fermata, spostata di lato di tanto (test)
    public float RearEndRelease = float.MaxValue; // e quando l'auto fermata riparte
    public Vector2? TrainHit;      // lato, angolo (gradi): l'auto ferma sul binario davanti al treno lanciato (test)
    public bool TrainHitTraffic;   // con TrainHit sul binario va invece un'auto del traffico (test)
    public bool Gates;             // il passaggio a livello più vicino si chiude e l'auto parte davanti alle sbarre (test)
    public bool Barricade;         // l'auto del giocatore si ferma davanti a un'auto del traffico, nella sua corsia (test)
    public float BarricadeRoom = 2f; // con --sbarra-rettilineo: strada che deve restare dopo (per provare i sorpassi)
    public float Shove;            // istante in cui l'auto del traffico seguita riceve una spinta di lato (test)
    public float ShoveSpin = 2.2f; // e con che rotazione (rad/s)
    public bool Obstruct;          // l'auto lasciata di traverso davanti a un'auto del traffico, e si scende (test)
    public Roads.Characters.BodyStyle? BodyStyle; // il traffico ha solo questa carrozzeria (test)
    public bool AimPole;           // l'auto parte puntata contro il palo abbattibile più vicino (test)
    public bool AimBridge;         // l'auto parte davanti al ponte più vicino, puntata ad attraversarlo (test del salto)
    public float? BridgeSpeed;     // velocità di partenza all'imbocco del ponte (test del salto)
    public bool AtGarage;          // l'auto parte ferma davanti all'officina più vicina (test del garage)
    public bool AtAirport;         // l'auto parte davanti al cancello dell'aeroporto (test)
    public bool AirportOnFoot;      // parte a piedi nel punto scelto (test)
    public bool AircraftTest;      // parte accanto a un aereo sulla pista (test)
    public Vector4? AutopilotTest; // in volo in quel punto dell'aeroporto (x, z, quota, direzione in gradi da +X) col pilota automatico
    public bool AutopilotHold;     // (test) spazio tenuto premuto
    public bool HouseTest;         // (test) a piedi dentro la casa con la porta più vicina
    public string? HouseRoom;      // (test) entrando, subito in questa stanza (cucina, bagno, camera, soggiorno)
    public bool BaggageTest;       // parte accanto al trenino dei bagagli (test)
    public Vector2? AirportSpot;   // ...o in questo punto dell'aeroporto (coordinate dell'aeroporto, test)
    public Vector3? LookAt;        // con --far, punto locale dell'aeroporto e altezza dal suolo (test)
    public bool AtSign;            // l'auto parte davanti al palo dei cartelli più vicino (test)
    public bool SitTest;           // appena a piedi ci si siede sulla seduta più vicina (test)
    public bool Platform;          // appena a piedi, il personaggio va sulla banchina dove è fermo il treno (test)
    public bool FaceHead;          // salito in treno, il personaggio guarda verso la locomotiva (test del cambio carrozza)
    public bool Driver;            // salito in treno, si va subito al posto del macchinista e si guida (test)
    public float? Health;          // vita di partenza dell'auto, 0..1 (test dei danni)
    public int Marks;              // segni a caso sulla carrozzeria alla partenza (test dei graffi)
    public float? TrainAhead;      // con Driver: il treno davanti fermo a questa distanza (test del tamponamento)
    public float? TrainBehind;     // con Driver: il treno dietro arriva lanciato da questa distanza (test della retromarcia)
    public List<float> Jumps { get; } = new();                    // istanti in cui premere spazio a piedi (test)
    public List<(Silk.NET.Input.Key Key, float At)> Keys { get; } = new(); // tasti da premere a quegli istanti (test)
    public List<(Vector2 Move, float Until)> Moves { get; } = new(); // WASD simulati: X = A/D, Y = S/W (test)
    public List<(float PixelsPerSecond, float Until)> MouseSteer { get; } = new(); // mouse simulato in orizzontale (test)
    public List<(float PixelsPerSecond, float Until)> MouseY { get; } = new();     // mouse simulato in verticale (test)
}

public sealed partial class Game : IDisposable
{
    private const float StartHour = 8f;    // il gioco parte di mattina
    private DayCycle _day = null!;
    private Hud _hud = null!;

    private readonly IWindow _window;
    private readonly DebugOptions _debug;
    private GL _gl = null!;
    private IInputContext _input = null!;
    private IKeyboard _keyboard = null!;
    private Shader _lit = null!, _depth = null!, _sky = null!;
    private Shader _litFull = null!, _litSolid = null!; // con e senza discard (vedi Shaders.LitFragmentSolid); _lit è quello in uso
    private uint _skyVao;
    private Clouds _clouds = null!;
    private readonly List<DrawItem> _cloudItems = new();
    private ShadowMap _shadow = null!;
    // Ombre in cache: la parte fissa (terreno, case, alberi) si ridisegna solo quando serve; a ogni fotogramma la si
    // copia nella mappa usata dallo shader e ci si aggiungono le cose che si muovono
    private ShadowMap _shadowStatic = null!;
    private Vector3? _shadowCenter;
    private Vector3 _shadowLight;
    private Matrix4x4 _shadowSpace;
    private (int, int) _shadowZones;
    private int _shadowRedos; // per il profilo
    private const float ShadowSlack = 4f; // di quanto la camera può spostarsi prima di ridisegnare la parte fissa
    private Mesh _flame = null!;
    private bool _rightHeld;
    private Vector2 _lastMouse;
    private int _toggleIndex;
    private bool _farView;        // visuale scelta: false = dietro l'auto (standard, tasto 1), true = lontana dall'alto (tasto 2)

    private WorldMap _world = null!;
    private Car _player = null!;
    // Le auto lasciate dal giocatore (la sua di partenza dopo averne rubata un'altra, e così via): restano dove sono,
    // si possono urtare e riprendere con E. Le più lontane, oltre un certo numero, vengono rimosse.
    private readonly List<Car> _parked = new();
    private const int MaxParked = 5;
    private readonly HashSet<Car> _lotCars = new(); // auto parcheggiate dal gioco (aeroporto): non contano per MaxParked
    private const float StealSpeed = 2.5f; // si ruba solo un'auto che va piano (o è ferma)
    private readonly List<Car> _owned = new();
    private int _stealStep; // test del furto
    private Villager _kid = null!;   // il personaggino: scende e sale dall'auto con E
    private bool _onFoot;

    // Chi si sta comandando in questo momento: l'auto o il personaggino a piedi
    private Vector3 ActivePos => _pilotedAircraft?.Position ?? (_onBaggage && _baggage != null ? _baggage.Position : _onFoot ? _kid.Position : _player.Position);
    private float ActiveYaw => _pilotedAircraft?.Yaw ?? (_onBaggage && _baggage != null ? _baggage.Yaw : _onFoot ? _kid.Yaw : _player.Yaw);
    private Vector3 ActiveVelocity => _pilotedAircraft?.Velocity ?? (_onBaggage && _baggage != null ? _baggage.Velocity : _onFoot ? _kid.Velocity : _player.Velocity);
    private Particles _particles = null!;
    private Trains? _trains;
    private Traffic? _traffic;   // le auto guidate dal gioco
    private Pedestrians? _peds;  // i passanti nei centri abitati
    private Mesh[] _signalLit = [];   // lente accesa del semaforo: rossa, gialla, verde (vedi TrafficLights.Light)
    private SkidMarks _skids = null!;
    private EngineSound? _engine;
    private bool _paused;
    private readonly IsoCamera _camera = new();
    private Vector3? _airportCameraTarget;
    private Bridge? _bridgeJumpTest;

    private readonly List<DrawItem> _opaque = new();
    private readonly List<DrawItem> _water = new();
    private readonly List<DrawItem> _ghost = new(); // il personaggio quando è trasparente (guardando il cielo da sotto)
    private float _kidAlpha = 1f;
    private readonly Random _rng = new();
    private float _time;
    private double _titleTimer;
    private int _frames;                 // per gli FPS mostrati nel titolo
    private double _frameTime, _worstFrame;
    private int _shotIndex;

    public Game(IWindow window, DebugOptions debug)
    {
        _window = window;
        _debug = debug;
        _window.Load += OnLoad;
        _window.Update += OnUpdate;
        _window.Render += OnRender;
        _window.Closing += Dispose; // il contesto GL è ancora valido qui
    }

    private void OnLoad()
    {
        _gl = _window.CreateOpenGL();
        _input = _window.CreateInput();
        _keyboard = _input.Keyboards[0];
        SetupGamepads();
        _keyboard.KeyDown += (_, key, _) => HandleKey(key); // (anche i tasti dei test, --tasto, passano di qui)
        // Il mouse serve solo alla visuale: rotella = distanza, tasto destro trascinato = rotazione
        foreach (var mouse in _input.Mice)
        {
            mouse.Scroll += (_, wheel) => _camera.Distance = Math.Clamp(_camera.Distance - wheel.Y * 1.2f, 8f, 32f);
            mouse.MouseMove += (_, pos) =>
            {
                Vector2 delta = pos - _lastMouse;
                _lastMouse = pos;
                if (_mouseSkip) { _mouseSkip = false; return; } // appena catturato/liberato il puntatore salta
                if (_paused) return; // in pausa il mouse non muove niente
                if (_mouseCaptured)
                {
                    // A piedi (e in treno) il mouse gira la visuale, senza tenere premuto niente
                    LookAround(delta);
                    return;
                }
                // Nel garage, tasto sinistro premuto e trascinando si gira la pedana con l'auto
                if (_garageDrag && _garage != null) { _garageYaw += delta.X * 0.012f; return; }
                // Visuale lontana: tasto destro premuto e trascinando si ruota la visuale
                if (_rightHeld)
                {
                    _camera.Yaw -= delta.X * 0.008f;
                    _manualYawAt = _time;
                    _camera.Pitch = Math.Clamp(_camera.Pitch + delta.Y * 0.005f, 0.3f, 1.4f);
                }
            };
            mouse.MouseDown += (m, button) =>
            {
                if (_paused) { if (button == MouseButton.Left) _paused = false; return; }
                if (button == MouseButton.Left && _bigMap) MapClick(m.Position); // sulla mappa: punto da seguire
                if (button == MouseButton.Left && _garage != null) { _garageDrag = true; _lastMouse = m.Position; GarageClick(m.Position); return; } // nel garage: si gira la pedana trascinando
                if (button != MouseButton.Right) return;
                _rightHeld = true;
                _lastMouse = m.Position;
            };
            mouse.MouseUp += (_, button) =>
            {
                if (button == MouseButton.Right) _rightHeld = false;
                if (button == MouseButton.Left) _garageDrag = false;
            };
        }

        _gl.Enable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.Multisample);

        _litFull = new Shader(_gl, Shaders.LitVertex, Shaders.LitFragment);
        _litSolid = new Shader(_gl, Shaders.LitVertex, Shaders.LitFragmentSolid);
        _lit = _litFull;
        _depth = new Shader(_gl, Shaders.DepthVertex, Shaders.DepthFragment);
        _sky = new Shader(_gl, Shaders.SkyVertex, Shaders.SkyFragment);
        _skyVao = _gl.GenVertexArray();
        _clouds = new Clouds(_gl);
        _shadow = new ShadowMap(_gl, 2048);
        _shadowStatic = new ShadowMap(_gl, 2048);
        _hud = new Hud(_gl);
        _flame = Props.BuildFlame(_gl);
        _day = new DayCycle(_debug.Hour ?? StartHour);

        // La mappa disegnata a mano va caricata prima di generare qualunque pezzo di territorio
        LoadMap(_debug.Map ?? MapFile("isola.txt"));
        _bigMap = _debug.BigMap;
        _waypoint = _debug.Waypoint;
        if (_debug.VerifyRoads)
        {
            // Si generano (in parallelo, senza scheda grafica) tutti i pezzi attraversati da strade
            var cells = RoadNetwork.Current.Edges.SelectMany(e => e.Points)
                .Select(p => ((int)MathF.Round(p.X / Terrain.ChunkSize), (int)MathF.Round(p.Y / Terrain.ChunkSize)))
                .Distinct().ToList();
            var zones = cells.AsParallel().Select(c => new Zone(c.Item1, c.Item2)).ToList();
            var holes = zones.SelectMany(z => z.RoadHoles()).ToList();
            Console.WriteLine($"Verifica strade: {cells.Count} pezzi, {holes.Count} punti di strada mancanti");
            // Cuciture: per ogni tratto, i pezzi che lo disegnano devono coprirlo tutto, da un capo all'altro
            int seams = 0;
            foreach (var e in RoadNetwork.Current.Edges)
            {
                var spans = zones.SelectMany(z => z.RoadRuns(e)).Where(r => r.Count >= 2).Select(r => (A: r[0], B: r[^1]))
                                 .OrderBy(r => r.A).ToList();
                float reached = 0f;
                foreach (var (a, b) in spans)
                {
                    if (a > reached + 0.05f && seams++ < 30)
                        Console.WriteLine($"  cucitura scoperta nel tratto {e.Id} ({e.Kind}) da s={reached:F2} a {a:F2}, a {e.At(reached)}");
                    reached = MathF.Max(reached, b);
                }
                if (reached < e.Length - 0.05f && seams++ < 30)
                    Console.WriteLine($"  cucitura scoperta in fondo al tratto {e.Id} ({e.Kind}) da s={reached:F2} a {e.Length:F2}, a {e.At(reached)}");
            }
            Console.WriteLine($"Verifica cuciture: {seams} tratti di strada non disegnati da nessun pezzo");
            // Incroci e giunzioni: la carreggiata prolungata fino al centro dev'essere tutta coperta (niente buchi a V)
            int gapNodes = 0;
            foreach (var n in RoadNetwork.Current.Nodes)
            {
                var gaps = Zone.JunctionGaps(n).ToList();
                if (gaps.Count == 0) continue;
                if (gapNodes++ < 30)
                    Console.WriteLine($"  incrocio scoperto a {n.Pos.X:F1}, {n.Pos.Y:F1} ({n.Degree} strade, {gaps.Count} punti, "
                                      + $"es. {gaps[0].X:F1}, {gaps[0].Y:F1})");
            }
            Console.WriteLine($"Verifica incroci: {gapNodes} incroci con buchi nella carreggiata");
            VerifyAvenueUTurns();
            var defects = RoadNetwork.Current.FindDefects();
            Console.WriteLine($"Verifica geometria: {defects.Count} difetti");
            foreach (var d in defects.Take(30)) Console.WriteLine("  " + d);
            foreach (var g in holes.GroupBy(h => (h.Edge.Id, (int)(h.Point.X / 8f), (int)(h.Point.Y / 8f))).Take(40))
            {
                var h = g.First();
                Console.WriteLine($"  buco a {h.Point.X:F1}, {h.Point.Y:F1} ({h.Edge.Kind}, tratto {h.Edge.Id}, {g.Count()} punti, "
                                  + $"fiume a {Terrain.RiverDistance(h.Point.X, h.Point.Y):F1}, quota {Terrain.Height(h.Point.X, h.Point.Y):F2})");
            }
            _window.Close();
            return;
        }

        _particles = new Particles(_gl);
        // Lenti accese dei semafori (una mesh per colore), appena davanti a quelle spente del cassonetto
        Vector3[] litColor = [new(1f, 0.16f, 0.1f), new(1f, 0.72f, 0.08f), new(0.2f, 1f, 0.45f)];
        _signalLit = new Mesh[3];
        for (int k = 0; k < 3; k++) // nell'ordine di TrafficLights.Light: rossa in alto, gialla, verde in basso
        {
            var sb = new MeshBuilder();
            sb.AddBox(new Vector3(0f, Zone.SignalLensY[k], Zone.SignalLensZ - 0.004f), new Vector3(0.15f, 0.15f, 0.02f), litColor[k]);
            _signalLit[k] = sb.Build(_gl);
        }
        CreateWorld(_debug.Start ?? Vector2.Zero, _debug.Character ?? Villager.DefaultCharacter);
        _farView = _debug.Far;
        if (_debug.Zoom is { } zoom) _camera.Distance = Math.Clamp(zoom, 8f, 32f);
        _player.Headlights = _debug.Lights;
        if (_debug.Health is { } life) _player.SetHealthForTest(life);
        if (_debug.Marks > 0) _player.AddTestMarks(_debug.Marks);
        _camera.Snap(_player.Position, chase: !_farView, _player.Yaw);
        if (!_debug.Mute) _engine = new EngineSound();
    }

    /// <summary>Un tasto premuto (vero o simulato dai test con --tasto).</summary>
    private void HandleKey(Key key)
    {
        // Esc mette in pausa (e libera il mouse); in pausa Esc esce, un altro tasto o un clic riprende
        if (key == Key.Escape && _garage != null && !_paused) { LeaveGarage(); return; } // nel garage Esc fa uscire
        if (_garage != null && !_paused && GarageKey(key)) return; // nel garage le frecce scelgono nel pannello
        if (key == Key.Escape) { if (_paused) _window.Close(); else _paused = true; return; }
        if (_paused) { _paused = false; return; }
        // La visuale cambia solo con questi tasti e resta quella scelta
        // Tasti: E sali/scendi, F fari, H clacson (vedi sotto), V visuale, Shift corsa, Ctrl passo lento, spazio salto
        if (key is Key.Number1 or Key.Keypad1) _farView = false;
        if (key is Key.Number2 or Key.Keypad2) _farView = true;
        if (key == Key.V) _farView = !_farView;
        // Le isole: 3 quella di sempre, 4 quella dei binari (linea attorno all'isola, sopraelevata in città)
        if (key is Key.Number3 or Key.Keypad3) _switchTo = MapFile("isola.txt");
        if (key is Key.Number4 or Key.Keypad4) _switchTo = MapFile("binari.txt");
        if (key == Key.F && InCar) _player.Headlights = !_player.Headlights; // i fari si comandano solo da dentro l'auto
        else if (key == Key.F && _onTrain && _trains != null) _trains.Headlights = !_trains.Headlights; // in treno: i fari del treno
        if (key is Key.E or Key.Enter or Key.KeypadEnter) ToggleOnFoot(); // E (o Invio): sali o scendi dall'auto
        if (key == Key.Space && _onFoot) _jumpQueued = true; // a piedi lo spazio fa saltare (in auto è il freno a mano)
        if (key == Key.M) _bigMap = !_bigMap; // mappa dell'isola a tutto schermo
        if (key == Key.C) // cambia personaggio (con Shift: il precedente)
        {
            _kid.CycleCharacter(_keyboard.IsKeyPressed(Key.ShiftLeft) || _keyboard.IsKeyPressed(Key.ShiftRight) ? -1 : 1);
            Console.WriteLine($"Personaggio: {_kid.Character}");
        }
    }

    // ------------------------------------------------------------------ mappe (tasti 3 e 4)

    private string _mapPath = "";
    private string? _switchTo; // mappa chiesta coi tasti: si cambia all'inizio del prossimo aggiornamento

    private static string MapFile(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", name);

    /// <summary>Carica la mappa e genera strade e ferrovia (le rende quelle in uso).</summary>
    private void LoadMap(string path)
    {
        var map = GameMap.Load(path);
        _mapPath = Path.GetFullPath(path);
        Console.WriteLine($"Mappa: {map.Name} ({map.MaxI - map.MinI + 1} x {map.MaxJ - map.MinJ + 1} celle, "
                          + $"{map.Landmarks.Count} punti di riferimento)");
    }

    /// <summary>
    /// Il mondo della mappa in uso: territorio, treni, traffico, passanti, l'auto e il personaggio. Si parte sulla strada
    /// più vicina alla cella <paramref name="startCell"/> (o al punto chiesto dai test), rivolti verso la città.
    /// </summary>
    private void CreateWorld(Vector2 startCell, string character)
    {
        var (start, startYaw) = StartOnRoad(startCell);
        _world = new WorldMap(_gl, start);
        SpawnAircraft();
        if (_debug.PreSpawn > 0) _world.PreSpawn(_debug.PreSpawn);
        _trains = new Trains(_gl, Railway.Current);
        _traffic = new Traffic(_gl) { OnlyStyle = _debug.BodyStyle, LogHits = _debug.RamTraffic || _debug.TrainHitTraffic, TrackOverlap = _debug.Shots.Count > 0,
                                     Reckless = _debug.Reckless };
        _peds = new Pedestrians(_gl);
        _skids = new SkidMarks(_gl);
        start.Y = _world.GroundHeight(start);
        _player = new Car(_gl, start, startYaw);
        SpawnAirportCars();
        _kid = new Villager(_gl, start, 0f, character); // seduto in auto finché non si scende
    }

    /// <summary>
    /// Cambia isola: via il mondo di quella in uso (territorio, treni, traffico, auto lasciate...), si carica l'altra e
    /// si riparte in auto sulla sua strada di partenza. Visuale, fari e personaggio restano quelli scelti.
    /// </summary>
    private void SwitchMap(string path)
    {
        if (Path.GetFullPath(path) == _mapPath) return;
        if (!File.Exists(path)) { Console.WriteLine($"Mappa non trovata: {path}"); return; }
        Console.WriteLine($"Cambio mappa: {Path.GetFileName(path)}");
        bool lights = _player.Headlights;
        string character = _kid.Character;

        _miniJob?.Wait();
        _miniJob = null;
        _miniLayer?.Dispose();
        _miniLayer = null;
        _miniExplored = -1;
        _landTiles = null;
        _mapRoads = null;

        _world.Dispose();
        DisposeAircraft();
        _trains?.Dispose();
        _traffic?.Dispose();
        _peds?.Dispose();
        _skids.Dispose();
        _player.Dispose();
        foreach (var car in _parked) car.Dispose();
        _parked.Clear();
        _lotCars.Clear();
        _owned.Clear();
        _kid.Dispose();

        _onFoot = _onTrain = _boarding = _driving = false;
        _seat = -1;
        _waypoint = null;
        _bigMap = false;
        _shadowCenter = null;
        _fading.Clear();
        _kidAlpha = 1f;
        _fov = FieldOfView;

        LoadMap(path);
        CreateWorld(Vector2.Zero, character);
        _player.Headlights = lights;
        _camera.Snap(_player.Position, chase: !_farView, _player.Yaw);
    }


    private const float FieldOfView = MathF.PI / 180f * 40f;
    // Dentro il vagone la visuale si allarga (come l'occhio in uno spazio stretto); seduti ancora di più
    private const float CabinFov = MathF.PI / 180f * 62f, SeatFov = MathF.PI / 180f * 72f;
    private float _fov = FieldOfView;

    // Lontano abbastanza da vedere i punti di riferimento all'altro capo dell'isola; vicino abbastanza per i vagoni
    private Matrix4x4 Projection(float aspect) =>
        Matrix4x4.CreatePerspectiveFieldOfView(_fov, aspect,
            !_farView && (_onTrain || (_onFoot && _camera.ClipPoint.HasValue)) ? 0.08f : 0.3f, 1200f);

    // ------------------------------------------------------------------ profilo (--profilo)
    private readonly System.Diagnostics.Stopwatch _prof = new();
    private readonly Dictionary<string, double> _profMs = new();
    private int _profFrames;
    private double _profClock;
    private readonly Dictionary<string, long> _profTris = new();
    private readonly Dictionary<string, double> _frameMs = new(), _worstMs = new();
    private double _worstTotal;
    private long _allocAtReport;
    private int _gc0, _gc1, _gc2;
    private long _trisAtMark;
    private void Mark(string phase)
    {
        if (!_debug.Profile) return;
        _profMs[phase] = _profMs.GetValueOrDefault(phase) + _prof.Elapsed.TotalMilliseconds;
        _frameMs[phase] = _frameMs.GetValueOrDefault(phase) + _prof.Elapsed.TotalMilliseconds;
        _profTris[phase] = _profTris.GetValueOrDefault(phase) + (Mesh.Triangles - _trisAtMark);
        _trisAtMark = Mesh.Triangles;
        _prof.Restart();
    }

    private void ProfileReport(double deltaTime)
    {
        if (!_debug.Profile) return;
        double total = _frameMs.Values.Sum();
        if (total > _worstTotal)
        {
            _worstTotal = total;
            _worstMs.Clear();
            foreach (var kv in _frameMs) _worstMs[kv.Key] = kv.Value;
        }
        _frameMs.Clear();
        _profFrames++;
        _profClock += deltaTime;
        if (_profClock < 3.0) return;
        string parts = string.Join("  ", _profMs.Select(kv => $"{kv.Key} {kv.Value / _profFrames:F2}"));
        Console.WriteLine($"Profilo: {_profFrames / _profClock:F0} FPS, ms per fotogramma: {parts}; oggetti {_opaque.Count}, "
                          + $"ombre fisse ridisegnate {_shadowRedos} volte su {_profFrames}, "
                          + $"{Mesh.Triangles / _profFrames / 1000} mila triangoli e {Mesh.DrawCalls / _profFrames} disegni per fotogramma");
        Console.WriteLine("  triangoli (mila) per fase: " + string.Join("  ", _profTris.Where(kv => kv.Value > 0)
                              .Select(kv => $"{kv.Key} {kv.Value / _profFrames / 1000}")));
        _profTris.Clear();
        Console.WriteLine($"  fotogramma peggiore {_worstTotal:F1} ms: " + string.Join("  ", _worstMs.Where(kv => kv.Value > 0.5)
                              .Select(kv => $"{kv.Key} {kv.Value:F1}")));
        _worstTotal = 0;
        long alloc = GC.GetTotalAllocatedBytes();
        Console.WriteLine($"  memoria allocata {(alloc - _allocAtReport) / _profClock / 1e6:F1} MB/s, raccolte gen0/1/2: "
                          + $"{GC.CollectionCount(0) - _gc0}/{GC.CollectionCount(1) - _gc1}/{GC.CollectionCount(2) - _gc2}");
        _allocAtReport = alloc;
        (_gc0, _gc1, _gc2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
        Mesh.Triangles = 0;
        _trisAtMark = 0;
        Mesh.DrawCalls = 0;
        _shadowRedos = 0;
        _profMs.Clear();
        _profFrames = 0;
        _profClock = 0;
    }

    private void OnUpdate(double deltaTime)
    {
        _prof.Restart();
        float dt = (float)Math.Min(deltaTime, 0.05);
        if (_paused)
        {
            // In pausa il mondo è fermo: il mouse è libero e il motore tace
            UpdateMouseCapture();
            if (_engine != null) _engine.Horn = false;
            _engine?.Update(dt, 0f, 0f, running: false);
            return;
        }
        if (_switchTo is { } next)
        {
            _switchTo = null;
            SwitchMap(next);
            return;
        }
        _time += dt;

        // Rotazione della visuale lontana
        if (_keyboard.IsKeyPressed(Key.Q)) { _camera.Yaw -= 1.8f * dt; _manualYawAt = _time; }
        if (_keyboard.IsKeyPressed(Key.R)) { _camera.Yaw += 1.8f * dt; _manualYawAt = _time; } // (E sale e scende dall'auto)

        // Tastiera = guida "da gioco di auto" in entrambe le visuali: sterzo e gas relativi all'auto
        // Guida con le frecce o con WASD (W gas, S freno/retro, A/D sterzo): i due insiemi si possono usare insieme
        bool K(Key a, Key b) => _keyboard.IsKeyPressed(a) || _keyboard.IsKeyPressed(b);
        float steerIn = (K(Key.Right, Key.D) ? 1f : 0f) - (K(Key.Left, Key.A) ? 1f : 0f);
        float throttleIn = (K(Key.Up, Key.W) ? 1f : 0f) - (K(Key.Down, Key.S) ? 1f : 0f);
        bool slow = _keyboard.IsKeyPressed(Key.ControlLeft) || _keyboard.IsKeyPressed(Key.ControlRight); // passo lento
        bool sprint = _keyboard.IsKeyPressed(Key.ShiftLeft) || _keyboard.IsKeyPressed(Key.ShiftRight); // a piedi: corsa
        // A piedi: WASD o frecce (e spazio per saltare)
        float moveX = (K(Key.D, Key.Right) ? 1f : 0f) - (K(Key.A, Key.Left) ? 1f : 0f);
        float moveY = (K(Key.W, Key.Up) ? 1f : 0f) - (K(Key.S, Key.Down) ? 1f : 0f);
        // Controller (si somma alla tastiera): vedi Game.Gamepad.cs
        var pad = ReadPad();
        // In aereo (vedi Game.Aircraft.cs): A/D rollio, W/S beccheggio (S tira su il muso), frecce su/giù la potenza
        float planeRoll = (_keyboard.IsKeyPressed(Key.D) ? 1f : 0f) - (_keyboard.IsKeyPressed(Key.A) ? 1f : 0f);
        float flightPitch = Math.Clamp((_keyboard.IsKeyPressed(Key.S) ? 1f : 0f) - (_keyboard.IsKeyPressed(Key.W) ? 1f : 0f) - pad.MoveY, -1f, 1f);
        float planeThrottle = Math.Clamp((_keyboard.IsKeyPressed(Key.Up) ? 1f : 0f) - (_keyboard.IsKeyPressed(Key.Down) ? 1f : 0f) + pad.Gas - pad.Brake, -1f, 1f);
        planeRoll = Math.Clamp(planeRoll + pad.SteerX, -1f, 1f);
        steerIn = Math.Clamp(steerIn + pad.SteerX, -1f, 1f);
        throttleIn = Math.Clamp(throttleIn + pad.Gas - pad.Brake, -1f, 1f);
        slow |= pad.Slow && _onFoot; // (in auto la levetta poco inclinata sterza piano, non rallenta)
        sprint |= pad.Sprint;
        moveX = Math.Clamp(moveX + pad.MoveX, -1f, 1f);
        moveY = Math.Clamp(moveY + pad.MoveY, -1f, 1f);
        PadLook(pad.Look, dt);
        if (pad.ZoomIn || pad.ZoomOut)
            _camera.Distance = Math.Clamp(_camera.Distance + (pad.ZoomOut ? 12f : -12f) * dt, 8f, 32f);
        bool jumpPressed = _jumpQueued || (_debug.Jumps.Count > 0 && _time >= _debug.Jumps[0] && _debug.Jumps.Remove(_debug.Jumps[0]));
        _jumpQueued = false;
        for (int i = _debug.Keys.Count - 1; i >= 0; i--) // (test: --tasto)
            if (_time >= _debug.Keys[i].At) { var key = _debug.Keys[i].Key; _debug.Keys.RemoveAt(i); HandleKey(key); }
        if (_debug.Moves.Count > 0 && _time > 0.5f)
            foreach (var (move, until) in _debug.Moves)
                if (_time < until) { (moveX, moveY, planeRoll, flightPitch) = (move.X, move.Y, move.X, -move.Y); break; }
        UpdateMouseCapture();
        if (_debug.MouseSteer.Count > 0 && _time > 0.5f)
            foreach (var (px, until) in _debug.MouseSteer)
                if (_time < until) { LookAround(new Vector2(px * dt, 0f)); break; }
        if (_debug.MouseY.Count > 0 && _time > 0.5f)
            foreach (var (py, until) in _debug.MouseY)
                if (_time < until) { LookAround(new Vector2(0f, py * dt)); break; }
        Vector3 input = Vector3.Zero;

        if (_debug.Walk is { } walk && _time > 0.5f && _time < _debug.WalkUntil)
            input = walk;
        if (_time > 0.5f)
            foreach (var (drive, until) in _debug.Drives)
                if (_time < until) { (steerIn, throttleIn, planeThrottle) = (drive.X, drive.Y, drive.Y); break; }
        if (_time < _debug.PilotUntil && InCar) steerIn = PilotSteer(); // test: si resta in corsia come un giocatore
        if (_debug.AircraftTest && _time > 0.3f)
        {
            _debug.AircraftTest = false;
            StartAircraftTest();
        }
        if (_debug.AutopilotTest is { } apTest && _time > 0.3f)
        {
            _debug.AutopilotTest = null;
            StartAutopilotTest(apTest);
        }
        if (_debug.HouseTest && _time > 1f && _world.NearestDoor(ActivePos, 250f, anyHeight: true) is { } testDoor)
        {
            _debug.HouseTest = false;
            _onFoot = true;
            _player.EngineOn = false;
            _kid.Appear(testDoor.Pos, testDoor.Yaw + MathF.PI);
            EnterHouse(testDoor);
        }
        if (_debug.BaggageTest && _time > 0.3f)
        {
            _debug.BaggageTest = false;
            StartBaggageTest();
        }
        if (_debug.Slow) slow = true;
        while (_toggleIndex < _debug.Toggles.Count && _time >= _debug.Toggles[_toggleIndex])
        {
            ToggleOnFoot();
            _toggleIndex++;
        }

        if (_debug.AtSign && _time > 0.3f && !_onFoot)
        {
            // Test: l'auto a 6 unità dal palo dei cartelli più vicino, rivolta verso di lui (si leggono le frecce)
            _debug.AtSign = false;
            var me = new Vector2(_player.Position.X, _player.Position.Z);
            if (Signposts.All.MinBy(s => Vector2.DistanceSquared(s.Pos, me)) is { } post)
            {
                Vector2 dir = Vector2.Normalize(post.Blades[0].Dir), side = new(-dir.Y, dir.X);
                var at2 = post.Pos + side * 7f;
                var at = new Vector3(at2.X, 0f, at2.Y);
                _player.Place(at with { Y = _world.GroundHeight(at) }, MathF.Atan2(post.Pos.X - at2.X, post.Pos.Y - at2.Y));
                Console.WriteLine($"Test: auto davanti al cartello in {post.Pos.X:F0}, {post.Pos.Y:F0}: {string.Join(" / ", post.Blades.Select(b => b.Text))}");
            }
        }

        if (_debug.AtAirport && _time > 0.3f && !_onFoot)
        {
            // Test: l'auto davanti al cancello dell'aeroporto, col muso verso dentro
            _debug.AtAirport = false;
            if (Airport.Current is { } ap)
            {
                var g = ap.World(_debug.AirportSpot ?? new Vector2(Airport.GateX, Airport.MinZ - 5f));
                var inward = ap.World(Airport.GateX, Airport.MinZ + 5f) - g;
                var at = new Vector3(g.X, 0f, g.Y);
                at.Y = _world.GroundHeight(at);
                float yaw = MathF.Atan2(inward.X, inward.Y);
                if (_debug.AirportOnFoot)
                {
                    _kid.Appear(at, yaw);
                    _footYaw = yaw;
                    _onFoot = true;
                    _player.EngineOn = false;
                    _camera.Snap(at, chase: !_farView, yaw);
                    Console.WriteLine($"Test: a piedi a {ap.Name}");
                }
                else
                {
                    _player.Place(at, yaw);
                    Console.WriteLine($"Test: auto a {ap.Name}");
                }
                if (_farView && _debug.LookAt is { } la)
                {
                    var spot = ap.World(new Vector2(la.X, la.Z));
                    var target = new Vector3(spot.X, 0f, spot.Y);
                    target.Y = _world.GroundHeight(target) + la.Y;
                    _airportCameraTarget = target;
                    var d = g - spot;
                    if (d.LengthSquared() > 0.001f) _camera.Yaw = MathF.Atan2(d.X, d.Y);
                    _camera.Snap(target, chase: false, heading: 0f);
                }
            }
        }

        if (_debug.AtGarage && _time > 0.3f && !_onFoot)
        {
            // Test: l'auto ferma davanti all'ingresso dell'officina più vicina, col muso verso la saracinesca
            _debug.AtGarage = false;
            var me = new Vector2(_player.Position.X, _player.Position.Z);
            if (Garages.Sites.MinBy(g => Vector2.DistanceSquared(g.Center, me)) is { } garage)
            {
                var at = new Vector3(garage.Door.X, 0f, garage.Door.Y);
                _player.Place(at with { Y = _world.GroundHeight(at) }, MathF.Atan2(-garage.Facing.X, -garage.Facing.Y));
                Console.WriteLine($"Test: auto davanti a {garage.Name}");
            }
        }

        if (_debug.AimBridge && _time > 0.3f && !_onFoot)
        {
            // Test: rincorsa sulla strada o partenza già in velocità all'imbocco del ponte più vicino
            _debug.AimBridge = false;
            Bridge? best = null;
            foreach (var zone in _world.Zones)
                foreach (var b in zone.Bridges)
                    if (best == null || Vector3.DistanceSquared(b.Center, _player.Position) < Vector3.DistanceSquared(best.Center, _player.Position))
                        best = b;
            if (best != null)
            {
                // La rincorsa segue la strada (davanti ai ponti spesso curva), nel verso che attraversa il ponte
                Vector2 c2 = new(best.Center.X, best.Center.Z), d2 = new(best.Dir.X, best.Dir.Z);
                float runUp = _debug.BridgeSpeed.HasValue ? 2f : 40f;
                Vector3 start = best.Center - best.Dir * (best.Span * 0.5f + runUp);
                float yaw = MathF.Atan2(best.Dir.X, best.Dir.Z);
                if (!_debug.BridgeSpeed.HasValue && RoadNetwork.Current.Nearest(c2, 4f, out var onRoad))
                {
                    float sign = Vector2.Dot(onRoad.Edge.Tangent(onRoad.S), d2) >= 0f ? 1f : -1f;
                    float s0 = Math.Clamp(onRoad.S - sign * (best.Span * 0.5f + 40f), 0f, onRoad.Edge.Length);
                    Vector2 p = onRoad.Edge.At(s0), t = onRoad.Edge.Tangent(s0) * sign;
                    start = new Vector3(p.X, 0f, p.Y);
                    yaw = MathF.Atan2(t.X, t.Y);
                }
                _player.Place(start with { Y = _world.GroundHeight(start) }, yaw, Math.Min(_debug.BridgeSpeed ?? 0f, _player.MaxSpeed));
                _bridgeJumpTest = best;
                Console.WriteLine($"Test: auto davanti al ponte in {best.Center.X:F1}, {best.Center.Z:F1} (lungo {best.Span:F1})");
            }
            else Console.WriteLine("Test: nessun ponte nel territorio caricato");
        }

        if (_debug.AimPole && _time > 0.3f && !_onFoot)
        {
            // Test: l'auto sulla strada a 10 unità dal palo più vicino, puntata contro di lui
            _debug.AimPole = false;
            Vector3? best = null;
            foreach (var zone in _world.Zones)
                foreach (var pole in zone.PoleBases())
                    if (best == null || Vector3.DistanceSquared(pole, _player.Position) < Vector3.DistanceSquared(best.Value, _player.Position))
                        best = pole;
            if (best is { } target && RoadNetwork.Current.Nearest(new Vector2(target.X, target.Z), 8f, out var hit))
            {
                Vector2 t = hit.Edge.Tangent(hit.S), from = hit.Point - t * 10f;
                Vector2 aim = Vector2.Normalize(new Vector2(target.X, target.Z) - from);
                _player.Place(new Vector3(from.X, _player.Position.Y, from.Y), MathF.Atan2(aim.X, aim.Y));
                Console.WriteLine($"Test: auto puntata contro il palo in {target.X:F1}, {target.Z:F1}");
            }
        }

        if (_debug.HitTest && _time > 0.4f && !_onFoot && _peds?.Nearest(_player.Position) is { } walker)
        {
            // Test: l'auto a 9 unità dal passante, sulla strada se possibile, puntata contro di lui
            _debug.HitTest = false;
            Vector3 origin = walker;
            for (int i = 0; i < 16; i++)
            {
                float a = i * MathF.Tau / 16f;
                Vector3 p = walker + new Vector3(MathF.Sin(a), 0f, MathF.Cos(a)) * 9f;
                if (_world.IsRoad(p) && _world.IsWalkable(p, 0.7f)) { origin = p; break; }
            }
            _player.Place(origin with { Y = _world.GroundHeight(origin) }, MathF.Atan2(walker.X - origin.X, walker.Z - origin.Z));
            Console.WriteLine($"Test: auto puntata contro un passante in {walker.X:F1}, {walker.Z:F1}");
        }

        if (_debug.StealTest && _traffic != null)
        {
            // Test del furto: l'auto del traffico più vicina si ferma, si scende, si va alla sua portiera e si preme E
            if (_stealStep == 0 && _time > 0.4f && !_onFoot && _traffic.Followed(_player.Position) is not null)
            {
                _traffic.FreezeFollowed();
                ToggleOnFoot();
                _stealStep = 1;
            }
            else if (_stealStep == 1 && _time > 1.3f && _traffic.Followed(_player.Position) is { } target)
            {
                Vector3 left = new(MathF.Cos(target.Yaw), 0f, -MathF.Sin(target.Yaw));
                foreach (float k in new[] { 1f, -1f })
                {
                    Vector3 spot = target.Pos + left * (1.25f * k);
                    if (!_world.IsWalkable(spot, Villager.Radius)) continue;
                    _kid.Position = spot with { Y = _world.GroundHeight(spot) };
                    break;
                }
                _stealStep = 2;
            }
            else if (_stealStep == 2 && _time > 1.8f)
            {
                Console.WriteLine($"Test: furto {(_traffic.CanSteal(new Vector2(_kid.Position.X, _kid.Position.Z), StealSpeed) ? "possibile" : "NON possibile")}");
                ToggleOnFoot();
                _stealStep = 3;
            }
        }

        if (_debug.Barricade && _time > 0.3f && !_onFoot && _traffic?.BarrierSpot(_player.Position, 7f, _debug.BarricadeRoom) is { } barrier)
        {
            _debug.Barricade = false;
            _player.Place(barrier.Pos with { Y = _world.GroundHeight(barrier.Pos) }, barrier.Yaw);
        }

        if (_debug.Shove > 0f && _time > _debug.Shove && _traffic != null)
        {
            _debug.Shove = 0f;
            _traffic.KnockFollowed(3.5f, _debug.ShoveSpin);
            Console.WriteLine("Test: spinta all'auto seguita");
        }

        if (_debug.Obstruct && _time > 0.3f && !_onFoot && _traffic?.Followed(_player.Position) is { } waiting)
        {
            // Test: l'auto messa di traverso sulla strada, 8 unità davanti a un'auto del traffico; poi si scende e ci si
            // allontana (vedi --wasd)
            _debug.Obstruct = false;
            Vector3 fwd = new(MathF.Sin(waiting.Yaw), 0f, MathF.Cos(waiting.Yaw));
            Vector3 at = waiting.Pos + fwd * 8f;
            _player.Place(at with { Y = _world.GroundHeight(at) }, waiting.Yaw + MathF.PI * 0.5f);
            _player.EngineOn = false;
            _debug.Toggles.Add(_time + 0.2f);
            Console.WriteLine($"Test: auto di traverso davanti a un'auto del traffico in {at.X:F1}, {at.Z:F1}");
        }

        if (_debug.RearEnd is { } offset && _time > 0.3f && !_onFoot && _traffic?.Followed(_player.Position) is { } rear)
        {
            // Test: l'auto 6 unità dietro a quella del traffico più vicina, che si ferma (come al rosso) fino a RearEndRelease
            _debug.RearEnd = null;
            _traffic.FreezeFollowed();
            Vector3 fwd = new(MathF.Sin(rear.Yaw), 0f, MathF.Cos(rear.Yaw)), side = new(fwd.Z, 0f, -fwd.X);
            Vector3 origin = rear.Pos - fwd * 6f + side * offset;
            _player.Place(origin with { Y = _world.GroundHeight(origin) }, rear.Yaw);
            Console.WriteLine($"Test: auto dietro a un'auto del traffico in {rear.Pos.X:F1}, {rear.Pos.Z:F1}, di lato {offset:F1}");
        }
        if (_debug.TrainHit is { } th && !_onFoot && _trains?.AheadOfNose(20f, out var railDir) is { } onRail)
        {
            // Test: col treno lanciato l'auto ferma sul binario 20 unità davanti al muso, spostata di lato e ruotata
            _debug.TrainHit = null;
            Vector2 o = onRail + new Vector2(-railDir.Y, railDir.X) * th.X;
            float yaw = MathF.Atan2(railDir.X, railDir.Y) + th.Y * MathF.PI / 180f;
            // Con --treno-traffico sul binario va un'auto del traffico e la nostra guarda da 6 unità di lato
            if (_debug.TrainHitTraffic && _traffic?.PlaceNearest(o, yaw) == true)
                o = onRail + new Vector2(-railDir.Y, railDir.X) * 6f;
            _player.Place(new Vector3(o.X, _world.GroundHeight(new Vector3(o.X, 0f, o.Y)), o.Y), yaw);
            Console.WriteLine($"Test: {(_debug.TrainHitTraffic ? "auto del traffico" : "auto")} sul binario in {onRail.X:F1}, {onRail.Y:F1}");
        }
        if (_debug.Gates && _time > 0.3f && !_onFoot && _trains?.CloseNearest(new Vector2(_player.Position.X, _player.Position.Z), 40f, out var roadDir) is { } gate)
        {
            // Test: il passaggio a livello più vicino si chiude e l'auto parte 12 unità prima, puntata contro le sbarre
            _debug.Gates = false;
            foreach (float k in new[] { 1f, -1f })
            {
                Vector2 o = gate - roadDir * (12f * k);
                var p = new Vector3(o.X, 0f, o.Y);
                if (!_world.IsRoad(p)) continue;
                _player.Place(p with { Y = _world.GroundHeight(p) }, MathF.Atan2(gate.X - o.X, gate.Y - o.Y));
                Console.WriteLine($"Test: passaggio a livello chiuso in {gate.X:F1}, {gate.Y:F1}");
                break;
            }
        }
        if (_time > _debug.RearEndRelease) { _debug.RearEndRelease = float.MaxValue; _traffic?.ReleaseFollowed(); }
        if (_debug.RamTraffic && _time > 0.3f && !_onFoot && _traffic?.Followed(_player.Position) is { } victim)
        {
            // Test: l'auto a 7 unità di fianco a quella del traffico, puntata contro di lei (anticipandone la marcia)
            _debug.RamTraffic = false;
            _traffic.FreezeFollowed();
            Vector3 side = new(MathF.Cos(victim.Yaw), 0f, -MathF.Sin(victim.Yaw));
            Vector3 aim = victim.Pos + new Vector3(MathF.Sin(victim.Yaw), 0f, MathF.Cos(victim.Yaw)) * 3f;
            // Di fianco, dal lato dove c'è strada libera; se non c'è, dietro (tamponamento)
            Vector3 origin = victim.Pos - new Vector3(MathF.Sin(victim.Yaw), 0f, MathF.Cos(victim.Yaw)) * 8f;
            foreach (float k in new[] { 1f, -1f })
            {
                Vector3 p = aim + side * (7f * k);
                if (_world.IsRoad(p) && _world.IsWalkable(p, 0.6f)) { origin = p; break; }
            }
            _player.Place(origin with { Y = _world.GroundHeight(origin) }, MathF.Atan2(aim.X - origin.X, aim.Z - origin.Z));
            Console.WriteLine($"Test: auto puntata contro un'auto del traffico in {victim.Pos.X:F1}, {victim.Pos.Z:F1}");
        }

        if (_wreck != null) UpdateWreck(dt); // l'aereo si è schiantato: vedi Game.Aircraft.cs
        else if (_onFoot)
        {
            // L'auto resta parcheggiata a motore spento.
            if (_debug.SitTest && !_kid.Busy && !_onTrain && !_kid.Seated)
            {
                // Test: davanti alla seduta più vicina (entro 80), poi E: ci si siede
                _debug.SitTest = false;
                if (_world.NearestSeat(_kid.Position, 80f) is { } near)
                {
                    var front = near.Pos + new Vector3(MathF.Sin(near.Yaw), 0f, MathF.Cos(near.Yaw)) * 0.5f;
                    _kid.Position = front with { Y = _world.GroundHeight(front) };
                    HandleKey(Key.E);
                    Console.WriteLine($"Test: seduti in {near.Pos.X:F1}, {near.Pos.Z:F1}");
                }
            }
            if (_debug.Platform && !_kid.Busy && !_onTrain && !_boarding && _trains != null
                && _trains.AlightPoint(out var platform, out float platformYaw))
            {
                // Test: subito sulla banchina, girati verso il treno
                _kid.Position = platform;
                _kid.Yaw = _footYaw = platformYaw + MathF.PI;
                _debug.Platform = false;
            }
            // A piedi come in GTA 5: WASD o frecce (levetta sinistra) rispetto alla visuale, e il personaggio si volta
            // sempre da solo dove va: con indietro si gira e corre verso la camera, non indietreggia mai. Shift (✕) corre,
            // Ctrl (levetta appena inclinata) va piano. Il mouse (levetta destra) gira la visuale attorno a lui.
            if (_onTrain || _house != null) input = Vector3.Zero; // a bordo cammina RideTrain, in casa UpdateHouse
            else if (input == Vector3.Zero)
                input = _camera.Right * moveX + _camera.Forward * moveY;
            if (!_onTrain && _house == null && jumpPressed) _kid.Jump();
            _player.Handbrake = false;
            _player.Update(dt, Vector2.Zero, false, _world, _particles);
            if (_house != null) { } // in casa: vedi UpdateHouse
            else if (_kid.Seated)
            {
                // Seduti: si resta fermi; muovendosi ci si alza
                _kid.SitTick(dt);
                if (MathF.Abs(moveX) + MathF.Abs(moveY) > 0.3f) StandFromSeat();
            }
            else if (!_onTrain) _kid.Update(dt, input, slow, _world, _particles, BlockedByOwnCars, sprint: sprint && !slow);
            if (_kid.Hidden && _boarding)
            {
                // Il saltello sulla carrozza è finito: si è dentro, davanti alla porta, rivolti verso i sedili
                _boarding = false;
                _onTrain = true;
                _seat = -1;
                _cabin = new Vector2(0f, Trains.DoorZ - 0.15f);
                _cabinYaw = _cabinLook = MathF.PI;
                if (_debug.FaceHead) _cabinYaw = _cabinLook = 0f;
                if (_debug.Driver && _trains != null)
                {
                    // Test: subito nella cabina, ai comandi
                    _trains.RideCar = 0;
                    _cabin = Trains.DriverSeat;
                    _driving = true;
                    _trains.TakeControl();
                    if (_debug.Lights) _trains.Headlights = true; // (test: --lights accende anche i fari del treno)
                    if (_debug.TrainAhead is { } dist) _trains.PlaceAheadForTest(dist, 20f);
                    if (_debug.TrainBehind is { } back) _trains.PlaceBehindForTest(back);
                }
                _cabinTilt = CabinTiltRest;
                _kid.SizeScale = Trains.InsideScale; // dentro si è più piccoli: la carrozza diventa grande
                if (_trains != null) _trains.Inside = true;
                Console.WriteLine("In treno");
            }
            else if (_kid.Hidden && !_onTrain)
            {
                // Il saltello per rientrare è finito: si torna a guidare
                _onFoot = false;
                _player.EngineOn = true;
            }
        }
        else if (_onBaggage) UpdateBaggage(dt, steerIn, throttleIn, _keyboard.IsKeyPressed(Key.Space) || pad.Handbrake); // vedi Game.Baggage.cs
        else if (_pilotedAircraft is { } aircraft)
        {
            // Spazio tenuto: in volo il pilota automatico porta a terra (vedi Game.Aircraft.cs); a terra frena
            bool space = _keyboard.IsKeyPressed(Key.Space) || pad.Handbrake || _debug.AutopilotHold;
            if (LandingAssist(aircraft, space) is { } auto) (planeRoll, flightPitch, planeThrottle) = auto;
            aircraft.Update(dt, planeRoll, flightPitch, planeThrottle, space, _world, BlockedByOwnCars);
            if (_debug.Shots.Count > 0 && (int)(_time * 2f) != (int)((_time - dt) * 2f)) // test: lo stato del volo ogni mezzo secondo
                Console.WriteLine($"  t={_time:F1} quota={aircraft.Height:F1} v={aircraft.Speed:F1} becc={aircraft.Pitch * 57.3f:F0} roll={aircraft.Roll * 57.3f:F0} su={aircraft.Up.Y:F2} {(aircraft.Airborne ? "in volo" : "a terra")}"
                    + (Airport.Current is { } apt ? $" locale={apt.Local(new Vector2(aircraft.Position.X, aircraft.Position.Z)):F0} pista={Airport.OnRunway(apt.Local(new Vector2(aircraft.Position.X, aircraft.Position.Z)))}" : "")
                    + (_autopilot is { } ap ? $" [{ap.Phase}]" : ""));
            if (aircraft.Crashed != null) StartWreck(aircraft);
        }
        else
        {
            // Guida con le frecce; rilasciati i tasti l'auto prosegue per inerzia, senza frenare da sola.
            // Freno a mano (spazio): tirato in velocità con lo sterzo fa entrare in curva in derapata
            _player.Handbrake = _keyboard.IsKeyPressed(Key.Space) || pad.Handbrake
                                || (_time >= _debug.HandbrakeFrom && _time < _debug.HandbrakeUntil);
            if (_garage != null) UpdateGarage(dt, pad.SteerX); // nel garage l'auto sta sulla pedana (vedi Game.Garage.cs)
            else
            {
                bool wasAirborne = _player.Airborne;
                _player.Update(dt, new Vector2(steerIn, throttleIn), slow, _world, _particles);
                if (_bridgeJumpTest is { } bridge && !wasAirborne && _player.Airborne && _world.BridgeUnder(_player.Position) == bridge)
                {
                    Console.WriteLine($"Test: stacco dal ponte a {MathF.Abs(_player.Speed):F1} u/s");
                    _bridgeJumpTest = null;
                }
            }
            CheckGarageEntry(); // entrando in auto in un'officina si apre la schermata del meccanico
        }
        // Il treno avanza; se il muso in corsa prende l'auto la sbalza via, poi chi gli è finito addosso va di lato
        if (_trains != null) _trains.Aboard = _onTrain; // (i fari del treno li comanda chi è a bordo)
        _trains?.Update(dt, new Vector2(ActivePos.X, ActivePos.Z));
        // Il treno guidato ha preso quello davanti: scintille e schegge tra i due, la botta, e chi è a bordo sente lo
        // scossone (la camera trema; in piedi si viene sbalzati in avanti)
        if (_trains != null && _trains.TakeCrash(out var trainAt, out var trainDir, out float trainHit))
        {
            var p3 = new Vector3(trainAt.X, Terrain.Height(trainAt.X, trainAt.Y) + 1.3f, trainAt.Y);
            _particles.Shards(p3, trainDir, trainHit * 1.5f);
            _particles.Dust(p3 with { Y = p3.Y - 1f }, 4 + (int)(trainHit * 2f));
            CrashSound(trainAt, MathF.Min(trainHit / 5f, 1.5f));
            if (_onTrain)
            {
                _trainShake = MathF.Max(_trainShake, Math.Clamp(trainHit / 6f, 0.15f, 1f));
                if (_seat < 0 && !_driving)
                {
                    float r = Villager.Radius * Trains.InsideScale;
                    for (float push = MathF.Min(trainHit * 0.08f, 0.6f); push > 0.02f; push *= 0.5f)
                    {
                        var to = _cabin + new Vector2(0f, push);
                        if (Trains.FreeInside(to, r, _trains.InLoco)) { _cabin = to; break; }
                    }
                }
            }
        }
        _trainShake = MathF.Max(0f, _trainShake - dt * 1.2f);
        if (_trains != null)
        {
            // L'auto del giocatore, quelle parcheggiate (anche quella lasciata sul binario scendendo) e il traffico
            TrainStrike(_player);
            foreach (var car in _parked) TrainStrike(car);
            if (_traffic != null)
                foreach (var (at, vel, strength) in _traffic.TrainStrikes(_trains))
                {
                    _particles.Shards(at, vel, vel.Length());
                    _particles.Dust(at with { Y = at.Y - 0.4f }, 6);
                    CrashSound(new Vector2(at.X, at.Z), strength);
                }
            if (_onTrain) RideTrain(dt, moveX, moveY, sprint, slow, jumpPressed);
            else if (_onFoot && !_boarding && _house == null) _trains.PushOut(ref _kid.Position, Villager.Radius);
        }
        if (_house != null) UpdateHouse(dt, moveX, moveY, sprint, slow, jumpPressed); // in casa: vedi Game.House.cs
        UpdateFade(dt);
        Mark("guida");

        // Il muso del treno in corsa prende l'auto: la sbalza via; poi, se gli è rimasta addosso, va di lato
        void TrainStrike(Car car)
        {
            var vel = new Vector2(car.Velocity.X, car.Velocity.Z);
            if (_trains!.Strike(car.Box, vel, out var dir, out float speed, out var at, out var away))
                CrashSound(at, car.TrainStrike(dir, speed, at, away, _particles));
            _trains.PushOut(ref car.Position, 1.05f);
        }
        // Il colpo si sente forte da vicino e sfuma con la distanza da chi si comanda
        void CrashSound(Vector2 at, float strength)
        {
            float near = 1f - Math.Clamp(Vector2.Distance(at, new Vector2(ActivePos.X, ActivePos.Z)) / 60f, 0f, 1f);
            if (near > 0f) _engine?.Crash(strength, near);
        }
        // Il traffico gira attorno a chi si comanda; il personaggio conta come ostacolo solo quando è a terra
        // Le auto parcheggiate restano lì (spinte da un urto scivolano e si fermano)
        foreach (var car in _parked) car.Update(dt, Vector2.Zero, false, _world, _particles);
        _owned.Clear();
        _owned.Add(_player);
        _owned.AddRange(_parked);
        // I passanti non attraversano le auto del giocatore; le auto del traffico si fermano per loro
        _peds?.Update(dt, _world, _particles, ActivePos, BlockedByOwnCars, driver: InCar ? _player : null, makeWay: _traffic?.MakeWay);
        _traffic?.Update(dt, _time, _world, _owned,
                         _onFoot && !_onTrain && _house == null && !_kid.Hidden ? _kid.Position : null, ActivePos, _peds?.Positions);
        Mark("traffico+passanti");
        Zone? spawned = _world.Update(dt, ActivePos);
        Mark("territorio");
        if (spawned != null)
            Console.WriteLine($"Nuovo territorio ({spawned.X},{spawned.Z}): {spawned.Name}");

        // Scintille dai falò (solo quelli che si possono vedere)
        foreach (var zone in _world.Zones)
        {
            if (!InView(ZoneArea(zone))) continue;
            foreach (var c in zone.Campfires)
                if (_rng.NextSingle() < dt * 7f)
                    _particles.Ember(zone.Origin + c + new Vector3(0, zone.YOffset, 0));
        }

        _particles.Update(dt);
        _skids.Update(dt, _player);
        // La camera anticipa un po' nella direzione di marcia, di più quando si va veloci
        // In derapata la camera da dietro segue la direzione di marcia, così si vede l'auto di traverso
        // A piedi la visuale da dietro segue il personaggio come se fosse una mini auto
        // In treno la camera sta dietro la carrozza, larga come dietro l'auto (walk: false)
        _fov = Noise.Lerp(_fov, _garage != null ? SeatFov : _house != null ? CabinFov : !_onTrain || _farView ? FieldOfView : _seat >= 0 || _driving ? SeatFov : CabinFov, Noise.Damp(6f, dt));
        // In treno, dall'alto, la camera si allontana (di più quanto più si va forte): si vede il convoglio intero
        float zoomTo = _onTrain && _farView && _trains != null ? 6f + MathF.Min(MathF.Abs(_trains.RideView.Speed) * 0.7f, 10f) : 0f;
        _trainZoom = Noise.Lerp(_trainZoom, zoomTo, Noise.Damp(1.5f, dt));
        _camera.Extra = _pilotedAircraft != null ? 10f : _trainZoom;
        _camera.ChaseExtra = _pilotedAircraft != null ? 6f : _onBaggage ? 1.5f : 0f;
        // In treno la visuale è dentro la carrozza (la decide RideTrain); altrimenti quella normale
        if (_garage != null) GarageCamera(dt); // nel garage: visuale fissa sulla pedana (vedi Game.Garage.cs)
        else if (_pilotedAircraft is { } piloted && !_farView) FlightCamera(dt, piloted); // vedi Game.Aircraft.cs
        else if (_wreck != null && !_farView) WreckCamera(dt);
        else if (_house != null) { } // in casa la camera la mette UpdateHouse
        else if (!_onTrain)
        {
            _flightCam = false;
            _camera.Unfix();
            // Come in GTA la camera, se il mouse è fermo, torna piano alle spalle di chi corre in avanti o di lato; quando
            // invece indietreggia verso la camera non gira: arretra con lui, che resta di spalle
            _mouseLookIdle += dt;
            Vector3 kv = _kid.Velocity with { Y = 0f };
            float follow = 0f, heading = _onFoot ? _kid.Yaw : _onBaggage && _baggage != null ? _baggage.Yaw : _player.CameraYaw; // (nell'inversione a U la camera gira con l'auto)
            if (_onFoot && _mouseLookIdle > 0.6f && kv.LengthSquared() > 0.5f)
                follow = Noise.Smooth(-0.2f, 0.5f, Vector3.Dot(Vector3.Normalize(kv), _camera.Forward));
            Vector3 camAt = ActivePos + ActiveVelocity * 0.3f;
            if (_debug.FollowTraffic && _traffic?.Followed(ActivePos) is { } car) (camAt, heading) = car;
            if (_farView && _airportCameraTarget is { } airportTarget) camAt = airportTarget;
            if (_pilotedAircraft is { } flight)
                (camAt, heading) = (flight.Position + flight.Forward * 2.1f + Vector3.UnitY * 0.75f, flight.Yaw);
            _camera.Update(dt, camAt, chase: !_farView, heading,
                           walk: _onFoot, follow: follow);
            AvoidWalls(dt);
            // A piedi la camera può scendere quasi a terra (guardando in su): mai sotto il terreno, e la visuale passa
            // sopra prati e scarpate tra lei e il personaggio
            if (!_onFoot) _camera.Floor = _camFloor = float.MinValue;
            else
            {
                float floor = TerrainFloor();
                _camFloor = _camera.ClipLookAt.HasValue || floor >= _camFloor ? floor : Noise.Lerp(_camFloor, floor, Noise.Damp(4f, dt));
                _camera.Floor = _camFloor;
                _cameraInside = !_farView && _world.InsideSolid(_camera.Position, 0f);
            }
            // Guardando il cielo da sotto, o con la camera addosso (stretti contro un muro), il personaggio sta davanti alla
            // camera: diventa quasi trasparente
            float near = Vector3.Distance(_camera.Position, ActivePos + new Vector3(0f, FootCameraHeight, 0f));
            float fadeStart = _camera.ClipLookAt.HasValue ? 0.65f : 0.25f;
            _kidAlpha = MathF.Min(1f - 0.8f * Noise.Smooth(0.06f, 0.4f, _camera.LookUp), Noise.Smooth(fadeStart, 1.3f, near));
        }
        UpdateMap(dt);
        if (_engine != null) _engine.Horn = (InCar || _onBaggage) && (_keyboard.IsKeyPressed(Key.H) || pad.Horn); // clacson: H (solo in auto)
        if (_onBaggage && _baggage != null) // il motorino del trattorino: basso, sale un poco col gas
            _engine?.Update(dt, 0.12f + 0.3f * MathF.Abs(_baggage.Speed) / BaggageTrain.MaxSpeed, MathF.Abs(throttleIn) * 0.6f, running: true);
        else if (_pilotedAircraft is { } engineAircraft)
            _engine?.Update(dt, 0.22f + 0.45f * engineAircraft.Throttle + 0.3f * engineAircraft.Speed / Aircraft.MaxSpeed, engineAircraft.Throttle, running: true);
        else _engine?.Update(dt, _player.Rpm, _player.Throttle, running: _player.EngineOn, skid: _player.Skid);

        _day.Update(dt);

        _titleTimer += deltaTime;
        if (_titleTimer > 0.25)
        {
            _titleTimer = 0;
            var here = _world.ZoneAt(ActivePos);
            // Prestazioni sempre visibili: FPS medi e fotogramma più lento dall'ultimo aggiornamento
            string perf = _frameTime > 0 ? $"{_frames / _frameTime:F0} FPS (max {_worstFrame * 1000:F0} ms)" : "";
            _frames = 0;
            _frameTime = _worstFrame = 0;
            // Vicino a un punto di riferimento se ne legge il nome: così si impara la mappa
            string near = "";
            foreach (var l in GameMap.Current.Landmarks)
                if (Vector2.Distance(l.Pos, new Vector2(ActivePos.X, ActivePos.Z)) < 45f) near = $"  ({l.Name})";
            string place = RoadNetwork.Current.SettlementAt(ActivePos.X, ActivePos.Z)?.Name
                           ?? (here != null ? GameMap.DistrictName(GameMap.Current.At(here.X, here.Z)) : "...");
            _window.Title = $"Roads  |  {_day.Clock}  |  {place}{near}  |  territorio esplorato: {_world.Count}"
                            + (_onBaggage ? "  |  trenino dei bagagli: W/S o FRECCE avanti e indietro, A/D sterzo, SPAZIO freno, E per scendere da fermo"
                              : _pilotedAircraft != null ? "  |  aereo: FRECCIA SU/GIÙ potenza, A/D rollio (a terra sterza), W/S beccheggio (S muso su), SPAZIO tenuto: in volo pilota automatico di atterraggio, a terra freni, E per scendere da fermo"
                              : _onTrain ? TrainStatus() : _house != null ? HouseStatus() : _onFoot ? "  |  a piedi" + BoardHint() : "")
                            + (_player.Headlights ? "  |  fari accesi" : "") + (_player.NeedsService ? "  |  auto da riparare" : _player.Wear > 0f ? "  |  auto danneggiata" : "") + GarageHint() + $"  |  {perf}";
        }
    }

    /// <summary>Gli uniform del fotogramma per lo shader in uso (<see cref="_lit"/>): camera, luci, cielo, lampioni.</summary>
    private void SetupLit(Matrix4x4 proj, Matrix4x4 lightSpace, Vector3 lightDir)
    {
        _lit.Use();
        _lit.SetFloat("uAlpha", 1f);
        _lit.SetMatrix("uProj", proj);
        _lit.SetMatrix("uView", _camera.View);
        _lit.SetMatrix("uLightSpace", lightSpace);
        _lit.SetVector3("uLightDir", lightDir);
        _lit.SetVector3("uLightColor", _day.LightColor);
        _lit.SetVector3("uAmbientLow", _day.AmbientLow);
        _lit.SetVector3("uAmbientHigh", _day.AmbientHigh);
        SetSkyColors(_lit);
        // Fari: quelli dell'auto, o in treno quelli della locomotiva (accesi col tasto F): illuminano il binario davanti
        if (_onTrain && _trains != null)
        {
            var (pl, pr, dl, dr) = _trains.RideHeadlights;
            _lit.SetInt("uHeadOn", _trains.Headlights ? 1 : 0);
            _lit.SetVector3("uHeadPos[0]", pl);
            _lit.SetVector3("uHeadPos[1]", pr);
            _lit.SetVector3("uHeadDir[0]", dl);
            _lit.SetVector3("uHeadDir[1]", dr);
        }
        else
        {
            _lit.SetInt("uHeadOn", _player.Headlights ? 1 : 0);
            _lit.SetVector3("uHeadPos[0]", _player.HeadlightPos(-1f));
            _lit.SetVector3("uHeadPos[1]", _player.HeadlightPos(1f));
            _lit.SetVector3("uHeadDir[0]", _player.HeadlightDir(-1f));
            _lit.SetVector3("uHeadDir[1]", _player.HeadlightDir(1f));
        }
        // Fari e bagliore degli stop: pieni di notte; di giorno il sole li copre (niente terreno bruciato sul bianco)
        float darkness = 1f - _day.Daylight;
        _lit.SetFloat("uHeadGlow", 0.2f + 0.8f * darkness * darkness);
        _lit.SetVector3("uTailPos", _player.TailLightPos);
        _lit.SetVector3("uTailDir", _player.TailLightDir);
        _lit.SetFloat("uTailGlow", darkness * ((_player.Headlights ? 0.25f : 0f) + 0.9f * _player.BrakeLight));
        SetLamps();
        _lit.SetVector3("uCameraPos", _camera.Position);
        _lit.SetVector3("uFocus", ActivePos + new Vector3(0, _onFoot ? 0.35f : 0.45f, 0));
        _lit.SetInt("uOnFoot", _onFoot || _garage != null ? 1 : 0); // (nel garage le sue pareti restano solide, come le case a piedi)
        _lit.SetInt("uCamInside", _cameraInside && !_onTrain && _garage == null && _house == null ? 1 : 0);

        _farFog = null;
        SetFog(false);
        _lit.SetFloat("uTime", _time);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _shadow.Texture);
        _lit.SetInt("uShadowMap", 0);

        _lit.SetInt("uWater", 0);
        _lit.SetInt("uCloud", 0);
    }

    private const int MaxLamps = 24; // come uLampPos nello shader
    private readonly float[] _lampXyz = new float[MaxLamps * 3];
    private readonly List<(float D, Vector3 P)> _lampNear = new();

    /// <summary>Di notte i lampioni più vicini alla visuale fanno luce vera sulla strada (pozze di luce calda).</summary>
    private void SetLamps()
    {
        float glow = Noise.Smooth(0.3f, 0.75f, 1f - _day.Daylight);
        float natural = glow; // i lampioni in strada si accendono col buio
        if (_garage != null) glow = MathF.Max(glow, 0.8f); // nel garage la luce del soffitto è sempre accesa
        if (_house != null) natural = 0f; // in casa niente lampioni: le lampade di casa (accese, più forti col buio)
        if (_house != null) glow = 0.22f + 0.42f * glow;
        _lampNear.Clear();
        if (glow > 0.01f || _garage != null)
        {
            // Centro un po' avanti alla camera: lì c'è ciò che si vede
            Vector3 c = _camera.Target + _camera.Forward * 10f;
            foreach (var zone in natural > 0.01f ? _world.Zones : [])
                foreach (var p in zone.LampLights)
                {
                    float d = Vector2.DistanceSquared(new(p.X, p.Z), new(c.X, c.Z));
                    if (d < 45f * 45f) _lampNear.Add((d, p));
                }
            _lampNear.Sort((a, b) => a.D.CompareTo(b.D));
            if (_garage != null) _lampNear.Insert(0, (0f, GarageLight())); // la plafoniera dell'officina, per prima
        }
        HouseLamps();
        _lampGlow = glow;
        _lampArea = new Vector4(float.NaN);
        LampsFor(default);
        _lit.SetFloat("uLampGlow", glow);
    }

    private float _lampGlow;
    private Vector4 _lampArea = new(float.NaN);

    /// <summary>
    /// Di notte ogni pezzo di territorio riceve solo i lampioni che possono illuminarlo (entro la portata della loro
    /// pozza di luce): lo shader ne scorre pochi invece di tutti quelli vicini alla camera. Gli oggetti senza ingombro
    /// (auto, personaggi) ricevono i più vicini alla camera.
    /// </summary>
    private void LampsFor(in DrawItem item)
    {
        if (_lampGlow <= 0.01f) return;
        Vector4 area = item.HasArea ? item.Area : default;
        if (area == _lampArea) return;
        _lampArea = area;
        int n = 0;
        foreach (var (_, p) in _lampNear)
        {
            if (item.HasArea && RectDistance(new Vector2(p.X, p.Z), area) > 8.6f) continue;
            _lampXyz[n * 3] = p.X;
            _lampXyz[n * 3 + 1] = p.Y;
            _lampXyz[n * 3 + 2] = p.Z;
            if (++n == MaxLamps) break;
        }
        _lit.SetInt("uLampCount", n);
        if (n > 0) _lit.SetVector3Array("uLampPos[0]", _lampXyz.AsSpan(0, n * 3));
    }

    private void CollectScene(Matrix4x4 viewProj)
    {
        _fading.Clear();
        _viewProj = viewProj;
        _opaque.Clear();
        _water.Clear();
        _ghost.Clear();
        _cloudItems.Clear();
        if (_house != null)
        {
            // In casa si vede solo la casa (e chi c'è dentro): il resto del mondo è fuori dalle finestre
            _house.Collect(_opaque, _day.Daylight);
            if (_kidAlpha > 0.01f) _kid.Collect(_kidAlpha < 0.99f ? _ghost : _opaque);
            _particles.Collect(_opaque);
            return;
        }
        // Finestre, lampioni e lanterne: accesi col buio
        float night = Noise.Smooth(0.3f, 0.75f, 1f - _day.Daylight);

        foreach (var zone in _world.Zones)
        {
            // Si disegna solo ciò che è entro la nebbia E dentro l'inquadratura
            Vector4 area = ZoneArea(zone);
            float lift = zone.YOffset;
            if (!InView(area) || !InFrustum(area, -5f + MathF.Min(lift, 0f), 8f + MathF.Max(lift, 0f))) continue;
            Matrix4x4 m = zone.Model;
            _opaque.Add(new DrawItem(zone.Opaque, m, Area: area, Static: true));
            _opaque.Add(new DrawItem(zone.Scenery, m, SeeThrough: true, Area: area, Static: true));
            if (NearSightLine(area) && AnyFading(zone))
            {
                _fading.Add(zone.Scenery);
                if (zone.Glow != null) _fading.Add(zone.Glow);
            }
            zone.CollectMovables(_opaque, area); // rocce e cespugli spostati, disegnati a parte
            if (zone.Water != null) _water.Add(new DrawItem(zone.Water, m, Area: area));
            if (zone.Glow != null)
                _opaque.Add(new DrawItem(zone.Glow, m, 0.1f + 0.9f * night, CastShadow: false, SeeThrough: true, Area: area));
            // Semafori: per ogni testa la lente accesa in questo istante
            foreach (var h in zone.TrafficHeads)
            {
                var light = TrafficLights.State(h.Node, h.Group, _time);
                _opaque.Add(new DrawItem(_signalLit[(int)light],
                                         Matrix4x4.CreateRotationY(h.Yaw) * Matrix4x4.CreateTranslation(h.World), 1f, CastShadow: false));
            }

            for (int i = 0; i < zone.Campfires.Count; i++)
            {
                float t = _time * 1f + i;
                var flicker = Matrix4x4.CreateScale(1f + 0.12f * MathF.Sin(t * 11f), 0.9f + 0.2f * MathF.Sin(t * 17f + 1f), 1f + 0.12f * MathF.Cos(t * 13f));
                _opaque.Add(new DrawItem(_flame, flicker * Matrix4x4.CreateRotationY(t * 0.8f)
                                                 * Matrix4x4.CreateTranslation(zone.Campfires[i] + new Vector3(0, 0.1f, 0)) * m,
                                         0.9f, CastShadow: false));
            }
        }

        // Punti di riferimento: si disegnano sempre, ma la nebbia li copre come tutto il resto
        foreach (var l in _world.Landmarks) l.Collect(_opaque, _time, night);
        // Treno e passaggi a livello (solo quelli entro la vista)
        var camFlat = new Vector2(_camera.Position.X, _camera.Position.Z);
        _trains?.Collect(_opaque, night, p => Vector2.Distance(p, camFlat) < ViewRange + 12f);
        _traffic?.Collect(_opaque, night, p => Vector2.Distance(p, camFlat) < ViewRange + 4f);
        _peds?.Collect(_opaque, p => Vector2.Distance(p, camFlat) < ViewRange);

        _cloudItems.Clear();
        _clouds.Collect(_cloudItems, _camera.Target, _time);

        _player.Collect(_opaque);
        foreach (var aircraft in _aircraft)
            if (aircraft == _pilotedAircraft || Vector2.Distance(new(aircraft.Position.X, aircraft.Position.Z), camFlat) < ViewRange + 5f)
                aircraft.Collect(_opaque, night);
        _wreck?.Collect(_opaque);
        if (_baggage != null && (_onBaggage || Vector2.Distance(new(_baggage.Position.X, _baggage.Position.Z), camFlat) < ViewRange + 6f))
            _baggage.Collect(_opaque, night);
        if (_garage != null) CollectTurntable(_opaque);
        foreach (var car in _parked)
            if (Vector2.Distance(new Vector2(car.Position.X, car.Position.Z), camFlat) < ViewRange + 4f) car.Collect(_opaque);
        if (_kidAlpha > 0.01f) _kid.Collect(_kidAlpha < 0.99f ? _ghost : _opaque);
        _particles.Collect(_opaque);
    }

    private unsafe void OnRender(double deltaTime)
    {
        Mark("resto aggiornamento");
        _frames++;
        _frameTime += deltaTime;
        _worstFrame = Math.Max(_worstFrame, deltaTime);

        Vector2D<int> size = _window.FramebufferSize;
        if (size.X == 0 || size.Y == 0) return;

        CollectScene(_camera.View * Projection((float)size.X / size.Y));
        Mark("raccolta scena");

        // --- 1. Shadow map dal punto di vista del sole, centrata sulla camera ---
        // In vista di guida si vede lontano davanti: l'area delle ombre si sposta in avanti
        Vector3 center = _camera.Target + _camera.Forward * (12f * _camera.Chase);
        Vector3 lightDir = _day.LightDir;
        // La parte fissa si ridisegna se la camera si è spostata oltre il margine, se il sole (o la luna) si è mosso o
        // se il territorio caricato è cambiato; altrimenti si riusa
        var zones = (_world.LoadedCount, _world.Count);
        bool redo = _shadowCenter is not { } old || Vector3.Distance(old, center) > ShadowSlack
                    || Vector3.Distance(_shadowLight, lightDir) > 0.004f || zones != _shadowZones;
        _gl.Enable(EnableCap.PolygonOffsetFill);
        _gl.PolygonOffset(1.5f, 3f);
        _depth.Use();
        if (redo)
        {
            _shadowRedos++;
            _shadowCenter = center;
            _shadowLight = lightDir;
            _shadowZones = zones;
            Matrix4x4 view = Matrix4x4.CreateLookAt(center - lightDir * 50f, center, Vector3.UnitY);
            // Un po' più grande del necessario: la camera può spostarsi di ShadowSlack senza uscire dal riquadro
            _shadowSpace = view * Matrix4x4.CreateOrthographic(56f + 2f * ShadowSlack, 56f + 2f * ShadowSlack, 1f, 110f);
            _shadowStatic.Bind();
            _gl.Clear(ClearBufferMask.DepthBufferBit);
            _depth.SetMatrix("uLightSpace", _shadowSpace);
            var staticCenter = new Vector2(center.X, center.Z);
            foreach (var item in _opaque)
            {
                if (!item.CastShadow || !item.Static) continue;
                // Fuori dal riquadro della shadow map non serve disegnarlo nel pass delle ombre
                if (item.HasArea && RectDistance(staticCenter, item.Area) > ShadowReach + ShadowSlack) continue;
                _depth.SetMatrix("uModel", item.Model);
                item.Mesh.Draw();
            }
        }
        Matrix4x4 lightSpace = _shadowSpace;
        _shadow.CopyFrom(_shadowStatic);
        _depth.SetMatrix("uLightSpace", lightSpace);
        var shadowCenter = new Vector2(_shadowCenter!.Value.X, _shadowCenter.Value.Z);
        foreach (var item in _opaque)
        {
            if (!item.CastShadow || item.Static) continue;
            if (item.HasArea && RectDistance(shadowCenter, item.Area) > ShadowReach + ShadowSlack) continue;
            _depth.SetMatrix("uModel", item.Model);
            item.Mesh.Draw();
        }
        foreach (var item in _ghost) // anche trasparente, il personaggio fa ombra
        {
            _depth.SetMatrix("uModel", item.Model);
            item.Mesh.Draw();
        }
        _gl.Disable(EnableCap.PolygonOffsetFill);
        Mark("ombre (cpu)");
        if (_debug.Profile) { _gl.Finish(); Mark("ombre (gpu)"); }

        // --- 2. Scena principale ---
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        _gl.Viewport(0, 0, (uint)size.X, (uint)size.Y);
        Vector3 horizon = _house != null ? new Vector3(0.05f, 0.04f, 0.04f) : _day.SkyHorizon; // (in casa il cielo non si vede)
        _gl.ClearColor(horizon.X, horizon.Y, horizon.Z, 1f);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        var proj = Projection((float)size.X / size.Y);

        // Cielo a gradiente dietro a tutto
        if (_house == null && Matrix4x4.Invert(_camera.View * proj, out Matrix4x4 invViewProj))
        {
            _gl.Disable(EnableCap.DepthTest);
            _gl.DepthMask(false);
            _sky.Use();
            _sky.SetMatrix("uInvViewProj", invViewProj);
            SetSkyColors(_sky);
            _sky.SetFloat("uStars", _day.Stars);
            _sky.SetFloat("uTime", _time);
            _gl.BindVertexArray(_skyVao);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
            _gl.DepthMask(true);
            _gl.Enable(EnableCap.DepthTest);
        }

        foreach (var shader in new[] { _litSolid, _litFull })
        {
            _lit = shader;
            SetupLit(proj, lightSpace, lightDir);
        }

        // Prima tutto ciò che non sbiadisce mai, con lo shader senza discard; poi gli oggetti che possono sbiadire
        foreach (bool seeThrough in new[] { false, true })
        {
            _lit = seeThrough ? _litFull : _litSolid;
            _lit.Use();
            _lampArea = new Vector4(float.NaN);
            _farFog = null;
            foreach (var item in _opaque)
            {
                if (item.SeeThrough != seeThrough) continue;
                _lit.SetMatrix("uModel", item.Model);
                _lit.SetInt("uSeeThrough", item.SeeThrough ? 1 : 0);
                _lit.SetInt("uSmooth", item.Smooth ? 1 : 0);
                _lit.SetFloat("uEmissive", item.Emissive);
                SetFog(item.Far);
                LampsFor(item);
                item.Mesh.Draw();
            }
        }
        LampsFor(default); // acqua, trasparenze e personaggio: i lampioni più vicini alla camera
        _lit.SetInt("uSmooth", 0);
        SetFog(false);
        Mark("scena: opachi");
        if (_debug.Profile) { _gl.Finish(); Mark("opachi (gpu)"); }

        _lit.SetInt("uSeeThrough", 0);
        _lit.SetInt("uCloud", 1);
        foreach (var item in _cloudItems)
        {
            _lit.SetMatrix("uModel", item.Model);
            _lit.SetFloat("uEmissive", item.Emissive);
            item.Mesh.Draw();
        }
        _lit.SetInt("uCloud", 0);

        Mark("scena: nuvole");
        // Impronte delle gomme: sopra il terreno, sotto acqua e trasparenze
        _skids.Draw(_camera.View, proj);
        _lit.Use();
        Mark("scena: gomme");

        // --- 3. Acqua trasparente ---
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        _lit.SetInt("uWater", 1);
        _lit.SetFloat("uEmissive", 0f);
        foreach (var item in _water)
        {
            _lit.SetMatrix("uModel", item.Model);
            item.Mesh.Draw();
        }
        _lit.SetInt("uWater", 0);
        Mark("scena: acqua");

        // --- 4. Alberi e rocce che coprono il giocatore: semitrasparenti, con i soli spigoli marcati ---
        // Prima solo la profondità (così di ogni oggetto resta la superficie più vicina, senza
        // facce interne sovrapposte), poi il colore in blending su quella superficie.
        _gl.ColorMask(false, false, false, false);
        _gl.DepthMask(true);
        _lit.SetInt("uSeeThrough", 2);
        DrawSeeThrough();
        _gl.ColorMask(true, true, true, true);
        _gl.DepthMask(false);
        _gl.DepthFunc(DepthFunction.Lequal);
        DrawSeeThrough();
        _gl.DepthFunc(DepthFunction.Less);
        _lit.SetInt("uSeeThrough", 0);
        Mark("scena: trasparenti");

        // --- 5. Il personaggio trasparente: come sopra, prima la profondità e poi il colore della sola superficie davanti ---
        if (_ghost.Count > 0)
        {
            _gl.ColorMask(false, false, false, false);
            _gl.DepthMask(true);
            DrawGhost();
            _gl.ColorMask(true, true, true, true);
            _gl.DepthMask(false);
            _gl.DepthFunc(DepthFunction.Lequal);
            _lit.SetFloat("uAlpha", _kidAlpha);
            DrawGhost();
            _lit.SetFloat("uAlpha", 1f);
            _gl.DepthFunc(DepthFunction.Less);
            _lit.SetInt("uSmooth", 0);
        }

        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);

        SetFog(false);

        if (_garage != null) DrawGarage(size); // nel garage il gestionale al posto di mappe e barra
        else if (_mapReveal > 0f) DrawBigMap(size);
        Mark("scena: personaggio e mappa");
        if (_garage == null) DrawCompass(size);
        if (_pilotedAircraft is { } aircraftHud) DrawAircraftHud(size, aircraftHud);
        else if (_garage == null && !_onBaggage && !_onFoot && !_onTrain) DrawCarHealth(size); // solo in auto
        DrawHouseOverlay(size); // suggerimenti per entrare e uscire, velo del passaggio (vedi Game.House.cs)
        if (_paused) DrawPause(size);
        Mark("scena: minimappa");
        if (_debug.Profile) { _gl.Finish(); Mark("attesa gpu"); }
        ProfileReport(deltaTime);
        TakeScreenshotIfDue(size);
    }

    private bool? _farFog;

    /// <summary>
    /// Nebbia normale, oppure quella "lunga" dei punti di riferimento: comincia oltre la vista normale e non
    /// li copre mai del tutto, così si vedono stagliati nella foschia da un capo all'altro dell'isola.
    /// </summary>
    private void SetFog(bool far)
    {
        if (_farFog == far) return;
        _farFog = far;
        _lit.SetFloat("uFogNear", far ? ViewRange * 0.7f : _camera.EffectiveDistance + (_pilotedAircraft?.Airborne == true ? 34f + FlightLift * 0.6f : 14f));
        _lit.SetFloat("uFogFar", far ? 900f : ViewRange);
        _lit.SetFloat("uFogMax", far ? 0.8f : 1f);
    }

    /// <summary>Oltre questa distanza dalla camera la nebbia copre tutto (è la stessa uFogFar dello shader).</summary>
    private float ViewRange => _camera.EffectiveDistance + (_pilotedAircraft?.Airborne == true ? 100f + FlightLift : 55f);
    /// <summary>In volo alto si vede più lontano: guardando in giù in picchiata il suolo dev'essere oltre la nebbia.</summary>
    private float FlightLift => _pilotedAircraft is { Airborne: true } a ? MathF.Min(a.Height, 150f) : 0f;

    /// <summary>Metà diagonale del riquadro delle ombre (56 x 56) più lo spazio per le ombre lunghe.</summary>
    private const float ShadowReach = 48f;

    private static Vector4 ZoneArea(Zone z) =>
        new(z.Origin.X - Zone.Half, z.Origin.Z - Zone.Half, z.Origin.X + Zone.Half, z.Origin.Z + Zone.Half);

    /// <summary>Distanza sul piano tra un punto e un rettangolo (0 se il punto è dentro).</summary>
    private static float RectDistance(Vector2 p, Vector4 area)
    {
        float dx = MathF.Max(MathF.Max(area.X - p.X, p.X - area.Z), 0f);
        float dz = MathF.Max(MathF.Max(area.Y - p.Y, p.Y - area.W), 0f);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private Matrix4x4 _viewProj;

    private const float FootTurnRate = 2.8f; // radianti al secondo: quanto gira il personaggio a piedi con le frecce
    private float _footYaw;

    /// <summary>
    /// Punto di partenza: sulla strada più vicina a <paramref name="near"/> (le asfaltate valgono un po' di più), con
    /// l'auto rivolta lungo la strada verso la città.
    /// </summary>
    private static (Vector3 Pos, float Yaw) StartOnRoad(Vector2 near)
    {
        var net = RoadNetwork.Current;
        RoadEdge? best = null;
        float bestScore = float.MaxValue, bestS = 0f;
        foreach (var e in net.Edges)
            for (int i = 0; i < e.Count; i++)
            {
                float score = Vector2.Distance(e.Points[i], near) + (e.Paved ? 0f : 25f);
                // Non proprio su un incrocio: lì l'auto partirebbe di traverso
                if (i < 4 || i > e.Count - 5) score += 15f;
                if (score < bestScore) { bestScore = score; best = e; bestS = e.CumAt(i); }
            }
        if (best == null) return (new Vector3(near.X, 0f, near.Y), MathF.PI / 2f);
        Vector2 p = best.At(bestS), t = best.Tangent(bestS);
        Vector2 goal = net.Settlements.FirstOrDefault(s => s.City)?.Pos ?? Vector2.Zero;
        float dir = 1f;
        if (Vector2.Dot(t, goal - p) < 0f) { t = -t; dir = -1f; }
        // Nella corsia di destra, non sulla mezzeria
        p += new Vector2(-t.Y, t.X) * best.TravelLanes(dir).Max();
        return (new Vector3(p.X, 0f, p.Y), MathF.Atan2(t.X, t.Y));
    }

    /// <summary>Margine sui lati: un albero appena fuori inquadratura può ancora proiettare l'ombra dentro.</summary>
    private const float FrustumMargin = 8f;

    /// <summary>
    /// Il volume (rettangolo <paramref name="area"/> sul piano, tra le quote indicate) tocca la piramide di vista?
    /// Scartato solo se tutti gli 8 vertici stanno fuori dallo stesso piano della piramide (test conservativo).
    /// </summary>
    private bool InFrustum(Vector4 area, float yMin, float yMax)
    {
        int left = 0, right = 0, down = 0, up = 0, behind = 0, far = 0;
        for (int i = 0; i < 8; i++)
        {
            float x = (i & 1) == 0 ? area.X - FrustumMargin : area.Z + FrustumMargin;
            float z = (i & 2) == 0 ? area.Y - FrustumMargin : area.W + FrustumMargin;
            float y = (i & 4) == 0 ? yMin : yMax;
            Vector4 c = Vector4.Transform(new Vector4(x, y, z, 1f), _viewProj);
            if (c.X < -c.W) left++;
            if (c.X > c.W) right++;
            if (c.Y < -c.W) down++;
            if (c.Y > c.W) up++;
            if (c.Z < 0f) behind++;   // System.Numerics: profondità NDC in [0, 1]
            if (c.Z > c.W) far++;
        }
        return left < 8 && right < 8 && down < 8 && up < 8 && behind < 8 && far < 8;
    }

    /// <summary>
    /// Solo vicino al tratto camera → giocatore un albero può coprire l'auto: i due pass della trasparenza
    /// ridisegnano soltanto la vegetazione delle isole che toccano quella striscia.
    /// </summary>
    // Lo scenario dei pezzi in cui qualche oggetto copre davvero il giocatore: solo questi passano dal disegno
    // semitrasparente (due passate in più su tutta la loro vegetazione, che altrimenti si sprecherebbero)
    private readonly HashSet<Mesh> _fading = new();

    /// <summary>
    /// Qualche oggetto dello scenario del pezzo sbiadisce in questo fotogramma? Stesso test dello shader (objectFade),
    /// con gli stessi margini: se qui dice di no, lì nessun vertice avrebbe vFade > 0.
    /// </summary>
    private bool AnyFading(Zone zone)
    {
        Vector3 cam = _camera.Position, focus = ActivePos + new Vector3(0, _onFoot ? 0.35f : 0.45f, 0);
        Vector2 a = new(cam.X, cam.Z), ab = new Vector2(focus.X, focus.Z) - a;
        float abLen2 = MathF.Max(ab.LengthSquared(), 1e-4f), abLen = MathF.Sqrt(abLen2);
        Vector3 o = zone.Origin;
        foreach (var (x, z, rs, y0, y1) in zone.SceneryObjects)
        {
            var b = new Vector2(x + o.X, z + o.Z);
            float r = MathF.Abs(rs), top = y1 - y0 + (y0 + o.Y + zone.YOffset);
            float toCam = Vector2.Distance(b, a);
            if (rs < 0f && _onFoot)
            {
                if (_cameraInside && !_onTrain && toCam < r * 1.5f) return true;
                continue;
            }
            float tRaw = Vector2.Dot(b - a, ab) / abLen2, t = Math.Clamp(tRaw, 0f, 1f);
            float dist = Vector2.Distance(a + ab * t, b);
            float rayY = cam.Y + (focus.Y - cam.Y) * t;
            if (dist < r + 1.4f && rayY < top + 0.8f && (tRaw - 1f) * abLen < 0.4f) return true;
            if (toCam < r + 1.8f && cam.Y < top + 0.6f) return true;
        }
        return false;
    }

    private bool NearSightLine(Vector4 area)
    {
        Vector3 cam = _camera.Position, focus = ActivePos;
        const float reach = 8f;
        return area.X <= MathF.Max(cam.X, focus.X) + reach && area.Z >= MathF.Min(cam.X, focus.X) - reach
            && area.Y <= MathF.Max(cam.Z, focus.Z) + reach && area.W >= MathF.Min(cam.Z, focus.Z) - reach;
    }

    private bool InView(Vector4 area)
    {
        Vector3 cam = _camera.Position;
        return RectDistance(new Vector2(cam.X, cam.Z), area) < ViewRange;
    }

    private void SetSkyColors(Shader shader)
    {
        shader.SetVector3("uSkyZenith", _day.SkyZenith);
        shader.SetVector3("uSkyHorizon", _day.SkyHorizon);
        shader.SetVector3("uSkyBelow", _day.SkyBelow);
    }

    // ------------------------------------------------------------------ scendere e salire dall'auto

    /// <summary>
    /// E (o Invio, △ sul controller): se si guida e l'auto è (quasi) ferma, il personaggino salta fuori dalla portiera del guidatore
    /// (o da quella opposta se è bloccata) e il motore si spegne; se si è a piedi vicino all'auto, ci risale.
    /// </summary>
    private void ToggleOnFoot()
    {
        if (_wreck != null) return; // durante lo schianto (sotto la polvere) non si sale da nessuna parte
        if (_onBaggage) { ExitBaggage(); return; }
        if (_pilotedAircraft is { } aircraft)
        {
            ExitAircraft(aircraft);
            return;
        }
        if (!_onFoot)
        {
            if (MathF.Abs(_player.Speed) > 0.6f) return;
            // Nel garage E fa uscire
            if (_garage != null) { LeaveGarage(); return; }
            // (nell'officina si entra guidando: vedi CheckGarageEntry)
            foreach (float side in new[] { 1f, -1f }) // +1 = sinistra (guidatore), -1 = destra
            {
                Vector3 spot = _player.DoorPoint(side);
                if (!_world.IsWalkable(spot, Villager.Radius) || _player.Blocks(spot, Villager.Radius)) continue;
                spot.Y = _world.GroundHeight(spot);
                Vector3 outward = Vector3.Normalize(new Vector3(spot.X - _player.Position.X, 0, spot.Z - _player.Position.Z));
                _kid.HopOut(_player.SeatPoint(side), spot, MathF.Atan2(outward.X, outward.Z));
                _footYaw = _player.Yaw; // appena a terra si gira nel verso dell'auto: la camera sta alle sue spalle, non dietro l'auto
                _onFoot = true;
                _player.EngineOn = false;
                return;
            }
            return; // non c'è spazio per scendere da nessuna delle due parti
        }

        if (_kid.Busy || _fadeThen != null) return;
        if (_house != null) { HouseKey(); return; } // in casa: sedersi, alzarsi, uscire (vedi Game.House.cs)

        // In treno: seduti ci si alza; vicino a un sedile ci si siede; alla porta, a treno fermo, si scende
        if (_onTrain)
        {
            if (_trains == null) return;
            if (_seat >= 0)
            {
                var s = Trains.Seats[_seat];
                // Ci si alza nel corridoio accanto al posto, rivolti verso la marcia
                _cabin = new Vector2(s.Side * 0.1f, s.Z);
                _cabinYaw = _cabinLook = s.Facing > 0f ? 0f : MathF.PI;
                _seat = -1;
                return;
            }
            if (_driving)
            {
                // Ci si alza dal posto del macchinista, nel passaggio accanto; il treno torna a fare servizio da solo
                _driving = false;
                _trains.ReleaseControl();
                _cabin = Trains.DriverSeat + new Vector2(0.34f, -0.05f);
                _cabinYaw = _cabinLook = 0f;
                Console.WriteLine("Lasciati i comandi");
                return;
            }
            if (NearDriverSeat())
            {
                _driving = true;
                _trains.TakeControl();
                _kid.StandStill();
                _lookPan = _lookTilt = 0f;
                Console.WriteLine("Alla guida del treno");
                return;
            }
            int near = NearSeat();
            if (near >= 0)
            {
                _seat = near;
                _kid.StandStill();
                _lookPan = _lookTilt = 0f;
                return;
            }
            if (!_trains.InLoco && _cabin.Y > Trains.DoorZ - 0.35f && _trains.AlightPoint(out var spot, out float yaw))
            {
                var m = _trains.RideMatrix;
                _kid.SizeScale = 1f;
                _kid.HopOut(Vector3.Transform(new Vector3(_cabin.X, Trains.Floor, _cabin.Y), m), spot, yaw);
                _footYaw = yaw;
                _onTrain = false;
                _trains.Inside = false;
            }
            return;
        }

        // Seduti: ci si alza, davanti alla seduta
        if (_kid.Seated)
        {
            StandFromSeat();
            return;
        }
        if (NearbyBaggage()) { EnterBaggage(); return; } // il trenino dei bagagli: vedi Game.Baggage.cs
        // Davanti alla porta di un edificio (più vicini che a una portiera): si entra in casa
        if (NearbyHouseDoor() is { } houseDoor && NearbyAircraft() == null
            && !NearerDoor(Vector2.Distance(new Vector2(houseDoor.Pos.X, houseDoor.Pos.Z), new Vector2(_kid.Position.X, _kid.Position.Z))))
        {
            FadeThrough(() => EnterHouse(houseDoor));
            return;
        }
        if (NearbyAircraft() is { } nearbyAircraft)
        {
            EnterAircraft(nearbyAircraft);
            return;
        }
        // Vicino a una sedia o a una panchina (più vicino che a una portiera): ci si siede
        var seat = _world.NearestSeat(_kid.Position, SeatReach);
        if (seat is { } st && !NearerDoor(Vector2.Distance(new Vector2(st.Pos.X, st.Pos.Z), new Vector2(_kid.Position.X, _kid.Position.Z))))
        {
            _kid.Sit(st.Pos, st.Yaw);
            _seatAt = st;
            Console.WriteLine("Seduti");
            return;
        }

        // Si risale dalla portiera più vicina, se si è abbastanza vicini a una delle proprie auto (anche una lasciata
        // parcheggiata: diventa quella che si guida)
        float best = float.MaxValue, bestSide = 1f;
        Car? bestCar = null;
        foreach (var car in _parked.Prepend(_player))
        {
            foreach (float side in new[] { 1f, -1f })
            {
                float d = Vector2.Distance(new(_kid.Position.X, _kid.Position.Z), new(car.DoorPoint(side).X, car.DoorPoint(side).Z));
                if (d < best) { best = d; bestSide = side; bestCar = car; }
            }
        }
        if (best < 1.3f && bestCar != null)
        {
            if (bestCar != _player)
            {
                _parked.Remove(bestCar);
                _lotCars.Remove(bestCar); // (presa: ora è un'auto del giocatore come le altre)
                _parked.Add(_player);
                _player = bestCar;
            }
            _kid.HopIn(_player.SeatPoint(bestSide));
            return;
        }

        // Un'auto del traffico vicina e lenta: si apre la portiera, chi guida viene buttato fuori e si sale al suo posto
        if (_traffic?.Steal(new Vector2(_kid.Position.X, _kid.Position.Z), StealSpeed) is { } stolen)
        {
            var car = new Car(_gl, stolen.Pos, stolen.Yaw, stolen.Paint, stolen.Style) { EngineOn = false };
            _parked.Add(_player);
            _player.EngineOn = false;
            _player.Headlights = false;
            _player = car;
            TrimParked();
            _peds?.Eject(stolen.Seat, stolen.Door, stolen.Pos, ActivePos);
            _kid.HopIn(car.SeatPoint(1f));
            Console.WriteLine($"Auto rubata: {stolen.Style}");
            return;
        }

        // Altrimenti, se si è sulla banchina accanto a una carrozza del treno fermo, si sale in treno
        if (_trains != null && _trains.CanBoard(new Vector2(_kid.Position.X, _kid.Position.Z), out var door))
        {
            _kid.HopIn(door);
            _boarding = true;
        }
    }

    /// <summary>
    /// Verifica (test): su ogni viale, da ogni corsia e in entrambi i versi, l'inversione a U guidata resta nella propria
    /// metà carreggiata, e dopo essersi girati (anche con una derapata libera vicino agli incroci) l'aiuto in corsia
    /// tiene l'auto dalla stessa parte dello spartitraffico.
    /// </summary>
    private static void VerifyAvenueUTurns()
    {
        var net = RoadNetwork.Current;
        int tried = 0, turns = 0, crossTurn = 0, intoHub = 0;
        // Da che parte dello spartitraffico sta un punto, rispetto al viale e al suo verso A→B (0 se non è su un viale)
        float SideOf(Vector2 p, RoadEdge e)
        {
            if (net.HubAt(p, 0f) != null) return 0f; // dentro un incrocio o la piazza non c'è spartitraffico
            if (!net.Nearest(p, e.HalfWidth + 0.5f, out var h) || h.Edge.Layout != RoadLayout.Avenue) return 0f;
            Vector2 t = h.Edge.Tangent(h.S);
            // Lo stesso viale può proseguire in un altro tratto con verso opposto: si confronta col verso di e
            if (Vector2.Dot(t, e.Tangent(e.Length * 0.5f)) < 0f) t = -t;
            return MathF.Sign(Vector2.Dot(p - h.Point, new Vector2(-t.Y, t.X)));
        }
        foreach (var e in net.Edges.Where(e => e.Layout == RoadLayout.Avenue))
            for (float s = 1f; s < e.Length - 1f; s += 1f)
                foreach (float dir in new[] { 1f, -1f })
                    foreach (float lane in e.TravelLanes(dir))
                    {
                        Vector2 t = e.Tangent(s) * dir, right = new(-t.Y, t.X);
                        Vector2 p = e.At(s) + right * lane;
                        float side = MathF.Sign(lane * dir); // nel verso A→B
                        tried++;
                        var travel = new Vector3(t.X, 0f, t.Y);
                        if (Characters.DriftLine.AlongRoad(new Vector3(p.X, 0f, p.Y), travel, 6f) is { } line)
                        {
                            turns++;
                            bool crossed = false, inHub = false;
                            for (float u = 0f; u <= line.Length; u += 0.25f)
                            {
                                var q = line.At(u);
                                float sd = SideOf(new Vector2(q.X, q.Z), e);
                                if (sd != 0f && sd != side) crossed = true;
                                // Dentro un incrocio (o una piazza): oltre l'imbocco della strada su cui si è; il viale può
                                // proseguire in un altro tratto attraverso un semplice raccordo, e lì non è un incrocio
                                if (!net.NearestAligned(new Vector2(q.X, q.Z), Vector2.Zero, e.HalfWidth + 0.5f, out var hq)) inHub = true;
                                else
                                {
                                    var g = hq.Edge;
                                    bool junA = g.A.Degree >= 3 || g.A.Piazza, junB = g.B.Degree >= 3 || g.B.Piazza;
                                    if ((junA && hq.S < g.A.TrimFor(g)) || (junB && hq.S > g.Length - g.B.TrimFor(g))) inHub = true;
                                }
                            }
                            if (crossed && crossTurn++ < 5)
                                Console.WriteLine($"  inversione oltre lo spartitraffico: viale {e.Id} a {p.X:F1}, {p.Y:F1}");
                            if (inHub && intoHub++ < 5)
                                Console.WriteLine($"  inversione che entra nell'incrocio: viale {e.Id} a {p.X:F1}, {p.Y:F1}");
                        }
                    }
        Console.WriteLine($"Verifica inversioni sui viali: {tried} prove, {turns} inversioni guidate, "
                          + $"{crossTurn} oltre lo spartitraffico, {intoHub} dentro un incrocio");
    }

    /// <summary>
    /// Solo per i test: lo sterzo che terrebbe l'auto in corsia (inseguimento di un punto della corsia poco più avanti),
    /// come farebbe un giocatore prima di tirare il freno a mano.
    /// </summary>
    private float PilotSteer()
    {
        var travel = _player.Velocity.LengthSquared() > 0.01f ? _player.Velocity : new Vector3(MathF.Sin(_player.Yaw), 0f, MathF.Cos(_player.Yaw));
        float look = MathF.Max(4f, MathF.Abs(_player.Speed) * 0.6f);
        if (Characters.DriftLine.AlongRoad(_player.Position, travel, look, anywhere: true) is not { } line) return 0f;
        var aim = line.At(line.Length);
        float diff = Noise.WrapAngle(MathF.Atan2(aim.X - _player.Position.X, aim.Z - _player.Position.Z) - _player.Yaw);
        return Math.Clamp(-diff * 3f, -1f, 1f); // sterzo a destra = yaw che diminuisce
    }

    // ------------------------------------------------------------------ mouse e visuale a piedi

    private bool _mouseCaptured, _mouseSkip, _jumpQueued;
    private const float MouseYaw = 0.0045f, MousePitch = 0.0032f;

    /// <summary>In pausa: lo schermo velato di scuro e il simbolo della pausa al centro.</summary>
    private void DrawPause(Vector2D<int> size)
    {
        Vector2 s = new(size.X, size.Y), c = s * 0.5f;
        _hud.Quad(Vector2.Zero, new(s.X, 0f), s, new(0f, s.Y), new Vector4(0f, 0f, 0f, 0.45f));
        float k = MathF.Min(s.X, s.Y) / 900f;
        _hud.Disc(c, 70f * k, 40, new Vector4(0f, 0f, 0f, 0.5f));
        foreach (float x in new[] { -16f, 16f })
            _hud.Quad(c + new Vector2(x - 9f, -28f) * k, c + new Vector2(x + 9f, -28f) * k,
                c + new Vector2(x + 9f, 28f) * k, c + new Vector2(x - 9f, 28f) * k, new Vector4(1f, 1f, 1f, 0.95f));
        _hud.Flush(size.X, size.Y);
    }

    /// <summary>
    /// Con la visuale da vicino il puntatore è catturato: a piedi e in treno il mouse gira la visuale, in auto non fa niente.
    /// Si libera con la mappa aperta (per cliccarci), nella visuale lontana e se la finestra non è attiva.
    /// </summary>
    private void UpdateMouseCapture()
    {
        // (nelle prove automatiche con gli screenshot il puntatore resta libero)
        bool want = !_paused && !_farView && !_bigMap && _garage == null && _window.IsVisible && _debug.Shots.Count == 0;
        if (want == _mouseCaptured) return;
        _mouseCaptured = want;
        _mouseSkip = true;
        foreach (var mouse in _input.Mice)
            mouse.Cursor.CursorMode = !want ? CursorMode.Normal
                : mouse.Cursor.IsSupported(CursorMode.Raw) ? CursorMode.Raw : CursorMode.Disabled;
    }

    /// <summary>Il mouse ha mosso la visuale: attorno al personaggio, nella carrozza o seduti al finestrino.</summary>
    private void LookAround(Vector2 delta)
    {
        if (!_onFoot)
        {
            // In auto il mouse non fa niente: si guida con tastiera o controller, la camera segue l'auto da sola
            return;
        }
        if (_onTrain && (_seat >= 0 || _driving))
        {
            // Come a piedi: mouse a destra, sguardo a destra (il finestrino può stare da una parte o dall'altra)
            _lookPan = Math.Clamp(_lookPan + delta.X * MouseYaw, -1.4f, 1.4f);
            _lookTilt = Math.Clamp(_lookTilt - delta.Y * MousePitch, -0.6f, 0.5f);
        }
        else if (_house != null)
        {
            // In casa: come per strada, il mouse gira la visuale attorno al personaggio, anche su e giù
            _roomLook -= delta.X * MouseYaw * _house.Mirror; // (pianta specchiata: si gira dall'altra parte)
            _roomTilt = Math.Clamp(_roomTilt + delta.Y * MousePitch, RoomTiltMin, RoomTiltMax);
        }
        else if (_onTrain)
        {
            // In piedi nella carrozza: come per strada, il mouse gira la visuale attorno al personaggio, anche su e giù
            _cabinLook -= delta.X * MouseYaw;
            _cabinTilt = Math.Clamp(_cabinTilt + delta.Y * MousePitch, CabinTiltMin, CabinTiltMax);
        }
        else
        {
            // A piedi il mouse gira la visuale attorno al personaggio
            _camera.Orbit(-delta.X * MouseYaw, delta.Y * MousePitch);
            if (delta.LengthSquared() > 1f) _mouseLookIdle = 0f;
        }
    }

    private float _mouseLookIdle = 10f; // s dall'ultimo movimento del mouse a piedi

    /// <summary>
    /// A piedi, la camera si ferma sul lato del giocatore e può arrivare fino alla sua testa.
    /// Si avvicina subito al muro e torna alla distanza normale con calma.
    /// </summary>
    private void AvoidWalls(float dt)
    {
        _cameraInside = false;
        if (_farView || _camera.Fixed) { _camera.ClipPoint = null; _clipDist = float.MaxValue; return; }
        Vector3 origin = _onFoot ? ActivePos + new Vector3(0f, FootCameraHeight, 0f) : new(ActivePos.X, _camera.Target.Y, ActivePos.Z);
        Vector3 desired = _camera.DesiredPosition;
        float len = Vector3.Distance(origin, desired);
        if (len < 0.01f) { _camera.ClipPoint = null; return; }
        Vector3 dir = (desired - origin) / len;
        // A piedi la camera si avvicina al personaggio fin quasi alla sua testa piuttosto che entrare in un muro e
        // vedere dall'altra parte (il personaggio, così vicino, diventa trasparente: vedi _kidAlpha)
        float minDist = _onFoot ? 0f : MathF.Min(len, 3f);
        float want = FreeAlong(origin, dir, len) is { } free ? MathF.Max(free, minDist) : len;
        _clipDist = want < MathF.Min(_clipDist, len) ? want : MathF.Min(want, MathF.Min(_clipDist, len) + 5f * dt);
        if (_clipDist >= len - 0.01f)
        {
            _clipDist = float.MaxValue;
            _camera.ClipPoint = null;
        }
        else
        {
            Vector3 eye = origin + dir * _clipDist;
            _camera.ClipPoint = eye;
            if (_onFoot)
            {
                var level = eye + _camera.Forward * 0.6f;
                _camera.ClipLookAt = Vector3.Lerp(level, origin - dir * 0.2f, Noise.Smooth(0.3f, 1.1f, _clipDist));
            }
        }
        if (!_onFoot) _cameraInside = _world.InsideSolid(_camera.Position, 0.15f);
    }

    private const float FootCameraHeight = 0.60f;
    private float _clipDist = float.MaxValue;
    private float _camFloor = float.MinValue;

    /// <summary>
    /// A piedi, quota minima della camera: sopra il terreno sotto di lei e abbastanza alta perché la linea di vista verso
    /// il personaggio passi sopra prati e scarpate in mezzo (con la visuale rasoterra, o guardando in su, la camera sta
    /// quasi a terra e una gobba del prato coprirebbe tutto).
    /// </summary>
    private float TerrainFloor()
    {
        Vector3 cam = _camera.ClipPoint ?? _camera.DesiredPosition;
        if (_camera.ClipLookAt.HasValue) return _world.GroundHeight(cam) + 0.2f;
        Vector3 from = new(ActivePos.X, _camera.Target.Y, ActivePos.Z);
        float floor = _world.GroundOrObstacle(cam) + 0.2f;
        for (float t = 0.3f; t < 0.99f; t += 0.07f)
        {
            var p = Vector3.Lerp(from, cam, t);
            float need = _world.GroundOrObstacle(p) + 0.15f;
            if (need > p.Y) floor = MathF.Max(floor, from.Y + (need - from.Y) / t);
        }
        return floor;
    }
    private bool _cameraInside; // la camera è dentro (o addosso a) un edificio: a piedi solo allora le case sbiadiscono

    /// <summary>Fin dove si può andare da <paramref name="from"/> lungo <paramref name="dir"/> senza entrare in un edificio.</summary>
    private float? FreeAlong(Vector3 from, Vector3 dir, float dist)
    {
        float margin = _onFoot ? 0.10f : 0.3f;
        float step = _onFoot ? 0.07f : 0.12f;
        float start = _onFoot ? step : 0.3f;
        for (float s = start; ; s += step)
        {
            var p = from + dir * MathF.Min(s, dist);
            // A piedi anche rocce e cespugli (non diventano trasparenti): con la camera bassa la si porta davanti a loro
            if (_world.InsideSolid(p, margin) || (_onFoot && _world.ObstacleTop(p) is { } top && p.Y < top + 0.15f))
                return MathF.Max(0f, s - step);
            if (s >= dist) return null;
        }
    }


    // ------------------------------------------------------------------ a bordo del treno

    private int _seat = -1;          // posto occupato (-1 in piedi)
    private Vector2 _cabin;          // posizione nella carrozza (locale: x di lato, z verso la marcia)
    private float _cabinYaw;         // direzione nella carrozza (0 = verso la marcia)
    private float _lookPan;          // seduti: quanto si gira lo sguardo dal finestrino (radianti)

    /// <summary>
    /// Il posto più vicino a dove si è e si guarda (nel corridoio accanto alla fila, entro un passo e mezzo), -1 se nessuno.
    /// </summary>
    private float _manualYawAt = float.MinValue; // ultimo istante in cui si è girata a mano la visuale dall'alto
    private float _trainZoom;  // distanza in più della visuale dall'alto in treno (il convoglio è lungo e veloce)
    private float _trainShake; // scossone dopo uno schianto del treno: 1 forte, cala a 0 in meno di un secondo

    /// <summary>La camera dentro il treno, che trema con lo scossone (occhi e punto guardato insieme, a scatti).</summary>
    private void FixShaken(Vector3 eye, Vector3 look)
    {
        if (_trainShake > 0f)
        {
            float a = _trainShake * _trainShake * 0.06f;
            var jolt = new Vector3(_rng.NextSingle() - 0.5f, (_rng.NextSingle() - 0.5f) * 0.6f, _rng.NextSingle() - 0.5f) * a;
            eye += jolt;
            look += jolt * 2.5f;
        }
        _camera.Fix(eye, look);
    }

    // ------------------------------------------------------------------ sedersi su sedie e panchine

    private const float SeatReach = 0.85f;      // entro questa distanza (dal posto) E fa sedere
    private (Vector3 Pos, float Yaw) _seatAt;   // dove si è seduti

    /// <summary>Una propria auto ha la portiera più vicina di <paramref name="seatDist"/> (allora E fa salire, non sedere)?</summary>
    private bool NearerDoor(float seatDist)
    {
        var p = new Vector2(_kid.Position.X, _kid.Position.Z);
        foreach (var car in _parked.Prepend(_player))
            foreach (float side in new[] { 1f, -1f })
            {
                var d = car.DoorPoint(side);
                float dist = Vector2.Distance(p, new Vector2(d.X, d.Z));
                if (dist < 1.3f && dist < seatDist) return true;
            }
        return false;
    }

    /// <summary>Ci si alza: in piedi davanti alla seduta (o accanto, se davanti è occupato).</summary>
    private void StandFromSeat()
    {
        var (pos, yaw) = _seatAt;
        Vector3 fwd = new(MathF.Sin(yaw), 0f, MathF.Cos(yaw)), side = new(fwd.Z, 0f, -fwd.X);
        foreach (var off in new[] { fwd * 0.45f, fwd * 0.65f, side * 0.5f, -side * 0.5f, -fwd * 0.5f })
        {
            var p = pos + off;
            if (!_world.IsWalkable(p, Villager.Radius) || BlockedByOwnCars(p, Villager.Radius)) continue;
            p.Y = _world.GroundHeight(p);
            _kid.StandUp(p);
            _footYaw = yaw;
            return;
        }
        var fallback = pos + fwd * 0.45f;
        _kid.StandUp(fallback with { Y = _world.GroundHeight(fallback) });
    }

    /// <summary>In cabina, abbastanza vicini al sedile del macchinista per sedersi ai comandi?</summary>
    private bool NearDriverSeat() =>
        _onTrain && _seat < 0 && !_driving && _trains?.InLoco == true && Vector2.Distance(_cabin, Trains.DriverSeat) < 0.5f;

    private int NearSeat()
    {
        if (_trains?.InLoco == true) return -1; // in locomotiva i posti delle carrozze non ci sono
        int best = -1;
        float bestD = 0.62f;
        Vector2 aim = _cabin + new Vector2(MathF.Sin(_cabinYaw), MathF.Cos(_cabinYaw)) * 0.2f;
        for (int i = 0; i < Trains.Seats.Length; i++)
        {
            var s = Trains.Seats[i];
            float d = Vector2.Distance(aim, new Vector2(s.X, s.Z));
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    private float _cabinLook = MathF.PI; // a bordo, in piedi: dove si guarda nella carrozza (0 = verso la marcia)
    private float _lookTilt;             // seduti: sguardo più su o più giù
    private float _cabinTilt = CabinTiltRest; // in piedi: quanto la camera sta in alto dietro il personaggio (radianti)
    private const float CabinTiltRest = 0.28f, CabinTiltMin = -0.45f, CabinTiltMax = 0.85f;


    /// <summary>
    /// A bordo, rimpiccioliti: in piedi si cammina su tutto il pavimento libero con WASD rispetto a dove si guarda
    /// (il mouse gira lo sguardo, Shift corre), scivolando lungo i mobili; la camera segue da dietro e resta dentro
    /// la carrozza. Seduti la visuale è dagli occhi verso il finestrino e il mouse gira lo sguardo. Tutto in coordinate
    /// della carrozza, che poi si portano nel mondo: il treno si muove, noi con lui.
    /// </summary>
    private void RideTrain(float dt, float moveX, float moveY, bool run, bool slow, bool jump)
    {
        if (_trains == null) return;
        var m = _trains.RideMatrix;
        Vector3 W(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), m);
        float carYaw = MathF.Atan2(m.M31, m.M33); // direzione della marcia (asse +Z locale nel mondo)
        const float k = Trains.InsideScale;

        // Ai comandi: W (o freccia su) accelera, S (o giù) frena, niente sterzo: il treno segue il binario. Vale anche
        // con la visuale dall'alto, come in auto
        _trains.DriveInput = _driving ? moveY : 0f;
        var driverPos = Trains.DriverSeat;

        // Visuale dall'alto (tasto 2), come in auto: la camera segue il treno da fuori e si vede la carrozza intera.
        // Il personaggio resta dove era (seduto o in piedi) e non cammina; col tasto 1 si torna dentro
        _trains.Inside = !_farView;
        if (_farView)
        {
            if (_seat >= 0)
            {
                var s = Trains.Seats[_seat];
                _kid.Hide();
                _kid.Position = W(s.X, Trains.Floor + 0.2f, s.Z);
            }
            else if (_driving)
            {
                _kid.Hide();
                _kid.Position = W(driverPos.X, Trains.Floor + 0.2f, driverPos.Y);
            }
            else _kid.Position = W(_cabin.X, Trains.Floor, _cabin.Y);
            _kid.Yaw = carYaw + (_seat >= 0 ? 0f : _cabinYaw);
            // La camera guarda il treno intero (non solo il proprio vagone)
            // da più lontano (vedi _trainZoom); in curva gira piano alle spalle del convoglio,
            // così davanti c'è sempre il binario. Girata a mano (Q/R, tasto destro, levetta) resta dov'è per un po'
            var (center, dir, speed) = _trains.RideView;
            float heading = MathF.Atan2(dir.X, dir.Y);
            // (niente anticipo: la camera è già alle spalle del treno, davanti c'è il binario; i vagoni vicini alla camera
            // sembrano più lunghi, così il punto guardato sta appena dietro la metà del convoglio)
            Vector3 aim = center - new Vector3(dir.X, 0f, dir.Y) * 2f;
            _camera.Unfix();
            _camera.Update(dt, aim, chase: false, heading);
            _camera.FollowFar(heading, Noise.Smooth(2f, 4f, _time - _manualYawAt) * Noise.Smooth(0.3f, 2f, speed), dt); // (in retromarcia resta com'è)
            return;
        }

        if (_driving)
        {
            // Dagli occhi del macchinista, attraverso il parabrezza; il mouse gira lo sguardo (di lato, su e giù)
            float eyeY = Trains.Floor + 0.62f;
            Vector3 eye = W(driverPos.X, eyeY, driverPos.Y + 0.02f);
            Vector3 look = W(driverPos.X - MathF.Sin(_lookPan) * 3f, eyeY - 0.2f + MathF.Tan(_lookTilt) * 3f,
                             driverPos.Y + MathF.Cos(_lookPan) * 3f);
            _kid.Hide();
            _kid.Position = W(driverPos.X, Trains.Floor + 0.2f, driverPos.Y);
            _kid.Yaw = carYaw;
            FixShaken(eye, look);
            return;
        }

        if (_seat >= 0)
        {
            var s = Trains.Seats[_seat];
            // Occhi del personaggio seduto; lo sguardo parte dal finestrino e il mouse lo gira (avanti, indietro, su, giù)
            float eyeY = Trains.Floor + 0.44f;
            Vector3 eye = W(s.X - s.Side * 0.02f, eyeY, s.Z + s.Facing * 0.02f);
            Vector3 look = W(s.X + s.Side * MathF.Cos(_lookPan) * 3f, eyeY + MathF.Tan(_lookTilt) * 3f,
                             s.Z + MathF.Sin(_lookPan) * s.Side * 3f);
            _kid.Hide();
            _kid.Position = W(s.X, Trains.Floor + 0.2f, s.Z); // per mappe e caricamento del territorio
            _kid.Yaw = carYaw;
            FixShaken(eye, look);
            return;
        }

        // In piedi: come in strada (WASD rispetto allo sguardo, Shift corre, Ctrl piano, spazio salta), in proporzione
        // alla grandezza; il personaggio si volta da solo dove cammina
        var look2 = new Vector2(MathF.Sin(_cabinLook), MathF.Cos(_cabinLook));
        var right2 = new Vector2(-look2.Y, look2.X);
        Vector2 move = look2 * moveY + right2 * moveX;
        const float r = Villager.Radius * k;
        _kid.SizeScale = k;
        if (jump) _kid.Jump();
        bool loco = _trains.InLoco;
        _kid.WalkInside(dt, move, slow, run && !slow, p => Trains.FreeInside(p, r, loco), ref _cabin, ref _cabinYaw);
        // Contro la porta d'intercomunicazione in fondo si passa nel vagone accanto: avanti verso la locomotiva (fino
        // alla cabina di guida), indietro fino all'ultima carrozza. Si entra appena oltre la porta, nella stessa direzione
        float limit = Trains.EndOf(loco) - r + 0.1f;
        if (MathF.Abs(_cabin.X) < Trains.PassHalf)
        {
            int to = _cabin.Y > limit - 0.03f && move.Y > 0.3f ? _trains.RideCar - 1
                   : _cabin.Y < -limit + 0.03f && move.Y < -0.3f ? _trains.RideCar + 1 : -1;
            if (to >= 0 && to < Trains.CarCount)
            {
                bool forward = to < _trains.RideCar;
                _trains.RideCar = to;
                float end = Trains.EndOf(_trains.InLoco) - r + 0.1f;
                _cabin = new Vector2(_cabin.X, forward ? -end + 0.12f : end - 0.12f);
                m = _trains.RideMatrix;
                Console.WriteLine(_trains.InLoco ? "In locomotiva" : $"Carrozza {_trains.RideCar}");
            }
        }
        _kid.Position = W(_cabin.X, Trains.Floor + _kid.Air, _cabin.Y);
        _kid.Yaw = carYaw + _cabinYaw;

        // Camera dietro il personaggio rispetto allo sguardo, che gira attorno a un punto poco davanti alla sua testa
        // come la camera per strada: alzando il mouse scende e guarda in su (verso il soffitto), abbassandolo sale e
        // guarda in giù. Sempre sotto il soffitto, sopra il pavimento e dentro le pareti (più vicina se dietro c'è
        // una parete di fondo)
        const float arm = 1.45f, ahead = 0.45f, headY = 0.26f;
        float tilt = _cabinTilt;
        Vector2 pivot = _cabin + look2 * ahead;
        Vector2 back = pivot - look2 * (arm * MathF.Cos(tilt));
        back.X = Math.Clamp(back.X, -Trains.WalkX + 0.02f, Trains.WalkX - 0.02f);
        float camEnd = Trains.EndOf(_trains.InLoco);
        back.Y = Math.Clamp(back.Y, -camEnd, camEnd);
        // In locomotiva la camera si ferma prima della parete della cabina e dell'armadio dei macchinari
        if (_trains.InLoco)
        {
            Vector2 span = back - _cabin;
            float len = span.Length();
            for (float t = 0.04f; t <= len; t += 0.03f)
                if (Trains.CameraBlocked(_cabin + span * (t / len), true))
                {
                    back = _cabin + span * (MathF.Max(t - 0.06f, 0f) / len);
                    break;
                }
        }
        float camY = Math.Clamp(headY + arm * MathF.Sin(tilt), 0.07f, Trains.CeilingHeight - 0.06f);
        // Guardando in su il punto guardato sale anche lui: si vedono portapacchi e soffitto
        float targetY = headY + MathF.Max(0f, -tilt) * 1.3f;
        // Come per strada: guardando in su il personaggio sta davanti alla camera e diventa quasi trasparente
        _kidAlpha = 1f - 0.88f * Noise.Smooth(0.05f, 0.3f, -tilt);
        Vector3 eyeAt = W(back.X, Trains.Floor + camY, back.Y);
        Vector3 target = W(pivot.X, Trains.Floor + targetY, pivot.Y);
        FixShaken(eyeAt, target);
    }

    /// <summary>Nel titolo, in treno: cosa si può fare, dove si è fermi e quando si riparte.</summary>
    private string TrainStatus()
    {
        if (_driving && _trains != null)
        {
            // (un'unità del mondo è circa due metri)
            int kmh = (int)MathF.Round(MathF.Abs(_trains.RideSpeed) * 7.2f);
            string doors = _trains.RideStuck > 0f ? $"bloccati dopo lo scontro frontale ({_trains.RideStuck:F0} s)"
                : _trains.StoppedAt is { } at ? $"fermi a {at.Name}, porte aperte" : _trains.RideSpeed < -0.05f ? "in retromarcia"
                : _trains.RideSpeed < 0.05f ? "fermi" : "in marcia";
            return $"  |  alla guida del treno: {kmh} km/h, {doors}{(_trains.Headlights ? ", fari accesi" : "")}  |  W accelera, S frena (da fermi: retromarcia), F fari, E per alzarsi"
                   + (_farView ? ", 1 per tornare in cabina" : ", 2 per la visuale dall'alto");
        }
        string where = (_trains?.InLoco == true ? "locomotiva, " : $"carrozza {_trains?.RideCar}, ")
            + (_trains?.StoppedAt is { } st ? (_trains.Driving ? $"fermi a {st.Name}" : $"fermi a {st.Name} (si riparte tra {_trains.DepartsIn:F0} s)") : "in viaggio");
        string hint = _farView ? "visuale dall'alto: 1 per tornare dentro la carrozza"
            : _seat >= 0 ? "seduti: mouse per guardare, E per alzarsi"
            : NearDriverSeat() ? "E per metterti alla guida"
            : NearSeat() >= 0 ? "E per sedersi"
            : _trains?.InLoco != true && _cabin.Y > Trains.DoorZ - 0.35f && _trains?.StoppedAt != null ? "E per scendere"
            : _trains?.InLoco == true ? "in locomotiva: davanti la cabina di guida, la porta in coda torna alle carrozze"
            : "WASD o frecce per camminare, Shift per correre, mouse per guardare; le porte per scendere nel vestibolo davanti, quelle verdi in fondo portano alle altre carrozze";
        return $"  |  in treno, {where}  |  {hint}";
    }

    /// <summary>Nel titolo, a piedi accanto al treno fermo: si può salire.</summary>
    private string BoardHint()
    {
        var at = new Vector2(_kid.Position.X, _kid.Position.Z);
        if (_trains != null && _trains.CanBoard(at, out _)) return "  (E per salire sul treno)";
        if (_kid.Seated) return "  (seduti: E o un passo per alzarsi)";
        if (NearbyBaggage()) return "  (E per guidare il trenino dei bagagli)";
        if (NearbyAircraft() != null) return "  (E per salire sull'aereo)";
        if (_world.NearestSeat(_kid.Position, SeatReach) != null) return "  (E per sederti)";
        if (_traffic != null && _traffic.CanSteal(at, StealSpeed)) return "  (E per rubare l'auto)";
        return "";
    }

    /// <summary>Un cerchio nel punto tocca una delle auto del giocatore (quella guidata o una parcheggiata)?</summary>
    private bool BlockedByOwnCars(Vector3 p, float r)
    {
        if (_player.Blocks(p, r)) return true;
        foreach (var car in _parked)
            if (car.Blocks(p, r)) return true;
        return false;
    }

    /// <summary>Troppe auto lasciate in giro: la più lontana viene rimossa (portata via dal carro attrezzi).</summary>
    private void TrimParked()
    {
        while (_parked.Count(c => !_lotCars.Contains(c)) > MaxParked)
        {
            var far = _parked.Where(c => !_lotCars.Contains(c)).MaxBy(c => Vector3.DistanceSquared(c.Position, ActivePos))!;
            _parked.Remove(far);
            far.Dispose();
        }
    }

    private bool _onTrain;   // il personaggio viaggia in treno
    private bool _driving;   // è seduto al posto del macchinista e guida il treno
    private bool _boarding;  // sta saltando sulla carrozza

    private void DrawGhost()
    {
        foreach (var item in _ghost)
        {
            _lit.SetMatrix("uModel", item.Model);
            _lit.SetInt("uSmooth", item.Smooth ? 1 : 0);
            _lit.SetFloat("uEmissive", item.Emissive);
            item.Mesh.Draw();
        }
    }

    private void DrawSeeThrough()
    {
        foreach (var item in _opaque)
        {
            if (!item.SeeThrough || (item.HasArea && !_fading.Contains(item.Mesh))) continue;
            _lit.SetMatrix("uModel", item.Model);
            _lit.SetFloat("uEmissive", item.Emissive);
            SetFog(item.Far);
            item.Mesh.Draw();
        }
        SetFog(false);
    }

    private unsafe void TakeScreenshotIfDue(Vector2D<int> size)
    {
        if (_shotIndex >= _debug.Shots.Count || _time < _debug.Shots[_shotIndex].Time) return;

        int w = size.X, h = size.Y;
        var pixels = new byte[w * h * 4];
        fixed (byte* p = pixels)
            _gl.ReadPixels(0, 0, (uint)w, (uint)h, PixelFormat.Rgba, PixelType.UnsignedByte, p);

        // OpenGL legge dal basso verso l'alto: capovolgo le righe
        var flipped = new byte[pixels.Length];
        int stride = w * 4;
        for (int y = 0; y < h; y++)
            System.Buffer.BlockCopy(pixels, (h - 1 - y) * stride, flipped, y * stride, stride);
        for (int i = 3; i < flipped.Length; i += 4) flipped[i] = 255;

        PngWriter.Save(_debug.Shots[_shotIndex].Path, w, h, flipped);
        Console.WriteLine($"Screenshot salvato: {_debug.Shots[_shotIndex].Path}  ({_window.Title})");
        if (_traffic != null) Console.WriteLine("  " + _traffic.Status() + $"; passanti: {_peds?.Count ?? 0} ({_peds?.DownCount ?? 0} a terra)");
        _shotIndex++;
        if (_shotIndex >= _debug.Shots.Count) _window.Close();
    }

    public void Dispose()
    {
        _engine?.Dispose();
        _miniLayer?.Dispose();
        _hud?.Dispose();
        _world?.Dispose();
        DisposeAircraft();
        _player?.Dispose();
        foreach (var car in _parked) car.Dispose();
        _kid?.Dispose();
        _particles?.Dispose();
        _trains?.Dispose();
        _traffic?.Dispose();
        _peds?.Dispose();
        foreach (var m in _signalLit) m.Dispose();
        _flame?.Dispose();
        _shadow?.Dispose();
        _shadowStatic?.Dispose();
        _litFull?.Dispose();
        _litSolid?.Dispose();
        _depth?.Dispose();
        _sky?.Dispose();
        _clouds?.Dispose();
        if (_skyVao != 0) _gl?.DeleteVertexArray(_skyVao);
        _input?.Dispose();
        _gl?.Dispose();
    }
}
