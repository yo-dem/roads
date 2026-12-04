using System.Numerics;
using Roads.Characters;
using Roads.Rendering;
using Roads.World;
using Silk.NET.Maths;

namespace Roads;

/// <summary>
/// Dentro le case. A piedi, davanti alla porta d'ingresso di un edificio, E fa entrare: lo schermo sfuma al nero e ci si
/// ritrova nell'ingresso di un interno a sÃ© (vedi <see cref="HouseInterior"/>), che non Ã¨ dentro i muri visti da fuori
/// ma una scena a parte, e del mondo si vede solo la luce che entra dalle finestre. Dentro si cammina come per strada
/// (WASD rispetto alla visuale, mouse per guardarsi attorno, Shift corre), ci si siede con E su divano, poltrona e
/// sedie; davanti alla porta E fa uscire, sul marciapiede davanti all'edificio.
/// </summary>
public sealed partial class Game
{
    private HouseInterior? _house;   // l'interno in cui si Ã¨ (null fuori)
    private Vector2 _room;           // posizione nella stanza (locale: x di lato, y verso la porta)
    private float _roomYaw;          // dove guarda il personaggio (locale)
    private float _roomLook;         // dove guarda la camera (locale)
    private float _roomTilt = RoomTiltRest;
    private int _roomSeat = -1;      // posto in cui si Ã¨ seduti (-1 in piedi)
    private const float RoomTiltRest = 0.34f, RoomTiltMin = -0.5f, RoomTiltMax = 1.0f;

    // Passaggio dentro/fuori: lo schermo sfuma al nero, si cambia scena, e torna
    private float _fade;
    private Action? _fadeThen;

    private const float DoorReach = 0.75f;

    /// <summary>A piedi davanti a una porta d'ingresso (e liberi di muoversi): quella porta.</summary>
    private HouseDoor? NearbyHouseDoor() =>
        !_onFoot || _onTrain || _house != null || _kid.Busy || _kid.Hidden || _kid.Seated || _fadeThen != null
            ? null : _world.NearestDoor(_kid.Position, DoorReach);

    /// <summary>Sfuma al nero, poi esegue <paramref name="then"/> (cambio di scena) e torna a vedere.</summary>
    private void FadeThrough(Action then)
    {
        if (_fadeThen != null) return;
        _fadeThen = then;
    }

    private void UpdateFade(float dt)
    {
        if (_fadeThen != null)
        {
            _fade = MathF.Min(1f, _fade + dt / 0.22f);
            if (_fade >= 1f)
            {
                var then = _fadeThen;
                _fadeThen = null;
                then();
            }
        }
        else _fade = MathF.Max(0f, _fade - dt / 0.35f);
    }

    private void EnterHouse(HouseDoor door)
    {
        _house?.Dispose();
        _house = new HouseInterior(_gl, door);
        _room = _house.Spawn;
        _roomYaw = _roomLook = MathF.PI; // verso l'interno della stanza
        _roomTilt = RoomTiltRest;
        _roomSeat = -1;
        _farView = false;
        _kid.StandStill();
        _kid.SizeScale = 1f;
        if (_debug.HouseRoom is { } roomName && _house.RoomSpot(roomName) is { } spot) _room = spot; // (test: --stanza)
        PlaceInHouse();
        Console.WriteLine($"Dentro casa (seme {door.Seed}{(door.City ? ", in cittÃ " : "")}{(door.Shop ? ", negozio" : "")})");
    }

    private void ExitHouse()
    {
        if (_house is not { } h) return;
        var door = h.Door;
        if (_kid.Seated) _kid.StandUp(_kid.Position);
        h.Dispose();
        _house = null;
        _roomSeat = -1;
        var at = door.Pos with { Y = _world.GroundHeight(door.Pos) };
        _kid.Appear(at, door.Yaw);
        _footYaw = door.Yaw;
        _camera.Unfix();
        _camera.Snap(at, chase: true, door.Yaw + MathF.PI); // dal lato della strada, rivolta alla porta (dietro c'è il muro)
        Console.WriteLine("Usciti di casa");
    }

    /// <summary>E dentro casa: seduti ci si alza; vicino a un posto ci si siede; davanti alla porta si esce.</summary>
    private void HouseKey()
    {
        if (_house is not { } h) return;
        if (_roomSeat >= 0) { StandInHouse(); return; }
        int seat = NearHouseSeat();
        if (seat >= 0)
        {
            _roomSeat = seat;
            _kid.StandStill();
            // Seduti la camera passa davanti, di tre quarti, e guarda chi siede (dietro di solito c'è il muro)
            _roomLook = h.Seats[seat].Yaw + MathF.PI + 0.55f;
            _roomTilt = 0.3f;
            Console.WriteLine("Seduti");
            return;
        }
        if (h.AtExit(_room)) FadeThrough(ExitHouse);
    }

