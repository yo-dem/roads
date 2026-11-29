using System.Numerics;
using Roads.Rendering;

namespace Roads.World;

/// <summary>
/// La ferrovia nel pezzo di territorio: massicciata di pietrisco, traversine e rotaie (sulle strade solo le rotaie,
/// annegate nell'asfalto) e le stazioni con banchina, pensilina, cartello ed edificio. Ogni pezzetto di binario lo
/// disegna il pezzo in cui cade il suo punto di mezzo: niente doppioni né buchi sui bordi.
/// </summary>
public sealed partial class Zone
{
    private const float RailStep = 0.7f;
    private static readonly Vector3 Gravel = new(0.52f, 0.50f, 0.47f);
    private static readonly Vector3 Sleeper = new(0.32f, 0.24f, 0.18f);
    private static readonly Vector3 Steel = new(0.62f, 0.63f, 0.66f);
    private static readonly Vector3 PlatformStone = new(0.72f, 0.70f, 0.66f);
    private static readonly Vector3 SafetyLine = new(0.95f, 0.82f, 0.20f);

    /// <summary>Punto del binario alla distanza s, scostato verso destra (del verso di marcia), in coordinate locali.</summary>
    private Vector3 RailLocal(Railway rail, float s, float offset)
    {
        Vector2 c = rail.At(s), t = rail.Tangent(s);
        Vector2 p = c + new Vector2(-t.Y, t.X) * offset;
        return new Vector3(p.X - Origin.X, 0f, p.Y - Origin.Z);
    }

    private bool MidInZone(Railway rail, float s0, float s1) => InZone(RailLocal(rail, (s0 + s1) * 0.5f, 0f), 0f);

    /// <summary>Striscia lungo il binario tra s0 e s1, allo scostamento dato, alta <paramref name="top"/> sul terreno, con i fianchi.</summary>
    private void RailStrip(MeshBuilder mb, Railway rail, float s0, float s1, float offset, float width, float top, float sideDrop,
                           Vector3 color, Vector3 side)
    {
        Vector3 a0 = RailLocal(rail, s0, offset - width * 0.5f), a1 = RailLocal(rail, s0, offset + width * 0.5f);
        Vector3 b0 = RailLocal(rail, s1, offset - width * 0.5f), b1 = RailLocal(rail, s1, offset + width * 0.5f);
        float ya = HeightLocal((a0.X + a1.X) * 0.5f, (a0.Z + a1.Z) * 0.5f) + top;
        float yb = HeightLocal((b0.X + b1.X) * 0.5f, (b0.Z + b1.Z) * 0.5f) + top;
        RailStripAt(mb, rail, s0, s1, offset, width, ya, yb, sideDrop, color, side);
    }

    /// <summary>Come <see cref="RailStrip"/>, ma alle quote date (sulla sopraelevata); con <paramref name="under"/> anche la faccia di sotto.</summary>
    private void RailStripAt(MeshBuilder mb, Railway rail, float s0, float s1, float offset, float width, float ya, float yb,
                             float sideDrop, Vector3 color, Vector3 side, bool under = false)
    {
        Vector3 a0 = RailLocal(rail, s0, offset - width * 0.5f), a1 = RailLocal(rail, s0, offset + width * 0.5f);
        Vector3 b0 = RailLocal(rail, s1, offset - width * 0.5f), b1 = RailLocal(rail, s1, offset + width * 0.5f);
        a0.Y = a1.Y = ya;
        b0.Y = b1.Y = yb;
        var down = new Vector3(0, sideDrop, 0);
        mb.AddQuad(a1, b1, b0, a0, color);
        mb.AddQuad(a0 - down, b0 - down, b0, a0, side);
        mb.AddQuad(b1 - down, a1 - down, a1, b1, side);
        mb.AddQuad(b0 - down, a0 - down, a0, b0, side); // l'altra faccia (si vede da entrambi i lati)
        mb.AddQuad(a1 - down, b1 - down, b1, a1, side);
        if (under) mb.AddQuad(a0 - down, b0 - down, b1 - down, a1 - down, side * 0.8f);
    }

