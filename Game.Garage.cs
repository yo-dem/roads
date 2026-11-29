using System.Numerics;
using Roads.Characters;
using Roads.Rendering;
using Roads.World;
using Silk.NET.Input;
using Silk.NET.Maths;

namespace Roads;

/// <summary>
/// Dal meccanico. In auto, fermi davanti all'ingresso di un'officina, E fa entrare: l'auto sale sulla pedana girevole
/// in mezzo al capannone e la schermata diventa il gestionale del garage. La camera guarda dal fondo verso l'ingresso
/// aperto (fuori si vede la strada); la pedana si gira con A/D o trascinando col mouse. A destra il pannello: si sceglie
/// la voce con W/S (gomme, motore, carrozzeria), l'opzione con le frecce destra/sinistra e la si applica con Invio
/// (o con un clic). Tutto gratis. E o Esc fanno uscire: l'auto torna dov'era, davanti all'ingresso.
/// </summary>
public sealed partial class Game
{
    private GarageSite? _garage;   // l'officina in cui si è entrati (null fuori)
    private float _garageYaw;      // rotazione della pedana (rispetto al capannone)
    private bool _garageDrag;      // tasto sinistro premuto sulla scena: si gira la pedana
    private int _garageSection;    // voce scelta nel pannello
    private int _garageOption;     // opzione scelta nella voce
    private string _garageMsg = ""; // l'ultimo intervento fatto (si vede per qualche secondo)
    private float _garageMsgAt = float.MinValue;
    private bool _garageArmed = true; // si entra di nuovo solo dopo esserne usciti (non appena ci si gira dentro)
    private Mesh? _turntable;

    private static readonly string[] GarageSections = ["GOMME", "MOTORE", "CARROZZERIA"];
    private const int TyreSection = 0, EngineSection = 1, PaintSection = 2;

    private static readonly (TyreType Type, string Name, string What)[] TyreChoices =
    [
        (TyreType.Stradali, "STRADALI", "EQUILIBRATE DAPPERTUTTO"),
        (TyreType.Sportive, "SPORTIVE", "VELOCI SULL'ASFALTO, NON FUORI"),
        (TyreType.Fuoristrada, "FUORISTRADA", "STERRATO E PRATO, LENTE IN CITTÀ"),
        (TyreType.Invernali, "INVERNALI", "TENGONO SULLA NEVE"),
    ];

    private static readonly (Vector3 Color, string Name)[] PaintChoices =
    [
        (new(0.92f, 0.26f, 0.22f), "ROSSO"), (new(0.95f, 0.55f, 0.15f), "ARANCIO"), (new(0.95f, 0.82f, 0.20f), "GIALLO"),
        (new(0.50f, 0.80f, 0.25f), "VERDE PRATO"), (new(0.15f, 0.45f, 0.25f), "VERDE BOSCO"), (new(0.30f, 0.65f, 0.95f), "AZZURRO"),
        (new(0.15f, 0.28f, 0.70f), "BLU"), (new(0.50f, 0.30f, 0.75f), "VIOLA"), (new(0.95f, 0.50f, 0.70f), "ROSA"),
        (new(0.93f, 0.93f, 0.92f), "BIANCO"), (new(0.50f, 0.52f, 0.55f), "GRIGIO"), (new(0.10f, 0.10f, 0.12f), "NERO"),
    ];

    private int OptionCount(int section) => section switch
    {
        TyreSection => TyreChoices.Length,
        EngineSection => 1,
        _ => PaintChoices.Length,
    };

    /// <summary>Dove sta la pedana nel capannone (locale: +Z verso l'ingresso).</summary>
    private const float TurntableZ = GarageSite.TurntableZ;

    /// <summary>Un punto del capannone (locale, y sopra il pavimento) nel mondo.</summary>
    private Vector3 GarageLocal(GarageSite g, float x, float y, float z)
    {
        Vector2 p = Footprint.ToWorld(g.Center, g.Yaw, new Vector2(x, z));
        float floor = float.IsNaN(g.BaseY) ? _world.GroundHeight(new Vector3(g.Center.X, 0f, g.Center.Y)) + 0.1f : g.BaseY;
        return new Vector3(p.X, floor + y, p.Y);
    }

