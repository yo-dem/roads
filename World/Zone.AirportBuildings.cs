using System.Numerics;
using Roads.Rendering;

namespace Roads.World;

/// <summary>
/// Gli edifici dell'aeroporto in cui si entra a piedi: il terminal (due porte, dentro la sala con check-in, tabellone,
/// sedili, bar e piante) e la caserma dei vigili del fuoco (portoni aperti, l'autopompa, gli armadietti). Muri come
/// ostacoli (registrati come edificio: la camera non li attraversa), porte libere, dentro luci e arredi.
/// </summary>
public sealed partial class Zone
{
    private static readonly Vector3 TerminalWall = new(0.92f, 0.91f, 0.87f);
    private static readonly Vector3 FloorTileA = new(0.86f, 0.85f, 0.82f), FloorTileB = new(0.74f, 0.74f, 0.72f);
    private static readonly Vector3 SeatBlue = new(0.18f, 0.36f, 0.66f);
    private static readonly Vector3 FireRed = new(0.80f, 0.10f, 0.08f);

    /// <summary>
    /// Un muro dritto da <paramref name="a"/> a <paramref name="b"/> (locale dell'aeroporto), alto <paramref name="h"/>,
    /// coi tratti vuoti (porte) in <paramref name="gaps"/> (distanze lungo il muro: inizio e fine). Con <paramref name="windows"/>
    /// tra 0,9 e 2,6 di quota corre una vetrata coi montanti. Ostacolo ed edificio, tratto per tratto.
    /// </summary>
    private void Wall(MeshBuilder mb, Vector2 a, Vector2 b, float h, Vector3 color, (float From, float To)[] gaps, bool windows = false,
                      float doorTop = 2.5f)
    {
        const float T = 0.22f;
        float len = Vector2.Distance(a, b);
        Vector2 u = (b - a) / len;
        float ang = MathF.Atan2(u.Y, u.X);
        var pieces = new List<(float, float)>();
        float t = 0f;
        foreach (var (g0, g1) in gaps.OrderBy(g => g.From))
        {
            if (g0 > t) pieces.Add((t, g0));
            t = g1;
        }
        if (t < len) pieces.Add((t, len));
        foreach (var (p0, p1) in pieces)
            AirBox(a + u * ((p0 + p1) * 0.5f), new Vector2((p1 - p0) * 0.5f, T * 0.5f), ang, h);
        Vector2 mid = (a + b) * 0.5f;
        if (!Mine(mid)) return;
        var frame = Matrix4x4.CreateRotationY(-ang) * Matrix4x4.CreateTranslation(a.X, 0f, a.Y) * _apFrame;
        mb.Transform = frame;
        foreach (var (p0, p1) in pieces)
        {
            // Ogni tratto è un pezzo d'edificio: se la camera ci finisce dentro (a piedi, girandosi contro il muro) sbiadisce
            mb.BeginObject();
            float l = p1 - p0, cx = (p0 + p1) * 0.5f;
            if (!windows)
            {
                mb.AddBox(new Vector3(cx, h * 0.5f, 0), new Vector3(l, h, T), color);
                mb.EndObject(building: true);
                continue;
            }
            mb.AddBox(new Vector3(cx, 0.45f, 0), new Vector3(l, 0.9f, T), color);              // zoccolo
            mb.AddBox(new Vector3(cx, (2.6f + h) * 0.5f, 0), new Vector3(l, h - 2.6f, T), color); // fascia alta
            mb.AddBox(new Vector3(cx, 1.75f, 0), new Vector3(l, 1.7f, T * 0.3f), Glass);       // vetro
            for (float x = p0 + 0.05f; x <= p1; x += 1.6f)                                       // montanti
                mb.AddBox(new Vector3(MathF.Min(x, p1 - 0.05f), 1.75f, 0), new Vector3(0.08f, 1.7f, T * 0.9f), Dark);
            mb.EndObject(building: true);
        }
        // Sopra le porte: l'architrave
        foreach (var (g0, g1) in gaps)
        {
            mb.BeginObject();
            mb.AddBox(new Vector3((g0 + g1) * 0.5f, (doorTop + h) * 0.5f, 0), new Vector3(g1 - g0, h - doorTop, T), color);
            mb.EndObject(building: true);
        }
        mb.Transform = _apFrame;
    }