    /// <summary>Il binario nel pezzo.</summary>
    private void BuildRail(MeshBuilder mb)
    {
        var rail = Railway.Current;
        if (!rail.Exists) return;
        // Il binario passa di qui? (controllo veloce al centro e agli angoli allargati)
        bool near = false;
        foreach (var (dx, dz) in new[] { (0f, 0f), (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f), (0f, 1f), (0f, -1f), (1f, 0f), (-1f, 0f) })
            if (rail.Distance(Origin.X + dx * Half * 0.75f, Origin.Z + dz * Half * 0.75f) < Half * 0.6f) near = true;
        if (!near && !rail.Points.Any(p => MathF.Abs(p.X - Origin.X) <= Half && MathF.Abs(p.Y - Origin.Z) <= Half)) return;

        int n = (int)MathF.Ceiling(rail.Length / RailStep);
        float step = rail.Length / n;
        for (int k = 0; k < n; k++)
        {
            float s0 = k * step, s1 = s0 + step;
            if (!MidInZone(rail, s0, s1)) continue;
            Vector3 mid = RailLocal(rail, (s0 + s1) * 0.5f, 0f);
            if (rail.Deck((s0 + s1) * 0.5f) > 0f)
            {
                BuildViaduct(mb, rail, s0, s1);
                continue;
            }
            if (HeightLocal(mid.X, mid.Z) < WaterY + 0.15f) continue;
            bool onRoad = PathDistance(mid.X, mid.Z) < PathHalf + 0.4f;
            if (onRoad)
            {
                // Sulla strada: solo le rotaie, appena sopra l'asfalto
                foreach (float g in new[] { -Railway.Gauge, Railway.Gauge })
                    RailStrip(mb, rail, s0, s1, g, 0.1f, PathRaise + 0.035f, 0.04f, Steel * 1.1f, Steel * 0.7f);
                continue;
            }
            RailStrip(mb, rail, s0, s1, 0f, Railway.BallastHalf * 2f, Railway.BallastTop, Railway.BallastTop + 0.08f, Gravel, Gravel * 0.82f);
            // Traversina (una per passo) e rotaie
            Vector3 sc = RailLocal(rail, s0 + step * 0.5f, 0f);
            Vector2 t = rail.Tangent(s0 + step * 0.5f);
            sc.Y = HeightLocal(sc.X, sc.Z) + Railway.BallastTop + 0.03f;
            Matrix4x4 old = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationY(MathF.Atan2(t.X, t.Y)) * Matrix4x4.CreateTranslation(sc) * old;
            mb.AddBox(Vector3.Zero, new Vector3(1.55f, 0.07f, 0.24f), Sleeper);
            mb.Transform = old;
            foreach (float g in new[] { -Railway.Gauge, Railway.Gauge })
                RailStrip(mb, rail, s0, s1, g, 0.09f, Railway.RailTop, Railway.RailTop - Railway.BallastTop, Steel * 1.1f, Steel * 0.7f);
        }
    }

    private static readonly Vector3 Concrete = new(0.70f, 0.68f, 0.64f);
    private static readonly Vector3 Embankment = new(0.50f, 0.46f, 0.38f);

    /// <summary>
    /// Un passo di binario in alto: sulle rampe un terrapieno col muro di sostegno, più su l'impalcato di cemento coi
    /// parapetti (con la faccia di sotto: ci si passa sotto). Sopra, massicciata, traversina e rotaie come a terra.
    /// </summary>
    private void BuildViaduct(MeshBuilder mb, Railway rail, float s0, float s1)
    {
        float GroundAt(float s)
        {
            var p = RailLocal(rail, s, 0f);
            return HeightLocal(p.X, p.Z);
        }
        float ya = rail.Bed(s0, GroundAt(s0)), yb = rail.Bed(s1, GroundAt(s1));
        float sm = (s0 + s1) * 0.5f, lift = rail.Lift(sm);
        if (lift < 1.5f)
        {
            // Rampa bassa: terrapieno con i fianchi di cemento fino a terra
            RailStripAt(mb, rail, s0, s1, 0f, Railway.DeckHalf * 2f, ya, yb, lift + 0.4f, Concrete * 0.95f, Embankment);
        }
        else
        {
            RailStripAt(mb, rail, s0, s1, 0f, Railway.DeckHalf * 2f, ya, yb, Railway.DeckThick, Concrete, Concrete * 0.78f, under: true);
            // Trave sotto l'impalcato (più stretta): da sotto si vede lo spessore
            RailStripAt(mb, rail, s0, s1, 0f, Railway.DeckHalf * 1.1f, ya - Railway.DeckThick, yb - Railway.DeckThick, 0.35f,
                        Concrete * 0.85f, Concrete * 0.7f, under: true);
        }
        foreach (float side in new[] { -1f, 1f })
            RailStripAt(mb, rail, s0, s1, side * (Railway.DeckHalf - 0.09f), 0.18f, ya + 0.5f, yb + 0.5f, 0.5f, Concrete * 1.05f, Concrete * 0.85f);
        RailStripAt(mb, rail, s0, s1, 0f, Railway.BallastHalf * 2f, ya + Railway.BallastTop, yb + Railway.BallastTop, Railway.BallastTop,
                    Gravel, Gravel * 0.82f);
        Vector3 sc = RailLocal(rail, sm, 0f);
        Vector2 t = rail.Tangent(sm);
        sc.Y = (ya + yb) * 0.5f + Railway.BallastTop + 0.03f;
        Matrix4x4 old = mb.Transform;
        mb.Transform = Matrix4x4.CreateRotationY(MathF.Atan2(t.X, t.Y)) * Matrix4x4.CreateTranslation(sc) * old;
        mb.AddBox(Vector3.Zero, new Vector3(1.55f, 0.07f, 0.24f), Sleeper);
        mb.Transform = old;
        foreach (float g in new[] { -Railway.Gauge, Railway.Gauge })
            RailStripAt(mb, rail, s0, s1, g, 0.09f, ya + Railway.RailTop, yb + Railway.RailTop, Railway.RailTop - Railway.BallastTop,
                        Steel * 1.1f, Steel * 0.7f);
    }

