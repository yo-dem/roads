using System.Numerics;
using Roads.Rendering;

namespace Roads.World;

/// <summary>
/// I dettagli dell'aeroporto, perché non sia una distesa piatta: l'officina degli aerei, il deposito con container,
/// casse e gomme accatastate, il deposito del carburante con l'autocisterna, il trattorino coi carrelli bagagli, i coni,
/// le torri faro (illuminano di notte), le luci delle piste e della via di rullaggio, i numeri delle piste dipinti
/// (dalla loro direzione vera), l'erba tagliata a strisce, aiuole, alberi, bandiere, il radar, le auto nel parcheggio
/// e la scritta AEROPORTO sul terminal. Dentro gli hangar: banchi, armadi, scaffali, fusti, scala, un'elica di scorta.
/// </summary>
public sealed partial class Zone
{
    private static readonly Vector3 Rust = new(0.62f, 0.30f, 0.16f);
    private static readonly Vector3 CrateWood = new(0.62f, 0.46f, 0.28f);
    private static readonly Vector3 Cone = new(0.98f, 0.45f, 0.10f);
    private static readonly Vector3 ToolRed = new(0.75f, 0.12f, 0.10f);

    // Sette segmenti separati, sullo stesso piano: i tratti non condividono superfici sovrapposte.
    private static void AirportDigits(MeshBuilder mb, string text, Vector3 center, float size, Vector3 color)
    {
        ReadOnlySpan<byte> digits = [0x3f, 0x06, 0x5b, 0x4f, 0x66, 0x6d, 0x7d, 0x07, 0x7f, 0x6f];
        ReadOnlySpan<Vector4> segments =
        [
            new(0.14f, 0.88f, 0.51f, 1f), new(0.53f, 0.53f, 0.65f, 0.87f),
            new(0.53f, 0.13f, 0.65f, 0.47f), new(0.14f, 0f, 0.51f, 0.12f),
            new(0f, 0.13f, 0.12f, 0.47f), new(0f, 0.53f, 0.12f, 0.87f),
            new(0.14f, 0.44f, 0.51f, 0.56f),
        ];
        float left = -(0.78f * (text.Length - 1) + 0.65f) * 0.5f;
        foreach (char digit in text)
        {
            byte mask = digits[digit - '0'];
            for (int i = 0; i < segments.Length; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                var r = segments[i];
                Vector3 P(float x, float y) => center + new Vector3((left + x) * size, (y - 0.5f) * size, 0f);
                mb.AddQuad(P(r.X, r.Y), P(r.Z, r.Y), P(r.Z, r.W), P(r.X, r.W), color);
            }
            left += 0.78f;
        }
    }

    private void AirportDetails(MeshBuilder mb, MeshBuilder glow)
    {
        var rng = new Random((int)(_ap!.Center.X * 3f + _ap.Center.Y * 5f));
        var pal = Terrain.PaletteAt(_ap.Center.X, _ap.Center.Y);

        MowedGrass(mb, pal.Grass);
        RunwayNumbers(mb);
        AirfieldLights(mb, glow);
        AirWorkshop(mb, glow, new Vector2(-2f, -39f));
        StorageYard(mb, rng);
        FuelDepot(mb, new Vector2(58f, -30f));
        PlaceModel(mb, glow, new Vector2(52f, -12f), 0f, new Vector2(2.2f, 0.62f), 1.6f, VehicleModels.FuelTanker);
        // Il trattorino coi carrelli bagagli, in fila dietro (muso verso -X)
        PlaceModel(mb, glow, new Vector2(10f, -27f), MathF.PI, new Vector2(0.6f, 0.36f), 1f, VehicleModels.BaggageTug);
        for (int k = 0; k < 3; k++)
        {
            var cartRng = new Random(31 + k);
            PlaceModel(mb, glow, new Vector2(11.25f + k * 1.15f, -27f), MathF.PI, new Vector2(0.48f, 0.32f), 0.7f, (m, g) => VehicleModels.BaggageCart(m, cartRng));
        }
        ApronDressing(mb, glow);
        ApronCones(mb);
        Floodlights(mb, glow);
        Landscaping(mb, rng);
        Gardens(mb, glow, rng);
        Radar(mb, new Vector2(Airport.MaxX - 18f, 54f));
        TerminalSign(mb, glow);
        mb.Transform = glow.Transform = _apFrame;
    }

    /// <summary>
    /// Un modello (+Z il muso) messo in <paramref name="at"/> col muso verso <paramref name="angle"/> (da +X dell'aeroporto),
    /// Le ruote poggiano sulla superficie locale. Il modello può sbiadire se copre il personaggio.
    /// </summary>
    private void PlaceModel(MeshBuilder mb, MeshBuilder glow, Vector2 at, float angle, Vector2 half, float top, Action<MeshBuilder, MeshBuilder> draw)
    {
        AirBox(at, half, angle);
        if (!Mine(at)) return;
        mb.Transform = glow.Transform = Matrix4x4.CreateRotationY(MathF.PI / 2f - angle) * Matrix4x4.CreateTranslation(at.X, ServiceGround(at), at.Y) * _apFrame;
        mb.BeginObject();
        glow.BeginObject();
        draw(mb, glow);
        float r = half.Length();
        mb.EndObject();
        glow.EndObject(new Vector3(-r, 0f, -r), new Vector3(r, top, r));
        mb.Transform = glow.Transform = _apFrame;
    }

    // ------------------------------------------------------------------ piccoli oggetti riutilizzabili

    /// <summary>Gomme accatastate: <paramref name="count"/> gomme una sull'altra, nere col cerchio grigio. Ostacolo.</summary>
    private void TyreStack(MeshBuilder mb, Vector2 at, int count, float r = 0.42f, bool collide = true)
    {
        if (collide) AirBox(at, new Vector2(r, r), 0f);
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateTranslation(at.X, ServiceGround(at), at.Y) * _apFrame;
        mb.BeginObject();
        for (int k = 0; k < count; k++)
        {
            float y = k * r * 0.52f;
            mb.AddPrism(new Vector3(0, y, 0), r, r * 0.97f, r * 0.52f, 12, TyreBlack);
            if (k == count - 1)
                mb.AddPrism(new Vector3(0, y + r * 0.52f, 0), r * 0.5f, r * 0.5f, 0.005f, 10, new Vector3(0.35f, 0.35f, 0.38f));
        }
        mb.EndObject();
        mb.Transform = _apFrame;
    }

    /// <summary>Un fusto metallico (olio, carburante), del colore dato, col bordo e il tappo.</summary>
    private void Drum(MeshBuilder mb, Vector2 at, Vector3 color, bool collide = true)
    {
        if (collide) AirBox(at, new Vector2(0.3f, 0.3f), 0f);
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateTranslation(at.X, ServiceGround(at), at.Y) * _apFrame;
        mb.BeginObject();
        mb.AddPrism(Vector3.Zero, 0.28f, 0.28f, 0.85f, 10, color);
        foreach (float y in new[] { 0.28f, 0.58f })
            mb.AddPrism(new Vector3(0, y, 0), 0.29f, 0.29f, 0.03f, 10, color * 0.75f);
        mb.AddPrism(new Vector3(0.12f, 0.85f, 0), 0.05f, 0.05f, 0.03f, 6, Steel);
        mb.EndObject();
        mb.Transform = _apFrame;
    }