    /// <summary>Un vaso con una pianta da interni (o da esterni): foglie a ciuffo su un vaso tondo.</summary>
    private void PottedPlant(MeshBuilder mb, Vector2 at, float size, Random rng)
    {
        AirBox(at, new Vector2(0.3f * size, 0.3f * size), 0f);
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateTranslation(at.X, 0.05f, at.Y) * _apFrame;
        mb.AddPrism(Vector3.Zero, 0.24f * size, 0.3f * size, 0.45f * size, 8, new Vector3(0.82f, 0.80f, 0.76f));
        var leaf = new Vector3(0.18f, 0.48f, 0.22f) * (0.85f + rng.NextSingle() * 0.3f);
        for (int k = 0; k < 5; k++)
        {
            float a = k * MathF.Tau / 5f + rng.NextSingle();
            mb.AddIcosphere(new Vector3(MathF.Cos(a) * 0.15f * size, (0.65f + rng.NextSingle() * 0.4f) * size, MathF.Sin(a) * 0.15f * size),
                            new Vector3(0.22f, 0.3f, 0.22f) * size, 0, leaf, rng, 0.05f);
        }
        mb.Transform = _apFrame;
    }

    // ------------------------------------------------------------------ il terminal

    /// <summary>
    /// Il terminal, visitabile: porta verso il parcheggio e porta verso il piazzale, vetrate a nastro, tetto piano con la
    /// fascia blu e la pensilina. Dentro: pavimento a scacchi, i banchi del check-in coi monitor e il nastro, il
    /// tabellone delle PARTENZE, file di sedili blu, il bar col bancone e gli sgabelli, piante, cestini, plafoniere.
    /// </summary>
    private void AirTerminal(MeshBuilder mb, MeshBuilder glow)
    {
        var (c, h) = Airport.Terminal;
        const float H = 3.6f;
        var rng = new Random(23);
        float x0 = c.X - h.X, x1 = c.X + h.X, z0 = c.Y - h.Y, z1 = c.Y + h.Y;
        // Muri: davanti (parcheggio, -Z) la porta al centro; dietro (piazzale, +Z) la porta a sinistra
        Wall(mb, new Vector2(x0, z0), new Vector2(x1, z0), H, TerminalWall, [(h.X - 1.3f, h.X + 1.3f)], windows: true);
        Wall(mb, new Vector2(x0, z1), new Vector2(x1, z1), H, TerminalWall, [(4.2f, 6.8f)], windows: true);
        Wall(mb, new Vector2(x0, z0), new Vector2(x0, z1), H, TerminalWall, []);
        Wall(mb, new Vector2(x1, z0), new Vector2(x1, z1), H, TerminalWall, []);
        // --- Dentro, a misura del personaggio (le sedute sono vere: ci si siede). Coordinate del terminal: x lungo, z verso
        // il piazzale (porta dal parcheggio al centro di -Z, porta verso il piazzale a x -5,8..-3,2 di +Z)
        float[] desks = [-1.2f, 1.4f, 4.0f];
        foreach (float x in desks) AirBox(c + new Vector2(x, h.Y - 0.9f), new Vector2(0.6f, 0.22f), 0f, 0.6f);      // check-in
        foreach (var (rx, rz) in new[] { (-7.3f, -0.4f), (-4.1f, -0.4f), (-7.3f, 2.0f), (-4.1f, 2.0f) })
            AirBox(c + new Vector2(rx, rz), new Vector2(1.45f, 0.28f), 0f, 0.5f);                                   // file di sedili
        AirBox(c + new Vector2(8.3f, -0.5f), new Vector2(0.2f, 2.1f), 0f, 0.6f);                                     // bancone del bar
        foreach (var (tx, tz) in new[] { (5.4f, -2.7f), (5.4f, -0.9f), (5.4f, 0.9f) })
            AirBox(c + new Vector2(tx, tz), new Vector2(0.25f, 0.25f), 0f, 0.4f);                                    // tavolini
        PottedPlant(mb, new Vector2(x0 + 0.5f, z0 + 0.5f), 1.4f, rng);
        PottedPlant(mb, new Vector2(c.X - 1.9f, z0 + 0.5f), 1.2f, rng);
        PottedPlant(mb, new Vector2(c.X + 1.9f, z0 + 0.5f), 1.2f, rng);
        PottedPlant(mb, new Vector2(x1 - 0.5f, z1 - 0.5f), 1.4f, rng);
        PottedPlant(mb, new Vector2(c.X - 2.6f, c.Y + 0.8f), 1.3f, rng);
        PottedPlant(mb, new Vector2(x0 + 0.5f, z1 - 0.5f), 1.3f, rng);
        if (!Mine(c)) return;
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.BeginObject();
        glow.BeginObject();
        // Pavimento a scacchi e tetto
        for (float x = -h.X; x < h.X - 0.01f; x += 1.25f)
            for (float z = -h.Y; z < h.Y - 0.01f; z += 1.25f)
            {
                float w = MathF.Min(1.25f, h.X - x), d = MathF.Min(1.25f, h.Y - z);
                bool odd = ((int)MathF.Round((x + h.X) / 1.25f) + (int)MathF.Round((z + h.Y) / 1.25f)) % 2 == 0;
                UpTriangle(mb, new Vector3(x, 0.06f, z), new Vector3(x + w, 0.06f, z), new Vector3(x + w, 0.06f, z + d), odd ? FloorTileA : FloorTileB);
                UpTriangle(mb, new Vector3(x, 0.06f, z), new Vector3(x + w, 0.06f, z + d), new Vector3(x, 0.06f, z + d), odd ? FloorTileA : FloorTileB);
            }
        mb.AddBox(new Vector3(0, H + 0.12f, 0), new Vector3(h.X * 2f + 0.3f, 0.24f, h.Y * 2f + 0.3f), new Vector3(0.80f, 0.80f, 0.78f));
        mb.AddBox(new Vector3(0, H + 0.4f, 0), new Vector3(h.X * 2f + 0.35f, 0.35f, h.Y * 2f + 0.35f), GarageBand);
        // Plafoniere
        for (float x = -h.X + 2.5f; x < h.X; x += 5f)
            for (float z = -h.Y + 1.5f; z < h.Y; z += 3f)
                glow.AddBox(new Vector3(x, H - 0.03f, z), new Vector3(1.4f, 0.04f, 0.5f), new Vector3(0.95f, 0.97f, 1f));
        // Pensilina sull'ingresso dal parcheggio
        mb.AddBox(new Vector3(0, 2.75f, -h.Y - 1.2f), new Vector3(5f, 0.15f, 2.4f), GarageBand);
        foreach (float sx in new[] { -2.2f, 2.2f })
            mb.AddBox(new Vector3(sx, 1.35f, -h.Y - 2.2f), new Vector3(0.15f, 2.7f, 0.15f), Pole);
        glow.AddBox(new Vector3(0, 2.66f, -h.Y - 1.2f), new Vector3(3f, 0.03f, 0.3f), LitWindow);

        // Check-in: banco basso col piano in laminato, monitor acceso, la bilancia dei bagagli col nastro che entra nel muro,
        // il numero luminoso su un'asta e il percorso coi paletti e i nastri tesi davanti
        for (int k = 0; k < desks.Length; k++)
        {
            float x = desks[k], z = h.Y - 0.9f;
            mb.AddBox(new Vector3(x, 0.26f, z), new Vector3(1.1f, 0.52f, 0.36f), new Vector3(0.95f, 0.95f, 0.93f));
            mb.AddBox(new Vector3(x, 0.53f, z), new Vector3(1.16f, 0.025f, 0.42f), GarageBand);
            mb.AddBox(new Vector3(x, 0.2f, z - 0.185f), new Vector3(1.0f, 0.3f, 0.01f), GarageBand * 1.3f);       // fascia sul davanti
            mb.AddBox(new Vector3(x - 0.25f, 0.62f, z + 0.05f), new Vector3(0.26f, 0.17f, 0.02f), Dark);         // monitor
            mb.AddBox(new Vector3(x - 0.25f, 0.56f, z + 0.07f), new Vector3(0.03f, 0.05f, 0.03f), Dark);
            glow.AddBox(new Vector3(x - 0.25f, 0.62f, z + 0.038f), new Vector3(0.23f, 0.14f, 0.005f), new Vector3(0.35f, 0.6f, 0.95f));
            mb.AddBox(new Vector3(x + 0.8f, 0.12f, z), new Vector3(0.42f, 0.16f, 0.36f), Steel);               // bilancia
            mb.AddBox(new Vector3(x + 0.8f, 0.21f, z), new Vector3(0.38f, 0.02f, 0.32f), Dark);
            mb.AddBox(new Vector3(x + 0.8f, 0.14f, z + 0.42f), new Vector3(0.36f, 0.06f, 0.5f), Dark);          // nastro
            mb.AddBox(new Vector3(x, 1.4f, z + 0.25f), new Vector3(0.03f, 0.9f, 0.03f), Dark);                 // asta
            mb.AddBox(new Vector3(x, 1.85f, z + 0.25f), new Vector3(0.34f, 0.22f, 0.04f), Dark);
            glow.AddBox(new Vector3(x, 1.85f, z + 0.225f), new Vector3(0.3f, 0.18f, 0.005f), GarageBand * 1.6f);
            string num = (k + 1).ToString();
            float tw = HudGeometry.TextWidth(num, 0.13f);
            glow.Transform = Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(c.X + x, 0f, c.Y + z + 0.22f) * _apFrame;
            Text3D(glow, num, new Vector3(-tw * 0.5f, 1.915f, 0f), 0.13f, MarkWhite);
            glow.Transform = mb.Transform;
            // Paletti coi nastri tesi: un corridoio di coda davanti al banco
            for (int p = 0; p < 4; p++)
                foreach (float s in new[] { -0.35f, 0.35f })
                {
                    float pz = z - 0.6f - p * 0.45f;
                    mb.AddPrism(new Vector3(x + s, 0.06f, pz), 0.05f, 0.05f, 0.015f, 10, Steel);
                    mb.AddPrism(new Vector3(x + s, 0.07f, pz), 0.012f, 0.012f, 0.3f, 6, Steel);
                    if (p < 3) mb.AddBox(new Vector3(x + s, 0.34f, pz - 0.225f), new Vector3(0.01f, 0.03f, 0.45f), new Vector3(0.75f, 0.12f, 0.12f));
                }
        }

        // Il tabellone delle partenze, appeso al muro di sinistra (-X): righe con città e orari, accese
        mb.AddBox(new Vector3(-h.X + 0.15f, 2.3f, 0), new Vector3(0.1f, 1.4f, 3.6f), Dark);
        mb.AddBox(new Vector3(-h.X + 0.2f, 2.3f, 0), new Vector3(0.04f, 1.46f, 3.66f), Steel * 0.8f);
        glow.Transform = Matrix4x4.CreateRotationY(-MathF.PI / 2f) * Matrix4x4.CreateTranslation(c.X - h.X + 0.23f, 0f, c.Y) * _apFrame;
        Text3D(glow, "PARTENZE", new Vector3(-1.6f, 2.88f, 0f), 0.22f, MarkYellow);
        string[] rows = ["RODA      10:30  IMBARCO", "ISOLA     11:15  IN ORARIO", "PORTO     12:40  IN ORARIO", "CAPO SUD  14:05  RITARDO"];
        for (int r = 0; r < rows.Length; r++)
            Text3D(glow, rows[r], new Vector3(-1.6f, 2.5f - r * 0.24f, 0f), 0.12f, r == 3 ? new Vector3(1f, 0.4f, 0.3f) : new Vector3(0.95f, 0.85f, 0.4f));
        glow.Transform = mb.Transform;

        // Sala d'attesa: quattro file di sedili coi braccioli su una trave d'acciaio, a coppie schiena contro schiena
        foreach (var (rx, rz, face) in new[] { (-7.3f, -0.4f, -1f), (-4.1f, -0.4f, -1f), (-7.3f, 2.0f, 1f), (-4.1f, 2.0f, 1f),
                                               (-7.3f, -0.4f + 0.3f, 1f), (-4.1f, -0.4f + 0.3f, 1f), (-7.3f, 2.0f - 0.3f, -1f), (-4.1f, 2.0f - 0.3f, -1f) })
        {
            var keep = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationY(face > 0f ? 0f : MathF.PI) * Matrix4x4.CreateTranslation(rx, 0.06f, rz) * keep;
            mb.AddBox(new Vector3(0, 0.12f, 0), new Vector3(2.8f, 0.04f, 0.05f), Steel);                       // trave
            foreach (float lx in new[] { -1.3f, 1.3f }) mb.AddBox(new Vector3(lx, 0.06f, 0), new Vector3(0.05f, 0.12f, 0.2f), Steel);
            for (int s = 0; s < 8; s++) ChairModel(mb, new Vector3(-1.19f + s * 0.34f, 0f, 0.1f), SeatBlue, arms: true, legs: Steel);
            mb.Transform = keep;
        }

        // Il bar: bancone col piano scuro e la fascia di legno, macchina del caffè, vetrina dei dolci accesa, mensole
        // con le bottiglie, insegna; sgabelli davanti al bancone e tre tavolini con due sedie ciascuno
        mb.AddBox(new Vector3(8.3f, 0.25f, -0.5f), new Vector3(0.36f, 0.5f, 4.2f), DoorWood);
        mb.AddBox(new Vector3(8.3f, 0.51f, -0.5f), new Vector3(0.46f, 0.025f, 4.3f), new Vector3(0.20f, 0.20f, 0.22f));
        for (float z = -2.4f; z < 1.5f; z += 0.35f)
            mb.AddBox(new Vector3(8.11f, 0.25f, z), new Vector3(0.02f, 0.44f, 0.04f), DoorWood * 0.8f);       // doghe
        mb.AddBox(new Vector3(8.35f, 0.62f, -2.1f), new Vector3(0.24f, 0.2f, 0.28f), Steel);                // caffè
        mb.AddBox(new Vector3(8.25f, 0.57f, -2.1f), new Vector3(0.03f, 0.03f, 0.2f), Dark);
        foreach (float cz in new[] { -2.2f, -2.0f }) mb.AddPrism(new Vector3(8.2f, 0.525f, cz), 0.025f, 0.022f, 0.04f, 8, MarkWhite);
        mb.AddBox(new Vector3(8.33f, 0.64f, 0.3f), new Vector3(0.3f, 0.22f, 0.8f), Glass);                  // vetrina
        glow.AddBox(new Vector3(8.33f, 0.56f, 0.3f), new Vector3(0.26f, 0.015f, 0.76f), LitWindow);
        for (int k = 0; k < 5; k++)
            mb.AddPrism(new Vector3(8.33f, 0.575f, 0.0f + k * 0.15f), 0.04f, 0.035f, 0.04f, 8, k % 2 == 0 ? new Vector3(0.62f, 0.38f, 0.2f) : new Vector3(0.95f, 0.8f, 0.6f));
        foreach (float y in new[] { 1.0f, 1.35f })                                                            // mensole
        {
            mb.AddBox(new Vector3(h.X - 0.2f, y, -0.5f), new Vector3(0.18f, 0.025f, 3.2f), DoorWood);
            for (int k = 0; k < 12; k++)
                mb.AddPrism(new Vector3(h.X - 0.2f, y + 0.012f, -1.9f + k * 0.25f), 0.03f, 0.022f, 0.16f, 6,
                            new Vector3(0.2f + rng.NextSingle() * 0.6f, 0.3f + rng.NextSingle() * 0.5f, 0.15f + rng.NextSingle() * 0.4f));
        }
        mb.AddBox(new Vector3(h.X - 0.14f, 2.0f, -0.5f), new Vector3(0.05f, 0.35f, 1.4f), new Vector3(0.45f, 0.25f, 0.15f));
        glow.Transform = Matrix4x4.CreateRotationY(-MathF.PI / 2f) * Matrix4x4.CreateTranslation(c.X + h.X - 0.11f, 0f, c.Y - 0.5f) * _apFrame;
        float bw = HudGeometry.TextWidth("CAFFE", 0.2f);
        Text3D(glow, "CAFFE", new Vector3(-bw * 0.5f, 2.1f, 0f), 0.2f, LitWindow);
        glow.Transform = mb.Transform;
        for (int k = 0; k < 6; k++)
        {
            var keep = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationY(MathF.PI / 2f) * Matrix4x4.CreateTranslation(7.8f, 0.06f, -2.2f + k * 0.62f) * keep;
            StoolModel(mb, Vector3.Zero, 0.36f, new Vector3(0.75f, 0.14f, 0.12f));
            mb.Transform = keep;
        }
        foreach (var (tx, tz) in new[] { (5.4f, -2.7f), (5.4f, -0.9f), (5.4f, 0.9f) })
        {
            RoundTable(mb, new Vector3(tx, 0.06f, tz), 0.22f, new Vector3(0.95f, 0.95f, 0.93f));
            mb.AddPrism(new Vector3(tx + 0.06f, 0.42f, tz), 0.025f, 0.022f, 0.04f, 8, MarkWhite);          // tazzina
            foreach (float s in new[] { -1f, 1f })
            {
                var keep = mb.Transform;
                mb.Transform = Matrix4x4.CreateRotationY(s > 0f ? -MathF.PI / 2f : MathF.PI / 2f) * Matrix4x4.CreateTranslation(tx + s * 0.38f, 0.06f, tz) * keep;
                ChairModel(mb, Vector3.Zero, new Vector3(0.75f, 0.14f, 0.12f), legs: new Vector3(0.75f, 0.75f, 0.72f));
                mb.Transform = keep;
            }
        }

        // Cestini con la differenziata, un orologio sopra la porta del piazzale
        foreach (var (bx, bz) in new[] { (-h.X + 0.4f, -h.Y + 1.6f), (2.2f, -h.Y + 0.4f), (h.X - 3f, h.Y - 0.4f) })
            foreach (var (dx, col) in new[] { (-0.12f, new Vector3(0.2f, 0.45f, 0.75f)), (0.12f, new Vector3(0.95f, 0.75f, 0.15f)) })
            {
                mb.AddBox(new Vector3(bx + dx, 0.06f + 0.15f, bz), new Vector3(0.2f, 0.3f, 0.2f), col);
                mb.AddBox(new Vector3(bx + dx, 0.06f + 0.31f, bz), new Vector3(0.22f, 0.02f, 0.22f), Dark);
            }
        mb.AddPrism(new Vector3(-4.5f, 2.95f, h.Y - 0.15f), 0.3f, 0.3f, 0.05f, 16, MarkWhite);

        mb.EndObject(building: true);
        glow.EndObject(new Vector3(-h.X, 0f, -h.Y), new Vector3(h.X, H + 0.6f, h.Y), building: true);
        mb.Transform = glow.Transform = _apFrame;
    }