    /// <summary>Si è entrati in auto nell'officina: l'auto si mette dritta in mezzo alla pedana, col muso verso la camera.</summary>
    private void EnterGarage(GarageSite garage)
    {
        _garage = garage;
        _garageArmed = false;
        _garageYaw = MathF.PI; // dritta, allineata al capannone, il muso verso il fondo (e la camera)
        _garageSection = TyreSection;
        _garageOption = CurrentOption(TyreSection);
        _garageMsg = "";
        _player.Handbrake = false;
        _player.EngineOn = false;
        PlaceOnTurntable();
        Console.WriteLine($"Dal meccanico: {garage.Name}");
    }

    /// <summary>Si esce: l'auto resta sulla pedana, dritta e girata verso l'ingresso, pronta a uscire guidando.</summary>
    private void LeaveGarage()
    {
        if (_garage == null) return;
        Console.WriteLine($"Usciti da {_garage.Name}");
        _garageYaw = 0f;
        PlaceOnTurntable();
        _garage = null;
        _garageDrag = false;
        _player.EngineOn = true;
    }

    /// <summary>
    /// In auto, entrando in un'officina (il centro dell'auto ben dentro il capannone) si apre la schermata del meccanico;
    /// per rientrare bisogna prima esserne usciti.
    /// </summary>
    private void CheckGarageEntry()
    {
        if (_garage != null || _onFoot) return;
        var at = new Vector2(_player.Position.X, _player.Position.Z);
        var inside = Garages.InsideOf(at);
        if (inside == null) { _garageArmed = true; return; }
        if (_garageArmed) EnterGarage(inside);
    }

    private void PlaceOnTurntable()
    {
        if (_garage is not { } g) return;
        _player.Place(GarageLocal(g, 0f, 0.035f, TurntableZ), g.Yaw + _garageYaw);
        _player.Straighten(); // dritta e in bolla, anche se le manca una ruota
    }