    /// <summary>Una cassa di legno con le assi più scure, ruotata un po'.</summary>
    private void Crate(MeshBuilder mb, Vector2 at, float size, float y, float turn, bool collide = true)
    {
        if (collide && y < 0.1f) AirBox(at, new Vector2(size * 0.5f, size * 0.5f), turn);
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateRotationY(-turn) * Matrix4x4.CreateTranslation(at.X, ServiceGround(at) + y, at.Y) * _apFrame;
        mb.BeginObject();
        mb.AddBox(new Vector3(0, size * 0.5f, 0), new Vector3(size, size, size), CrateWood);
        foreach (float s in new[] { -1f, 1f })
        {
            mb.AddBox(new Vector3(0, size * 0.5f, s * (size * 0.5f + 0.005f)), new Vector3(size, size * 0.14f, 0.02f), CrateWood * 0.7f);
            mb.AddBox(new Vector3(s * (size * 0.5f + 0.005f), size * 0.5f, 0), new Vector3(0.02f, size * 0.14f, size), CrateWood * 0.7f);
        }
        mb.EndObject();
        mb.Transform = _apFrame;
    }

    /// <summary>Un container da trasporto, a costole, del colore dato (anche uno sopra l'altro).</summary>
    private void Container(MeshBuilder mb, Vector2 at, float turn, Vector3 color, float y = 0f)
    {
        const float L = 6f, W = 2.4f, H = 2.6f;
        if (y < 0.1f) AirBox(at, new Vector2(L * 0.5f, W * 0.5f), turn);
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateRotationY(-turn) * Matrix4x4.CreateTranslation(at.X, ServiceGround(at) + y, at.Y) * _apFrame;
        mb.BeginObject();
        mb.AddBox(new Vector3(0, H * 0.5f, 0), new Vector3(L, H, W), color);
        for (float x = -L * 0.5f + 0.35f; x < L * 0.5f; x += 0.45f) // costole
            foreach (float s in new[] { -1f, 1f })
                mb.AddBox(new Vector3(x, H * 0.5f, s * (W * 0.5f + 0.02f)), new Vector3(0.12f, H - 0.2f, 0.04f), color * 0.82f);
        mb.AddBox(new Vector3(L * 0.5f + 0.02f, H * 0.5f, 0), new Vector3(0.04f, H - 0.15f, W - 0.15f), color * 0.7f); // porte
        mb.AddBox(new Vector3(L * 0.5f + 0.05f, H * 0.5f, 0), new Vector3(0.03f, H - 0.4f, 0.05f), Steel);
        mb.EndObject();
        mb.Transform = _apFrame;
    }

    /// <summary>Un cono stradale arancione con la fascia bianca.</summary>
    private void TrafficCone(MeshBuilder mb, Vector2 at)
    {
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateTranslation(at.X, ServiceGround(at), at.Y) * _apFrame;
        mb.AddBox(new Vector3(0, 0.02f, 0), new Vector3(0.36f, 0.04f, 0.36f), Cone * 0.8f);
        mb.AddPrism(new Vector3(0, 0.04f, 0), 0.14f, 0.02f, 0.5f, 8, Cone);
        mb.AddPrism(new Vector3(0, 0.22f, 0), 0.105f, 0.085f, 0.1f, 8, MarkWhite);
        mb.Transform = _apFrame;
    }

    /// <summary>Un alberello: tronco e chioma tonda (in vaso se <paramref name="pot"/>).</summary>
    private void SmallTree(MeshBuilder mb, Vector2 at, float size, Random rng, bool pot = false)
    {
        AirBox(at, new Vector2(pot ? 0.5f : 0.2f, pot ? 0.5f : 0.2f), 0f);
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateTranslation(at.X, ServiceGround(at), at.Y) * _apFrame;
        mb.BeginObject();
        float y0 = 0f;
        if (pot)
        {
            mb.AddPrism(Vector3.Zero, 0.5f, 0.55f, 0.5f, 8, new Vector3(0.62f, 0.60f, 0.56f));
            y0 = 0.5f;
        }
        mb.AddPrism(new Vector3(0, y0, 0), 0.08f * size, 0.06f * size, 1.2f * size, 6, new Vector3(0.40f, 0.28f, 0.18f));
        var leaf = new Vector3(0.22f, 0.50f, 0.20f) * (0.85f + rng.NextSingle() * 0.3f);
        mb.AddIcosphere(new Vector3(0, y0 + 1.5f * size, 0), new Vector3(0.75f, 0.68f, 0.75f) * size, 1, leaf, rng, 0.08f);
        mb.EndObject();
        mb.Transform = _apFrame;
    }

    // ------------------------------------------------------------------ a terra

    /// <summary>L'erba tra le piste tagliata a strisce: una più chiara ogni due, del colore del prato di quel posto.</summary>
    private void MowedGrass(MeshBuilder mb, Vector3 grass)
    {
        var light = Vector3.Min(grass * 1.13f, Vector3.One);
        for (float z = 13f; z < Airport.MaxZ - 2f; z += 8f)
            Flat(mb, new Vector2(0f, z + 2f), 0f, (Airport.MaxX - 3f) * 2f, 4f, GrassL, light);
    }

    /// <summary>
    /// I numeri delle piste, dipinti grandi dopo le soglie: la direzione magnetica in decine di gradi (nord = 36),
    /// diversa alle due testate (es. 09 e 27), leggibile da chi arriva.
    /// </summary>
    private void RunwayNumbers(MeshBuilder mb)
    {
        foreach (var (c, a, len, w) in Airport.Runways)
        {
            Vector2 u = new(MathF.Cos(a), MathF.Sin(a));
            foreach (float end in new[] { -1f, 1f })
            {
                Vector2 f = -u * end;                         // chi atterra da questa testata va verso il centro
                Vector2 at = c + u * end * (len * 0.5f - 12f);
                if (!Mine(at)) continue;
                // Direzione nel mondo e prua in gradi (nord = -Z del mondo, est = +X)
                Vector2 wf = Footprint.ToWorld(Vector2.Zero, _ap!.Yaw, f);
                float deg = (MathF.Atan2(wf.X, -wf.Y) * 180f / MathF.PI + 360f) % 360f;
                int num = (int)MathF.Round(deg / 10f) % 36;
                if (num == 0) num = 36;
                string text = num.ToString("00");
                float size = MathF.Min(3.2f, w * 0.5f);
                // Lettura per chi arriva: "su" del testo lungo f, "destra" a destra di f
                var right = new Vector3(-f.Y, 0f, f.X);
                var m = new Matrix4x4(right.X, 0f, right.Z, 0f, f.X, 0f, f.Y, 0f, 0f, 1f, 0f, 0f, at.X, 0f, at.Y, 1f);
                mb.Transform = m * _apFrame;
                AirportDigits(mb, text, new Vector3(0f, 0f, (a != 0f ? CrossL : RunwayL) + PaintL), size, MarkWhite);
            }
        }
        mb.Transform = _apFrame;
    }

