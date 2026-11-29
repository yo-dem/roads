using System.Numerics;
using Roads.Rendering;
using Roads.World;
using Silk.NET.Input;
using Silk.NET.Maths;

namespace Roads;

/// <summary>
/// Dal meccanico. In auto, fermi davanti all'ingresso di un'officina, E fa entrare: l'auto sale sulla pedana girevole
/// in mezzo al capannone e la schermata diventa il gestionale del garage. La camera guarda dal fondo verso l'ingresso
/// aperto (fuori si vede la strada); la pedana si gira con A/D, le frecce o trascinando col mouse; a destra il pannello
/// con le voci (gomme, motore, carrozzeria) che si scelgono con su/giù o col mouse. E o Esc fanno uscire: l'auto torna
/// dov'era, davanti all'ingresso.
/// </summary>
public sealed partial class Game
{
    private GarageSite? _garage;   // l'officina in cui si è entrati (null fuori)
    private float _garageYaw;      // rotazione della pedana (rispetto al capannone)
    private bool _garageDrag;      // tasto sinistro premuto sulla scena: si gira la pedana
    private int _garageSection;    // voce scelta nel pannello
    private Vector3 _garageReturnPos;
    private float _garageReturnYaw;
    private Mesh? _turntable;

    private static readonly string[] GarageSections = ["GOMME", "MOTORE", "CARROZZERIA"];

    /// <summary>Dove sta la pedana nel capannone (locale: +Z verso l'ingresso).</summary>
    private const float TurntableZ = 0.15f, TurntableRadius = 1.75f;

    /// <summary>Un punto del capannone (locale, y sopra il pavimento) nel mondo.</summary>
    private Vector3 GarageLocal(GarageSite g, float x, float y, float z)
    {
        Vector2 p = Footprint.ToWorld(g.Center, g.Yaw, new Vector2(x, z));
        float floor = float.IsNaN(g.BaseY) ? _world.GroundHeight(new Vector3(g.Center.X, 0f, g.Center.Y)) + 0.1f : g.BaseY;
        return new Vector3(p.X, floor + y, p.Y);
    }

    private void EnterGarage(GarageSite garage)
    {
        _garage = garage;
        _garageReturnPos = _player.Position;
        _garageReturnYaw = _player.Yaw;
        _garageYaw = MathF.PI * 0.8f; // l'auto si presenta di tre quarti
        _garageSection = 0;
        _player.Handbrake = false;
        _player.EngineOn = false;
        PlaceOnTurntable();
        Console.WriteLine($"Dal meccanico: {garage.Name}");
    }

    private void LeaveGarage()
    {
        if (_garage == null) return;
        Console.WriteLine($"Usciti da {_garage.Name}");
        _garage = null;
        _garageDrag = false;
        _player.Place(_garageReturnPos, _garageReturnYaw); // di nuovo davanti all'ingresso, com'era
        _player.EngineOn = true;
    }

    private void PlaceOnTurntable()
    {
        if (_garage is not { } g) return;
        _player.Place(GarageLocal(g, 0f, 0.07f, TurntableZ), g.Yaw + _garageYaw);
    }

    /// <summary>Nel garage, a ogni fotogramma: A/D (o le frecce, o il controller) girano la pedana; l'auto ci sta sopra.</summary>
    private void UpdateGarage(float dt, float turn, float select)
    {
        _garageYaw -= turn * 1.6f * dt;
        PlaceOnTurntable();
    }

    /// <summary>Visuale fissa dal fondo del capannone verso l'ingresso: in primo piano l'auto sulla pedana, dietro la strada.</summary>
    private void GarageCamera(float dt)
    {
        if (_garage is not { } g) return;
        const float D = GarageSite.Depth;
        // (+X locale è a sinistra di chi guarda verso l'ingresso: la camera sta in alto contro il muro di fondo e
        // guarda un po' a destra dell'auto, così l'auto resta nella metà sinistra dello schermo e il pannello non la copre)
        Vector3 eye = GarageLocal(g, 0.5f, 2.15f, -D * 0.5f + 0.9f);
        Vector3 look = GarageLocal(g, -1.35f, 0.35f, TurntableZ + 2.8f);
        _camera.Fix(eye, look);
    }

    /// <summary>La plafoniera dell'officina (per le luci della scena): sopra la pedana.</summary>
    private Vector3 GarageLight() => _garage is { } g ? GarageLocal(g, 0f, GarageSite.Height - 0.4f, TurntableZ + 0.3f) : default;

