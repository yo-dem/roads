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
    private static readonly Vector3 TerminalGlass = new(0.52f, 0.71f, 0.80f);
    private static readonly Vector3 FloorTileA = new(0.86f, 0.85f, 0.82f), FloorTileB = new(0.74f, 0.74f, 0.72f);
    private static readonly Vector3 SeatBlue = new(0.18f, 0.36f, 0.66f);
    private static readonly Vector3 FireRed = new(0.80f, 0.10f, 0.08f);
    private static readonly Matrix4x4 TerminalChairScale = Matrix4x4.CreateScale(1.36f, 1.12f, 1.35f);

    /// <summary>
    /// Un muro dritto da <paramref name="a"/> a <paramref name="b"/> (locale dell'aeroporto), alto <paramref name="h"/>,
    /// coi tratti vuoti (porte) in <paramref name="gaps"/> (distanze lungo il muro: inizio e fine). Con <paramref name="windows"/>
    /// tra 0,9 e 2,6 di quota corre una vetrata coi montanti. Ostacolo ed edificio, tratto per tratto.
    /// </summary>
    private void Wall(MeshBuilder mb, Vector2 a, Vector2 b, float h, Vector3 color, (float From, float To)[] gaps, bool windows = false,
                      float doorTop = 2.5f, Vector3? windowColor = null)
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
            mb.AddBox(new Vector3(cx, 1.75f, 0), new Vector3(l, 1.7f, T * 0.3f), windowColor ?? Glass);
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
        AirBox(at, new Vector2(0.24f * size, 0.24f * size), 0f);
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateTranslation(at.X, 0.06f, at.Y) * _apFrame;
        mb.BeginObject();
        VehicleModels.PottedPlant(mb, size, rng, new Vector3(0.82f, 0.78f, 0.70f));
        mb.EndObject();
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
        Wall(mb, new Vector2(x0, z0), new Vector2(x1, z0), H, TerminalWall, [(h.X - 1.3f, h.X + 1.3f)], windows: true, windowColor: TerminalGlass);
        Wall(mb, new Vector2(x0, z1), new Vector2(x1, z1), H, TerminalWall, [(4.2f, 6.8f)], windows: true, windowColor: TerminalGlass);
        Wall(mb, new Vector2(x0, z0), new Vector2(x0, z1), H, TerminalWall, []);
        Wall(mb, new Vector2(x1, z0), new Vector2(x1, z1), H, TerminalWall, []);
        // --- Dentro, a misura del personaggio (le sedute sono vere: ci si siede). Coordinate del terminal: x lungo, z verso
        // il piazzale (porta dal parcheggio al centro di -Z, porta verso il piazzale a x -5,8..-3,2 di +Z)
        float[] desks = [-1.2f, 1.4f, 4.0f];
        (float X, float Z)[] benches = [(-7.3f, -0.25f), (-4.1f, -0.25f), (-7.3f, 1.85f), (-4.1f, 1.85f)];
        (float X, float Z)[] tables = [(5.3f, -2.7f), (5.3f, -0.9f), (5.3f, 0.9f)];
        (float X, float Z)[] bins = [(-h.X + 0.42f, -h.Y + 1.6f), (2.85f, -h.Y + 0.38f), (h.X - 3f, h.Y - 0.38f)];
        foreach (float x in desks) AirBox(c + new Vector2(x, h.Y - 0.9f), new Vector2(0.6f, 0.22f), 0f);
        foreach (var (rx, rz) in benches)
            AirBox(c + new Vector2(rx, rz), new Vector2(1.46f, 0.45f), 0f);                                   // file di sedili
        AirBox(c + new Vector2(8.3f, -0.5f), new Vector2(0.2f, 2.1f), 0f);                                     // bancone del bar
        foreach (var (tx, tz) in tables)
        {
            AirBox(c + new Vector2(tx, tz), new Vector2(0.30f, 0.30f), 0f);
            foreach (float side in new[] { -1f, 1f })
                AirBox(c + new Vector2(tx + side * 0.52f, tz), new Vector2(0.15f, 0.17f), 0f);
        }
        for (int k = 0; k < 6; k++)
            AirBox(c + new Vector2(7.72f, -2.2f + k * 0.62f), new Vector2(0.13f), 0f);
        foreach (var (bx, bz) in bins)
            AirBox(c + new Vector2(bx, bz), new Vector2(0.29f, 0.14f), 0f);
        PottedPlant(mb, new Vector2(x0 + 0.5f, z0 + 0.5f), 1.4f, rng);
        PottedPlant(mb, new Vector2(c.X - 1.9f, z0 + 0.5f), 1.2f, rng);
        PottedPlant(mb, new Vector2(c.X + 1.9f, z0 + 0.5f), 1.2f, rng);
        PottedPlant(mb, new Vector2(x1 - 0.5f, z1 - 0.5f), 1.4f, rng);
        PottedPlant(mb, new Vector2(c.X - 2.6f, c.Y + 0.8f), 1.3f, rng);
        PottedPlant(mb, new Vector2(x0 + 0.5f, z1 - 0.5f), 1.3f, rng);
        foreach (float x in new[] { -2.8f, 2.8f })
            AirBox(c + new Vector2(x, -h.Y - 2.7f), new Vector2(0.09f, 0.09f), 0f, 2.72f);
        if (!Mine(c)) return;
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        // Il pavimento e gli arredi restano opachi anche quando la camera è a ridosso di un muro.
        for (float x = -h.X; x < h.X - 0.01f; x += 1.25f)
            for (float z = -h.Y; z < h.Y - 0.01f; z += 1.25f)
            {
                float w = MathF.Min(1.25f, h.X - x), d = MathF.Min(1.25f, h.Y - z);
                bool odd = ((int)MathF.Round((x + h.X) / 1.25f) + (int)MathF.Round((z + h.Y) / 1.25f)) % 2 == 0;
                UpTriangle(mb, new Vector3(x, 0.06f, z), new Vector3(x + w, 0.06f, z), new Vector3(x + w, 0.06f, z + d), odd ? FloorTileA : FloorTileB);
                UpTriangle(mb, new Vector3(x, 0.06f, z), new Vector3(x + w, 0.06f, z + d), new Vector3(x, 0.06f, z + d), odd ? FloorTileA : FloorTileB);
            }
        mb.BeginObject();
        mb.AddBox(new Vector3(0, H + 0.12f, 0), new Vector3(h.X * 2f + 0.3f, 0.24f, h.Y * 2f + 0.3f), new Vector3(0.80f, 0.80f, 0.78f));
        // Parapetto perimetrale e impianti sul tetto
        foreach (float side in new[] { -1f, 1f })
        {
            mb.AddBox(new Vector3(0, H + 0.45f, side * h.Y), new Vector3(2f * h.X + 0.24f, 0.46f, 0.24f), GarageBand);
            mb.AddBox(new Vector3(side * h.X, H + 0.45f, 0), new Vector3(0.24f, 0.46f, 2f * h.Y - 0.24f), GarageBand);
        }
        foreach (float x in new[] { -4.6f, 4.6f })
        {
            mb.AddBox(new Vector3(x, H + 0.6f, 1f), new Vector3(2.1f, 0.72f, 1.35f), Steel);
            mb.AddBox(new Vector3(x, H + 0.98f, 1f), new Vector3(2.2f, 0.08f, 1.45f), TerminalWall);
            for (int slat = 0; slat < 5; slat++)
                mb.AddBox(new Vector3(x, H + 0.39f + slat * 0.1f, 0.31f), new Vector3(1.8f, 0.035f, 0.04f), Dark);
        }
        mb.AddBox(new Vector3(0, H + 0.39f, 1f), new Vector3(7.2f, 0.3f, 0.42f), Steel);
        mb.EndObject(building: true);
        // Plafoniere
        for (float x = -h.X + 2.5f; x < h.X; x += 5f)
            for (float z = -h.Y + 1.5f; z < h.Y; z += 3f)
                glow.AddBox(new Vector3(x, H - 0.03f, z), new Vector3(1.4f, 0.04f, 0.5f), new Vector3(0.95f, 0.97f, 1f));
        // Pensilina e telaio dell'ingresso a vetri, con il varco centrale libero
        mb.AddBox(new Vector3(0, 2.82f, -h.Y - 1.5f), new Vector3(6.4f, 0.24f, 3.12f), GarageBand);
        mb.AddBox(new Vector3(0, 2.94f, -h.Y - 1.5f), new Vector3(6.25f, 0.06f, 3f), TerminalWall);
        mb.AddBox(new Vector3(0, 2.65f, -h.Y - 0.14f), new Vector3(3.05f, 0.27f, 0.08f), TerminalGlass);
        foreach (float side in new[] { -1f, 1f })
        {
            mb.AddBox(new Vector3(side * 2.8f, 1.36f, -h.Y - 2.7f), new Vector3(0.18f, 2.72f, 0.18f), Pole);
            mb.AddBox(new Vector3(side * 1.36f, 1.25f, -h.Y - 0.14f), new Vector3(0.29f, 2.5f, 0.06f), TerminalGlass);
            mb.AddBox(new Vector3(side * 1.51f, 1.39f, -h.Y - 0.14f), new Vector3(0.07f, 2.78f, 0.1f), Steel);
            glow.AddBox(new Vector3(side * 1.55f, 2.695f, -h.Y - 1.5f), new Vector3(1.2f, 0.03f, 0.16f), LitWindow);
        }

        // Check-in: banco basso col piano in laminato, monitor acceso, la bilancia dei bagagli col nastro che entra nel muro,
        // il numero luminoso su un'asta e il percorso coi paletti e i nastri tesi davanti
        for (int k = 0; k < desks.Length; k++)
        {
            float x = desks[k], z = h.Y - 0.9f;
            mb.BeginObject();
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
            mb.EndObject();
            string num = (k + 1).ToString();
            glow.Transform = Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(c.X + x, 0f, c.Y + z + 0.22f) * _apFrame;
            AirportDigits(glow, num, new Vector3(0f, 1.85f, 0f), 0.13f, MarkWhite);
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
        foreach (var (rx, rz) in benches)
        foreach (float face in new[] { -1f, 1f })
        {
            var keep = mb.Transform;
            var row = Matrix4x4.CreateRotationY(face > 0f ? 0f : MathF.PI) * Matrix4x4.CreateTranslation(rx, 0.06f, rz + face * 0.18f) * keep;
            mb.Transform = row;
            mb.AddBox(new Vector3(0, 0.12f, 0), new Vector3(2.8f, 0.04f, 0.05f), Steel);                       // trave
            foreach (float lx in new[] { -1.3f, 1.3f }) mb.AddBox(new Vector3(lx, 0.06f, 0), new Vector3(0.05f, 0.12f, 0.2f), Steel);
            for (int s = -3; s <= 3; s++)
            {
                mb.Transform = TerminalChairScale * Matrix4x4.CreateTranslation(s * 0.42f, 0f, 0.1f) * row;
                mb.BeginObject();
                ChairModel(mb, Vector3.Zero, SeatBlue, arms: true, legs: Steel);
                mb.EndObject();
            }
            mb.Transform = keep;
        }

        // Il bar: bancone col piano scuro e la fascia di legno, macchina del caffè, vetrina dei dolci accesa, mensole
        // con le bottiglie, insegna; sgabelli davanti al bancone e tre tavolini con due sedie ciascuno
        mb.BeginObject();
        mb.AddBox(new Vector3(8.3f, 0.28f, -0.5f), new Vector3(0.36f, 0.44f, 4.2f), DoorWood);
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
        mb.EndObject();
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
            mb.Transform = Matrix4x4.CreateScale(1.25f, 1f, 1.25f) * Matrix4x4.CreateRotationY(MathF.PI / 2f)
                * Matrix4x4.CreateTranslation(7.72f, 0.06f, -2.2f + k * 0.62f) * keep;
            mb.BeginObject();
            StoolModel(mb, Vector3.Zero, 0.39f, new Vector3(0.75f, 0.14f, 0.12f));
            mb.EndObject();
            mb.Transform = keep;
        }
        foreach (var (tx, tz) in tables)
        {
            mb.BeginObject();
            RoundTable(mb, new Vector3(tx, 0.06f, tz), 0.30f, new Vector3(0.95f, 0.95f, 0.93f));
            mb.AddPrism(new Vector3(tx + 0.08f, 0.465f, tz), 0.035f, 0.031f, 0.05f, 8, MarkWhite);
            mb.EndObject();
            foreach (float s in new[] { -1f, 1f })
            {
                var keep = mb.Transform;
                mb.Transform = TerminalChairScale * Matrix4x4.CreateRotationY(s > 0f ? -MathF.PI / 2f : MathF.PI / 2f)
                    * Matrix4x4.CreateTranslation(tx + s * 0.52f, 0.06f, tz) * keep;
                mb.BeginObject();
                ChairModel(mb, Vector3.Zero, new Vector3(0.75f, 0.14f, 0.12f), legs: new Vector3(0.75f, 0.75f, 0.72f));
                mb.EndObject();
                mb.Transform = keep;
            }
        }

        // Cestini con la differenziata, un orologio sopra la porta del piazzale
        foreach (var (bx, bz) in bins)
            foreach (var (dx, col) in new[] { (-0.15f, new Vector3(0.2f, 0.45f, 0.75f)), (0.15f, new Vector3(0.95f, 0.75f, 0.15f)) })
            {
                mb.BeginObject();
                mb.AddBox(new Vector3(bx + dx, 0.24f, bz), new Vector3(0.25f, 0.36f, 0.25f), col);
                mb.AddBox(new Vector3(bx + dx, 0.425f, bz), new Vector3(0.27f, 0.02f, 0.27f), Dark);
                mb.EndObject();
            }
        Extinguisher(mb, new Vector3(3.45f, 0.06f, -h.Y + 0.12f));
        mb.AddPrism(new Vector3(-4.5f, 2.95f, h.Y - 0.15f), 0.3f, 0.3f, 0.05f, 16, MarkWhite);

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
        AirBox(new Vector2(c.X - 2.9f, c.Y + 0.2f), new Vector2(0.66f, 2.4f), 0f);       // autopompa
        AirBox(new Vector2(x0 + 0.5f, c.Y), new Vector2(0.3f, 3f), 0f);                         // armadietti
        if (!Mine(c)) return;
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.AddBox(new Vector3(0, 0.04f, 0), new Vector3(W, 0.06f, D), new Vector3(0.62f, 0.62f, 0.60f));
        mb.BeginObject();
        mb.AddBox(new Vector3(0, H + 0.1f, 0), new Vector3(W + 0.3f, 0.2f, D + 0.3f), FireRed * 0.85f);
        mb.EndObject(building: true);
        // La facciata: fascia rossa con la scritta e il lampeggiante sul tetto
        mb.AddBox(new Vector3(0, 3.8f, D * 0.5f + 0.13f), new Vector3(W, 0.6f, 0.04f), FireRed);
        float tw = HudGeometry.TextWidth("VIGILI DEL FUOCO", 0.34f);
        Text3D(mb, "VIGILI DEL FUOCO", new Vector3(-tw * 0.5f, 3.97f, D * 0.5f + 0.16f), 0.34f, MarkWhite);
        glow.AddBox(new Vector3(W * 0.5f - 1f, H + 0.35f, D * 0.5f - 0.5f), new Vector3(0.3f, 0.3f, 0.3f), new Vector3(0.3f, 0.5f, 1f));
        for (float z = -D * 0.5f + 1.5f; z < D * 0.5f; z += 3f)
            glow.AddBox(new Vector3(0, H - 0.03f, z), new Vector3(2f, 0.04f, 0.5f), new Vector3(0.95f, 0.97f, 1f));
        // L'autopompa, col muso verso i portoni
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(c.X - 2.9f, 0.07f, c.Y + 0.2f) * _apFrame;
        mb.BeginObject();
        glow.BeginObject();
        VehicleModels.FireEngine(mb, glow);
        mb.EndObject();
        glow.EndObject(new Vector3(-0.69f, 0f, -2.36f), new Vector3(0.69f, 1.7f, 2.36f));
        // Armadietti con gli elmetti gialli sopra, rastrelliera delle manichette, la panca
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        for (int k = 0; k < 6; k++)
        {
            float z = -2.2f + k * 0.45f;
            VehicleModels.RBox(mb, -W * 0.5f + 0.35f, 0.47f, z - 0.2f, z + 0.2f, 0.2f, 0.42f, (cc, aa) => MathF.Cos(aa) > 0.7f && MathF.Abs(MathF.Sin(aa)) < 0.6f && MathF.Abs(cc.Y - 0.75f) < 0.05f ? Dark : new Vector3(0.55f, 0.6f, 0.65f), 0.015f, 8f);
            mb.AddBox(new Vector3(-W * 0.5f + 0.57f, 0.55f, z + 0.13f), new Vector3(0.03f, 0.1f, 0.03f), Dark);
            mb.AddIcosphere(new Vector3(-W * 0.5f + 0.35f, 0.95f, z), new Vector3(0.11f, 0.07f, 0.11f), 1, MarkYellow);
        }
        {
            // La panca davanti agli armadietti, rivolta verso l'autopompa (ci si siede)
            var keep = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationY(MathF.PI / 2f) * Matrix4x4.CreateTranslation(-W * 0.5f + 1.5f, 0.07f, 0f) * keep;
            BenchModel(mb, Vector3.Zero, 3.2f, back: false);
            mb.Transform = keep;
        }
        mb.AddBox(new Vector3(W * 0.5f - 0.25f, 0.45f, -1f), new Vector3(0.06f, 0.9f, 3f), Steel);
        for (int k = 0; k < 5; k++)
        {
            var keep = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationZ(MathF.PI / 2f) * Matrix4x4.CreateTranslation(W * 0.5f - 0.4f, 0.55f, -2.2f + k * 0.6f) * keep;
            mb.AddPrism(new Vector3(0, -0.09f, 0), 0.2f, 0.2f, 0.18f, 14, new Vector3(0.85f, 0.82f, 0.70f)); // manichette arrotolate
            mb.AddPrism(new Vector3(0, -0.1f, 0), 0.07f, 0.07f, 0.2f, 10, FireRed);
            mb.Transform = keep;
        }
        // Estintori accanto ai portoni
        var room = mb.Transform;
        foreach (float side in new[] { -1f, 1f })
        {
            mb.Transform = Matrix4x4.CreateRotationY(-side * MathF.PI * 0.5f)
                * Matrix4x4.CreateTranslation(side * (W * 0.5f - 0.16f), 0.07f, D * 0.5f - 0.65f) * room;
            Extinguisher(mb, Vector3.Zero);
        }
        mb.Transform = glow.Transform = _apFrame;
    }
}