    /// <summary>I piloni della sopraelevata che cadono nel pezzo: dal terreno (o dal fondo del fiume) all'impalcato.</summary>
    private void BuildPillars(MeshBuilder mb)
    {
        var rail = Railway.Current;
        if (!rail.HasViaduct) return;
        foreach (var pl in rail.Pillars)
        {
            var p = new Vector3(pl.Pos.X - Origin.X, 0f, pl.Pos.Y - Origin.Z);
            if (!InZone(p, 0f)) continue;
            float ground = MathF.Min(HeightLocal(p.X, p.Z), 0f) - 0.4f;
            float top = rail.Bed(pl.S, HeightLocal(p.X, p.Z)) - Railway.DeckThick - 0.35f;
            if (top <= ground + 0.5f) continue;
            Vector2 t = rail.Tangent(pl.S);
            Matrix4x4 old = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationY(MathF.Atan2(t.X, t.Y)) * Matrix4x4.CreateTranslation(p.X, 0f, p.Z) * old;
            mb.BeginObject();
            float h = top - ground;
            mb.AddBox(new Vector3(0f, ground + h * 0.5f, 0f), new Vector3(Railway.PillarHalf * 2f, h, Railway.PillarHalf * 2f), Concrete * 0.92f);
            // Pulvino in cima, largo quanto la trave
            mb.AddBox(new Vector3(0f, top - 0.2f, 0f), new Vector3(Railway.DeckHalf * 1.5f, 0.4f, Railway.PillarHalf * 2.4f), Concrete * 0.86f);
            mb.EndObject();
            mb.Transform = old;
        }
    }

    /// <summary>
    /// L'insegna del fabbricato viaggiatori, dipinta sulle due falde del tetto: un grande riquadro blu col treno bianco
    /// visto di fronte, lo stesso simbolo delle mappe (si riconosce dall'alto, dai binari e dal piazzale). Il treno è
    /// nella mesh luminosa: di notte si accende. Sfuma insieme al fabbricato (stesso ingombro).
    /// </summary>
    private static void StationRoofSign(MeshBuilder mb, MeshBuilder glow, Vector3 basePos, float yaw)
    {
        const float W = 7.2f, D = 4.4f, H = 2.7f;
        // Il tetto come lo fa BuildBuilding (Gable col colmo lungo x): falda da z = ±hz in gronda a z = 0 al colmo
        float hz = D * 0.5f + 0.25f, rise = 0.55f + D * 0.22f;
        float slope = MathF.Atan2(rise, hz);
        Matrix4x4 old = mb.Transform, oldGlow = glow.Transform, building = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(basePos);
        mb.Transform = glow.Transform = building;
        Vector3 boundsMin = new(-W * 0.5f, -0.6f, -D * 0.5f), boundsMax = new(W * 0.5f, H + rise + 0.3f, D * 0.5f);
        mb.BeginObject();
        glow.BeginObject();
        const float u = 0.135f; // metri per unità del simbolo (lo stesso disegno di StationIcon)
        foreach (float side in new[] { -1f, 1f })
        {
            // Sistema della falda: y lungo la normale, z in discesa verso la gronda; il colmo è "in alto" nel disegno
            var onRoof = Matrix4x4.CreateRotationX(side * slope)
                       * Matrix4x4.CreateTranslation(0f, H + rise * 0.5f, side * hz * 0.5f) * building;
            mb.Transform = glow.Transform = onRoof;
            mb.AddBox(new Vector3(0f, 0.03f, 0f), new Vector3(2.2f, 0.06f, 1.95f), SignWhite * 0.9f); // cornice
            mb.AddBox(new Vector3(0f, 0.04f, 0f), new Vector3(2.0f, 0.06f, 1.75f), SignBlue);
            void Box(float x0, float y0, float x1, float y1, Vector3 c, MeshBuilder into, float top) =>
                into.AddBox(new Vector3((x0 + x1) * 0.5f * u, top, side * (y0 + y1) * 0.5f * u),
                            new Vector3((x1 - x0) * u, 0.01f, (y1 - y0) * u), c);
            const float Paint = 0.075f, Over = 0.085f;
            Box(-3.6f, -5.2f, 3.6f, 2.6f, SignWhite, glow, Paint);   // cassa
            Box(-2.7f, -4.2f, 2.7f, -1.6f, SignBlue, mb, Over);      // parabrezza
            Box(-2.6f, 0f, -1.4f, 1.2f, SignBlue, mb, Over);         // fari
            Box(1.4f, 0f, 2.6f, 1.2f, SignBlue, mb, Over);
            Box(-3f, 3.4f, -1.6f, 4.4f, SignWhite, glow, Paint);     // carrelli
            Box(1.6f, 3.4f, 3f, 4.4f, SignWhite, glow, Paint);
            Box(-4.6f, 5f, 4.6f, 5.8f, SignWhite, glow, Paint);      // binario
        }
        mb.Transform = glow.Transform = building;
        mb.EndObject(boundsMin, boundsMax, building: true);
        glow.EndObject(boundsMin, boundsMax, building: true);
        mb.Transform = old;
        glow.Transform = oldGlow;
    }

