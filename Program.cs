using System.Globalization;
using System.Numerics;
using Silk.NET.Maths;
using Silk.NET.Windowing;

namespace Roads;

public static class Program
{
    /// <summary>
    /// Argomenti opzionali (per test automatici):
    ///   --shot file.png@secondi   (ripetibile) salva uno screenshot e chiude dopo l'ultimo
    ///   --walk x,z[,finoA]        cammina in direzione mondo (x,z) fino al secondo indicato
    ///   --slow                    passo lento (come tenere premuto Ctrl)
    ///   --mute                    nessun suono
    ///   --handbrake da,a          tiene tirato il freno a mano tra i due istanti (secondi)
    ///   --start x,z               parte sulla strada più vicina al punto del mondo (test)
    ///   --char nome               personaggio di partenza (es. female-a, male-c; tasto C in gioco)
    ///   --enter secondi           (ripetibile) preme E: scende o sale dall'auto
    ///   --time ore                ora di partenza (es. 12 = mezzogiorno; di serie si parte alle 8:00)
    ///   --lights                  fari accesi da subito (come premere F)
    ///   --zoom distanza           distanza della visuale lontana (8..32, come la rotella)
    ///   --far                     parte con la visuale lontana dall'alto (tasto 2)
    ///   --prespawn R              crea subito le isole entro R celle (test di prestazioni)
    ///   --drive sterzo,gas[,finoA] guida con la visuale da dietro (come i tasti freccia); ripetibile, tratti in ordine
    ///   --map file.txt            usa un'altra mappa (di serie Assets/Maps/isola.txt; in gioco: tasto 3 isola, 4 binari)
    ///   --mappa-grande            parte con la mappa dell'isola aperta (tasto M)
    ///   --punto x,z               punto da raggiungere già scelto (come un clic sulla mappa)
    ///   --salto secondi           (ripetibile) a piedi preme spazio: salto
    ///   --wasd x,y[,finoA]        a piedi tiene premuti WASD (x: D=+1 A=-1, y: W=+1 S=-1); ripetibile, tratti in ordine
    ///   --mouse pixel/s[,finoA]   muove il mouse in orizzontale (a piedi e in treno gira la visuale; in auto non fa niente); ripetibile, tratti in ordine
    ///   --mouse-y pixel/s[,finoA] muove il mouse in verticale (a piedi: negativo = mouse in su, la camera scende e guarda in su)
    ///   --msaa N                  campioni di antialiasing (di serie 4; 1 = spento)
    ///   --profilo                 VSync spento e tempi medi di ogni fase del fotogramma in console, ogni 3 s
    ///   --investi                 l'auto parte puntata contro il passante più vicino (test)
    ///   --ruba                    scende, si mette accanto a un'auto del traffico ferma e la ruba con E (test)
    ///   --sperona                 l'auto parte di fianco all'auto del traffico più vicina, puntata contro (test degli urti)
    ///   --sbarre                  il passaggio a livello più vicino si chiude e l'auto parte davanti alle sbarre (test)
    ///   --treno lato[,angolo]     col treno lanciato l'auto è ferma sul binario davanti al muso, spostata di lato e ruotata in gradi (test dello schianto)
    ///   --treno-traffico          con --treno sul binario va un'auto del traffico (ferma) e la nostra guarda da 6 unità di lato
    ///   --tampona lato[,riparte]  l'auto parte dietro all'auto del traffico più vicina, fermata (fino a "riparte"), spostata di lato (test di urti e spinte)
    ///   --carrozzeria nome        il traffico ha solo questa carrozzeria: hatch, wagon, sport, tractor (test)
    ///   --segui-traffico          la camera segue l'auto del traffico più vicina alla partenza (test)
    ///   --palo                    l'auto parte sulla strada a 10 unità dal palo abbattibile più vicino, puntata contro
    ///   --banchina              appena sceso dall'auto, il personaggio è sulla banchina dove è fermo il treno
    ///   --verso-testa             salito in treno si guarda verso la locomotiva (test del cambio carrozza)
    ///   --macchinista             salito in treno si va al posto del macchinista e si guida (con --wasd: W accelera, S frena)
    ///   --vita v                  vita di partenza dell'auto, da 0 (da riparare) a 1 (nuova)
    ///   --segni n                 n graffi e ammaccature a caso sulla carrozzeria alla partenza
    ///   --ponte [velocità]        test del salto: partenza 40 unità prima del ponte, oppure in corsa vicino all'imbocco (u/s)
    ///   --garage                  l'auto parte ferma davanti all'officina più vicina, col muso verso l'ingresso
    ///   --aeroporto               l'auto parte davanti al cancello dell'aeroporto, col muso verso dentro
    ///   --guarda x,z[,altezza]    con --aeroporto-punto e --far: inquadra quel punto dell'aeroporto, a quota relativa al suolo
    ///   --aeroporto-punto x,z     l'auto parte in quel punto dell'aeroporto (x lungo le piste, z verso le piste; il cancello è a 23,-69)
    ///   --aeroporto-piede x,z     il personaggio parte a piedi in quel punto dell'aeroporto
    ///   --volo-test               il personaggio parte accanto a un aereo all'inizio della pista
    ///   --autopilota x,z,q,gradi  in volo sopra quel punto (coordinate dell'aeroporto), a quota q, muso a quei gradi da +X,
    ///                             tenendo premuto spazio (pilota automatico di atterraggio)
    ///   --casa                    a piedi, dentro la casa con la porta più vicina
    ///   --stanza nome             come --casa, subito in quella stanza (cucina, bagno, camera, soggiorno)
    ///   --cartello                l'auto parte davanti al palo dei cartelli più vicino, rivolta verso di lui
    ///   --siedi                   appena a piedi il personaggio si siede sulla seduta più vicina (con --enter)
    ///   --tasto NOME@secondi      (ripetibile) preme quel tasto a quell'istante (nomi di Silk.NET: Right, Enter, W, ...)
    ///   --tampona-treno distanza  come --macchinista, col treno davanti fermo a quella distanza (test del tamponamento)
    ///   --treno-dietro distanza   come --macchinista, col treno dietro lanciato a quella distanza (test di retromarcia e scontro frontale)
    ///   --pilota secondi          fino a quell'istante lo sterzo tiene da solo l'auto in corsia (per provare le derapate)
    ///   --verifica-strade        genera tutti i pezzi con strade e segnala i punti dove la carreggiata manca, poi esce
    /// </summary>
    public static void Main(string[] args)
    {
        // Durante il gioco il garbage collector evita le raccolte complete che fermano tutto (scatti mentre si genera
        // il territorio nuovo): le fa in background
        System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;
        var debug = ParseArgs(args);

        var options = WindowOptions.Default with
        {
            Size = new Vector2D<int>(1280, 720),
            Title = "Roads",
            VSync = !debug.Profile, // col profilo si misura quanto si potrebbe andare veloci
            Samples = debug.Msaa ?? 4,
            API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible, new APIVersion(3, 3)),
        };

