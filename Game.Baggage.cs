using System.Numerics;
using Roads.Characters;
using Roads.World;

namespace Roads;

/// <summary>
/// Il trenino dei bagagli dell'aeroporto (vedi <see cref="BaggageTrain"/>): a piedi, accanto al sedile del trattorino,
/// E per salire; ci si siede e lo si guida coi tasti dell'auto (W/S o frecce, A/D sterzo, spazio freno), ovunque,
/// anche fuori dal cancello. Da fermi E per scendere.
/// </summary>
public sealed partial class Game
{
    private BaggageTrain? _baggage;
    private bool _onBaggage;

    private const float BaggageReach = 1.0f; // distanza dal posto accanto al sedile per salire

    /// <summary>In auto (né a piedi, né in aereo, né sul trenino dei bagagli).</summary>
    private bool InCar => !_onFoot && _pilotedAircraft == null && !_onBaggage;

    /// <summary>Il trenino, fermo al suo posto sul piazzale dell'aeroporto della mappa (se c'è).</summary>
    private void SpawnBaggageTrain()
    {
        if (Airport.Current is not { } ap) return;
        var (local, angle) = Airport.BaggageSpot;
        Vector2 at = ap.World(local);
        _baggage = new BaggageTrain(_gl, new Vector3(at.X, ap.BaseY + Zone.AirportSurface(local), at.Y), MathF.PI / 2f - angle + ap.Yaw);
    }

    /// <summary>A piedi, accanto al sedile del trenino fermo: E per salire.</summary>
    private bool NearbyBaggage()
    {
        if (_baggage is not { } b || !_onFoot || _onTrain || _kid.Busy || _kid.Hidden || _kid.Seated || MathF.Abs(b.Speed) > 0.3f) return false;
        var at = new Vector2(_kid.Position.X, _kid.Position.Z);
        foreach (float side in new[] { 1f, -1f })
        {
            var door = b.DoorPoint(side);
            if (Vector2.Distance(at, new Vector2(door.X, door.Z)) < BaggageReach) return true;
        }
        return false;
    }

    private void EnterBaggage()
    {
        var b = _baggage!;
        _onBaggage = true;
        _onFoot = false;
        _player.EngineOn = false;
        _kid.StandStill();
        _kid.Sit(b.SeatPoint, b.Yaw);
        Console.WriteLine("Alla guida del trenino dei bagagli");
    }

    /// <summary>Si scende solo da fermi, dalla parte libera (sinistra, se no destra).</summary>
    private void ExitBaggage()
    {
        var b = _baggage!;
        if (MathF.Abs(b.Speed) > 0.6f) return;
        foreach (float side in new[] { 1f, -1f })
        {
            var spot = b.DoorPoint(side);
            spot.Y = _world.GroundHeight(spot);
            if (!_world.IsWalkable(spot, Villager.Radius) || BlockedByOwnCars(spot, Villager.Radius)) continue;
            var outward = new Vector2(spot.X - b.Position.X, spot.Z - b.Position.Z);
            float yaw = MathF.Atan2(outward.X, outward.Y);
            b.Speed = 0f;
            _onBaggage = false;
            _kid.StandUp(spot);
            _kid.HopOut(b.SeatPoint, spot, yaw);
            _footYaw = b.Yaw; // la camera resta alle spalle, nel verso del trenino
            _onFoot = true;
            Console.WriteLine("Sceso dal trenino dei bagagli");
            return;
        }
    }

    private void UpdateBaggage(float dt, float steer, float throttle, bool brake)
    {
        if (_baggage is not { } b) { _onBaggage = false; _onFoot = true; return; }
        b.Update(dt, steer, throttle, brake, _world, BlockedByOwnCars);
        if (b.Bump > 1.2f) _engine?.Crash(0.15f + 0.1f * b.Bump);
        // Seduto al volante, col trenino
        _kid.Sit(b.SeatPoint, b.Yaw);
        _kid.SitTick(dt);
        if (_debug.Shots.Count > 0 && (int)(_time * 2f) != (int)((_time - dt) * 2f)) // test: lo stato ogni mezzo secondo
            Console.WriteLine($"  t={_time:F1} trenino v={b.Speed:F2} sterzo={b.Steer * 57.3f:F0} rotta={b.Yaw * 57.3f:F0} pieghe={b.FoldInfo()}");
    }

    /// <summary>Test (--trenino-bagagli): a piedi accanto al sedile del trenino, rivolti come lui.</summary>
    private void StartBaggageTest()
    {
        if (_baggage is not { } b)
        {
            Console.WriteLine("Test del trenino: nessun aeroporto su questa mappa");
            return;
        }
        var door = b.DoorPoint(1f);
        door.Y = _world.GroundHeight(door);
        _kid.Appear(door, b.Yaw);
        _footYaw = b.Yaw;
        _onFoot = true;
        _player.EngineOn = false;
        _camera.Snap(door, chase: !_farView, b.Yaw);
        Console.WriteLine("Test: accanto al trenino dei bagagli");
    }
}
