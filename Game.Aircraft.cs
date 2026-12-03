using System.Numerics;
using Roads.Characters;
using Roads.World;
using Silk.NET.Maths;

namespace Roads;

/// <summary>
/// Gli aerei dell'aeroporto: fermi negli hangar e sul piazzale, ci si sale a piedi con E e si pilotano.
/// Comandi: A/D rollio (a terra sterzano), W/S beccheggio (W muso giù, S muso su), freccia su/giù aumenta o
/// diminuisce la potenza dei motori (la leva resta dove la si lascia), spazio i freni a terra, E per scendere da fermi.
/// </summary>
public sealed partial class Game
{
    private readonly List<Aircraft> _aircraft = new();
    private Aircraft? _pilotedAircraft;

    private const float AircraftReach = 1.4f; // distanza dalla porta per salire

    /// <summary>Un aereo per ogni posto dell'aeroporto della mappa (se c'è), con la livrea scelta dal suo seme.</summary>
    private void SpawnAircraft()
    {
        _world.AircraftObstacle = (p, r) =>
        {
            foreach (var a in _aircraft)
                if (a != _pilotedAircraft && a.Blocks(p, r)) return true;
            return _baggage?.Blocks(p, r) == true; // (anche il trenino dei bagagli, guidato o no: vedi Game.Baggage.cs)
        };
        SpawnBaggageTrain();
        if (Airport.Current is not { } ap) return;
        foreach (var spot in ap.Planes)
        {
            var rng = new Random(spot.Seed);
            var livery = Zone.AircraftLiveries[rng.Next(Zone.AircraftLiveries.Length)];
            Vector2 at = ap.World(spot.At);
            var pos = new Vector3(at.X, ap.BaseY + Zone.AirportSurface(spot.At), at.Y);
            _aircraft.Add(new Aircraft(_gl, pos, MathF.PI / 2f - spot.Angle + ap.Yaw, spot.Twin, livery));
        }
    }

    private void DisposeAircraft()
    {
        _wreck?.Dispose();
        _wreck = null;
        _wreckPlane = null;
        _baggage?.Dispose();
        _baggage = null;
        _onBaggage = false;
        foreach (var a in _aircraft) a.Dispose();
        _aircraft.Clear();
        _pilotedAircraft = null;
    }

    /// <summary>A piedi, accanto alla porta di un aereo fermo a terra: quello su cui si sale con E.</summary>
    private Aircraft? NearbyAircraft()
    {
        if (!_onFoot || _onTrain || _kid.Busy || _kid.Hidden) return null;
        var at = new Vector2(_kid.Position.X, _kid.Position.Z);
        Aircraft? best = null;
        float bestD = AircraftReach;
        foreach (var a in _aircraft)
        {
            if (a.Airborne || a.Wrecked) continue;
            foreach (float side in new[] { 1f, -1f })
            {
                var door = a.DoorPoint(side);
                float d = Vector2.Distance(at, new Vector2(door.X, door.Z));
                if (d < bestD) (bestD, best) = (d, a);
            }
        }
        return best;
    }

    // ------------------------------------------------------------------ schianto

    private AircraftWreck? _wreck;      // l'aereo si è schiantato: pezzi, fuoco e polvere (null se no)
    private Aircraft? _wreckPlane;      // quello schiantato: ricompare al suo posto quando la polvere copre tutto
    private bool _wreckRevealed;        // il personaggio è già lì, sotto la polvere

    /// <summary>
    /// L'aereo pilotato si è schiantato: al suo posto i pezzi (vedi <see cref="AircraftWreck"/>), il botto, e il
    /// personaggio "a piedi" ma ancora nascosto finché la polvere non copre tutto.
    /// </summary>
    private void StartWreck(Aircraft aircraft)
    {
        var (why, at, velocity) = aircraft.Crashed!.Value;
        _wreck?.Dispose();
        _wreck = new AircraftWreck(aircraft.BuildWreckParts(_gl), aircraft.Pose, velocity, _world, _particles);
        _wreckPlane = aircraft;
        _wreckRevealed = false;
        aircraft.Wreck();
        _pilotedAircraft = null;
        _flightCam = false;
        _onFoot = true;
        _kid.Appear(at with { Y = _world.GroundHeight(at) }, aircraft.Yaw);
        _kid.Hide();
        _engine?.Crash(1f);
        Console.WriteLine($"Schianto {why}: l'aereo esplode");
    }