    /// <summary>
    /// Luci di pista: bianche lungo i bordi, verdi all'inizio e rosse alla fine (accese di notte); blu lungo la via di
    /// rullaggio; davanti alle testate delle piste parallele una fila di luci d'avvicinamento su paletti.
    /// </summary>
    private void AirfieldLights(MeshBuilder mb, MeshBuilder glow)
    {
        var white = new Vector3(1f, 0.95f, 0.8f);
        void Light(Vector2 at, Vector3 color, float h = 0.18f)
        {
            if (!Mine(at)) return;
            mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(at.X, 0.03f, at.Y) * _apFrame;
            mb.AddPrism(Vector3.Zero, 0.05f, 0.04f, h, 6, Steel);
            glow.AddBox(new Vector3(0, h + 0.04f, 0), new Vector3(0.12f, 0.08f, 0.12f), color);
        }
        foreach (var (c, a, len, w) in Airport.Runways)
        {
            Vector2 u = new(MathF.Cos(a), MathF.Sin(a)), v = new(-u.Y, u.X);
            for (float s = -len * 0.5f + 2f; s <= len * 0.5f - 2f; s += 9f)
                foreach (float side in new[] { -1f, 1f })
                    Light(c + u * s + v * side * (w * 0.5f + 0.35f), white);
            for (int k = -2; k <= 2; k++)
            {
                Light(c - u * (len * 0.5f + 0.4f) + v * (k * w * 0.2f), new Vector3(0.2f, 1f, 0.3f));
                Light(c + u * (len * 0.5f + 0.4f) + v * (k * w * 0.2f), new Vector3(1f, 0.15f, 0.1f));
            }
        }
        for (float x = Airport.TaxiFrom; x <= Airport.TaxiTo; x += 8f)
            foreach (float side in new[] { -1f, 1f })
                if (!Airport.TaxiLinks.Any(l => MathF.Abs(l - x) < Airport.TaxiHalf + 1f) || side < 0f)
                    Light(new Vector2(x, Airport.TaxiZ + side * (Airport.TaxiHalf + 0.3f)), new Vector3(0.25f, 0.45f, 1f), 0.12f);
        // Luci d'avvicinamento oltre le testate delle due piste parallele (dentro la recinzione)
        for (int r = 0; r < 2; r++)
        {
            var (c, _, len, _) = Airport.Runways[r];
            foreach (float end in new[] { -1f, 1f })
                for (float d = 2.2f; c.X + end * (len * 0.5f + d) < Airport.MaxX - 1f && c.X + end * (len * 0.5f + d) > Airport.MinX + 1f; d += 2.4f)
                    Light(new Vector2(c.X + end * (len * 0.5f + d), c.Y), white, 0.7f);
        }
        mb.Transform = glow.Transform = _apFrame;
    }

    // ------------------------------------------------------------------ costruzioni e depositi

    /// <summary>
    /// L'officina degli aerei: capannone basso tra gli hangar e il terminal, aperto sul piazzale, con la scritta OFFICINA;
    /// dentro un motore sul cavalletto, il banco, il paranco; fuori gomme accatastate e fusti.
    /// </summary>
    private void AirWorkshop(MeshBuilder mb, MeshBuilder glow, Vector2 c)
    {
        const float W = 9.5f, D = 10f, H = 3.4f, T = 0.22f, Door = 6f;
        Vector2 h = new(W * 0.5f, D * 0.5f);
        AirBox(c + new Vector2(0f, -h.Y + T * 0.5f), new Vector2(h.X, T * 0.5f), 0f, H);
        foreach (float sx in new[] { -1f, 1f })
        {
            AirBox(c + new Vector2(sx * (h.X - T * 0.5f), 0f), new Vector2(T * 0.5f, h.Y), 0f, H);
            float pw = (W - Door) * 0.5f;
            AirBox(c + new Vector2(sx * (h.X - pw * 0.5f), h.Y - T * 0.5f), new Vector2(pw * 0.5f, T * 0.5f), 0f, H);
        }
        // Fuori, ai lati dell'apertura: gomme accatastate e fusti (anche se il centro è in un altro pezzo)
        TyreStack(mb, c + new Vector2(h.X + 1f, h.Y + 0.5f), 5);
        TyreStack(mb, c + new Vector2(h.X + 1.1f, h.Y - 0.6f), 3);
        TyreStack(mb, c + new Vector2(-h.X - 1f, h.Y + 0.3f), 4);
        Drum(mb, c + new Vector2(-h.X - 0.9f, h.Y - 0.9f), new Vector3(0.15f, 0.35f, 0.70f));
        Drum(mb, c + new Vector2(-h.X - 1.5f, h.Y - 1.4f), new Vector3(0.75f, 0.15f, 0.12f));
        if (!Mine(c)) return;
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.BeginObject();
        glow.BeginObject();
        var wall = new Vector3(0.80f, 0.78f, 0.70f);
        mb.AddBox(new Vector3(0, 0.03f, 0), new Vector3(W, 0.04f, D), ApronConcrete * 0.85f);
        mb.AddBox(new Vector3(0, H * 0.5f, -h.Y + T * 0.5f), new Vector3(W, H, T), wall);
        foreach (float sx in new[] { -1f, 1f })
        {
            mb.AddBox(new Vector3(sx * (h.X - T * 0.5f), H * 0.5f, 0), new Vector3(T, H, D), wall);
            float pw = (W - Door) * 0.5f;
            mb.AddBox(new Vector3(sx * (h.X - pw * 0.5f), H * 0.5f, h.Y - T * 0.5f), new Vector3(pw, H, T), wall);
        }
        mb.AddBox(new Vector3(0, H - 0.3f, h.Y - T * 0.5f), new Vector3(Door, 0.6f, T), wall);
        // Tetto a shed (falde a dente di sega)
        for (int k = 0; k < 3; k++)
        {
            float z0 = -h.Y + k * D / 3f, z1 = z0 + D / 3f;
            var a = new Vector3(-h.X - 0.1f, H, z0); var b = new Vector3(h.X + 0.1f, H, z0);
            var cc = new Vector3(h.X + 0.1f, H + 0.9f, z1); var d = new Vector3(-h.X - 0.1f, H + 0.9f, z1);
            mb.AddQuad(a, b, cc, d, GarageRoof);
            glow.AddBox(new Vector3(0, H + 0.45f, z1 - 0.02f), new Vector3(W - 0.4f, 0.8f, 0.03f), new Vector3(0.75f, 0.85f, 0.95f)); // lucernari
            mb.AddBox(new Vector3(0, H + 0.45f, z1), new Vector3(W + 0.2f, 0.9f, 0.05f), GarageRoof * 0.9f);
        }
        // Dentro: motore sul cavalletto, banco, armadio, paranco
        mb.AddBox(new Vector3(-1.5f, 0.45f, 0f), new Vector3(0.8f, 0.9f, 0.8f), ToolRed);        // cavalletto
        mb.AddBox(new Vector3(-1.5f, 1.15f, 0f), new Vector3(0.9f, 0.7f, 1.1f), new Vector3(0.3f, 0.3f, 0.33f)); // motore
        for (int k = 0; k < 4; k++)
            mb.AddPrism(new Vector3(-1.5f + (k - 1.5f) * 0.22f, 1.5f, 0f), 0.08f, 0.08f, 0.12f, 6, Steel);   // cilindri
        mb.AddBox(new Vector3(1.8f, 0.45f, -h.Y + 0.6f), new Vector3(3f, 0.9f, 0.8f), new Vector3(0.45f, 0.30f, 0.18f));
        mb.AddBox(new Vector3(-3.6f, 0.9f, -h.Y + 0.5f), new Vector3(1.2f, 1.8f, 0.6f), ToolRed);
        mb.AddBox(new Vector3(0, H - 0.4f, 0), new Vector3(0.12f, 0.12f, D - 1f), Steel);              // trave del paranco
        mb.AddBox(new Vector3(-1.5f, H - 1f, 0), new Vector3(0.04f, 1.1f, 0.04f), Steel);
        var room = mb.Transform;
        mb.Transform = Matrix4x4.CreateRotationY(-MathF.PI * 0.5f)
            * Matrix4x4.CreateTranslation(h.X - 0.24f, 0.05f, h.Y - 0.7f) * room;
        Extinguisher(mb, Vector3.Zero);
        mb.Transform = room;
        // La scritta sopra l'apertura
        mb.AddBox(new Vector3(0, H - 0.3f, h.Y + 0.02f), new Vector3(Door - 0.4f, 0.5f, 0.04f), GarageBand);
        float tw = HudGeometry.TextWidth("OFFICINA", 0.32f);
        Text3D(mb, "OFFICINA", new Vector3(-tw * 0.5f, H - 0.14f, h.Y + 0.05f), 0.32f, MarkWhite);
        glow.AddBox(new Vector3(0, H - 0.1f, 0), new Vector3(2f, 0.05f, 0.3f), new Vector3(0.95f, 0.97f, 1f));
        mb.EndObject(building: true);
        glow.EndObject(new Vector3(-h.X, 0f, -h.Y), new Vector3(h.X, H + 1f, h.Y), building: true);
        mb.Transform = glow.Transform = _apFrame;
    }