        using var window = Window.Create(options);
        _ = new Game(window, debug);
        window.Run();
    }

    private static DebugOptions ParseArgs(string[] args)
    {
        var d = new DebugOptions();
        var inv = CultureInfo.InvariantCulture;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--shot" when i + 1 < args.Length:
                    var parts = args[++i].Split('@');
                    d.Shots.Add((parts[0], float.Parse(parts[1], inv)));
                    break;
                case "--walk" when i + 1 < args.Length:
                    var v = args[++i].Split(',').Select(s => float.Parse(s, inv)).ToArray();
                    d.Walk = new Vector3(v[0], 0, v[1]);
                    if (v.Length > 2) d.WalkUntil = v[2];
                    break;
                case "--slow":
                    d.Slow = true;
                    break;
                case "--drive" when i + 1 < args.Length:
                    var dv = args[++i].Split(',').Select(s => float.Parse(s, inv)).ToArray();
                    d.Drives.Add((new Vector2(dv[0], dv[1]), dv.Length > 2 ? dv[2] : float.MaxValue));
                    break;
                case "--handbrake" when i + 1 < args.Length:
                    var hb = args[++i].Split(',').Select(s => float.Parse(s, inv)).ToArray();
                    (d.HandbrakeFrom, d.HandbrakeUntil) = (hb[0], hb[1]);
                    break;
                case "--prespawn" when i + 1 < args.Length:
                    d.PreSpawn = int.Parse(args[++i], inv);
                    break;
                case "--far":
                    d.Far = true;
                    break;
                case "--time" when i + 1 < args.Length:
                    d.Hour = float.Parse(args[++i], inv);
                    break;
                case "--zoom" when i + 1 < args.Length:
                    d.Zoom = float.Parse(args[++i], inv);
                    break;
                case "--lights":
                    d.Lights = true;
                    break;
                case "--enter" when i + 1 < args.Length:
                    d.Toggles.Add(float.Parse(args[++i], inv));
                    break;
                case "--char" when i + 1 < args.Length:
                    d.Character = args[++i];
                    break;
                case "--start" when i + 1 < args.Length:
                    var st = args[++i].Split(',').Select(s => float.Parse(s, inv)).ToArray();
                    d.Start = new Vector2(st[0], st[1]);
                    break;
                case "--mute":
                    d.Mute = true;
                    break;
                case "--map" when i + 1 < args.Length:
                    d.Map = args[++i];
                    break;
                case "--mappa-grande":
                    d.BigMap = true;
                    break;
                case "--salto" when i + 1 < args.Length:
                    d.Jumps.Add(float.Parse(args[++i], inv));
                    break;
                case "--wasd" when i + 1 < args.Length:
                    var wv = args[++i].Split(',').Select(s => float.Parse(s, inv)).ToArray();
                    d.Moves.Add((new Vector2(wv[0], wv[1]), wv.Length > 2 ? wv[2] : float.MaxValue));
                    break;
                case "--mouse" when i + 1 < args.Length:
                    var mv = args[++i].Split(',').Select(s => float.Parse(s, inv)).ToArray();
                    d.MouseSteer.Add((mv[0], mv.Length > 1 ? mv[1] : float.MaxValue));
                    break;
                case "--mouse-y" when i + 1 < args.Length:
                    var my = args[++i].Split(',').Select(s => float.Parse(s, inv)).ToArray();
                    d.MouseY.Add((my[0], my.Length > 1 ? my[1] : float.MaxValue));
                    break;
                case "--tampona-treno" when i + 1 < args.Length:
                    d.Driver = true;
                    d.TrainAhead = float.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--treno-dietro" when i + 1 < args.Length:
                    d.Driver = true;
                    d.TrainBehind = float.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--vita" when i + 1 < args.Length:
                    d.Health = float.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--ponte":
                    d.AimBridge = true;
                    if (i + 1 < args.Length && float.TryParse(args[i + 1], NumberStyles.Float, inv, out float bridgeSpeed))
                    {
                        if (!float.IsFinite(bridgeSpeed) || bridgeSpeed <= 0f)
                            throw new ArgumentException("--ponte richiede una velocità positiva e finita");
                        d.BridgeSpeed = bridgeSpeed;
                        i++;
                    }
                    break;
                case "--garage":
                    d.AtGarage = true;
                    break;
                case "--tasto" when i + 1 < args.Length:
                {
                    var keyAt = args[++i].Split('@');
                    d.Keys.Add((Enum.Parse<Silk.NET.Input.Key>(keyAt[0], ignoreCase: true), float.Parse(keyAt[1], CultureInfo.InvariantCulture)));
                    break;
                }
                case "--segni" when i + 1 < args.Length:
                    d.Marks = int.Parse(args[++i]);
                    break;
                case "--aeroporto":
                    d.AtAirport = true;
                    break;
                case "--trenino-bagagli":
                    d.BaggageTest = true;
                    break;
                case "--volo-test":
                    d.AircraftTest = true;
                    break;
                case "--autopilota" when i + 1 < args.Length:
                {
                    var apv = args[++i].Split(',').Select(t => float.Parse(t, inv)).ToArray();
                    d.AutopilotTest = new Vector4(apv[0], apv[1], apv[2], apv[3]);
                    break;
                }
                case "--casa":
                    d.HouseTest = true;
                    break;
                case "--stanza" when i + 1 < args.Length:
                    d.HouseTest = true;
                    d.HouseRoom = args[++i];
                    break;
                case "--cartello":
                    d.AtSign = true;
                    break;
                case "--aeroporto-piede" when i + 1 < args.Length:
                case "--aeroporto-punto" when i + 1 < args.Length:
                {
                    d.AirportOnFoot = args[i] == "--aeroporto-piede";
                    var xz = args[++i].Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                    d.AtAirport = true;
                    d.AirportSpot = new Vector2(xz[0], xz[1]);
                    break;
                }
                case "--guarda" when i + 1 < args.Length:
                {
                    var coordinates = args[++i].Split(',');
                    float height = 0f;
                    if (coordinates.Length is < 2 or > 3
                        || !float.TryParse(coordinates[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                        || !float.TryParse(coordinates[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)
                        || (coordinates.Length == 3
                            && !float.TryParse(coordinates[2], NumberStyles.Float, CultureInfo.InvariantCulture, out height))
                        || !float.IsFinite(x) || !float.IsFinite(z) || !float.IsFinite(height))
                        throw new ArgumentException("--guarda richiede coordinate finite nel formato x,z[,altezza]");
                    d.LookAt = new Vector3(x, height, z);
                    break;
                }
                case "--siedi":
                    d.SitTest = true;
                    break;
                case "--macchinista":
                    d.Driver = true;
                    break;
                case "--verso-testa":
                    d.FaceHead = true;
                    break;
                case "--banchina":
                    d.Platform = true;
                    break;
                case "--msaa" when i + 1 < args.Length:
                    d.Msaa = int.Parse(args[++i], inv);
                    break;
                case "--profilo":
                    d.Profile = true;
                    break;
                case "--investi":
                    d.HitTest = true;
                    break;
                case "--ruba":
                    d.StealTest = true;
                    break;
                case "--spingi" when i + 1 < args.Length:
                    var sv = args[++i].Split(',').Select(x => float.Parse(x, inv)).ToArray();
                    d.Shove = sv[0];
                    if (sv.Length > 1) d.ShoveSpin = sv[1];
                    break;
                case "--intralcio":
                    d.Obstruct = true;
                    break;
                case "--tampona" when i + 1 < args.Length:
                    var re = args[++i].Split(',').Select(s => float.Parse(s, inv)).ToArray();
                    d.RearEnd = re[0];
                    if (re.Length > 1) d.RearEndRelease = re[1];
                    break;
                case "--treno" when i + 1 < args.Length:
                    var tr = args[++i].Split(',').Select(s => float.Parse(s, inv)).ToArray();
                    d.TrainHit = new Vector2(tr[0], tr.Length > 1 ? tr[1] : 0f);
                    break;
                case "--treno-traffico":
                    d.TrainHitTraffic = true;
                    break;
                case "--sbarre":
                    d.Gates = true;
                    break;
                case "--sperona":
                    d.RamTraffic = true;
                    break;
                case "--carrozzeria" when i + 1 < args.Length:
                    d.BodyStyle = Enum.Parse<Roads.Characters.BodyStyle>(args[++i], ignoreCase: true);
                    break;
                case "--sbarra-rettilineo":
                    d.Barricade = true;
                    d.BarricadeRoom = 35f;
                    break;
                case "--sbarra":
                    d.Barricade = true;
                    break;
                case "--senza-precedenze":
                    d.Reckless = true;
                    break;
                case "--segui-traffico":
                    d.FollowTraffic = true;
                    break;
                case "--palo":
                    d.AimPole = true;
                    break;
                case "--pilota" when i + 1 < args.Length:
                    d.PilotUntil = float.Parse(args[++i], inv);
                    break;
                case "--verifica-strade":
                    d.VerifyRoads = true;
                    break;
                case "--punto" when i + 1 < args.Length:
                    var wp = args[++i].Split(',').Select(s => float.Parse(s, inv)).ToArray();
                    d.Waypoint = new Vector2(wp[0], wp[1]);
                    break;
            }
        }
        d.Shots.Sort((a, b) => a.Time.CompareTo(b.Time));
        return d;
    }
}