    /// <summary>Le stazioni del pezzo: banchina, pensilina con panchina, cartello col fondo blu e un edificio.</summary>
    private void BuildStations(MeshBuilder mb, MeshBuilder glow, Random rng, List<(float X, float Z, float R)> placed)
    {
        var rail = Railway.Current;
        foreach (var st in rail.Stations)
        {
            float off = st.Side * (Railway.BallastHalf + 0.2f + Railway.PlatformWidth * 0.5f);
            float H = st.HalfLength;
            // Banchina (a pezzetti, ognuno nel suo pezzo di territorio). Il piano è orizzontale in larghezza, alla quota
            // del terreno sulla mezzeria più l'altezza della banchina: la stessa che usa chi ci cammina (Railway.PlatformTop).
            // I fianchi scendono fino sotto il punto più basso del terreno lì sotto, le teste chiudono le due estremità.
            float halfW = Railway.PlatformWidth * 0.5f;
            float Top(float s) { var c = RailLocal(rail, s, off); return HeightLocal(c.X, c.Z) + Railway.PlatformHeight; }
            float Low(float s)
            {
                float low = float.MaxValue;
                foreach (float o in new[] { off - halfW, off, off + halfW })
                {
                    var p = RailLocal(rail, s, o);
                    low = MathF.Min(low, HeightLocal(p.X, p.Z));
                }
                return low - 0.15f;
            }
            float edge = st.Side * (Railway.BallastHalf + 0.2f + 0.22f);
            for (float s = st.S - H; s < st.S + H - 0.01f; s += 1f)
            {
                float s1 = MathF.Min(s + 1f, st.S + H);
                if (!MidInZone(rail, s, s1)) continue;
                float ya = Top(s), yb = Top(s1);
                float drop = MathF.Max(ya - Low(s), yb - Low(s1));
                RailStripAt(mb, rail, s, s1, off, Railway.PlatformWidth, ya, yb, drop, PlatformStone, PlatformStone * 0.78f);
                // La linea gialla appena sopra il piano della banchina (non alla quota del terreno sotto di lei, più bassa)
                RailStripAt(mb, rail, s, s1, edge, 0.12f, ya + 0.012f, yb + 0.012f, 0.012f, SafetyLine, SafetyLine);
                // Teste della banchina
                foreach (var (sc, y, outward) in new[] { (s, ya, -1f), (s1, yb, 1f) })
                {
                    if (outward < 0f ? s > st.S - H + 0.01f : s1 < st.S + H - 0.01f) continue;
                    Vector3 p0 = RailLocal(rail, sc, off - halfW), p1 = RailLocal(rail, sc, off + halfW);
                    p0.Y = p1.Y = y;
                    var down = new Vector3(0f, drop, 0f);
                    mb.AddQuad(p0 - down, p1 - down, p1, p0, PlatformStone * 0.85f);
                    mb.AddQuad(p1 - down, p0 - down, p0, p1, PlatformStone * 0.85f);
                }
            }
            // (Sulla banchina si sale a piedi, vedi PathLift; le auto no, vedi Railway.OnPlatform in Car)

            // Pensilina con panchina, a metà banchina
            var mid = RailLocal(rail, st.S, off);
            Vector2 t = rail.Tangent(st.S);
            float yaw = MathF.Atan2(t.X, t.Y);
            if (InZone(mid, 0f)) // (anche vicino al bordo del pezzo: lo costruisce il pezzo che ne contiene il centro)
            {
                // Pensilina, panchina e cartello sul lato della banchina lontano dai binari: lungo il treno si passa e si sale
                float back = -st.Side; // (nel sistema ruotato di yaw +x è dalla parte opposta a RailLocal)
                float y = HeightLocal(mid.X, mid.Z) + Railway.PlatformHeight;
                Matrix4x4 old = mb.Transform;
                mb.Transform = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(mid.X, y, mid.Z) * old;
                mb.BeginObject();
                foreach (float z in new[] { -2.6f, 2.6f })
                    mb.AddPrism(new Vector3(back * 0.45f, 0, z), 0.05f, 0.05f, 2.0f, 6, Pole);
                mb.AddBox(new Vector3(back * 0.15f, 2.05f, 0), new Vector3(1.6f, 0.1f, 6.2f), new Vector3(0.30f, 0.42f, 0.36f));
                {
                    // La panchina, rivolta verso i binari (ci si siede ad aspettare il treno)
                    var keep = mb.Transform;
                    mb.Transform = Matrix4x4.CreateRotationY(-back * MathF.PI / 2f) * Matrix4x4.CreateTranslation(back * 0.55f, 0f, 0f) * keep;
                    BenchModel(mb, Vector3.Zero, 2.0f);
                    mb.Transform = keep;
                }
                // Cartello della stazione: fondo blu con una riga bianca, su due paletti
                foreach (float z in new[] { 4.4f, 5.6f })
                    mb.AddPrism(new Vector3(back * 0.6f, 0, z), 0.03f, 0.03f, 1.5f, 6, Pole);
                mb.AddBox(new Vector3(back * 0.6f, 1.45f, 5f), new Vector3(0.04f, 0.38f, 1.5f), SignBlue);
                mb.AddBox(new Vector3(back * 0.6f - back * 0.03f, 1.45f, 5f), new Vector3(0.02f, 0.08f, 1.2f), SignWhite);
                // Come le case: a piedi resta solida (sbiadisce solo se la camera ci finisce dentro), in auto sbiadisce se copre
                mb.EndObject(building: true);
                mb.Transform = old;
                // Ostacoli come le case: la metà della banchina lontana dai binari sotto la pensilina (pali e panchina)
                // e il cartello; resta libera la striscia lungo i binari per camminare e salire sul treno
                var at = new Vector2(mid.X, mid.Z);
                foreach (var (local, half, top) in new[]
                {
                    (new Vector2(back * 0.55f, 0f), new Vector2(0.35f, 2.7f), 2.1f),
                    (new Vector2(back * 0.6f, 5f), new Vector2(0.12f, 0.8f), 1.65f),
                })
                {
                    var foot = Footprint.Box(Footprint.ToWorld(at, yaw, local), half, yaw);
                    AddBoxCollider(foot);
                    _buildings.Add(foot);
                    _buildingTops.Add(y + top);
                }
            }

            // Fabbricato viaggiatori dietro la banchina, rivolto verso i binari (posto scelto da Railway)
            if (st.BuildingPos is { } bw)
            {
                var b = new Vector3(bw.X - Origin.X, 0f, bw.Y - Origin.Z);
                if (!InZone(b, 0f)) continue;
                var foot = Footprint.Box(new Vector2(b.X, b.Z), new Vector2(RailStation.BuildingHalfLength, RailStation.BuildingHalfDepth), st.BuildingYaw);
                float baseY = Corners(foot).Min(p => HeightLocal(p.X, p.Y));
                BuildBuilding(mb, glow, rng, new Vector3(b.X, baseY, b.Z), st.BuildingYaw, 7.2f, 4.4f, 2.7f, false, new Vector3(0.93f, 0.84f, 0.62f));
                StationRoofSign(mb, glow, new Vector3(b.X, baseY, b.Z), st.BuildingYaw);
                AddBoxCollider(foot);
                _buildings.Add(foot);
                _buildingTops.Add(baseY + 2.7f + 1.8f); // tetto compreso
                placed.Add((b.X, b.Z, foot.Reach));
            }
        }
    }
}