    /// <summary>La pedana girevole: disco di lamiera con le scanalature (si vede girare) e il bordo giallo e nero.</summary>
    private void CollectTurntable(List<DrawItem> items)
    {
        if (_garage is not { } g) return;
        _turntable ??= BuildTurntable();
        var at = GarageLocal(g, 0f, 0f, TurntableZ);
        items.Add(new DrawItem(_turntable, Matrix4x4.CreateRotationY(g.Yaw + _garageYaw) * Matrix4x4.CreateTranslation(at), CastShadow: false));
    }

    private Mesh BuildTurntable()
    {
        var mb = new MeshBuilder();
        var steel = new Vector3(0.58f, 0.60f, 0.63f);
        mb.AddPrism(Vector3.Zero, TurntableRadius + 0.12f, TurntableRadius + 0.12f, 0.05f, 40, new Vector3(0.12f, 0.12f, 0.13f));
        for (int i = 0; i < 20; i++) // bordo a spicchi gialli e neri
        {
            float a = i * MathF.Tau / 20f;
            var p = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * (TurntableRadius + 0.02f);
            mb.Transform = Matrix4x4.CreateRotationY(-a) * Matrix4x4.CreateTranslation(p);
            mb.AddBox(new Vector3(0, 0.055f, 0), new Vector3(0.16f, 0.01f, 0.5f), i % 2 == 0 ? new Vector3(0.95f, 0.78f, 0.15f) : new Vector3(0.1f, 0.1f, 0.1f));
        }
        mb.Transform = Matrix4x4.Identity;
        mb.AddPrism(new Vector3(0, 0.05f, 0), TurntableRadius - 0.1f, TurntableRadius - 0.1f, 0.012f, 40, steel);
        for (int i = 0; i < 8; i++) // scanalature
        {
            mb.Transform = Matrix4x4.CreateRotationY(i * MathF.PI / 8f);
            mb.AddBox(new Vector3(0, 0.064f, 0), new Vector3((TurntableRadius - 0.15f) * 2f, 0.006f, 0.05f), steel * 0.7f);
        }
        mb.Transform = Matrix4x4.Identity;
        mb.AddPrism(new Vector3(0, 0.06f, 0), 0.35f, 0.35f, 0.012f, 20, steel * 0.8f);
        return mb.Build(_gl);
    }

    /// <summary>Nel garage: su/giù (W/S o frecce) scelgono la voce del pannello. Vero se il tasto è stato usato.</summary>
    private bool GarageKey(Key key)
    {
        switch (key)
        {
            case Key.Up or Key.W:
                _garageSection = (_garageSection + GarageSections.Length - 1) % GarageSections.Length;
                return true;
            case Key.Down or Key.S:
                _garageSection = (_garageSection + 1) % GarageSections.Length;
                return true;
        }
        return false;
    }

    /// <summary>Clic nel garage: sulle voci del pannello le sceglie (altrove comincia il trascinamento della pedana).</summary>
    private void GarageClick(Vector2 mouse)
    {
        float k = PixelScale;
        var px = mouse * k;
        var (min, max) = GaragePanel(_window.FramebufferSize);
        if (px.X < min.X || px.X > max.X || px.Y < min.Y || px.Y > max.Y) return;
        _garageDrag = false; // sul pannello non si gira la pedana
        for (int i = 0; i < GarageSections.Length; i++)
        {
            var (a, b) = SectionRow(min, max, i, k);
            if (px.Y >= a.Y && px.Y <= b.Y) _garageSection = i;
        }
    }

    // ------------------------------------------------------------------ il pannello

    private static readonly Vector4 PanelBg = new(0.07f, 0.09f, 0.13f, 0.86f);
    private static readonly Vector4 PanelLine = new(0.98f, 0.80f, 0.16f, 1f);
    private static readonly Vector4 TextDim = new(0.70f, 0.74f, 0.80f, 1f);

    /// <summary>Riquadro del pannello: la colonna a destra.</summary>
    private (Vector2 Min, Vector2 Max) GaragePanel(Vector2D<int> fb)
    {
        float k = PixelScale, m = 18f * k, w = MathF.Min(420f * k, fb.X * 0.36f);
        return (new Vector2(fb.X - m - w, m), new Vector2(fb.X - m, fb.Y - m));
    }

    /// <summary>La riga della voce <paramref name="i"/> nel pannello.</summary>
    private static (Vector2 A, Vector2 B) SectionRow(Vector2 min, Vector2 max, int i, float k)
    {
        float top = min.Y + 150f * k + i * 96f * k;
        return (new Vector2(min.X + 14f * k, top), new Vector2(max.X - 14f * k, top + 84f * k));
    }