    private void UpdateWreck(float dt)
    {
        var wreck = _wreck!;
        if (wreck.RevealAt == null && wreck.Time + dt >= AircraftWreck.DustAt)
        {
            // Un attimo prima che si alzi la polvere: si sceglie dove comparirà il personaggio (lì la polvere lo coprirà)
            var spot = SafeSpotNear(wreck.Impact, 1.1f, 25f) ?? SafeSpotNear(wreck.Impact, Villager.Radius, 80f);
            if (spot == null)
            {
                // (in mezzo al mare, lontano da tutto) accanto all'aereo che ricomparirà al suo posto
                _wreckPlane?.Respawn();
                var door = _wreckPlane?.DoorPoint(1f) ?? wreck.Impact;
                spot = door with { Y = _world.GroundHeight(door) };
            }
            wreck.RevealAt = spot;
        }
        wreck.Update(dt, _world, _particles);
        _player.Update(dt, Vector2.Zero, false, _world, _particles); // (l'auto resta dov'è)
        if (!wreck.Cleared)
        {
            // Il personaggio (nascosto) segue il relitto: il mondo attorno si carica lì
            var f = wreck.Focus;
            _kid.Position = f with { Y = _world.GroundHeight(f) };
        }
        else if (!_wreckRevealed)
        {
            // Sotto la polvere: i pezzi sono spariti, il personaggio è in piedi lì, illeso; l'aereo torna al suo posto
            _wreckRevealed = true;
            var spot = wreck.RevealAt ?? wreck.Impact;
            float yaw = OpenYaw(spot);
            _kid.Appear(spot, yaw);
            _footYaw = yaw;
            _wreckPlane?.Respawn();
            Console.WriteLine($"Il personaggio è illeso in {spot.X:F1}, {spot.Z:F1}; l'aereo è di nuovo al suo posto");
        }
        else _kid.Update(dt, Vector3.Zero, false, _world, _particles, BlockedByOwnCars);
        if (!wreck.Done) return;
        wreck.Dispose();
        _wreck = null;
        _wreckPlane = null;
        _jumpQueued = false;
    }

    /// <summary>
    /// Il punto più vicino a <paramref name="p"/> (entro <paramref name="reach"/>) dove il personaggio può stare in
    /// piedi all'asciutto con <paramref name="clearance"/> di spazio libero attorno; null se non ce n'è.
    /// </summary>
    private Vector3? SafeSpotNear(Vector3 p, float clearance, float reach)
    {
        for (float r = 0f; r < reach; r += 0.75f)
        {
            int steps = r < 0.1f ? 1 : Math.Max(8, (int)(r * 4f));
            for (int i = 0; i < steps; i++)
            {
                float a = i * MathF.Tau / steps;
                var q = p + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * r;
                q.Y = _world.GroundHeight(q);
                if (q.Y > Zone.WaterY && _world.IsWalkable(q, clearance) && !BlockedByOwnCars(q, clearance)) return q;
            }
        }
        return null;
    }

    /// <summary>
    /// Verso dove far guardare il personaggio comparso dopo lo schianto: la camera gli starà alle spalle, quindi dietro
    /// di lui non devono esserci muri, alberi o cespugli; tra le direzioni libere quella più vicina alla visuale attuale.
    /// </summary>
    private float OpenYaw(Vector3 spot)
    {
        var cam = _camera.Position;
        float current = MathF.Atan2(spot.X - cam.X, spot.Z - cam.Z); // di spalle alla camera com'è ora
        float best = current, bestTurn = float.MaxValue;
        for (int i = 0; i < 16; i++)
        {
            float yaw = current + i * MathF.Tau / 16f;
            var back = -new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
            bool clear = true;
            for (float d = 1.2f; d <= 4.8f && clear; d += 1.2f)
            {
                var q = spot + back * d;
                q.Y = _world.GroundHeight(q);
                clear = _world.IsWalkable(q, 0.35f) && !_world.InsideSolid(q + new Vector3(0f, 1.2f, 0f), 0.2f);
            }
            float turn = MathF.Abs(Noise.WrapAngle(yaw - current));
            if (clear && turn < bestTurn) (best, bestTurn) = (yaw, turn);
        }
        return best;
    }

