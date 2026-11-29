using System.Numerics;
using Roads.Rendering;

namespace Roads.World;

/// <summary>
/// Le officine del meccanico nel pezzo (i posti li sceglie <see cref="Garages"/>): capannone chiaro con l'ingresso
/// aperto sulla strada (saracinesca alzata), piazzale di cemento davanti, dentro banco da lavoro, gomme e fusti;
/// sopra l'ingresso l'insegna gialla con la chiave inglese (accesa di notte) e la stessa chiave dipinta sul tetto,
/// che si riconosce anche dall'alto.
/// </summary>
public sealed partial class Zone
{
    private static readonly Vector3 GarageWall = new(0.86f, 0.85f, 0.80f);
    private static readonly Vector3 GarageBand = new(0.18f, 0.32f, 0.58f);
    private static readonly Vector3 GarageRoof = new(0.36f, 0.38f, 0.42f);
    private static readonly Vector3 GarageFloor = new(0.46f, 0.46f, 0.47f);
    private static readonly Vector3 SignYellow = new(0.98f, 0.80f, 0.16f);
    private static readonly Vector3 WrenchBlue = new(0.10f, 0.16f, 0.32f);
    private static readonly Vector3 TyreBlack = new(0.07f, 0.07f, 0.08f);

    private void BuildGarages(MeshBuilder mb, MeshBuilder glow, List<(float X, float Z, float R)> placed)
    {
        foreach (var g in Garages.Sites)
        {
            var c = new Vector3(g.Center.X - Origin.X, 0f, g.Center.Y - Origin.Z);
            if (!InZone(c, 0f)) continue; // (lo costruisce il pezzo che ne contiene il centro)
            const float W = GarageSite.Width, D = GarageSite.Depth, H = GarageSite.Height;
            const float DW = GarageSite.DoorWidth, DH = GarageSite.DoorHeight, T = 0.2f;
            var foot = Footprint.Box(new Vector2(c.X, c.Z), new Vector2(W * 0.5f, D * 0.5f), g.Yaw);
            float baseY = Corners(foot).Min(p => HeightLocal(p.X, p.Y));
            g.BaseY = baseY + 0.1f; // (il pavimento; serve alla schermata del garage)

            Matrix4x4 old = mb.Transform, oldGlow = glow.Transform;
            var frame = Matrix4x4.CreateRotationY(g.Yaw) * Matrix4x4.CreateTranslation(c.X, baseY, c.Z) * old;
            mb.Transform = glow.Transform = frame;
            mb.BeginObject();
            glow.BeginObject();

            // Pavimento e piazzale davanti (fino al marciapiede)
            mb.AddBox(new Vector3(0, 0.05f, 0), new Vector3(W, 0.1f, D), GarageFloor);
            mb.AddBox(new Vector3(0, 0.04f, D * 0.5f + 0.8f), new Vector3(W, 0.08f, 1.6f), GarageFloor * 1.12f);
            // Muri: fondo, fianchi, e davanti i due pilastri ai lati dell'ingresso con l'architrave sopra
            mb.AddBox(new Vector3(0, H * 0.5f, -D * 0.5f + T * 0.5f), new Vector3(W, H, T), GarageWall);
            foreach (float sx in new[] { -1f, 1f })
            {
                mb.AddBox(new Vector3(sx * (W * 0.5f - T * 0.5f), H * 0.5f, 0), new Vector3(T, H, D), GarageWall);
                float pillar = (W - DW) * 0.5f;
                mb.AddBox(new Vector3(sx * (W * 0.5f - pillar * 0.5f), H * 0.5f, D * 0.5f - T * 0.5f), new Vector3(pillar, H, T), GarageWall);
                // Fascia blu alla base, all'esterno
                mb.AddBox(new Vector3(sx * (W * 0.5f + 0.005f), 0.35f, 0), new Vector3(0.02f, 0.5f, D), GarageBand);
                mb.AddBox(new Vector3(sx * (W * 0.5f - pillar * 0.5f), 0.35f, D * 0.5f + 0.005f), new Vector3(pillar, 0.5f, 0.02f), GarageBand);
            }
            mb.AddBox(new Vector3(0, (DH + H) * 0.5f, D * 0.5f - T * 0.5f), new Vector3(DW, H - DH, T), GarageWall);
            // Tetto piano, un po' sporgente
            mb.AddBox(new Vector3(0, H + 0.08f, 0), new Vector3(W + 0.3f, 0.16f, D + 0.3f), GarageRoof);
            // Saracinesca arrotolata sotto l'architrave, con le guide ai lati dell'ingresso
            mb.AddBox(new Vector3(0, DH + 0.12f, D * 0.5f - T - 0.15f), new Vector3(DW, 0.26f, 0.3f), new Vector3(0.62f, 0.64f, 0.66f));
            foreach (float sx in new[] { -1f, 1f })
                mb.AddBox(new Vector3(sx * (DW * 0.5f - 0.03f), DH * 0.5f, D * 0.5f - T * 0.5f), new Vector3(0.06f, DH, T + 0.04f), new Vector3(0.5f, 0.52f, 0.55f));

            // Dentro: banco da lavoro sul fondo con il pannello degli attrezzi, gomme impilate, un fusto dell'olio
            mb.AddBox(new Vector3(-0.8f, 0.45f, -D * 0.5f + T + 0.35f), new Vector3(2.4f, 0.9f, 0.7f), new Vector3(0.45f, 0.30f, 0.18f));
            mb.AddBox(new Vector3(-0.8f, 1.6f, -D * 0.5f + T + 0.02f), new Vector3(2.2f, 1.0f, 0.04f), new Vector3(0.55f, 0.48f, 0.38f));
            for (int k = 0; k < 6; k++)
                mb.AddBox(new Vector3(-1.7f + k * 0.35f, 1.6f + (k % 2) * 0.2f, -D * 0.5f + T + 0.05f), new Vector3(0.06f, 0.35f, 0.04f), new Vector3(0.6f, 0.6f, 0.64f));
            for (int k = 0; k < 4; k++)
                mb.AddPrism(new Vector3(W * 0.5f - T - 0.55f, k * 0.24f + 0.1f, -D * 0.5f + T + 0.6f), 0.4f, 0.4f, 0.22f, 12, TyreBlack);
            mb.AddPrism(new Vector3(W * 0.5f - T - 0.45f, 0.1f, 0.6f), 0.28f, 0.28f, 0.85f, 10, new Vector3(0.72f, 0.16f, 0.12f));
            // La pedana girevole in mezzo (ferma: gira solo nella schermata del garage, dove la si ridisegna sopra)
            AddTurntable(mb, new Vector3(0f, 0.1f, GarageSite.TurntableZ));
            // Banco, gomme e fusto sono ostacoli anche loro
            var c2i = new Vector2(c.X, c.Z);
            AddBoxCollider(Footprint.Box(Footprint.ToWorld(c2i, g.Yaw, new Vector2(-0.8f, -D * 0.5f + T + 0.35f)), new Vector2(1.2f, 0.35f), g.Yaw));
            AddBoxCollider(Footprint.Box(Footprint.ToWorld(c2i, g.Yaw, new Vector2(W * 0.5f - T - 0.55f, -D * 0.5f + T + 0.6f)), new Vector2(0.4f, 0.4f), g.Yaw));
            AddBoxCollider(Footprint.Box(Footprint.ToWorld(c2i, g.Yaw, new Vector2(W * 0.5f - T - 0.45f, 0.6f)), new Vector2(0.28f, 0.28f), g.Yaw));
            glow.AddBox(new Vector3(0, H - 0.02f, 0), new Vector3(1.6f, 0.03f, 0.2f), new Vector3(0.95f, 0.97f, 1f)); // neon

            // Insegna sopra l'ingresso: pannello giallo (acceso di notte) con la chiave inglese blu, e cornice scura
            float signY = DH + (H - DH) * 0.5f, signZ = D * 0.5f + 0.06f;
            mb.AddBox(new Vector3(0, signY, D * 0.5f + 0.02f), new Vector3(DW + 0.5f, H - DH - 0.06f, 0.06f), WrenchBlue);
            glow.AddBox(new Vector3(0, signY, signZ), new Vector3(DW + 0.3f, H - DH - 0.2f, 0.04f), SignYellow);
            var facade = Matrix4x4.CreateTranslation(0f, signY, signZ + 0.03f) * frame;
            foreach (float sx in new[] { -1.15f, 1.15f })
                Wrench(mb, Matrix4x4.CreateRotationZ(sx * 0.4f) * Matrix4x4.CreateTranslation(sx, 0f, 0f) * facade, 0.62f, WrenchBlue);
            // Un'auto stilizzata al centro dell'insegna, tra le due chiavi
            mb.Transform = facade;
            mb.AddBox(new Vector3(0, -0.06f, 0.01f), new Vector3(1.0f, 0.2f, 0.02f), WrenchBlue);
            mb.AddBox(new Vector3(0, 0.1f, 0.01f), new Vector3(0.55f, 0.16f, 0.02f), WrenchBlue);
            foreach (float wx in new[] { -0.3f, 0.3f })
                mb.AddBox(new Vector3(wx, -0.17f, 0.01f), new Vector3(0.16f, 0.16f, 0.02f), WrenchBlue);
            mb.Transform = frame;

            // Sul tetto, grande, la chiave inglese gialla su fondo blu: si riconosce dalla visuale dall'alto
            var roof = Matrix4x4.CreateRotationX(-MathF.PI / 2f) * Matrix4x4.CreateTranslation(0f, H + 0.17f, 0f) * frame;
            mb.Transform = roof;
            mb.AddBox(new Vector3(0, 0, 0.01f), new Vector3(3.6f, 3.6f, 0.02f), WrenchBlue);
            Wrench(glow, Matrix4x4.CreateRotationZ(0.7f) * Matrix4x4.CreateTranslation(0f, 0f, 0.025f) * roof, 2.6f, SignYellow); // (accesa di notte)
            mb.Transform = frame;

            mb.EndObject(building: true);
            glow.EndObject(new Vector3(-W * 0.5f, 0f, -D * 0.5f), new Vector3(W * 0.5f, H + 0.3f, D * 0.5f), building: true);
            mb.Transform = old;
            glow.Transform = oldGlow;

            // Ostacoli: solo i muri (fondo, fianchi e i due pilastri ai lati dell'ingresso): dentro si entra in auto.
            // La pianta intera resta "edificio" per la camera (non ci entra) e per le trasparenze
            float pw = (W - DW) * 0.5f;
            var c2 = new Vector2(c.X, c.Z);
            foreach (var (local, half) in new[]
            {
                (new Vector2(0f, -D * 0.5f + T * 0.5f), new Vector2(W * 0.5f, T * 0.5f)),
                (new Vector2(W * 0.5f - T * 0.5f, 0f), new Vector2(T * 0.5f, D * 0.5f)),
                (new Vector2(-W * 0.5f + T * 0.5f, 0f), new Vector2(T * 0.5f, D * 0.5f)),
                (new Vector2(W * 0.5f - pw * 0.5f, D * 0.5f - T * 0.5f), new Vector2(pw * 0.5f, T * 0.5f)),
                (new Vector2(-W * 0.5f + pw * 0.5f, D * 0.5f - T * 0.5f), new Vector2(pw * 0.5f, T * 0.5f)),
            })
                AddBoxCollider(Footprint.Box(Footprint.ToWorld(c2, g.Yaw, local), half, g.Yaw));
            _buildings.Add(foot);
            _buildingTops.Add(baseY + H + 0.2f);
            placed.Add((c.X, c.Z, foot.Reach + 1.8f)); // (col piazzale davanti)
        }
    }