    /// <summary>Il gestionale: nome dell'officina, stato dell'auto, le voci con quel che c'è adesso, e i comandi in fondo.</summary>
    private void DrawGarage(Vector2D<int> fb)
    {
        if (_garage is not { } g) return;
        float k = PixelScale;
        var (min, max) = GaragePanel(fb);
        void Box(Vector2 a, Vector2 b, Vector4 c) => _hud.Quad(a, new Vector2(b.X, a.Y), b, new Vector2(a.X, b.Y), c);
        void Frame(Vector2 a, Vector2 b, float t, Vector4 c)
        {
            _hud.Line(a, new Vector2(b.X, a.Y), t, c);
            _hud.Line(new Vector2(b.X, a.Y), b, t, c);
            _hud.Line(b, new Vector2(a.X, b.Y), t, c);
            _hud.Line(new Vector2(a.X, b.Y), a, t, c);
        }

        Box(min, max, PanelBg);
        Box(min, new Vector2(max.X, min.Y + 6f * k), PanelLine);
        float x = min.X + 22f * k;

        // Intestazione: officina e vita dell'auto
        _hud.Text("OFFICINA", new Vector2(x, min.Y + 24f * k), 14f * k, TextDim);
        _hud.Text(g.Name.Replace("Officina di ", "").ToUpperInvariant(), new Vector2(x, min.Y + 46f * k), 24f * k, White);
        int life = (int)MathF.Round(_player.Health * 100f);
        _hud.Text($"STATO DELL'AUTO {life}%", new Vector2(x, min.Y + 88f * k), 14f * k, TextDim);
        var barA = new Vector2(x, min.Y + 110f * k);
        var barB = new Vector2(max.X - 22f * k, min.Y + 124f * k);
        Box(barA, barB, new Vector4(0.86f, 0.14f, 0.12f, 1f));
        Box(barA, new Vector2(barA.X + (barB.X - barA.X) * _player.Health, barB.Y), new Vector4(0.30f, 0.85f, 0.35f, 1f));

        // Le voci, con quel che c'è adesso
        string engine = _player.NeedsService ? "DA RIPARARE" : _player.Wear > 0f ? "DANNEGGIATO" : _player.Health < 0.999f ? "QUALCHE AMMACCATURA" : "IN ORDINE";
        string tyres = _player.LostWheels > 0 ? $"STRADALI - MANCANO {_player.LostWheels}" : "STRADALI";
        string[] state = [tyres, engine, "COLORE ATTUALE"];
        for (int i = 0; i < GarageSections.Length; i++)
        {
            var (a, b) = SectionRow(min, max, i, k);
            bool on = i == _garageSection;
            Box(a, b, on ? new Vector4(0.16f, 0.20f, 0.28f, 0.95f) : new Vector4(0.11f, 0.13f, 0.18f, 0.9f));
            if (on) Frame(a, b, 2f * k, PanelLine);
            _hud.Text(GarageSections[i], a + new Vector2(16f, 16f) * k, 20f * k, on ? PanelLine : White);
            _hud.Text(state[i], a + new Vector2(16f, 50f) * k, 13f * k, TextDim);
            if (i == 2)
            {
                // Il colore della carrozzeria: un campione
                var p = _player.Paint;
                var sw = new Vector2(b.X - 56f * k, a.Y + 22f * k);
                Box(sw, sw + new Vector2(40f, 40f) * k, new Vector4(p, 1f));
                Frame(sw, sw + new Vector2(40f, 40f) * k, 1.5f * k, White);
            }
            if (on) _hud.Text(">", new Vector2(b.X - 28f * k, a.Y + 30f * k), 18f * k, PanelLine);
        }
        _hud.Text("GLI INTERVENTI ARRIVANO PRESTO", new Vector2(x, min.Y + 150f * k + 3 * 96f * k + 10f * k), 13f * k, TextDim);

        // Comandi in fondo
        float y = max.Y - 96f * k;
        _hud.Line(new Vector2(x, y - 14f * k), new Vector2(max.X - 22f * k, y - 14f * k), 1.5f * k, TextDim with { W = 0.4f });
        _hud.Text("A/D O MOUSE: GIRA LA PEDANA", new Vector2(x, y), 13f * k, TextDim);
        _hud.Text("W/S: SCEGLI LA VOCE", new Vector2(x, y + 24f * k), 13f * k, TextDim);
        _hud.Text("E O ESC: ESCI", new Vector2(x, y + 48f * k), 13f * k, TextDim);
        _hud.Flush(fb.X, fb.Y);
    }

    /// <summary>Nel titolo: dentro l'officina, o fermi davanti al suo ingresso.</summary>
    private string GarageHint()
    {
        if (_garage != null) return $"  |  {_garage.Name}";
        if (_onFoot || MathF.Abs(_player.Speed) > 0.6f) return "";
        return Garages.AtDoor(new Vector2(_player.Position.X, _player.Position.Z)) is { } g ? $"  |  {g.Name}: E per entrare" : "";
    }
}