    /// <summary>
    /// Durante lo schianto la camera si ferma e guarda il relitto da una certa distanza; quando la polvere si abbassa
    /// scende dietro al personaggio, dove la vuole la visuale a piedi (così, finito lo schianto, non c'è nessuno scatto).
    /// </summary>
    private void WreckCamera(float dt)
    {
        var wreck = _wreck!;
        Vector3 focus = _wreckRevealed ? _kid.Position + new Vector3(0f, 0.5f, 0f) : wreck.Focus + new Vector3(0f, 0.6f, 0f);
        Vector3 eye = _camera.Position;
        Vector3 flat = new(focus.X - eye.X, 0f, focus.Z - eye.Z);
        Vector3 dir = flat.LengthSquared() > 0.01f ? Vector3.Normalize(flat) : new Vector3(MathF.Sin(_kid.Yaw), 0f, MathF.Cos(_kid.Yaw));
        if (_wreckRevealed) dir = new Vector3(MathF.Sin(_kid.Yaw), 0f, MathF.Cos(_kid.Yaw));
        float close = Noise.Smooth(AircraftWreck.EndAt - 1.9f, AircraftWreck.EndAt, wreck.Time);
        float dist = Noise.Lerp(15f, 4.1f, close), height = Noise.Lerp(6.5f, 1.27f, close);
        Vector3 want = focus - dir * dist + Vector3.UnitY * height;
        eye = Vector3.Lerp(eye, want, Noise.Damp(_wreckRevealed ? 2.5f : 1.6f, dt));
        // Mai sotto terra né dentro un muro
        Vector3 back = eye - focus;
        float len = back.Length();
        if (len > 0.01f && FreeAlong(focus, back / len, len) is { } free) eye = focus + back / len * MathF.Max(free, MathF.Min(len, 2f));
        eye.Y = MathF.Max(eye.Y, MathF.Max(_world.GroundHeight(eye), Zone.WaterY) + 0.4f);
        _camera.Fix(eye, Vector3.Lerp(_camera.Target, focus, Noise.Damp(5f, dt)));
        _camera.Floor = _camFloor = float.MinValue;
        _cameraInside = _world.InsideSolid(eye, 0.15f);
    }

    private void EnterAircraft(Aircraft aircraft)
    {
        _pilotedAircraft = aircraft;
        _autopilot = null;
        _kid.Hide();
        _kid.StandStill();
        _onFoot = false;
        _player.EngineOn = false;
        Console.WriteLine("Ai comandi dell'aereo");
    }

    /// <summary>Si scende solo a terra e da fermi, dalla porta libera (sinistra, se no destra).</summary>
    private void ExitAircraft(Aircraft aircraft)
    {
        if (aircraft.Airborne || aircraft.Speed > 0.5f) return;
        foreach (float side in new[] { 1f, -1f })
        {
            var spot = aircraft.DoorPoint(side);
            spot.Y = _world.GroundHeight(spot);
            if (!_world.IsWalkable(spot, Villager.Radius) || BlockedByOwnCars(spot, Villager.Radius)) continue;
            var outward = new Vector2(spot.X - aircraft.Position.X, spot.Z - aircraft.Position.Z);
            float yaw = MathF.Atan2(outward.X, outward.Y);
            aircraft.Throttle = 0f;
            _pilotedAircraft = null;
            _kid.HopOut(aircraft.SeatPoint, spot, yaw);
            _footYaw = yaw;
            _onFoot = true;
            Console.WriteLine("Sceso dall'aereo");
            return;
        }
    }

    // Visuale di volo: la direzione e il "sopra" seguiti dalla camera, morbidi
    private Vector3 _flightCamDir, _flightCamUp;
    private bool _flightCam;