    /// <summary>Il posto piÃ¹ vicino a dove si Ã¨ e si guarda (entro mezzo passo abbondante), -1 se nessuno.</summary>
    private int NearHouseSeat()
    {
        if (_house is not { } h) return -1;
        Vector2 aim = _room + new Vector2(MathF.Sin(_roomYaw), MathF.Cos(_roomYaw)) * 0.15f;
        return h.NearestSeat(aim, 0.55f);
    }

    /// <summary>Ci si alza: in piedi davanti al posto (o accanto, se davanti c'Ã¨ un mobile).</summary>
    private void StandInHouse()
    {
        if (_house is not { } h || _roomSeat < 0) return;
        var (pos, yaw) = h.Seats[_roomSeat];
        Vector2 fwd = new(MathF.Sin(yaw), MathF.Cos(yaw)), side = new(fwd.Y, -fwd.X);
        Vector2 seat = new(pos.X, pos.Z);
        foreach (var off in new[] { fwd * 0.32f, fwd * 0.45f, side * 0.4f, -side * 0.4f, fwd * 0.6f, -fwd * 0.4f })
        {
            if (!h.Free(seat + off, Villager.Radius)) continue;
            _room = seat + off;
            break;
        }
        _roomYaw = _roomLook = yaw; // in piedi la camera torna alle spalle
        _roomTilt = RoomTiltRest;
        _roomSeat = -1;
        _kid.StandUp(h.World(_room.X, 0f, _room.Y));
    }

    private void PlaceInHouse()
    {
        if (_house is not { } h) return;
        _kid.Appear(h.World(_room.X, 0f, _room.Y), h.WorldYaw(_roomYaw));
    }

    /// <summary>
    /// In casa, a ogni fotogramma: in piedi si cammina come per strada ma nelle coordinate della stanza (scivolando lungo
    /// mobili e muri); seduti si resta fermi e muovendosi ci si alza. La camera sta dietro, dentro le pareti.
    /// </summary>
    private void UpdateHouse(float dt, float moveX, float moveY, bool run, bool slow, bool jump)
    {
        if (_house is not { } h) return;
        _farView = false;
        if (_roomSeat >= 0)
        {
            var (pos, yaw) = h.Seats[_roomSeat];
            _kid.Sit(h.World(pos), h.WorldYaw(yaw));
            _kid.SitTick(dt);
            if (MathF.Abs(moveX) + MathF.Abs(moveY) > 0.3f) StandInHouse();
        }
        else
        {
            var look = new Vector2(MathF.Sin(_roomLook), MathF.Cos(_roomLook));
            // (con la pianta specchiata la destra dello schermo è la sinistra della casa)
            var right = new Vector2(-look.Y, look.X) * h.Mirror;
            Vector2 move = look * moveY + right * moveX;
            if (jump) _kid.Jump();
            _kid.WalkInside(dt, move, slow, run && !slow, p => h.Free(p, Villager.Radius), ref _room, ref _roomYaw);
            _kid.Position = h.World(_room.X, _kid.Air, _room.Y);
            _kid.Yaw = h.WorldYaw(_roomYaw);
        }
        HouseCamera(h);
        if (_debug.Shots.Count > 0 && (int)(_time * 2f) != (int)((_time - dt) * 2f)) // test: dove si è nella casa
            Console.WriteLine($"  t={_time:F1} casa: pos={_room.X:F2},{_room.Y:F2} yaw={_roomYaw:F2} look={_roomLook:F2} specchio={h.Mirror}");
    }

