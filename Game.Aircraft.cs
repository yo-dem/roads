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
            return false;
        };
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
            if (a.Airborne) continue;
            foreach (float side in new[] { 1f, -1f })
            {
                var door = a.DoorPoint(side);
                float d = Vector2.Distance(at, new Vector2(door.X, door.Z));
                if (d < bestD) (bestD, best) = (d, a);
            }
        }
        return best;
    }

    private void EnterAircraft(Aircraft aircraft)
    {
        _pilotedAircraft = aircraft;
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
    /// Alle spalle dell'aereo lungo il suo muso, anche quando sale in verticale o è capovolto: nei giri della morte la
    /// camera gira con lui. In volo normale il "sopra" dello schermo resta il cielo (il mondo non ruota negli avvitamenti);
    /// solo col muso molto in su o in giù segue il tettuccio, così la visuale non si capovolge di colpo.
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
        float steep = Noise.Smooth(0.55f, 0.9f, MathF.Abs(dir.Y));
        Vector3 up = Vector3.Lerp(Vector3.UnitY, _flightCamUp, steep);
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
        string? warn = a.SinceCrash < 3f ? "ATTERRAGGIO FALLITO"
                     : a.Airborne && a.Stalling ? "STALLO: AUMENTA LA VELOCITA"
                     : !a.Airborne && a.Stalling ? "TROPPO LENTO PER DECOLLARE" : null;
        if (warn != null && blink)
            _hud.Text(warn, new Vector2(min.X + 10f * k, bottom.Y + 8f * k), 13f * k, new Vector4(1f, 0.3f, 0.25f, 1f));
    }
}
