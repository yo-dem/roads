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
            float l = p1 - p0, cx = (p0 + p1) * 0.5f;
            if (!windows)
            {
                mb.AddBox(new Vector3(cx, h * 0.5f, 0), new Vector3(l, h, T), color);
                continue;
            }
            mb.AddBox(new Vector3(cx, 0.45f, 0), new Vector3(l, 0.9f, T), color);              // zoccolo
            mb.AddBox(new Vector3(cx, (2.6f + h) * 0.5f, 0), new Vector3(l, h - 2.6f, T), color); // fascia alta
            mb.AddBox(new Vector3(cx, 1.75f, 0), new Vector3(l, 1.7f, T * 0.3f), Glass);       // vetro
            for (float x = p0 + 0.05f; x <= p1; x += 1.6f)                                       // montanti
                mb.AddBox(new Vector3(MathF.Min(x, p1 - 0.05f), 1.75f, 0), new Vector3(0.08f, 1.7f, T * 0.9f), Dark);
        }
        // Sopra le porte: l'architrave
        foreach (var (g0, g1) in gaps)
            mb.AddBox(new Vector3((g0 + g1) * 0.5f, (doorTop + h) * 0.5f, 0), new Vector3(g1 - g0, h - doorTop, T), color);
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
        // Dentro, gli arredi sono ostacoli
        for (int k = 0; k < 3; k++) AirBox(new Vector2(x0 + 2.5f + k * 2.6f, z1 - 1.3f), new Vector2(0.9f, 0.4f), 0f); // check-in
        foreach (float sz in new[] { -0.9f, 0.9f }) AirBox(new Vector2(c.X + 3.5f, c.Y + sz), new Vector2(2.2f, 0.3f), 0f); // sedili
        AirBox(new Vector2(x1 - 1.6f, c.Y - 0.6f), new Vector2(0.4f, 1.8f), 0f); // bancone del bar
        PottedPlant(mb, new Vector2(x0 + 0.6f, z0 + 0.6f), 1.4f, rng);
        PottedPlant(mb, new Vector2(c.X - 1.9f, z0 + 0.6f), 1.2f, rng);
        PottedPlant(mb, new Vector2(c.X + 1.9f, z0 + 0.6f), 1.2f, rng);
        PottedPlant(mb, new Vector2(x1 - 0.6f, z1 - 0.6f), 1.4f, rng);
        PottedPlant(mb, new Vector2(c.X + 7f, c.Y), 1.3f, rng);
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

        // Banchi del check-in lungo il muro verso il piazzale: banco, monitor acceso, nastro e la bilancia
        for (int k = 0; k < 3; k++)
        {
            float x = -h.X + 2.5f + k * 2.6f, z = h.Y - 1.3f;
            mb.AddBox(new Vector3(x, 0.55f, z), new Vector3(1.8f, 1.1f, 0.7f), new Vector3(0.95f, 0.95f, 0.93f));
            mb.AddBox(new Vector3(x, 1.12f, z), new Vector3(1.9f, 0.05f, 0.8f), GarageBand);
            mb.AddBox(new Vector3(x - 0.4f, 1.35f, z + 0.1f), new Vector3(0.5f, 0.4f, 0.05f), Dark);
            glow.AddBox(new Vector3(x - 0.4f, 1.35f, z + 0.07f), new Vector3(0.44f, 0.34f, 0.02f), new Vector3(0.35f, 0.6f, 0.95f));
            mb.AddBox(new Vector3(x + 0.55f, 0.3f, z - 0.55f), new Vector3(0.7f, 0.2f, 0.5f), Steel); // bilancia
            float tw = HudGeometry.TextWidth($"{k + 1}", 0.3f);
            glow.Transform = Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(c.X + x, 0f, c.Y + z - 0.36f) * _apFrame;
            Text3D(glow, $"{k + 1}", new Vector3(-tw * 0.5f, 0.9f, 0f), 0.3f, MarkYellow);
            glow.Transform = mb.Transform;
        }
        mb.AddBox(new Vector3(-h.X + 5.1f, 0.2f, h.Y - 0.55f), new Vector3(8f, 0.3f, 0.6f), Dark);   // nastro bagagli

        // Il tabellone delle partenze, appeso al muro di sinistra (-X): righe con città e orari, accese
        mb.AddBox(new Vector3(-h.X + 0.15f, 2.3f, 0), new Vector3(0.1f, 1.4f, 3.6f), Dark);
        glow.Transform = Matrix4x4.CreateRotationY(-MathF.PI / 2f) * Matrix4x4.CreateTranslation(c.X - h.X + 0.21f, 0f, c.Y) * _apFrame;
        Text3D(glow, "PARTENZE", new Vector3(-1.6f, 2.88f, 0f), 0.22f, MarkYellow);
        string[] rows = ["RODA      10:30", "ISOLA     11:15", "PORTO     12:40", "CAPO SUD  14:05"];
        for (int r = 0; r < rows.Length; r++)
            Text3D(glow, rows[r], new Vector3(-1.6f, 2.5f - r * 0.24f, 0f), 0.14f, new Vector3(0.95f, 0.85f, 0.4f));
        glow.Transform = mb.Transform;

        // File di sedili blu, schiena contro schiena, con le gambe e i braccioli
        foreach (float sz in new[] { -0.9f, 0.9f })
            for (int s = 0; s < 7; s++)
            {
                float x = 1.5f + s * 0.62f, face = sz < 0f ? -1f : 1f;
                mb.AddBox(new Vector3(x, 0.45f, sz), new Vector3(0.52f, 0.08f, 0.5f), SeatBlue);
                mb.AddBox(new Vector3(x, 0.75f, sz - face * 0.22f), new Vector3(0.52f, 0.55f, 0.06f), SeatBlue * 0.9f);
                mb.AddBox(new Vector3(x - 0.3f, 0.6f, sz), new Vector3(0.04f, 0.04f, 0.45f), Dark);
            }
        foreach (float sz in new[] { -0.9f, 0.9f })
            mb.AddBox(new Vector3(3.36f, 0.2f, sz), new Vector3(4.4f, 0.4f, 0.08f), Steel);

        // Il bar: bancone, macchina del caffè, la vetrina dei dolci, gli sgabelli e i tavolini con le sedie
        mb.AddBox(new Vector3(h.X - 1.6f, 0.55f, -0.6f), new Vector3(0.7f, 1.1f, 3.6f), DoorWood);
        mb.AddBox(new Vector3(h.X - 1.6f, 1.12f, -0.6f), new Vector3(0.8f, 0.06f, 3.7f), new Vector3(0.25f, 0.25f, 0.27f));
        mb.AddBox(new Vector3(h.X - 1.6f, 1.35f, -1.8f), new Vector3(0.45f, 0.4f, 0.5f), Steel);
        mb.AddBox(new Vector3(h.X - 1.6f, 1.3f, 0.4f), new Vector3(0.5f, 0.3f, 1.2f), Glass);
        glow.AddBox(new Vector3(h.X - 1.6f, 1.25f, 0.4f), new Vector3(0.4f, 0.04f, 1.1f), LitWindow);
        mb.AddBox(new Vector3(h.X - 0.25f, 1.8f, -0.6f), new Vector3(0.2f, 1.4f, 3.2f), new Vector3(0.55f, 0.38f, 0.22f)); // mensole
        for (int k = 0; k < 6; k++)
            mb.AddBox(new Vector3(h.X - 0.3f, 1.6f + (k % 2) * 0.4f, -1.8f + k * 0.5f), new Vector3(0.12f, 0.25f, 0.12f),
                      new Vector3(0.3f + rng.NextSingle() * 0.6f, 0.3f + rng.NextSingle() * 0.5f, 0.2f + rng.NextSingle() * 0.5f));
        for (int k = 0; k < 4; k++)
            mb.AddPrism(new Vector3(h.X - 2.3f, 0f, -1.9f + k * 0.9f), 0.17f, 0.12f, 0.75f, 8, Dark);
        foreach (var (tx, tz) in new[] { (h.X - 4.5f, -2.6f), (h.X - 4.5f, 2.6f) })
        {
            mb.AddPrism(new Vector3(tx, 0f, tz), 0.05f, 0.05f, 0.75f, 6, Steel);
            mb.AddPrism(new Vector3(tx, 0.75f, tz), 0.5f, 0.5f, 0.04f, 10, new Vector3(0.95f, 0.95f, 0.93f));
            foreach (float sx in new[] { -0.75f, 0.75f })
            {
                mb.AddBox(new Vector3(tx + sx, 0.45f, tz), new Vector3(0.4f, 0.05f, 0.4f), FireRed);
                mb.AddBox(new Vector3(tx + sx * 1.4f, 0.75f, tz), new Vector3(0.05f, 0.6f, 0.4f), FireRed);
            }
        }
        // Cestini e un orologio sopra la porta del piazzale
        foreach (var (bx, bz) in new[] { (-h.X + 0.4f, -h.Y + 1.6f), (1f, -h.Y + 0.4f), (h.X - 3f, h.Y - 0.4f) })
            mb.AddPrism(new Vector3(bx, 0f, bz), 0.2f, 0.18f, 0.6f, 8, new Vector3(0.3f, 0.32f, 0.35f));
        mb.AddPrism(new Vector3(-h.X + 5.5f, 2.95f, h.Y - 0.15f), 0.3f, 0.3f, 0.05f, 16, MarkWhite);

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
        AirBox(new Vector2(c.X - 2.9f, c.Y + 0.5f), new Vector2(1.1f, 3f), 0f);               // autopompa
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
        mb.AddBox(new Vector3(-W * 0.5f + 1.6f, 0.25f, 0), new Vector3(0.45f, 0.08f, 4f), DoorWood);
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