    /// <summary>
    /// Il deposito dietro gli hangar e lungo il lato ovest: container (anche impilati), casse, gomme accatastate,
    /// fusti, un'elica vecchia appoggiata, un rimorchio.
    /// </summary>
    private void StorageYard(MeshBuilder mb, Random rng)
    {
        var colors = new[] { new Vector3(0.70f, 0.20f, 0.14f), new Vector3(0.16f, 0.40f, 0.62f), new Vector3(0.20f, 0.48f, 0.30f), new Vector3(0.85f, 0.62f, 0.18f) };
        Container(mb, new Vector2(-64f, -54f), 0f, colors[0]);
        Container(mb, new Vector2(-64f, -54f), 0f, colors[1], 2.6f);
        Container(mb, new Vector2(-64f, -50.6f), 0f, colors[2]);
        Container(mb, new Vector2(-55f, -57f), 0.1f, colors[3]);
        Container(mb, new Vector2(-68f, -40f), MathF.PI / 2f, colors[1]);
        for (int k = 0; k < 6; k++)
        {
            var p = new Vector2(-46f + k * 1.3f, -56f + (k % 2) * 1.1f);
            Crate(mb, p, 1f, 0f, rng.NextSingle() * 0.3f);
            if (k % 3 == 0) Crate(mb, p, 0.8f, 1f, rng.NextSingle() * 0.5f, collide: false);
        }
        foreach (var (p, n) in new[] { (new Vector2(-36f, -55f), 6), (new Vector2(-35f, -56.2f), 4), (new Vector2(-33.8f, -55.2f), 5),
                                       (new Vector2(-43f, -33f), 4), (new Vector2(-25f, -33f), 5), (new Vector2(-25.2f, -34.3f), 3),
                                       (new Vector2(-68f, -30f), 6), (new Vector2(-68.5f, -28.6f), 4) })
            TyreStack(mb, p, n);
        foreach (var (p, col) in new[] { (new Vector2(-43f, -34.4f), new Vector3(0.15f, 0.35f, 0.70f)), (new Vector2(-42.4f, -35.1f), new Vector3(0.15f, 0.35f, 0.70f)),
                                         (new Vector2(-30f, -55f), new Vector3(0.75f, 0.15f, 0.12f)), (new Vector2(-29.3f, -55.6f), new Vector3(0.20f, 0.20f, 0.22f)),
                                         (new Vector2(-30.6f, -55.7f), new Vector3(0.80f, 0.70f, 0.15f)) })
            Drum(mb, p, col);
        // Un'elica vecchia appoggiata a un container e un rimorchio con le ruote
        var prop = new Vector2(-61f, -51f);
        if (Mine(prop))
        {
            mb.Transform = Matrix4x4.CreateRotationX(-0.25f) * Matrix4x4.CreateTranslation(prop.X, 1.1f, prop.Y) * _apFrame;
            mb.AddBox(Vector3.Zero, new Vector3(0.12f, 2.1f, 0.05f), new Vector3(0.18f, 0.18f, 0.2f));
            mb.AddPrism(new Vector3(0, -0.1f, 0), 0.12f, 0.12f, 0.2f, 8, Steel);
        }
        var trailer = new Vector2(-50f, -48f);
        AirBox(trailer, new Vector2(1.6f, 0.9f), 0f);
        if (Mine(trailer))
        {
            mb.Transform = Matrix4x4.CreateTranslation(trailer.X, 0f, trailer.Y) * _apFrame;
            mb.BeginObject();
            mb.AddBox(new Vector3(0, 0.55f, 0), new Vector3(3.2f, 0.12f, 1.6f), Steel);
            mb.AddBox(new Vector3(2f, 0.45f, 0), new Vector3(1f, 0.06f, 0.08f), Steel);
            mb.AddBox(new Vector3(1.42f, 0.24f, 0f), new Vector3(0.08f, 0.48f, 0.09f), Dark);
            mb.AddBox(new Vector3(0f, 0.28f, 0f), new Vector3(0.10f, 0.10f, 1.6f), Steel);
            mb.AddBox(new Vector3(0f, 0.39f, 0f), new Vector3(0.17f, 0.22f, 0.36f), Steel);
            foreach (float sz in new[] { -1f, 1f })
            {
                mb.Transform = Matrix4x4.CreateRotationX(MathF.PI / 2f) * Matrix4x4.CreateTranslation(trailer.X, 0.28f, trailer.Y + sz * 0.8f) * _apFrame;
                mb.AddPrism(new Vector3(0, -0.08f, 0), 0.28f, 0.28f, 0.16f, 10, TyreBlack, MathF.PI * 0.5f);
            }
            mb.Transform = Matrix4x4.CreateTranslation(trailer.X, 0.61f, trailer.Y) * _apFrame;
            mb.AddBox(new Vector3(-0.6f, 0.3f, 0), new Vector3(1.4f, 0.6f, 1.2f), CrateWood);
            mb.EndObject();
        }
        mb.Transform = _apFrame;
    }