    // ------------------------------------------------------------------ la caserma dei vigili del fuoco

    /// <summary>
    /// La caserma dei vigili del fuoco, visitabile: due portoni aperti verso le piste, l'autopompa rossa dentro, gli
    /// armadietti con gli elmetti, la rastrelliera delle manichette, il lampeggiante e la scritta sulla facciata.
    /// </summary>
    private void FireStation(MeshBuilder mb, MeshBuilder glow, Vector2 c)
    {
        const float W = 12f, D = 9f, H = 4.2f;
        float x0 = c.X - W * 0.5f, x1 = c.X + W * 0.5f, z0 = c.Y - D * 0.5f, z1 = c.Y + D * 0.5f;
        Wall(mb, new Vector2(x0, z1), new Vector2(x1, z1), H, new Vector3(0.88f, 0.85f, 0.80f), [(0.8f, 5.4f), (6.6f, 11.2f)], doorTop: 3.4f);
        Wall(mb, new Vector2(x0, z0), new Vector2(x1, z0), H, new Vector3(0.88f, 0.85f, 0.80f), [], windows: true);
        Wall(mb, new Vector2(x0, z0), new Vector2(x0, z1), H, new Vector3(0.88f, 0.85f, 0.80f), []);
        Wall(mb, new Vector2(x1, z0), new Vector2(x1, z1), H, new Vector3(0.88f, 0.85f, 0.80f), []);
        AirBox(new Vector2(c.X - 2.9f, c.Y + 0.5f), new Vector2(1.1f, 3f), 0f, 2.3f);         // autopompa
        AirBox(new Vector2(x0 + 0.5f, c.Y), new Vector2(0.3f, 3f), 0f);                         // armadietti
        if (!Mine(c)) return;
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.BeginObject();
        glow.BeginObject();
        mb.AddBox(new Vector3(0, 0.04f, 0), new Vector3(W, 0.06f, D), new Vector3(0.62f, 0.62f, 0.60f));
        mb.AddBox(new Vector3(0, H + 0.1f, 0), new Vector3(W + 0.3f, 0.2f, D + 0.3f), FireRed * 0.85f);
        // La facciata: fascia rossa con la scritta e il lampeggiante sul tetto
        mb.AddBox(new Vector3(0, 3.8f, D * 0.5f + 0.13f), new Vector3(W, 0.6f, 0.04f), FireRed);
        float tw = HudGeometry.TextWidth("VIGILI DEL FUOCO", 0.34f);
        Text3D(mb, "VIGILI DEL FUOCO", new Vector3(-tw * 0.5f, 3.97f, D * 0.5f + 0.16f), 0.34f, MarkWhite);
        glow.AddBox(new Vector3(W * 0.5f - 1f, H + 0.35f, D * 0.5f - 0.5f), new Vector3(0.3f, 0.3f, 0.3f), new Vector3(0.3f, 0.5f, 1f));
        for (float z = -D * 0.5f + 1.5f; z < D * 0.5f; z += 3f)
            glow.AddBox(new Vector3(0, H - 0.03f, z), new Vector3(2f, 0.04f, 0.5f), new Vector3(0.95f, 0.97f, 1f));
        // L'autopompa: cabina, cassone con le serrande, la scala sul tetto, sei ruote, il lampeggiante
        mb.Transform = Matrix4x4.CreateTranslation(c.X - 2.9f, 0.04f, c.Y + 0.5f) * _apFrame;
        mb.AddBox(new Vector3(0, 1.2f, 2.1f), new Vector3(2.1f, 1.7f, 1.6f), FireRed);
        mb.AddBox(new Vector3(0, 1.55f, 2.92f), new Vector3(1.9f, 0.7f, 0.04f), Glass);
        mb.AddBox(new Vector3(0, 1.15f, -0.9f), new Vector3(2.1f, 1.8f, 4.4f), FireRed);
        foreach (float sx in new[] { -1.06f, 1.06f })
            for (int k = 0; k < 3; k++)
                mb.AddBox(new Vector3(sx, 1.2f, -2.4f + k * 1.4f), new Vector3(0.02f, 1.2f, 1.2f), Steel); // serrande
        mb.AddBox(new Vector3(0.5f, 2.15f, -0.6f), new Vector3(0.5f, 0.08f, 4.8f), Steel);              // scala
        for (int k = 0; k < 12; k++) mb.AddBox(new Vector3(0.5f, 2.17f, -2.8f + k * 0.4f), new Vector3(0.5f, 0.04f, 0.04f), Steel);
        mb.AddBox(new Vector3(0, 1.98f, 2.4f), new Vector3(1.2f, 0.12f, 0.2f), Dark);
        glow.Transform = mb.Transform;
        glow.AddBox(new Vector3(-0.4f, 2.08f, 2.4f), new Vector3(0.3f, 0.12f, 0.18f), new Vector3(0.3f, 0.5f, 1f));
        glow.AddBox(new Vector3(0.4f, 2.08f, 2.4f), new Vector3(0.3f, 0.12f, 0.18f), new Vector3(0.3f, 0.5f, 1f));
        foreach (float z in new[] { 2f, -1.4f, -2.6f })
            foreach (float sx in new[] { -1f, 1f })
            {
                var keep = mb.Transform;
                mb.Transform = Matrix4x4.CreateRotationZ(MathF.PI / 2f) * Matrix4x4.CreateTranslation(sx * 0.95f, 0.45f, z) * keep;
                mb.AddPrism(new Vector3(0, -0.15f, 0), 0.45f, 0.45f, 0.3f, 10, TyreBlack);
                mb.Transform = keep;
            }
        // Armadietti con gli elmetti gialli sopra, rastrelliera delle manichette, la panca
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        for (int k = 0; k < 6; k++)
        {
            float z = -2.5f + k * 1f;
            mb.AddBox(new Vector3(-W * 0.5f + 0.5f, 0.95f, z), new Vector3(0.55f, 1.9f, 0.9f), new Vector3(0.55f, 0.6f, 0.65f));
            mb.AddBox(new Vector3(-W * 0.5f + 0.79f, 1.1f, z + 0.3f), new Vector3(0.02f, 0.15f, 0.04f), Dark);
            mb.AddIcosphere(new Vector3(-W * 0.5f + 0.5f, 2.02f, z), new Vector3(0.18f, 0.12f, 0.18f), 0, MarkYellow);
        }
        {
            // La panca davanti agli armadietti, rivolta verso l'autopompa (ci si siede)
            var keep = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationY(MathF.PI / 2f) * Matrix4x4.CreateTranslation(-W * 0.5f + 1.5f, 0.07f, 0f) * keep;
            BenchModel(mb, Vector3.Zero, 3.2f, back: false);
            mb.Transform = keep;
        }
        mb.AddBox(new Vector3(W * 0.5f - 0.3f, 1.4f, -1f), new Vector3(0.1f, 1.6f, 3f), Steel);
        for (int k = 0; k < 5; k++)
        {
            var keep = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationZ(MathF.PI / 2f) * Matrix4x4.CreateTranslation(W * 0.5f - 0.5f, 1.4f, -2.2f + k * 0.6f) * keep;
            mb.AddPrism(new Vector3(0, -0.12f, 0), 0.25f, 0.25f, 0.24f, 10, new Vector3(0.85f, 0.82f, 0.70f)); // manichette arrotolate
            mb.Transform = keep;
        }
        // Estintori accanto ai portoni
        foreach (float x in new[] { -W * 0.5f + 0.4f, 0f, W * 0.5f - 0.4f })
            mb.AddPrism(new Vector3(x, 0.04f, D * 0.5f - 0.4f), 0.1f, 0.1f, 0.5f, 8, FireRed);
        mb.EndObject(building: true);
        glow.EndObject(new Vector3(-W * 0.5f, 0f, -D * 0.5f), new Vector3(W * 0.5f, H + 0.5f, D * 0.5f), building: true);
        mb.Transform = glow.Transform = _apFrame;
    }
}