    /// <summary>
    /// La pedana girevole del meccanico, centrata in <paramref name="at"/> (sul pavimento): disco di lamiera con le
    /// scanalature (si vede girare) e il bordo a spicchi gialli e neri. Bassa: ci si sale in auto senza scalino.
    /// </summary>
    public static void AddTurntable(MeshBuilder mb, Vector3 at)
    {
        const float R = GarageSite.TurntableRadius;
        Matrix4x4 old = mb.Transform;
        var steel = new Vector3(0.58f, 0.60f, 0.63f);
        mb.AddPrism(at, R + 0.12f, R + 0.12f, 0.025f, 40, new Vector3(0.12f, 0.12f, 0.13f));
        for (int i = 0; i < 20; i++) // bordo a spicchi gialli e neri
        {
            float a = i * MathF.Tau / 20f;
            var p = at + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * (R + 0.02f);
            mb.Transform = Matrix4x4.CreateRotationY(-a) * Matrix4x4.CreateTranslation(p) * old;
            mb.AddBox(new Vector3(0, 0.028f, 0), new Vector3(0.16f, 0.008f, 0.5f), i % 2 == 0 ? new Vector3(0.95f, 0.78f, 0.15f) : new Vector3(0.1f, 0.1f, 0.1f));
        }
        mb.Transform = old;
        mb.AddPrism(at + new Vector3(0, 0.025f, 0), R - 0.1f, R - 0.1f, 0.006f, 40, steel);
        for (int i = 0; i < 8; i++) // scanalature
        {
            mb.Transform = Matrix4x4.CreateRotationY(i * MathF.PI / 8f) * Matrix4x4.CreateTranslation(at) * old;
            mb.AddBox(new Vector3(0, 0.032f, 0), new Vector3((R - 0.15f) * 2f, 0.003f, 0.05f), steel * 0.7f);
        }
        mb.Transform = old;
        mb.AddPrism(at + new Vector3(0, 0.031f, 0), 0.35f, 0.35f, 0.004f, 20, steel * 0.8f);
    }

    /// <summary>
    /// Chiave inglese piatta, lunga <paramref name="size"/>, nel piano XY di <paramref name="plane"/> (spessore lungo Z):
    /// manico, testa a forchetta in alto (due denti) e occhiello in basso.
    /// </summary>
    private static void Wrench(MeshBuilder mb, Matrix4x4 plane, float size, Vector3 color)
    {
        Matrix4x4 old = mb.Transform;
        mb.Transform = plane;
        float s = size, t = 0.02f;
        mb.AddBox(new Vector3(0, 0, 0), new Vector3(s * 0.14f, s * 0.7f, t), color);                 // manico
        foreach (float sx in new[] { -1f, 1f })                                                       // denti della forchetta
            mb.AddBox(new Vector3(sx * s * 0.11f, s * 0.42f, 0), new Vector3(s * 0.09f, s * 0.2f, t), color);
        mb.AddBox(new Vector3(0, s * 0.33f, 0), new Vector3(s * 0.31f, s * 0.08f, t), color);          // radice della testa
        mb.AddBox(new Vector3(0, -s * 0.38f, 0), new Vector3(s * 0.24f, s * 0.2f, t), color);           // occhiello
        mb.Transform = old;
    }
}