    /// <summary>Nel garage, a ogni fotogramma: A/D (o la levetta del controller) girano la pedana; l'auto ci sta sopra.</summary>
    private void UpdateGarage(float dt, float padTurn)
    {
        float turn = (_keyboard.IsKeyPressed(Key.D) ? 1f : 0f) - (_keyboard.IsKeyPressed(Key.A) ? 1f : 0f) + padTurn;
        if (_debug.Moves.Count > 0) // (test: --drive gira la pedana come A/D)
            foreach (var (move, until) in _debug.Moves)
                if (_time < until) { turn = move.X; break; }
        _garageYaw -= Math.Clamp(turn, -1f, 1f) * 1.6f * dt;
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

    /// <summary>La pedana che gira (nella schermata del garage), sopra quella ferma dell'officina.</summary>
    private void CollectTurntable(List<DrawItem> items)
    {
        if (_garage is not { } g) return;
        _turntable ??= BuildTurntable();
        var at = GarageLocal(g, 0f, 0.004f, TurntableZ); // appena sopra quella ferma: la copre e gira
        items.Add(new DrawItem(_turntable, Matrix4x4.CreateRotationY(g.Yaw + _garageYaw) * Matrix4x4.CreateTranslation(at), CastShadow: false));
    }

    private Mesh BuildTurntable()
    {
        var mb = new MeshBuilder();
        Zone.AddTurntable(mb, Vector3.Zero); // (la stessa della pedana ferma nell'officina)
        return mb.Build(_gl);
    }

    // ------------------------------------------------------------------ gli interventi

    /// <summary>L'opzione che corrisponde a com'è l'auto adesso (gomme montate, colore più vicino).</summary>
    private int CurrentOption(int section) => section switch
    {
        TyreSection => Math.Max(0, Array.FindIndex(TyreChoices, t => t.Type == _player.Tyres)),
        PaintSection => Enumerable.Range(0, PaintChoices.Length).MinBy(i => Vector3.DistanceSquared(PaintChoices[i].Color, _player.Paint)),
        _ => 0,
    };

    private void SelectSection(int section)
    {
        if (section == _garageSection) return;
        _garageSection = section;
        _garageOption = CurrentOption(section);
    }

    /// <summary>Fa l'intervento scelto (gratis): gomme nuove, riparazione, vernice.</summary>
    private void ApplyGarageOption()
    {
        switch (_garageSection)
        {
            case TyreSection:
                var tyre = TyreChoices[_garageOption];
                bool refit = _player.LostWheels > 0;
                _player.FitTyres(tyre.Type);
                Say(refit ? $"GOMME {tyre.Name} MONTATE, RUOTE A POSTO" : $"GOMME {tyre.Name} MONTATE");
                break;
            case EngineSection:
                if (_player.Health >= 0.999f && _player.LostWheels == 0) { Say("NIENTE DA RIPARARE"); break; }
                _player.Repair();
                Say("AUTO RIPARATA COME NUOVA");
                break;
            case PaintSection:
                var paint = PaintChoices[_garageOption];
                _player.Repaint(paint.Color);
                Say($"CARROZZERIA {paint.Name}");
                break;
        }
    }

    private void Say(string message)
    {
        _garageMsg = message;
        _garageMsgAt = _time;
        Console.WriteLine($"Meccanico: {message.ToLowerInvariant()}");
    }

    /// <summary>
    /// Nel garage: su/giù (W/S o frecce) scelgono la voce, destra/sinistra l'opzione, Invio o spazio la applicano.
    /// Vero se il tasto è stato usato.
    /// </summary>
    private bool GarageKey(Key key)
    {
        int n = OptionCount(_garageSection);
        switch (key)
        {
            case Key.Up or Key.W:
                SelectSection((_garageSection + GarageSections.Length - 1) % GarageSections.Length);
                return true;
            case Key.Down or Key.S:
                SelectSection((_garageSection + 1) % GarageSections.Length);
                return true;
            case Key.Left:
                _garageOption = (_garageOption + n - 1) % n;
                return true;
            case Key.Right:
                _garageOption = (_garageOption + 1) % n;
                return true;
            case Key.Enter or Key.KeypadEnter or Key.Space:
                ApplyGarageOption();
                return true;
        }
        return false;
    }

    /// <summary>Clic nel garage: su una voce la apre, su un'opzione la applica (altrove si gira la pedana trascinando).</summary>
    private void GarageClick(Vector2 mouse)
    {
        var px = mouse * PixelScale;
        var layout = GarageLayout(_window.FramebufferSize);
        if (px.X < layout.Min.X || px.X > layout.Max.X || px.Y < layout.Min.Y || px.Y > layout.Max.Y) return;
        _garageDrag = false; // sul pannello non si gira la pedana
        foreach (var (option, a, b) in layout.Options)
            if (Inside(px, a, b))
            {
                _garageOption = option;
                ApplyGarageOption();
                return;
            }
        foreach (var (section, a, b) in layout.Sections)
            if (Inside(px, a, b)) { SelectSection(section); return; }
    }

    private static bool Inside(Vector2 p, Vector2 a, Vector2 b) => p.X >= a.X && p.X <= b.X && p.Y >= a.Y && p.Y <= b.Y;

    // ------------------------------------------------------------------ il pannello

    private static readonly Vector4 PanelBg = new(0.07f, 0.09f, 0.13f, 0.86f);
    private static readonly Vector4 PanelLine = new(0.98f, 0.80f, 0.16f, 1f);
    private static readonly Vector4 TextDim = new(0.70f, 0.74f, 0.80f, 1f);
    private static readonly Vector4 RowBg = new(0.11f, 0.13f, 0.18f, 0.9f);
    private static readonly Vector4 RowOn = new(0.16f, 0.20f, 0.28f, 0.95f);

    /// <summary>
    /// Dove sta ogni cosa nel pannello (la colonna a destra): le voci (la scelta è aperta e mostra le sue opzioni, le
    /// altre sono una riga), e i riquadri delle opzioni. Serve sia al disegno che ai clic.
    /// </summary>
    private (Vector2 Min, Vector2 Max, List<(int Section, Vector2 A, Vector2 B)> Sections, List<(int Option, Vector2 A, Vector2 B)> Options)
        GarageLayout(Vector2D<int> fb)
    {
        float k = PixelScale, m = 18f * k, w = MathF.Min(420f * k, fb.X * 0.36f);
        var min = new Vector2(fb.X - m - w, m);
        var max = new Vector2(fb.X - m, fb.Y - m);
        var sections = new List<(int, Vector2, Vector2)>();
        var options = new List<(int, Vector2, Vector2)>();
        float x0 = min.X + 14f * k, x1 = max.X - 14f * k, y = min.Y + 136f * k;
        for (int s = 0; s < GarageSections.Length; s++)
        {
            float top = y;
            y += 60f * k; // titolo e stato
            if (s == _garageSection)
            {
                if (s == PaintSection)
                {
                    // Tavolozza: sei colori per riga
                    float cell = (x1 - x0 - 24f * k) / 6f;
                    for (int i = 0; i < PaintChoices.Length; i++)
                    {
                        var a = new Vector2(x0 + 12f * k + (i % 6) * cell, y + (i / 6) * cell);
                        options.Add((i, a + new Vector2(3f, 3f) * k, a + new Vector2(cell - 3f * k, cell - 3f * k)));
                    }
                    y += 2f * cell + 34f * k; // (sotto: la nota sui graffi)
                }
                else
                {
                    for (int i = 0; i < OptionCount(s); i++)
                    {
                        options.Add((i, new Vector2(x0 + 12f * k, y), new Vector2(x1 - 12f * k, y + 48f * k)));
                        y += 53f * k;
                    }
                    y += 6f * k;
                }
            }
            sections.Add((s, new Vector2(x0, top), new Vector2(x1, y)));
            y += 9f * k;
        }
        return (min, max, sections, options);
    }

    /// <summary>Il gestionale: officina e stato dell'auto, le voci (quella scelta aperta con le opzioni), i comandi.</summary>
    private void DrawGarage(Vector2D<int> fb)
    {
        if (_garage is not { } g) return;
        float k = PixelScale;
        var (min, max, sections, options) = GarageLayout(fb);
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
        _hud.Text("OFFICINA", new Vector2(x, min.Y + 22f * k), 13f * k, TextDim);
        _hud.Text(g.Name.Replace("Officina di ", "").ToUpperInvariant(), new Vector2(x, min.Y + 42f * k), 22f * k, White);
        int life = (int)MathF.Round(_player.Health * 100f);
        _hud.Text($"STATO DELL'AUTO {life}%", new Vector2(x, min.Y + 80f * k), 13f * k, TextDim);
        var barA = new Vector2(x, min.Y + 101f * k);
        var barB = new Vector2(max.X - 22f * k, min.Y + 115f * k);
        Box(barA, barB, new Vector4(0.86f, 0.14f, 0.12f, 1f));
        Box(barA, new Vector2(barA.X + (barB.X - barA.X) * _player.Health, barB.Y), new Vector4(0.30f, 0.85f, 0.35f, 1f));

        // Le voci, con quel che c'è adesso
        string tyreName = TyreChoices[CurrentOption(TyreSection)].Name;
        string tyres = _player.LostWheels > 0 ? $"{tyreName} - MANCANO {_player.LostWheels} RUOTE" : tyreName;
        string engine = _player.NeedsService ? "DA RIPARARE" : _player.Wear > 0f ? "DANNEGGIATO"
            : _player.Health < 0.999f ? "QUALCHE AMMACCATURA" : "IN ORDINE";
        string paintName = PaintChoices[CurrentOption(PaintSection)].Name
            + (_player.Marks > 0 ? $", {_player.Marks} {(_player.Marks == 1 ? "SEGNO" : "SEGNI")}" : "");
        string[] state = [tyres, engine, paintName];
        foreach (var (s, a, b) in sections)
        {
            bool on = s == _garageSection;
            Box(a, b, on ? RowOn : RowBg);
            if (on) Frame(a, b, 2f * k, PanelLine);
            _hud.Text(GarageSections[s], a + new Vector2(14f, 11f) * k, 18f * k, on ? PanelLine : White);
            _hud.Text(state[s], a + new Vector2(14f, 38f) * k, 12f * k, TextDim);
            if (s == PaintSection)
            {
                var sw = new Vector2(b.X - 46f * k, a.Y + 12f * k);
                Box(sw, sw + new Vector2(32f, 32f) * k, new Vector4(_player.Paint, 1f));
                Frame(sw, sw + new Vector2(32f, 32f) * k, 1.5f * k, White);
            }
        }

        // Le opzioni della voce aperta: quella scelta col bordo giallo, quella in uso col segno a sinistra
        int current = CurrentOption(_garageSection);
        foreach (var (i, a, b) in options)
        {
            bool chosen = i == _garageOption;
            if (_garageSection == PaintSection)
            {
                Box(a, b, new Vector4(PaintChoices[i].Color, 1f));
                Frame(a, b, chosen ? 3f * k : 1f * k, chosen ? PanelLine : White with { W = 0.5f });
                if (i == current) _hud.Disc((a + b) * 0.5f, 4f * k, 10, i == 9 ? Ink : White); // (sul bianco, scuro)
                if (i == PaintChoices.Length - 1)
                    _hud.Text("LA VERNICE NUOVA TOGLIE GRAFFI E BOZZE", new Vector2(min.X + 26f * k, b.Y + 10f * k), 11f * k, TextDim);
                continue;
            }
            Box(a, b, chosen ? new Vector4(0.22f, 0.27f, 0.36f, 1f) : new Vector4(0.13f, 0.16f, 0.22f, 1f));
            if (chosen) Frame(a, b, 2f * k, PanelLine);
            string name, what;
            if (_garageSection == TyreSection) (name, what) = (TyreChoices[i].Name, TyreChoices[i].What);
            else
            {
                name = "RIPARAZIONE COMPLETA";
                what = _player.Health >= 0.999f && _player.LostWheels == 0 ? "NIENTE DA RIPARARE"
                    : _player.LostWheels > 0 ? $"VITA {life}% > 100%, RUOTE RIMONTATE" : $"VITA {life}% > 100%";
            }
            bool inUse = _garageSection == TyreSection && i == current;
            if (inUse) Box(a, new Vector2(a.X + 5f * k, b.Y), PanelLine);
            _hud.Text(name + (inUse ? " (MONTATE)" : ""), a + new Vector2(14f, 8f) * k, 15f * k, chosen ? White : TextDim);
            _hud.Text(what, a + new Vector2(14f, 30f) * k, 11f * k, TextDim);
        }

        // L'ultimo intervento fatto, per qualche secondo: un cartellino giallo in alto, sopra la scena (a sinistra del pannello)
        if (_garageMsg.Length > 0 && _time - _garageMsgAt < 3.5f)
        {
            float fade = 1f - Noise.Smooth(2.8f, 3.5f, _time - _garageMsgAt);
            float size = 16f * k, tw = Hud.TextWidth(_garageMsg, size);
            float cx = (min.X - 18f * k) * 0.5f;
            var a = new Vector2(cx - tw * 0.5f - 18f * k, 22f * k);
            var b = new Vector2(cx + tw * 0.5f + 18f * k, 22f * k + size + 22f * k);
            Box(a, b, PanelLine with { W = 0.95f * fade });
            _hud.Text(_garageMsg, new Vector2(cx - tw * 0.5f, a.Y + 11f * k), size, Ink with { W = fade });
        }

        // Comandi in fondo
        float y = max.Y - 98f * k;
        _hud.Line(new Vector2(x, y - 12f * k), new Vector2(max.X - 22f * k, y - 12f * k), 1.5f * k, TextDim with { W = 0.4f });
        _hud.Text("W/S VOCE  < > SCELTA  INVIO APPLICA", new Vector2(x, y), 12f * k, TextDim);
        _hud.Text("A/D O MOUSE: GIRA LA PEDANA", new Vector2(x, y + 24f * k), 12f * k, TextDim);
        _hud.Text("E O ESC: ESCI", new Vector2(x, y + 48f * k), 12f * k, TextDim);
        _hud.Flush(fb.X, fb.Y);
    }

    /// <summary>
    /// Le auto nel parcheggio dell'aeroporto: auto vere, come quelle del traffico (stesse carrozzerie e colori), ferme e
    /// spente negli stalli. Ci si sale come nelle proprie auto lasciate in giro (E accanto alla portiera).
    /// </summary>
    private void SpawnAirportCars()
    {
        if (Airport.Current is not { } ap) return;
        var styles = new[] { BodyStyle.Hatch, BodyStyle.Hatch, BodyStyle.Wagon, BodyStyle.Sport };
        int i = 0;
        foreach (var (pos, yaw) in ap.ParkedCars())
        {
            int h = (int)(Noise.Hash01((int)pos.X, (int)pos.Z, 7) * 1000f);
            var car = new Car(_gl, pos, yaw, Traffic.Paints[h % Traffic.Paints.Length], styles[(h / 7 + i++) % styles.Length]) { EngineOn = false };
            _parked.Add(car);
            _lotCars.Add(car);
        }
    }

    /// <summary>Nel titolo: dentro l'officina, o fermi davanti al suo ingresso.</summary>
    private string GarageHint()
    {
        if (_garage != null) return $"  |  {_garage.Name}";
        if (_onFoot) return "";
        return Garages.AtDoor(new Vector2(_player.Position.X, _player.Position.Z)) is { } g ? $"  |  {g.Name}: entra con l'auto" : "";
    }
}