    /// <summary>
    /// Dietro il personaggio rispetto allo sguardo, attorno a un punto poco davanti alla sua testa: alzando il mouse si
    /// guarda in su (il soffitto, le lampade), abbassandolo dall'alto. Mai dentro muri e mobili alti: se dietro c'Ã¨
    /// qualcosa la camera si avvicina; vicinissima, il personaggio si fa trasparente.
    /// </summary>
    private void HouseCamera(HouseInterior h)
    {
        var look = new Vector2(MathF.Sin(_roomLook), MathF.Cos(_roomLook));
        Vector2 at = _room;
        float headY = 0.58f;
        if (_roomSeat >= 0)
        {
            var s = h.Seats[_roomSeat].Pos;
            at = new Vector2(s.X, s.Z);
            headY = 0.5f;
        }
        const float arm = 2.1f, ahead = 0.3f;
        float tilt = _roomTilt;
        Vector2 pivot = at + look * ahead;
        float camY = Math.Clamp(headY + arm * MathF.Sin(tilt), 0.14f, HouseInterior.Height - 0.1f);
        Vector2 want = pivot - look * (arm * MathF.Cos(tilt));
        // Dal personaggio verso il punto voluto, finchÃ© la camera ci sta
        Vector2 span = want - at;
        float len = span.Length();
        Vector2 back = want;
        for (float t = 0.04f; t <= len; t += 0.03f)
        {
            float y = Noise.Lerp(headY, camY, t / len);
            if (!h.CameraFree(at + span * (t / len), y, at))
            {
                back = at + span * (MathF.Max(t - 0.06f, 0f) / len);
                break;
            }
        }
        // Con un muro alle spalle (appena entrati, la porta dietro) la camera non arretra: sale verso il soffitto e
        // guarda il personaggio dall'alto, così resta in vista
        float lack = MathF.Max(0f, len - Vector2.Distance(back, at));
        camY = Math.Clamp(camY + MathF.Min(lack * 0.45f, 0.32f), 0.14f, HouseInterior.Height - 0.1f);
        float targetY = headY + MathF.Max(0f, -tilt) * 1.2f - MathF.Min(lack * 0.12f, 0.1f);
        Vector3 eye = h.World(back.X, camY, back.Y), target = h.World(pivot.X, targetY, pivot.Y);
        float near = Vector3.Distance(new Vector3(back.X, camY, back.Y), new Vector3(at.X, headY, at.Y));
        _kidAlpha = MathF.Min(1f - 0.85f * Noise.Smooth(0.05f, 0.3f, -tilt), Noise.Smooth(0.25f, 0.6f, near));
        _camera.Fix(eye, target);
    }

    /// <summary>Le lampade di casa come luci della scena (al posto dei lampioni).</summary>
    private void HouseLamps()
    {
        if (_house is not { } h) return;
        _lampNear.Clear();
        foreach (var p in h.LightsAt(_room)) _lampNear.Add((0f, p));
    }

    /// <summary>Nel titolo, in casa: cosa si puÃ² fare.</summary>
    private string HouseStatus() =>
        "  |  in casa  |  " + (_roomSeat >= 0 ? "seduti: E o un passo per alzarsi"
            : NearHouseSeat() >= 0 ? "E per sederti"
            : _house?.AtExit(_room) == true ? "E per uscire"
            : "WASD o frecce per camminare, Shift per correre, mouse per guardarsi attorno; alla porta E per uscire");

    /// <summary>
    /// Il suggerimento in basso al centro (E per entrare, uscire, sedersi) e il velo nero del passaggio dentro/fuori.
    /// </summary>
    private void DrawHouseOverlay(Vector2D<int> fb)
    {
        string? hint = null;
        if (_fadeThen == null && _fade < 0.5f)
        {
            if (_house != null)
                hint = _roomSeat >= 0 ? null : NearHouseSeat() >= 0 ? "SIEDITI" : _house.AtExit(_room) ? "ESCI" : null;
            else if (NearbyHouseDoor() != null && NearbyAircraft() == null && !NearbyBaggage())
                hint = "ENTRA";
        }
        bool any = false;
        if (hint != null)
        {
            float k = PixelScale, size = 15f * k;
            float w = HudGeometry.TextWidth(hint, size);
            float key = 26f * k, pad = 10f * k, total = key + pad + w;
            var c = new Vector2(fb.X * 0.5f, fb.Y - 70f * k);
            var min = new Vector2(c.X - total * 0.5f - 12f * k, c.Y - 18f * k);
            var max = new Vector2(c.X + total * 0.5f + 12f * k, c.Y + 18f * k);
            _hud.Quad(min, new Vector2(max.X, min.Y), max, new Vector2(min.X, max.Y), Ink with { W = 0.6f });
            var kc = new Vector2(min.X + 12f * k + key * 0.5f, c.Y);
            _hud.Disc(kc, key * 0.5f, 20, new Vector4(0.98f, 0.82f, 0.3f, 1f));
            _hud.Text("E", kc - new Vector2(size * 0.36f, size * 0.5f), size, new Vector4(0.1f, 0.1f, 0.12f, 1f));
            _hud.Text(hint, new Vector2(kc.X + key * 0.5f + pad, c.Y - size * 0.5f), size, White);
            any = true;
        }
        if (_fade > 0.001f)
        {
            _hud.Quad(Vector2.Zero, new Vector2(fb.X, 0f), new Vector2(fb.X, fb.Y), new Vector2(0f, fb.Y), new Vector4(0f, 0f, 0f, _fade));
            any = true;
        }
        if (any) _hud.Flush(fb.X, fb.Y);
    }
}