    /// <summary>
    /// Alle spalle dell'aereo lungo il suo muso, solidale con lui: nei giri della morte, negli avvitamenti e in volo
    /// capovolto l'aereo resta fermo sullo schermo e ruota il mondo attorno.
    /// </summary>
    private void FlightCamera(float dt, Aircraft a)
    {
        if (!_flightCam)
        {
            _flightCam = true;
            var look = _camera.LookAt - _camera.Position;
            _flightCamDir = look.LengthSquared() > 1e-4f ? Vector3.Normalize(look) : a.Forward;
            _flightCamUp = Vector3.UnitY;
        }
        _flightCamDir = Vector3.Normalize(Vector3.Lerp(_flightCamDir, a.Forward, Noise.Damp(3.2f, dt)));
        _flightCamUp = Vector3.Normalize(Vector3.Lerp(_flightCamUp, a.Up, Noise.Damp(3f, dt)));
        Vector3 dir = _flightCamDir;
        // La camera è solidale con l'aereo: il suo "sopra" è sempre il tettuccio, è il mondo che ruota
        Vector3 up = _flightCamUp;
        up -= Vector3.Dot(up, dir) * dir;
        if (up.LengthSquared() < 1e-4f) up = _flightCamUp - Vector3.Dot(_flightCamUp, dir) * dir;
        up = Vector3.Normalize(up);

        Vector3 pivot = a.Position + a.Up * 0.6f;
        Vector3 eye = pivot - dir * 12.5f + up * 2.8f;
        Vector3 target = pivot + dir * 4f + up * 0.6f;
        // Mai sotto terra, e nei muri (hangar) la camera si accosta all'aereo come dietro l'auto
        Vector3 toEye = eye - pivot;
        float len = toEye.Length();
        if (len > 0.01f && FreeAlong(pivot, toEye / len, len) is { } free)
            eye = pivot + toEye / len * MathF.Max(free, MathF.Min(len, 3f));
        eye.Y = MathF.Max(eye.Y, MathF.Max(_world.GroundHeight(eye), Zone.WaterY) + 0.4f);
        _camera.Fix(eye, target, up);
        _camera.Floor = _camFloor = float.MinValue;
        _cameraInside = _world.InsideSolid(eye, 0.15f);
    }

    /// <summary>Test (--volo-test): un aereo all'inizio della prima pista, col muso lungo la pista, e il personaggio a piedi accanto.</summary>
    private void StartAircraftTest()
    {
        if (Airport.Current is not { } ap || _aircraft.Count == 0)
        {
            Console.WriteLine("Test del volo: nessun aereo su questa mappa");
            return;
        }
        var (center, angle, length, _) = Airport.Runways[0];
        Vector2 local = center - new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (length * 0.5f - 8f);
        Vector2 at = ap.World(local);
        var plane = _aircraft.FirstOrDefault(a => !a.Twin) ?? _aircraft[0];
        plane.Place(new Vector3(at.X, ap.BaseY + Zone.AirportSurface(local), at.Y), MathF.PI / 2f - angle + ap.Yaw);
        var door = plane.DoorPoint(1f);
        door.Y = _world.GroundHeight(door);
        _kid.Appear(door, plane.Yaw);
        _footYaw = plane.Yaw;
        _onFoot = true;
        _player.EngineOn = false;
        _camera.Snap(door, chase: !_farView, plane.Yaw);
        Console.WriteLine($"Test: accanto a un aereo sulla pista di {ap.Name}");
    }

    // Pilota automatico di atterraggio: c'è finché si tiene spazio (inserito in volo); lasciato, i comandi tornano al pilota
    private LandingAutopilot? _autopilot;

    /// <summary>
    /// Con spazio tenuto, in volo (o a terra dopo un atterraggio del pilota automatico), i comandi del pilota
    /// automatico al posto di quelli del giocatore; null se pilota il giocatore.
    /// </summary>
    private (float Roll, float Pitch, float Throttle)? LandingAssist(Aircraft a, bool held)
    {
        if (!held || Airport.Current is not { } ap || (_autopilot == null && !a.Airborne) || (_autopilot != null && !a.Airborne && a.Speed < 0.2f))
        {
            if (_autopilot != null && !held) Console.WriteLine("Pilota automatico disinserito");
            if (!held) _autopilot = null;
            return null;
        }
        _autopilot ??= LandingAutopilot.Engage(a, ap);
        return _autopilot.Steer(a, _world);
    }

    /// <summary>Test (--autopilota): un aereo in volo sopra quel punto dell'aeroporto, ai comandi, con spazio tenuto.</summary>
    private void StartAutopilotTest(Vector4 at)
    {
        if (Airport.Current is not { } ap || _aircraft.Count == 0)
        {
            Console.WriteLine("Test del pilota automatico: nessun aereo su questa mappa");
            return;
        }
        var plane = _aircraft.FirstOrDefault(a => !a.Twin) ?? _aircraft[0];
        Vector2 p = ap.World(new Vector2(at.X, at.Y));
        plane.PlaceInFlight(new Vector3(p.X, ap.BaseY + at.Z, p.Y), MathF.PI / 2f - at.W * MathF.PI / 180f + ap.Yaw, 20f);
        _kid.Appear(plane.Position, plane.Yaw);
        EnterAircraft(plane);
        _debug.AutopilotHold = true;
        Console.WriteLine($"Test: in volo a quota {at.Z:F0} sopra {at.X:F0},{at.Y:F0} di {ap.Name}");
    }