    /// <summary>Il deposito del carburante: cisterna orizzontale sulle selle, la scala, la pompa col tubo, il recinto basso.</summary>
    private void FuelDepot(MeshBuilder mb, Vector2 c)
    {
        AirBox(c, new Vector2(5f, 2.2f), 0f, 4f);
        if (!Mine(c)) return;
        mb.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.BeginObject();
        mb.AddBox(new Vector3(0, 0.08f, 0), new Vector3(11f, 0.12f, 5f), ApronConcrete * 0.9f);    // platea
        foreach (float x in new[] { -3f, 0f, 3f })
            mb.AddBox(new Vector3(x, 0.55f, 0), new Vector3(0.4f, 0.9f, 2.6f), ApronConcrete * 0.8f); // selle
        mb.Transform = Matrix4x4.CreateRotationZ(MathF.PI / 2f) * Matrix4x4.CreateTranslation(c.X + 4.5f, 2.2f, c.Y) * _apFrame;
        mb.AddPrism(Vector3.Zero, 1.5f, 1.5f, 9f, 14, new Vector3(0.95f, 0.95f, 0.93f));          // cisterna lungo X
        mb.AddPrism(new Vector3(0, 4.3f, 0), 1.52f, 1.52f, 0.4f, 14, new Vector3(0.80f, 0.15f, 0.12f)); // fascia rossa
        mb.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.AddBox(new Vector3(0, 3.75f, 0), new Vector3(1f, 0.15f, 0.8f), Steel);                  // passerella
        for (int k = 0; k < 6; k++)
            mb.AddBox(new Vector3(-1f, 0.4f + k * 0.55f, 1.7f), new Vector3(0.5f, 0.05f, 0.12f), Steel); // scala
        // Pompa col tubo arrotolato, verso il piazzale
        mb.AddBox(new Vector3(-4.6f, 0.75f, 2.1f), new Vector3(0.7f, 1.3f, 0.5f), new Vector3(0.80f, 0.15f, 0.12f));
        mb.AddBox(new Vector3(-4.6f, 1.15f, 2.37f), new Vector3(0.4f, 0.3f, 0.02f), Glass);
        mb.AddPrism(new Vector3(-4.1f, 0.6f, 2.15f), 0.22f, 0.22f, 0.12f, 10, TyreBlack);
        // Recinto basso giallo e nero
        foreach (float x in new[] { -5.5f, 5.5f })
            mb.AddBox(new Vector3(x, 0.5f, 0), new Vector3(0.08f, 0.8f, 5f), MarkYellow);
        mb.AddBox(new Vector3(0, 0.5f, -2.5f), new Vector3(11f, 0.8f, 0.08f), MarkYellow);
        float tw = HudGeometry.TextWidth("CARBURANTE", 0.4f);
        mb.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y + 1.55f) * _apFrame;
        Text3D(mb, "CARBURANTE", new Vector3(-tw * 0.5f + 0.5f, 2.5f, 0f), 0.4f, new Vector3(0.80f, 0.15f, 0.12f));
        mb.EndObject(building: true);
        mb.Transform = _apFrame;
    }



    /// <summary>
    /// Il piazzale vissuto: per ogni posto degli aerei la piazzola segnata in giallo col numero, le zeppe sotto le ruote;
    /// le chiazze d'olio, una scala d'imbarco, un carrello attrezzi, un gruppo di avviamento, le sbarre gialle e nere
    /// sul bordo verso gli hangar.
    /// </summary>
    private void ApronDressing(MeshBuilder mb, MeshBuilder glow)
    {
        var rng = new Random(91);
        float[] stands = [-56f, -44f, -30f, -16f, -2f, 14f, 26f];
        for (int i = 0; i < stands.Length; i++)
        {
            var at = new Vector2(stands[i], -16f);
            // Piazzola: un riquadro giallo di linee sottili e il numero dipinto davanti
            foreach (float s in new[] { -1f, 1f })
            {
                Flat(mb, at + new Vector2(s * 4.5f, -0.5f), MathF.PI / 2f, 9f, 0.14f, ApronL + PaintL, MarkYellow);
                Flat(mb, at + new Vector2(0f, -0.5f + s * 4.5f), 0f, 9f, 0.14f, ApronL + PaintL, MarkYellow);
            }
            var num = at + new Vector2(0f, -6.2f);
            if (Mine(num))
            {
                // Il numero si legge guardando il piazzale dagli hangar (verso +Z)
                var m = new Matrix4x4(-1f, 0f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, num.X, ApronL + PaintL, num.Y, 1f);
                mb.Transform = m * _apFrame;
                string t = (stands.Length - i).ToString(); // (crescenti da sinistra guardando dagli hangar)
                AirportDigits(mb, t, Vector3.Zero, 1.4f, MarkYellow);
                mb.Transform = _apFrame;
            }
            // Una chiazza d'olio scura sotto il muso, se c'è (o c'era) un aereo
            if (rng.NextSingle() < 0.7f)
                Flat(mb, at + new Vector2((rng.NextSingle() - 0.5f) * 2f, 1.5f + rng.NextSingle()), rng.NextSingle() * 3f,
                     0.8f + rng.NextSingle() * 0.8f, 0.6f + rng.NextSingle() * 0.6f, ApronL + PaintL * 0.5f, new Vector3(0.36f, 0.36f, 0.36f));
        }
        // Scala d'imbarco su ruote accanto al bimotore, e il gruppo di avviamento col cavo
        PlaceModel(mb, glow, new Vector2(-24f, -14f), MathF.PI / 2f, new Vector2(0.8f, 0.35f), 1.6f, (m, g) => VehicleModels.BoardingStairs(m));
        PlaceModel(mb, glow, new Vector2(-8f, -21f), 0f, new Vector2(0.45f, 0.3f), 0.6f, VehicleModels.GroundPowerUnit);
        var cart = new Vector2(-38f, -22f);
        AirBox(cart, new Vector2(0.5f, 0.35f), 0f);
        if (Mine(cart))
        {
            mb.Transform = Matrix4x4.CreateTranslation(cart.X, ServiceGround(cart), cart.Y) * _apFrame;
            ToolCart(mb, Vector3.Zero);
        }
        // Sbarre gialle e nere a terra lungo il bordo del piazzale verso gli hangar (tra un hangar e l'altro)
        foreach (float x in new[] { -43f, -25f })
            for (int k = 0; k < 4; k++)
                Flat(mb, new Vector2(x + (k - 1.5f) * 0.9f, Airport.Apron.Min.Y + 1f), 0.6f, 0.6f, 1.6f, ApronL + PaintL, k % 2 == 0 ? MarkYellow : Dark);
        mb.Transform = _apFrame;
    }

    /// <summary>Coni e tacchi vicino agli aerei parcheggiati fuori: alle estremità delle ali.</summary>
    private void ApronCones(MeshBuilder mb)
    {
        foreach (var p in _ap!.Planes)
        {
            if (p.At.Y < Airport.Apron.Min.Y + 2f) continue; // (negli hangar no)
            float tip = p.Twin ? 3.9f : 3f;
            TrafficCone(mb, p.At + new Vector2(tip, -0.4f));
            TrafficCone(mb, p.At + new Vector2(-tip, -0.4f));
            TrafficCone(mb, p.At + new Vector2(0f, -3.6f));
        }
        for (int k = 0; k < 5; k++) TrafficCone(mb, new Vector2(30f + k * 0.8f, -30.5f)); // una fila al margine del piazzale
    }

    /// <summary>Le torri faro del piazzale: alte, con la batteria di fari che illumina di notte (come i lampioni).</summary>
    private void Floodlights(MeshBuilder mb, MeshBuilder glow)
    {
        const float H = 9f;
        foreach (var at in new[] { new Vector2(-62f, -30f), new Vector2(-43f, -31f), new Vector2(-25f, -31f), new Vector2(34f, -30f), new Vector2(34f, -6f) })
        {
            AirBox(at, new Vector2(0.25f, 0.25f), 0f);
            if (!Mine(at)) continue;
            mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(at.X, 0.03f, at.Y) * _apFrame;
            mb.AddPrism(Vector3.Zero, 0.2f, 0.12f, H, 8, Steel);
            mb.AddBox(new Vector3(0, H, 0), new Vector3(1.6f, 0.15f, 0.5f), Steel);
            for (int k = 0; k < 3; k++)
            {
                mb.AddBox(new Vector3((k - 1) * 0.5f, H + 0.3f, 0.15f), new Vector3(0.4f, 0.4f, 0.25f), Dark);
                glow.AddBox(new Vector3((k - 1) * 0.5f, H + 0.3f, 0.29f), new Vector3(0.32f, 0.32f, 0.03f), new Vector3(1f, 0.95f, 0.8f));
                glow.AddBox(new Vector3((k - 1) * 0.5f, H + 0.42f, 0.15f), new Vector3(0.34f, 0.2f, 0.2f), new Vector3(1f, 0.95f, 0.8f)); // (si vede accesa anche dall'alto)
            }
            // Di notte illumina come un lampione (la luce più in basso: copre il piazzale attorno)
            var w = _ap!.World(at);
            LampLights.Add(new Vector3(w.X, _ap.BaseY + H * 0.55f, w.Y));
        }
        mb.Transform = glow.Transform = _apFrame;
    }

    // ------------------------------------------------------------------ verde, auto e insegne

    /// <summary>Aiuole davanti al terminal, alberelli nel parcheggio e lungo la recinzione, panchine e bandiere.</summary>
    private void Landscaping(MeshBuilder mb, Random rng)
    {
        var (tc, th) = Airport.Terminal;
        var hedge = new Vector3(0.20f, 0.42f, 0.18f);
        // Aiuole con la siepe bassa e i fiori, ai lati dell'ingresso del terminal
        foreach (float sx in new[] { -1f, 1f })
        {
            var bed = tc + new Vector2(sx * 6f, -th.Y - 1.6f);
            AirBox(bed, new Vector2(3f, 0.6f), 0f);
            if (!Mine(bed)) continue;
            mb.Transform = Matrix4x4.CreateTranslation(bed.X, 0.03f, bed.Y) * _apFrame;
            mb.AddBox(new Vector3(0, 0.15f, 0), new Vector3(6.2f, 0.3f, 1.3f), new Vector3(0.62f, 0.60f, 0.56f));
            mb.AddBox(new Vector3(0, 0.45f, 0), new Vector3(5.8f, 0.4f, 1f), hedge);
            for (int k = 0; k < 9; k++)
                mb.AddBox(new Vector3(-2.6f + k * 0.65f, 0.7f, (rng.NextSingle() - 0.5f) * 0.6f), new Vector3(0.18f, 0.12f, 0.18f),
                          k % 3 == 0 ? new Vector3(0.95f, 0.3f, 0.35f) : k % 3 == 1 ? new Vector3(0.98f, 0.85f, 0.2f) : new Vector3(0.6f, 0.4f, 0.9f));
        }
        // Panchine sotto la pensilina
        foreach (float sx in new[] { -3.6f, 3.6f })
        {
            Bench(mb, tc + new Vector2(sx, -th.Y - 3.4f), MathF.PI); // (si guarda il parcheggio)
        }
        // Tre bandiere su pennoni, tra il terminal e la torre
        var flags = new[] { new Vector3(0.20f, 0.55f, 0.25f), MarkWhite, new Vector3(0.80f, 0.15f, 0.15f) };
        for (int k = 0; k < 3; k++)
        {
            var f = new Vector2(tc.X + th.X + 1.6f, tc.Y - th.Y - 1f - k * 1.3f);
            AirBox(f, new Vector2(0.1f, 0.1f), 0f);
            if (!Mine(f)) continue;
            mb.Transform = Matrix4x4.CreateTranslation(f.X, 0.03f, f.Y) * _apFrame;
            mb.AddPrism(Vector3.Zero, 0.05f, 0.035f, 5f, 6, MarkWhite);
            mb.Transform = Matrix4x4.CreateRotationZ(-0.05f) * Matrix4x4.CreateTranslation(f.X + 0.55f, 4.55f, f.Y) * _apFrame;
            mb.AddBox(Vector3.Zero, new Vector3(1.05f, 0.7f, 0.02f), flags[k]);
        }
        // Alberelli: nelle aiuole del parcheggio e lungo la recinzione davanti
        for (float x = Airport.Parking.Min.X + 4.5f; x < Airport.Parking.Max.X - 2f; x += 9f)
            SmallTree(mb, new Vector2(x, (Airport.Parking.Min.Y + Airport.Parking.Max.Y) * 0.5f), 1f, rng, pot: true);
        for (float x = Airport.MinX + 3f; x < Airport.MaxX - 3f; x += 7f)
        {
            if (x > Airport.Parking.Min.X - 3f && x < Airport.Parking.Max.X + 3f) continue;
            if (x > -74f && x < -40f) continue; // (lì c'è il deposito)
            SmallTree(mb, new Vector2(x, Airport.MinZ + 2.2f), 0.9f + rng.NextSingle() * 0.4f, rng);
        }
        mb.Transform = _apFrame;
    }


    /// <summary>Il radar: traliccio e antenna a parabola allungata, nell'erba in fondo alle piste.</summary>
    private void Radar(MeshBuilder mb, Vector2 c)
    {
        AirBox(c, new Vector2(1.2f, 1.2f), 0f);
        if (!Mine(c)) return;
        mb.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.BeginObject();
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
            {
                var keep = mb.Transform;
                mb.Transform = Matrix4x4.CreateRotationZ(-sx * 0.12f) * Matrix4x4.CreateRotationX(sz * 0.12f) * Matrix4x4.CreateTranslation(sx * 0.9f, 0f, sz * 0.9f) * keep;
                mb.AddBox(new Vector3(0, 3f, 0), new Vector3(0.12f, 6f, 0.12f), MarkWhite);
                mb.Transform = keep;
            }
        for (float y = 1f; y < 6f; y += 1.25f)
            mb.AddBox(new Vector3(0, y, 0), new Vector3(1.6f - y * 0.12f, 0.08f, 1.6f - y * 0.12f), new Vector3(0.80f, 0.15f, 0.12f));
        mb.AddBox(new Vector3(0, 6.1f, 0), new Vector3(0.8f, 0.3f, 0.8f), Steel);
        mb.Transform = Matrix4x4.CreateRotationX(-0.35f) * Matrix4x4.CreateTranslation(c.X, 6.8f, c.Y + 0.2f) * _apFrame;
        mb.AddBox(Vector3.Zero, new Vector3(3.6f, 1.1f, 0.12f), MarkWhite);
        mb.AddBox(new Vector3(0, 0, -0.2f), new Vector3(0.3f, 0.3f, 0.4f), Steel);
        mb.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.EndObject(building: true);
        mb.Transform = _apFrame;
    }

    /// <summary>La scritta AEROPORTO sul tetto del terminal, verso il parcheggio: lettere bianche accese di notte.</summary>
    private void TerminalSign(MeshBuilder mb, MeshBuilder glow)
    {
        var (c, h) = Airport.Terminal;
        if (!Mine(c)) return;
        const float Size = 1.1f;
        float tw = HudGeometry.TextWidth("AEROPORTO", Size);
        // Il retro della scritta, un telaio scuro sul tetto
        mb.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y - h.Y + 0.6f) * _apFrame;
        mb.AddBox(new Vector3(0, 4.05f, 0.1f), new Vector3(tw + 0.6f, 0.1f, 0.2f), Dark);
        mb.AddBox(new Vector3(0, 4.15f + Size * 0.5f, 0.1f), new Vector3(tw + 0.6f, Size + 0.4f, 0.06f), GarageBand); // pannello (dal piazzale si vede questo)
        foreach (float x in new[] { -tw * 0.35f, 0f, tw * 0.35f })
            mb.AddBox(new Vector3(x, 4.55f, 0.15f), new Vector3(0.08f, 1.1f, 0.08f), Dark);
        // Le lettere guardano il parcheggio (-Z): si scrivono girate di mezzo giro
        glow.Transform = Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(c.X, 0f, c.Y - h.Y + 0.6f) * _apFrame;
        Text3D(glow, "AEROPORTO", new Vector3(-tw * 0.5f, 4.15f + Size, 0f), Size, new Vector3(0.95f, 0.97f, 1f));
        mb.Transform = glow.Transform = _apFrame;
    }

    // ------------------------------------------------------------------ dentro gli hangar

    /// <summary>
    /// L'attrezzatura dentro un hangar (coordinate dell'hangar, apertura verso +Z): banco con la morsa e il pannello degli
    /// attrezzi sul fondo, armadio rosso, scaffale con le scatole, fusti, una scala, l'elica di scorta appesa, un carrello.
    /// </summary>
    private void HangarInterior(MeshBuilder mb, MeshBuilder glow, Vector2 h, int index, Vector3 accent)
    {
        var rng = new Random(107 + index);
        float back = -h.Y + 0.5f;
        var room = mb.Transform;
        mb.Transform = Matrix4x4.CreateTranslation(0f, HangarFloorL, 0f) * room;
        mb.BeginObject();
        // Banco sul fondo, con la morsa e il pannello degli attrezzi
        mb.AddBox(new Vector3(-2f, 0.48f, back + 0.2f), new Vector3(3.2f, 0.08f, 0.8f), new Vector3(0.50f, 0.36f, 0.22f));
        foreach (float x in new[] { -3.4f, -0.6f })
            foreach (float z in new[] { back - 0.1f, back + 0.5f })
                mb.AddBox(new Vector3(x, 0.24f, z), new Vector3(0.08f, 0.48f, 0.08f), Steel);
        mb.AddBox(new Vector3(-2f, 0.16f, back + 0.2f), new Vector3(2.9f, 0.045f, 0.60f), Steel);
        mb.AddBox(new Vector3(-2.8f, 0.62f, back + 0.3f), new Vector3(0.3f, 0.2f, 0.2f), new Vector3(0.2f, 0.35f, 0.65f));
        mb.EndObject();
        mb.AddBox(new Vector3(-2f, 1.5f, back - 0.18f), new Vector3(3f, 1.1f, 0.04f), new Vector3(0.62f, 0.55f, 0.42f));
        for (int k = 0; k < 8; k++)
            mb.AddBox(new Vector3(-3.2f + k * 0.34f, 1.5f + (k % 3 - 1) * 0.25f, back - 0.12f), new Vector3(0.05f, 0.3f, 0.04f), Steel * 0.9f); // (staccati dal pannello)
        // Armadio rosso degli attrezzi e carrello
        mb.BeginObject();
        mb.AddBox(new Vector3(0.6f, 0.75f, back + 0.25f), new Vector3(1f, 1.5f, 0.6f), ToolRed);
        for (int k = 0; k < 5; k++) mb.AddBox(new Vector3(0.6f, 0.25f + k * 0.27f, back + 0.56f), new Vector3(0.9f, 0.02f, 0.02f), Dark);
        mb.EndObject();
        ToolCart(mb, new Vector3(1.9f, 0f, back + 1.6f));
        // Scaffale con le scatole
        mb.BeginObject();
        mb.AddBox(new Vector3(h.X - 0.6f, 1.2f, -h.Y + 3f), new Vector3(0.6f, 2.4f, 0.06f), Steel);
        mb.AddBox(new Vector3(h.X - 0.6f, 1.2f, -h.Y + 0.9f), new Vector3(0.6f, 2.4f, 0.06f), Steel);
        for (int lvl = 0; lvl < 4; lvl++)
        {
            float y = 0.15f + lvl * 0.65f;
            mb.AddBox(new Vector3(h.X - 0.6f, y, -h.Y + 1.95f), new Vector3(0.62f, 0.04f, 2.1f), Steel);
            for (int b = 0; b < 3; b++)
                if (rng.NextSingle() < 0.8f)
                    mb.AddBox(new Vector3(h.X - 0.6f, y + 0.2f, -h.Y + 1.2f + b * 0.7f), new Vector3(0.5f, 0.34f, 0.5f),
                              CrateWood * (0.8f + rng.NextSingle() * 0.35f));
        }
        mb.EndObject();
        // Fusti e una scala appoggiata
        foreach (var (x, z) in new[] { (-h.X + 0.6f, back + 0.5f), (-h.X + 1.2f, back + 0.5f), (-h.X + 0.9f, back + 1.1f) })
        {
            mb.BeginObject();
            mb.AddPrism(new Vector3(x, 0f, z), 0.28f, 0.28f, 0.85f, 10, rng.NextSingle() < 0.5f ? new Vector3(0.15f, 0.35f, 0.70f) : ToolRed);
            mb.AddPrism(new Vector3(x, 0.3f, z), 0.29f, 0.29f, 0.03f, 10, Dark);
            mb.EndObject();
        }
        var keep = mb.Transform;
        mb.Transform = Matrix4x4.CreateRotationZ(0.21f) * Matrix4x4.CreateTranslation(-h.X + 0.85f, 0.024f, -1f) * keep;
        foreach (float sz in new[] { -0.25f, 0.25f })
        {
            mb.AddBox(new Vector3(0, 1.4f, sz), new Vector3(0.05f, 2.8f, 0.05f), MarkYellow);
            mb.AddBox(new Vector3(0, 0.005f, sz), new Vector3(0.09f, 0.045f, 0.075f), Dark);
        }
        for (int k = 0; k < 8; k++) mb.AddBox(new Vector3(0, 0.3f + k * 0.33f, 0), new Vector3(0.04f, 0.04f, 0.5f), MarkYellow);
        // L'elica di scorta appesa al muro di fondo
        mb.Transform = Matrix4x4.CreateRotationZ(0.4f) * Matrix4x4.CreateTranslation(3.2f, 2.4f, back - 0.15f) * keep;
        mb.AddBox(Vector3.Zero, new Vector3(0.14f, 2.2f, 0.05f), new Vector3(0.3f, 0.22f, 0.15f));
        mb.AddBox(new Vector3(0, 1f, 0.01f), new Vector3(0.15f, 0.2f, 0.05f), MarkYellow);
        mb.AddBox(new Vector3(0, -1f, 0.01f), new Vector3(0.15f, 0.2f, 0.05f), MarkYellow);
        mb.Transform = keep;
        foreach (float side in new[] { -1f, 1f })
        {
            float x = side * (h.X - 1.30f);
            mb.Transform = Matrix4x4.CreateRotationY(-side * MathF.PI * 0.5f)
                * Matrix4x4.CreateTranslation(side * (h.X - 0.27f), 0f, h.Y - 1.1f) * keep;
            Extinguisher(mb, Vector3.Zero);
            mb.Transform = Matrix4x4.CreateTranslation(x, 0f, 1.0f) * keep;
            HangarStation(mb, side < 0f ? index : (index + 1) % 3, accent);
        }
        mb.Transform = keep;
        foreach (float x in new[] { -3.7f, 3.7f })
        {
            PlaneModel.Strut(mb, new Vector3(x, 2.9f, -4.7f), new Vector3(x, 4.5f, -4.7f), 0.04f, Steel);
            mb.AddBox(new Vector3(x, 2.85f, -4.7f), new Vector3(1.6f, 0.10f, 0.28f), Steel);
            glow.AddBox(new Vector3(x, 2.78f, -4.7f), new Vector3(1.45f, 0.05f, 0.20f), LitWindow);
        }
        mb.Transform = room;
    }

    private static void ToolCart(MeshBuilder mb, Vector3 at)
    {
        mb.BeginObject();
        mb.AddBox(at + new Vector3(0f, 0.40f, 0f), new Vector3(0.82f, 0.52f, 0.50f), ToolRed);
        mb.AddBox(at + new Vector3(0f, 0.67f, 0f), new Vector3(0.88f, 0.045f, 0.55f), Dark);
        for (int k = 0; k < 3; k++)
            mb.AddBox(at + new Vector3(0f, 0.24f + k * 0.15f, 0.263f), new Vector3(0.48f, 0.027f, 0.028f), Steel);
        foreach (float x in new[] { -0.32f, 0.32f })
            foreach (float z in new[] { -0.18f, 0.18f })
            {
                PlaneModel.Wheel(mb, at + new Vector3(x, 0.065f, z), 0.065f, 0.045f);
                mb.AddBox(at + new Vector3(x, 0.122f, z), new Vector3(0.075f, 0.06f, 0.09f), Steel);
            }
        mb.EndObject();
    }

    // Il pannello indica l'estintore anche dall'ingresso; bombola, impugnatura e tubo sono distinti.
    private static void Extinguisher(MeshBuilder mb, Vector3 at)
    {
        mb.AddBox(at + new Vector3(0f, 0.51f, 0.025f), new Vector3(0.44f, 0.94f, 0.05f), ToolRed);
        mb.AddBox(at + new Vector3(0f, 0.80f, 0.06f), new Vector3(0.32f, 0.23f, 0.025f), MarkWhite);
        mb.AddBox(at + new Vector3(-0.04f, 0.79f, 0.077f), new Vector3(0.10f, 0.13f, 0.014f), ToolRed);
        PlaneModel.Strut(mb, at + new Vector3(-0.04f, 0.86f, 0.08f), at + new Vector3(0.075f, 0.88f, 0.08f), 0.025f, ToolRed);
        mb.AddPrism(at + new Vector3(0f, 0.06f, 0.16f), 0.095f, 0.095f, 0.40f, 12, ToolRed);
        mb.AddPrism(at + new Vector3(0f, 0.46f, 0.16f), 0.095f, 0.036f, 0.07f, 12, ToolRed);
        mb.AddBox(at + new Vector3(0f, 0.545f, 0.16f), new Vector3(0.15f, 0.032f, 0.06f), Dark);
        mb.AddBox(at + new Vector3(0f, 0.33f, 0.254f), new Vector3(0.12f, 0.10f, 0.012f), MarkWhite);
        PlaneModel.Strut(mb, at + new Vector3(0.06f, 0.52f, 0.17f), at + new Vector3(0.15f, 0.42f, 0.18f), 0.026f, Dark);
        PlaneModel.Strut(mb, at + new Vector3(0.15f, 0.42f, 0.18f), at + new Vector3(0.15f, 0.19f, 0.18f), 0.026f, Dark);
    }

    private static void HangarStation(MeshBuilder mb, int kind, Vector3 accent)
    {
        mb.BeginObject();
        mb.AddBox(new Vector3(0f, 0.045f, 0f), new Vector3(1.30f, 0.09f, 2.30f), Dark);
        if (kind == 0)
        {
            // Motore appoggiato a un cavalletto, con cilindri e flangia dell'elica.
            foreach (float z in new[] { -0.70f, 0.70f })
                mb.AddBox(new Vector3(0f, 0.28f, z), new Vector3(1.06f, 0.43f, 0.11f), accent);
            mb.AddBox(new Vector3(0f, 0.51f, 0f), new Vector3(0.94f, 0.14f, 1.50f), Steel);
            mb.AddBox(new Vector3(0f, 0.72f, 0f), new Vector3(0.75f, 0.34f, 1.16f), Dark);
            foreach (float x in new[] { -0.27f, 0.27f })
                for (int i = -1; i <= 1; i++)
                {
                    var p = new Vector3(x, 0.87f, i * 0.30f);
                    mb.AddPrism(p, 0.12f, 0.10f, 0.23f, 10, Steel);
                    for (int j = 1; j <= 3; j++)
                        mb.AddPrism(p + new Vector3(0f, j * 0.05f, 0f), 0.135f, 0.135f, 0.018f, 10, Steel * 0.76f);
                }
        }
        else if (kind == 1)
        {
            // Ricambi su pallet: traverse, assi, cinghie e etichette.
            foreach (float z in new[] { -0.83f, 0f, 0.83f })
                mb.AddBox(new Vector3(0f, 0.15f, z), new Vector3(1.18f, 0.12f, 0.14f), CrateWood * 0.7f);
            for (int i = -2; i <= 2; i++)
                mb.AddBox(new Vector3(i * 0.23f, 0.24f, 0f), new Vector3(0.21f, 0.08f, 2.10f), CrateWood);
            foreach (float z in new[] { -0.52f, 0.52f })
            {
                mb.AddBox(new Vector3(0f, 0.59f, z), new Vector3(0.96f, 0.62f, 0.88f), CrateWood);
                mb.AddBox(new Vector3(-0.487f, 0.68f, z), new Vector3(0.012f, 0.16f, 0.25f), MarkWhite);
                foreach (float dx in new[] { -0.31f, 0.31f })
                    mb.AddBox(new Vector3(dx, 0.91f, z), new Vector3(0.08f, 0.025f, 0.90f), Steel);
            }
        }
        else
        {
            // Carrello di servizio con due bombole sostenute dal telaio e bloccate da una traversa.
            mb.AddBox(new Vector3(0f, 0.19f, 0f), new Vector3(0.95f, 0.08f, 1.34f), Steel);
            foreach (float x in new[] { -0.47f, 0.47f })
            {
                PlaneModel.Wheel(mb, new Vector3(x, 0.21f, -0.42f), 0.12f, 0.08f);
                PlaneModel.Strut(mb, new Vector3(x, 0.22f, -0.54f), new Vector3(x, 1.0f, -0.54f), 0.07f, Steel);
                mb.AddBox(new Vector3(x, 0.14f, 0.48f), new Vector3(0.12f, 0.10f, 0.16f), Steel);
            }
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * 0.23f;
                mb.AddPrism(new Vector3(x, 0.23f, -0.20f), 0.16f, 0.16f, 0.70f, 12, side < 0f ? accent : Steel);
                mb.AddPrism(new Vector3(x, 0.93f, -0.20f), 0.16f, 0.05f, 0.11f, 12, Steel);
                mb.AddBox(new Vector3(x, 1.08f, -0.2f), new Vector3(0.12f, 0.065f, 0.07f), Dark);
            }
            mb.AddBox(new Vector3(0f, 0.59f, 0f), new Vector3(0.91f, 0.065f, 0.07f), Dark);
        }
        mb.EndObject();
    }
}