    /// <summary>
    /// In alto a destra, al posto della vita dell'auto: leva della potenza, velocità, quota e un piccolo orizzonte
    /// artificiale; sotto, gli avvisi (stallo, atterraggio fallito).
    /// </summary>
    private void DrawAircraftHud(Vector2D<int> fb, Aircraft a)
    {
        float k = PixelScale;
        const float W = 230f, H = 96f, Margin = 18f;
        var max = new Vector2(fb.X - Margin * k, Margin * k);
        var min = new Vector2(max.X - W * k, max.Y);
        var bottom = new Vector2(max.X, max.Y + H * k);
        void Box(Vector2 p, Vector2 q, Vector4 c) => _hud.Quad(p, new Vector2(q.X, p.Y), q, new Vector2(p.X, q.Y), c);
        Box(min, bottom, Ink with { W = 0.55f });

        // Leva della potenza: barra verticale a sinistra
        var lo = min + new Vector2(12f, H - 12f) * k;
        var hi = min + new Vector2(26f, 12f) * k;
        Box(new Vector2(lo.X, hi.Y), new Vector2(hi.X, lo.Y), new Vector4(0.08f, 0.08f, 0.1f, 0.9f));
        float level = lo.Y + (hi.Y - lo.Y) * a.Throttle;
        var power = Vector4.Lerp(new Vector4(0.30f, 0.85f, 0.35f, 1f), new Vector4(0.98f, 0.55f, 0.15f, 1f), a.Throttle);
        if (a.Throttle > 0.005f) Box(new Vector2(lo.X + 1.5f * k, level), new Vector2(hi.X - 1.5f * k, lo.Y - 1.5f * k), power);

        // Valori: potenza, velocità (km/h: una unità ≈ 2 m), quota dal suolo (m)
        float x = min.X + 36f * k;
        _hud.Text($"POTENZA {a.Throttle * 100f:F0}%", new Vector2(x, min.Y + 10f * k), 13f * k, White);
        _hud.Text($"VELOCITA {a.Speed * 7.2f:F0} KM/H", new Vector2(x, min.Y + 30f * k), 13f * k, White);
        _hud.Text(a.Airborne ? $"QUOTA {a.Height * 2f:F0} M" : "A TERRA", new Vector2(x, min.Y + 50f * k), 13f * k, White);

        // Orizzonte artificiale: la linea si inclina col rollio e sale/scende col beccheggio
        var c = new Vector2(max.X - 28f * k, min.Y + 76f * k);
        float r = 14f * k;
        _hud.Disc(c, r, 20, new Vector4(0.25f, 0.45f, 0.75f, 0.9f));
        Vector2 along = new Vector2(MathF.Cos(a.Roll), -MathF.Sin(a.Roll)) * r;
        Vector2 shift = new Vector2(0f, Math.Clamp(a.Pitch / 0.75f, -1f, 1f) * r * 0.8f);
        _hud.Line(c - along + shift, c + along + shift, 2f * k, new Vector4(0.55f, 0.38f, 0.2f, 1f));
        _hud.Line(c - new Vector2(6f, 0f) * k, c + new Vector2(6f, 0f) * k, 1.5f * k, new Vector4(1f, 0.85f, 0.2f, 1f));

        // Avvisi
        bool blink = (_time * 2.5f) % 1f < 0.5f;
        string? warn = a.Airborne && a.Stalling ? "STALLO: AUMENTA LA VELOCITA"
                     : !a.Airborne && a.Stalling ? "TROPPO LENTO PER DECOLLARE" : null;
        if (warn != null && blink)
            _hud.Text(warn, new Vector2(min.X + 10f * k, bottom.Y + 8f * k), 13f * k, new Vector4(1f, 0.3f, 0.25f, 1f));
        // Pilota automatico inserito: riquadro ciano sotto il pannello (sotto l'eventuale avviso), con la fase
        if (_autopilot != null)
        {
            var top = new Vector2(min.X, bottom.Y + (warn != null ? 28f : 6f) * k);
            var cyan = new Vector4(0.35f, 0.9f, 1f, 1f);
            Box(top, top + new Vector2(W, 44f) * k, Ink with { W = 0.55f });
            Box(top, top + new Vector2(4f, 44f) * k, cyan);
            _hud.Text("PILOTA AUTOMATICO", top + new Vector2(14f, 6f) * k, 13f * k, cyan);
            _hud.Text(_autopilot.Status, top + new Vector2(14f, 24f) * k, 13f * k, White);
        }
    }
}
