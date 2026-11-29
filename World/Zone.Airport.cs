using System.Numerics;
using Roads.Rendering;

namespace Roads.World;

/// <summary>
/// L'aeroporto nel pezzo (il posto e la pianta li decide <see cref="Airport"/>): tutto si disegna nelle coordinate
/// dell'aeroporto, e ogni pezzetto lo disegna il pezzo di territorio in cui cade il suo centro. Piste con le strisce,
/// via di rullaggio e raccordi gialli, piazzale, parcheggio, hangar ad arco con gli aerei dentro, terminal, torre di
/// controllo, manica a vento, recinzione col cancello, e gli aerei a elica (monomotore ad ala alta, bimotore ad ala
/// bassa) dentro e fuori dagli hangar. Muri, aerei e recinzione sono ostacoli (registrati in ogni pezzo che toccano).
/// </summary>
public sealed partial class Zone
{
    private static readonly Vector3 RunwayAsphalt = new(0.24f, 0.25f, 0.27f);
    private static readonly Vector3 TaxiAsphalt = new(0.30f, 0.31f, 0.33f);
    private static readonly Vector3 ApronConcrete = new(0.62f, 0.62f, 0.60f);
    private static readonly Vector3 MarkWhite = new(0.94f, 0.94f, 0.92f);
    private static readonly Vector3 MarkYellow = new(0.96f, 0.78f, 0.16f);
    private static readonly Vector3 HangarMetal = new(0.66f, 0.70f, 0.72f);
    private static readonly Vector3 HangarDoor = new(0.52f, 0.58f, 0.62f);
    private static readonly Vector3 FenceWire = new(0.42f, 0.45f, 0.47f);
    private static readonly Vector3 Dark = new(0.16f, 0.16f, 0.18f);

    private Airport? _ap;
    private Matrix4x4 _apFrame;

    /// <summary>Un punto dell'aeroporto (locale) cade in questo pezzo?</summary>
    private bool Mine(Vector2 local)
    {
        var w = _ap!.World(local);
        return InZone(new Vector3(w.X - Origin.X, 0f, w.Y - Origin.Z), 0f);
    }

    private void BuildAirport(MeshBuilder mb, MeshBuilder glow)
    {
        if (Airport.Current is not { } ap) return;
        // Il pezzo tocca l'aeroporto? (il suo centro entro la diagonale dell'aeroporto + mezzo pezzo)
        if (ap.Outside(new Vector2(Origin.X, Origin.Z)) > Half * 1.5f) return;
        _ap = ap;
        Matrix4x4 old = mb.Transform, oldGlow = glow.Transform;
        _apFrame = Matrix4x4.CreateRotationY(ap.Yaw) * Matrix4x4.CreateTranslation(ap.Center.X - Origin.X, ap.BaseY, ap.Center.Y - Origin.Z) * old;
        mb.Transform = glow.Transform = _apFrame;

        // --- A terra: piste, rullaggio, piazzale, parcheggio, vie interne
        for (int i = 0; i < Airport.Runways.Length; i++)
        {
            var (c, a, len, w) = Airport.Runways[i];
            float y = i == 2 ? 0.036f : 0.03f; // la pista di traverso sta sopra le altre dove si incrociano
            Flat(mb, c, a, len, w, y, RunwayAsphalt, 0.08f);
            Vector2 u = new(MathF.Cos(a), MathF.Sin(a)), v = new(-u.Y, u.X);
            foreach (float side in new[] { -1f, 1f })
                Flat(mb, c + v * side * (w * 0.5f - 0.3f), a, len - 1f, 0.22f, y + 0.004f, MarkWhite); // bordi
            for (float s = -len * 0.5f + 12f; s < len * 0.5f - 12f; s += 6f)                         // mezzeria
                Flat(mb, c + u * (s + 1.5f), a, 3f, 0.28f, y + 0.004f, MarkWhite);
            foreach (float end in new[] { -1f, 1f })                                                // soglie
                for (int b = 0; b < 6; b++)
                {
                    float across = (b - 2.5f) * w / 7f;
                    Flat(mb, c + u * end * (len * 0.5f - 4f) + v * across, a, 5f, 0.45f, y + 0.004f, MarkWhite);
                }
        }
        var taxiC = new Vector2((Airport.TaxiFrom + Airport.TaxiTo) * 0.5f, Airport.TaxiZ);
        Flat(mb, taxiC, 0f, Airport.TaxiTo - Airport.TaxiFrom + Airport.TaxiHalf * 2f, Airport.TaxiHalf * 2f, 0.024f, TaxiAsphalt);
        Flat(mb, taxiC, 0f, Airport.TaxiTo - Airport.TaxiFrom, 0.18f, 0.028f, MarkYellow);
        float linkLen = Airport.Runways[0].Center.Y - Airport.Runways[0].Width * 0.5f - Airport.TaxiZ;
        foreach (float x in Airport.TaxiLinks)
        {
            var lc = new Vector2(x, Airport.TaxiZ + linkLen * 0.5f);
            Flat(mb, lc, MathF.PI / 2f, linkLen + 0.5f, Airport.TaxiHalf * 2f, 0.024f, TaxiAsphalt);
            Flat(mb, lc, MathF.PI / 2f, linkLen, 0.18f, 0.028f, MarkYellow);
        }
        Flat(mb, (Airport.Apron.Min + Airport.Apron.Max) * 0.5f, 0f, Airport.Apron.Max.X - Airport.Apron.Min.X, Airport.Apron.Max.Y - Airport.Apron.Min.Y, 0.02f, ApronConcrete, 0.1f);
        Rect(mb, Airport.Parking, 0.018f, TaxiAsphalt);
        for (float x = Airport.Parking.Min.X + 3f; x < Airport.Parking.Max.X - 1f; x += 3f) // stalli
            foreach (float z in new[] { Airport.Parking.Min.Y + 2.6f, Airport.Parking.Max.Y - 2.6f })
                Flat(mb, new Vector2(x, z), MathF.PI / 2f, 4.8f, 0.14f, 0.022f, MarkWhite);
        foreach (var lane in Airport.Lanes) Rect(mb, lane, 0.022f, TaxiAsphalt);
        // Le linee gialle che portano ogni aereo parcheggiato fuori alla via di rullaggio
        foreach (var p in ap.Planes)
            if (p.At.Y > Airport.Apron.Min.Y + 2f)
                Flat(mb, new Vector2(p.At.X, (p.At.Y + Airport.TaxiZ) * 0.5f), MathF.PI / 2f, Airport.TaxiZ - p.At.Y, 0.16f, 0.026f, MarkYellow);

        // --- Costruzioni
        foreach (var (c, h) in Airport.Hangars) Hangar(mb, glow, c, h);
        AirTerminal(mb, glow);
        AirTower(mb, glow);
        Windsock(mb, new Vector2(Airport.MaxX - 14f, (Airport.Runways[0].Center.Y + Airport.Runways[1].Center.Y) * 0.5f));
        AirFence(mb);

        // --- Gli aerei
        foreach (var p in ap.Planes) Plane(mb, glow, p);

        // --- Tutto il resto: officina, depositi, carburante, luci, segnaletica, verde
        AirportDetails(mb, glow);

        mb.Transform = old;
        glow.Transform = oldGlow;
        _ap = null;
    }

    /// <summary>
    /// Una superficie piatta (rettangolo di centro <paramref name="c"/>, direzione <paramref name="angle"/> da +X,
    /// lunga e larga), alla quota <paramref name="y"/>: a quadrotti di 4 unità, ognuno nel pezzo in cui cade.
    /// </summary>
    private void Flat(MeshBuilder mb, Vector2 c, float angle, float len, float wid, float y, Vector3 color, float jitter = 0f)
    {
        Vector2 u = new(MathF.Cos(angle), MathF.Sin(angle)), v = new(-u.Y, u.X);
        int nu = Math.Max(1, (int)MathF.Ceiling(len / 4f)), nv = Math.Max(1, (int)MathF.Ceiling(wid / 4f));
        float cu = len / nu, cv = wid / nv;
        for (int i = 0; i < nu; i++)
            for (int j = 0; j < nv; j++)
            {
                Vector2 at = c + u * (-len * 0.5f + (i + 0.5f) * cu) + v * (-wid * 0.5f + (j + 0.5f) * cv);
                if (!Mine(at)) continue;
                mb.Transform = Matrix4x4.CreateRotationY(-angle) * Matrix4x4.CreateTranslation(at.X, y, at.Y) * _apFrame;
                // (con jitter ogni lastra ha la sua sfumatura: asfalto e cemento non sono mai tutti uguali)
                float tint = jitter > 0f ? 1f + (Noise.Hash01((int)MathF.Round(at.X * 4f), (int)MathF.Round(at.Y * 4f), 57) - 0.5f) * jitter : 1f;
                mb.AddBox(Vector3.Zero, new Vector3(cu + 0.02f, 0.012f, cv + 0.02f), color * tint);
            }
        mb.Transform = _apFrame;
    }

    private void Rect(MeshBuilder mb, (Vector2 Min, Vector2 Max) r, float y, Vector3 color) =>
        Flat(mb, (r.Min + r.Max) * 0.5f, 0f, r.Max.X - r.Min.X, r.Max.Y - r.Min.Y, y, color);

    /// <summary>
    /// Un ostacolo rettangolare dell'aeroporto (locale: centro, mezze misure, angolo da +X): registrato in ogni pezzo
    /// che tocca; con <paramref name="top"/> conta anche come edificio (la camera non ci entra).
    /// </summary>
    private void AirBox(Vector2 c, Vector2 half, float angle, float? top = null)
    {
        var w = _ap!.World(c);
        var local = new Vector2(w.X - Origin.X, w.Y - Origin.Z);
        float reach = half.Length();
        if (MathF.Abs(local.X) > Half + reach + 1f || MathF.Abs(local.Y) > Half + reach + 1f) return;
        // L'angolo locale si somma alla rotazione dell'aeroporto (Footprint ruota come CreateRotationY)
        var foot = Footprint.Box(local, half, _ap.Yaw - angle);
        AddBoxCollider(foot);
        if (top is { } t && Mine(c))
        {
            _buildings.Add(foot);
            _buildingTops.Add(_ap.BaseY + t);
        }
    }

    // ------------------------------------------------------------------ costruzioni

    /// <summary>Hangar ad arco di lamiera: aperto sul piazzale (+Z), con le porte scorrevoli accostate ai lati.</summary>
    private void Hangar(MeshBuilder mb, MeshBuilder glow, Vector2 c, Vector2 h)
    {
        const float T = 0.25f, H = Airport.HangarHeight;
        // Ostacoli: i muri (fondo e fianchi) e le porte accostate; dentro si entra
        AirBox(c + new Vector2(0f, -h.Y + T * 0.5f), new Vector2(h.X, T * 0.5f), 0f, H);
        foreach (float sx in new[] { -1f, 1f })
            AirBox(c + new Vector2(sx * (h.X - T * 0.5f), 0f), new Vector2(T * 0.5f, h.Y), 0f);
        if (!Mine(c)) return;
        mb.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        glow.Transform = mb.Transform;
        mb.BeginObject();
        glow.BeginObject();
        mb.AddBox(new Vector3(0, 0.03f, 0), new Vector3(h.X * 2f, 0.04f, h.Y * 2f), ApronConcrete * 0.92f); // pavimento
        float wall = H * 0.55f;
        mb.AddBox(new Vector3(0, wall * 0.5f, -h.Y + T * 0.5f), new Vector3(h.X * 2f, wall, T), HangarMetal);
        foreach (float sx in new[] { -1f, 1f })
            mb.AddBox(new Vector3(sx * (h.X - T * 0.5f), wall * 0.5f, 0), new Vector3(T, wall, h.Y * 2f), HangarMetal * 0.95f);
        // Tetto ad arco: spicchi da un fianco all'altro, a tutta lunghezza
        const int Seg = 8;
        for (int k = 0; k < Seg; k++)
        {
            float a0 = MathF.PI * k / Seg, a1 = MathF.PI * (k + 1) / Seg;
            Vector3 P(float a, float z) => new(h.X * MathF.Cos(a), wall + (H - wall) * MathF.Sin(a), z);
            var col = HangarMetal * (0.85f + 0.12f * MathF.Sin(a0 + 0.3f));
            mb.AddQuad(P(a0, h.Y), P(a1, h.Y), P(a1, -h.Y), P(a0, -h.Y), col);
            mb.AddQuad(P(a0, -h.Y), P(a1, -h.Y), P(a1, h.Y), P(a0, h.Y), col * 0.8f); // (dentro)
            // Le due facce ad arco: il fondo chiuso, il davanti aperto sotto (solo la lunetta sopra la porta)
            foreach (float z in new[] { -h.Y, h.Y })
            {
                Vector3 m = new(0f, wall, z);
                mb.AddTriangle(m, P(a0, z), P(a1, z), HangarMetal * 0.9f);
                mb.AddTriangle(m, P(a1, z), P(a0, z), HangarMetal * 0.9f);
            }
        }
        // Porte scorrevoli aperte, accostate ai fianchi, e la fascia col numero sopra l'apertura
        foreach (float sx in new[] { -1f, 1f })
            mb.AddBox(new Vector3(sx * (h.X - 1.1f), wall * 0.5f, h.Y + 0.15f), new Vector3(2f, wall, 0.12f), HangarDoor);
        mb.AddBox(new Vector3(0, wall + 0.05f, h.Y + 0.05f), new Vector3(h.X * 2f, 0.3f, 0.1f), MarkYellow);
        glow.AddBox(new Vector3(0, H - 0.3f, 0), new Vector3(2.2f, 0.05f, 0.4f), new Vector3(0.95f, 0.97f, 1f)); // luce
        HangarInterior(mb, h, (int)(c.X * 10f));
        mb.EndObject(building: true);
        glow.EndObject(new Vector3(-h.X, 0f, -h.Y), new Vector3(h.X, H, h.Y), building: true);
        mb.Transform = glow.Transform = _apFrame;
    }

    /// <summary>Il terminal: basso e lungo, vetrate a nastro, tetto piano con la fascia blu, la pensilina sull'ingresso.</summary>
    private void AirTerminal(MeshBuilder mb, MeshBuilder glow)
    {
        var (c, h) = Airport.Terminal;
        const float H = 3.6f;
        AirBox(c, h, 0f, H + 0.4f);
        if (!Mine(c)) return;
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.BeginObject();
        glow.BeginObject();
        var wall = new Vector3(0.90f, 0.90f, 0.86f);
        mb.AddBox(new Vector3(0, H * 0.5f, 0), new Vector3(h.X * 2f, H, h.Y * 2f), wall);
        mb.AddBox(new Vector3(0, H + 0.2f, 0), new Vector3(h.X * 2f + 0.3f, 0.4f, h.Y * 2f + 0.3f), GarageBand);
        foreach (float sz in new[] { -1f, 1f })
        {
            // Vetrate: accese di notte
            glow.AddBox(new Vector3(0, H * 0.55f, sz * (h.Y + 0.02f)), new Vector3(h.X * 2f - 1.2f, 1.4f, 0.04f), LitWindow);
            mb.AddBox(new Vector3(0, H * 0.55f - 0.75f, sz * (h.Y + 0.03f)), new Vector3(h.X * 2f - 1.2f, 0.08f, 0.05f), Dark);
        }
        // Ingresso verso il parcheggio (-Z), con la pensilina
        mb.AddBox(new Vector3(0, 1.1f, -h.Y - 0.04f), new Vector3(2.4f, 2.2f, 0.08f), Glass);
        mb.AddBox(new Vector3(0, 2.6f, -h.Y - 1.2f), new Vector3(5f, 0.15f, 2.4f), GarageBand);
        foreach (float sx in new[] { -2.2f, 2.2f })
            mb.AddBox(new Vector3(sx, 1.3f, -h.Y - 2.2f), new Vector3(0.15f, 2.6f, 0.15f), Pole);
        mb.EndObject(building: true);
        glow.EndObject(new Vector3(-h.X, 0f, -h.Y), new Vector3(h.X, H, h.Y), building: true);
        mb.Transform = glow.Transform = _apFrame;
    }

    /// <summary>La torre di controllo: fusto ottagonale, la cabina a vetri sporgente in cima, l'antenna col faro rosso.</summary>
    private void AirTower(MeshBuilder mb, MeshBuilder glow)
    {
        Vector2 c = Airport.Tower;
        const float Shaft = 8f;
        AirBox(c, new Vector2(1.4f, 1.4f), 0f, Shaft + 3f);
        if (!Mine(c)) return;
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.BeginObject();
        glow.BeginObject();
        var wall = new Vector3(0.88f, 0.88f, 0.84f);
        mb.AddPrism(Vector3.Zero, 1.5f, 1.2f, Shaft, 8, wall);
        mb.AddPrism(new Vector3(0, Shaft, 0), 1.6f, 2.3f, 0.3f, 8, GarageBand);            // ballatoio
        glow.AddPrism(new Vector3(0, Shaft + 0.3f, 0), 2.2f, 2.3f, 1.4f, 8, new Vector3(0.55f, 0.75f, 0.85f)); // vetri
        for (int k = 0; k < 8; k++)                                                          // montanti
        {
            float a = k * MathF.Tau / 8f;
            mb.AddBox(new Vector3(MathF.Cos(a) * 2.25f, Shaft + 1f, MathF.Sin(a) * 2.25f), new Vector3(0.1f, 1.4f, 0.1f), Dark);
        }
        mb.AddPrism(new Vector3(0, Shaft + 1.7f, 0), 2.5f, 1.2f, 0.5f, 8, GarageBand);      // tetto
        mb.AddPrism(new Vector3(0, Shaft + 2.2f, 0), 0.05f, 0.03f, 1.6f, 6, Pole);           // antenna
        glow.AddBox(new Vector3(0, Shaft + 3.85f, 0), new Vector3(0.18f, 0.18f, 0.18f), new Vector3(1f, 0.15f, 0.1f)); // faro
        mb.EndObject(building: true);
        glow.EndObject(new Vector3(-2.5f, 0f, -2.5f), new Vector3(2.5f, Shaft + 4f, 2.5f), building: true);
        mb.Transform = glow.Transform = _apFrame;
    }

    /// <summary>La manica a vento: palo e cono a strisce bianche e arancioni, gonfio di vento.</summary>
    private void Windsock(MeshBuilder mb, Vector2 c)
    {
        AirBox(c, new Vector2(0.2f, 0.2f), 0f);
        if (!Mine(c)) return;
        mb.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.AddPrism(Vector3.Zero, 0.07f, 0.05f, 3.2f, 6, Pole);
        for (int k = 0; k < 4; k++)
        {
            mb.Transform = Matrix4x4.CreateRotationZ(-MathF.PI / 2f + 0.15f) * Matrix4x4.CreateTranslation(0.05f + k * 0.4f, 3.1f - k * 0.05f, 0f)
                           * Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
            mb.AddPrism(Vector3.Zero, 0.32f - k * 0.05f, 0.27f - k * 0.05f, 0.4f, 8, k % 2 == 0 ? new Vector3(0.98f, 0.45f, 0.12f) : MarkWhite);
        }
        mb.Transform = _apFrame;
    }

    /// <summary>La recinzione: rete su paletti tutt'attorno, aperta al cancello (con la garitta e la sbarra alzata).</summary>
    private void AirFence(MeshBuilder mb)
    {
        const float H = 1.7f;
        var corners = new[] { new Vector2(Airport.MinX, Airport.MinZ), new Vector2(Airport.MaxX, Airport.MinZ),
                              new Vector2(Airport.MaxX, Airport.MaxZ), new Vector2(Airport.MinX, Airport.MaxZ) };
        for (int s = 0; s < 4; s++)
        {
            Vector2 a = corners[s], b = corners[(s + 1) % 4];
            float len = Vector2.Distance(a, b);
            Vector2 u = (b - a) / len;
            float ang = MathF.Atan2(u.Y, u.X);
            for (float t = 0f; t < len - 0.01f; t += 4f)
            {
                float t1 = MathF.Min(t + 4f, len);
                Vector2 p = a + u * ((t + t1) * 0.5f);
                if (s == 0 && MathF.Abs(p.X - Airport.GateX) < Airport.GateHalf + 1f) continue; // il cancello
                AirBox(p, new Vector2((t1 - t) * 0.5f, 0.06f), ang);
                if (!Mine(p)) continue;
                mb.Transform = Matrix4x4.CreateRotationY(-ang) * Matrix4x4.CreateTranslation(p.X, 0f, p.Y) * _apFrame;
                mb.AddBox(new Vector3(0, H * 0.5f + 0.1f, 0), new Vector3(t1 - t, H - 0.2f, 0.03f), FenceWire);
                mb.AddBox(new Vector3(0, H, 0), new Vector3(t1 - t, 0.06f, 0.06f), Pole);
                mb.AddBox(new Vector3(-(t1 - t) * 0.5f, H * 0.5f, 0), new Vector3(0.08f, H, 0.08f), Pole);
            }
        }
        // Il cancello: due pilastri, la garitta a destra e la sbarra alzata
        foreach (float sx in new[] { -1f, 1f })
        {
            var p = new Vector2(Airport.GateX + sx * (Airport.GateHalf + 0.4f), Airport.MinZ);
            AirBox(p, new Vector2(0.3f, 0.3f), 0f);
            if (!Mine(p)) continue;
            mb.Transform = Matrix4x4.CreateTranslation(p.X, 0f, p.Y) * _apFrame;
            mb.AddBox(new Vector3(0, 1.1f, 0), new Vector3(0.5f, 2.2f, 0.5f), new Vector3(0.85f, 0.85f, 0.82f));
            mb.AddBox(new Vector3(0, 2.25f, 0), new Vector3(0.6f, 0.1f, 0.6f), GarageBand);
        }
        var booth = new Vector2(Airport.GateX + Airport.GateHalf + 2.2f, Airport.MinZ + 2f);
        AirBox(booth, new Vector2(1f, 1f), 0f, 2.6f);
        if (Mine(booth))
        {
            mb.Transform = Matrix4x4.CreateTranslation(booth.X, 0f, booth.Y) * _apFrame;
            mb.BeginObject();
            mb.AddBox(new Vector3(0, 1.1f, 0), new Vector3(2f, 2.2f, 2f), new Vector3(0.9f, 0.9f, 0.86f));
            mb.AddBox(new Vector3(0, 1.4f, -1.02f), new Vector3(1.4f, 0.8f, 0.04f), Glass);
            mb.AddBox(new Vector3(0, 2.3f, 0), new Vector3(2.3f, 0.2f, 2.3f), GarageBand);
            // Sbarra alzata, accanto alla garitta
            mb.Transform = Matrix4x4.CreateRotationZ(1.35f) * Matrix4x4.CreateTranslation(-1.2f, 1f, -1.3f)
                           * Matrix4x4.CreateTranslation(booth.X, 0f, booth.Y) * _apFrame;
            for (int k = 0; k < 6; k++)
                mb.AddBox(new Vector3(k * 0.6f + 0.3f, 0, 0), new Vector3(0.6f, 0.1f, 0.1f), k % 2 == 0 ? new Vector3(0.85f, 0.12f, 0.12f) : MarkWhite);
            mb.EndObject(building: true);
        }
        mb.Transform = _apFrame;
    }

    // ------------------------------------------------------------------ aerei

    private static readonly Vector3[] PlaneStripes =
    [
        new(0.80f, 0.14f, 0.12f), new(0.14f, 0.32f, 0.70f), new(0.10f, 0.45f, 0.28f), new(0.95f, 0.62f, 0.10f), new(0.45f, 0.22f, 0.55f),
    ];

    /// <summary>
    /// Un aereo a elica fermo: monomotore ad ala alta (coi montanti) o bimotore ad ala bassa (due gondole con le eliche).
    /// Bianco con la fascia e la coda colorate. Locale: +Z il muso, y da terra. È un ostacolo come una casa.
    /// </summary>
    private void Plane(MeshBuilder mb, MeshBuilder glow, Airport.PlaneSpot spot)
    {
        var rng = new Random(spot.Seed);
        var stripe = PlaneStripes[rng.Next(PlaneStripes.Length)];
        var white = new Vector3(0.95f, 0.95f, 0.93f);
        var glass = new Vector3(0.25f, 0.38f, 0.52f);
        var tyre = new Vector3(0.08f, 0.08f, 0.09f);
        var metal = new Vector3(0.6f, 0.62f, 0.65f);
        // Muso verso spot.Angle (da +X locale dell'aeroporto): il +Z del modello va lì
        float yaw = MathF.PI / 2f - spot.Angle;
        var frame = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(spot.At.X, 0.03f, spot.At.Y) * _apFrame;
        Vector2 fwd = new(MathF.Cos(spot.Angle), MathF.Sin(spot.Angle));
        float len = spot.Twin ? 5.6f : 4f;
        // Ostacolo: la fusoliera (le ali sono sopra la testa di chi passa, o basse ma sottili: conta il corpo)
        AirBox(spot.At - fwd * 0.4f, new Vector2(len * 0.5f, spot.Twin ? 0.55f : 0.45f), spot.Angle);
        if (spot.Twin)
            foreach (float sx in new[] { -1.7f, 1.7f })
                AirBox(spot.At + new Vector2(-fwd.Y, fwd.X) * sx + fwd * 0.6f, new Vector2(0.9f, 0.3f), spot.Angle);
        if (!Mine(spot.At)) return;
        mb.Transform = glow.Transform = frame;
        mb.BeginObject();

        void Wheel(Vector3 at, float r)
        {
            var keep = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationZ(MathF.PI / 2f) * Matrix4x4.CreateTranslation(at) * keep;
            mb.AddPrism(new Vector3(0, -0.07f, 0), r, r, 0.14f, 8, tyre);
            mb.Transform = keep;
        }
        void Prop(Vector3 at, float r)
        {
            var keep = mb.Transform;
            mb.Transform = Matrix4x4.CreateRotationX(MathF.PI / 2f) * Matrix4x4.CreateTranslation(at) * keep;
            mb.AddPrism(new Vector3(0, -0.1f, 0), 0.13f, 0.03f, 0.22f, 8, metal); // ogiva
            mb.Transform = keep;
            float a = rng.NextSingle() * MathF.PI;
            mb.Transform = Matrix4x4.CreateRotationZ(a) * Matrix4x4.CreateTranslation(at) * keep;
            mb.AddBox(Vector3.Zero, new Vector3(0.1f, r * 2f, 0.04f), new Vector3(0.12f, 0.12f, 0.13f));
            mb.Transform = keep;
        }

        if (!spot.Twin)
        {
            // Monomotore ad ala alta
            mb.AddBox(new Vector3(0, 0.95f, 0.4f), new Vector3(0.8f, 0.85f, 2.0f), white);          // cabina
            mb.AddBox(new Vector3(0, 0.9f, 1.65f), new Vector3(0.7f, 0.65f, 0.6f), white);          // cofano
            mb.AddBox(new Vector3(0, 0.95f, -1.0f), new Vector3(0.55f, 0.6f, 1.0f), white);          // coda
            mb.AddBox(new Vector3(0, 1.0f, -1.9f), new Vector3(0.3f, 0.4f, 0.9f), white);
            foreach (float sx in new[] { -1f, 1f })
            {
                mb.AddBox(new Vector3(sx * 0.405f, 0.75f, 0.2f), new Vector3(0.02f, 0.12f, 3.6f), stripe);   // fascia
                mb.AddBox(new Vector3(sx * 0.41f, 1.15f, 0.55f), new Vector3(0.02f, 0.32f, 1.1f), glass);     // finestrini
                mb.AddBox(new Vector3(sx * 0.55f, 0.95f, 0.75f), new Vector3(0.04f, 0.9f, 0.06f), metal);     // montante
            }
            mb.AddBox(new Vector3(0, 1.25f, 1.1f), new Vector3(0.7f, 0.25f, 0.05f), glass);                   // parabrezza
            mb.AddBox(new Vector3(0, 1.42f, 0.5f), new Vector3(5.4f, 0.09f, 0.8f), white);                    // ala
            foreach (float sx in new[] { -1f, 1f })
                mb.AddBox(new Vector3(sx * 2.45f, 1.43f, 0.5f), new Vector3(0.5f, 0.1f, 0.82f), stripe);      // estremità
            mb.AddBox(new Vector3(0, 1.1f, -2.15f), new Vector3(1.9f, 0.06f, 0.55f), white);                  // piano di coda
            mb.AddBox(new Vector3(0, 1.55f, -2.2f), new Vector3(0.06f, 0.8f, 0.6f), stripe);                  // deriva
            Prop(new Vector3(0, 0.9f, 2.02f), 0.75f);
            foreach (float sx in new[] { -0.8f, 0.8f })
            {
                mb.AddBox(new Vector3(sx * 0.7f, 0.42f, 0.25f), new Vector3(0.5f, 0.05f, 0.08f), metal);     // gamba
                Wheel(new Vector3(sx, 0.2f, 0.25f), 0.2f);
            }
            mb.AddBox(new Vector3(0, 0.4f, 1.55f), new Vector3(0.05f, 0.4f, 0.05f), metal);
            Wheel(new Vector3(0, 0.16f, 1.55f), 0.16f);
        }
        else
        {
            // Bimotore ad ala bassa
            mb.AddBox(new Vector3(0, 1.0f, 0.3f), new Vector3(0.95f, 0.95f, 3.2f), white);          // fusoliera
            mb.AddBox(new Vector3(0, 0.95f, 2.2f), new Vector3(0.75f, 0.75f, 0.7f), white);          // muso
            mb.AddBox(new Vector3(0, 0.9f, 2.7f), new Vector3(0.45f, 0.45f, 0.35f), white);
            mb.AddBox(new Vector3(0, 1.15f, -1.8f), new Vector3(0.65f, 0.65f, 1.0f), white);         // coda
            mb.AddBox(new Vector3(0, 1.25f, -2.6f), new Vector3(0.35f, 0.4f, 0.7f), white);
            foreach (float sx in new[] { -1f, 1f })
            {
                mb.AddBox(new Vector3(sx * 0.48f, 0.85f, 0.3f), new Vector3(0.02f, 0.14f, 4.4f), stripe);    // fascia
                for (int w = 0; w < 4; w++)                                                                // oblò
                    mb.AddBox(new Vector3(sx * 0.485f, 1.2f, -0.6f + w * 0.55f), new Vector3(0.02f, 0.26f, 0.32f), glass);
            }
            mb.AddBox(new Vector3(0, 1.35f, 1.85f), new Vector3(0.75f, 0.28f, 0.05f), glass);                // parabrezza
            mb.AddBox(new Vector3(0, 0.62f, 0.55f), new Vector3(7.2f, 0.12f, 1.1f), white);                  // ala
            foreach (float sx in new[] { -1f, 1f })
            {
                mb.AddBox(new Vector3(sx * 3.35f, 0.63f, 0.55f), new Vector3(0.5f, 0.13f, 1.12f), stripe);
                // Gondola del motore con l'elica e il carrello sotto
                mb.AddBox(new Vector3(sx * 1.7f, 0.78f, 0.95f), new Vector3(0.55f, 0.5f, 1.8f), white);
                mb.AddBox(new Vector3(sx * 1.7f, 0.78f, 1.9f), new Vector3(0.4f, 0.38f, 0.2f), stripe);
                Prop(new Vector3(sx * 1.7f, 0.78f, 2.05f), 0.8f);
                mb.AddBox(new Vector3(sx * 1.7f, 0.35f, 0.7f), new Vector3(0.08f, 0.45f, 0.08f), metal);
                Wheel(new Vector3(sx * 1.7f, 0.2f, 0.7f), 0.2f);
            }
            mb.AddBox(new Vector3(0, 1.3f, -2.85f), new Vector3(2.6f, 0.07f, 0.65f), white);                 // piano di coda
            mb.AddBox(new Vector3(0, 1.85f, -2.8f), new Vector3(0.07f, 1.05f, 0.8f), stripe);                // deriva
            mb.AddBox(new Vector3(0, 0.4f, 2.3f), new Vector3(0.06f, 0.4f, 0.06f), metal);
            Wheel(new Vector3(0, 0.16f, 2.3f), 0.16f);
        }
        mb.EndObject(building: true);
        // Luci di posizione sulle estremità delle ali (rossa a sinistra, verde a destra), accese di notte
        float tip = spot.Twin ? 3.6f : 2.7f, ty = spot.Twin ? 0.62f : 1.42f;
        glow.AddBox(new Vector3(tip, ty, 0.55f), new Vector3(0.06f, 0.06f, 0.1f), new Vector3(1f, 0.1f, 0.1f));
        glow.AddBox(new Vector3(-tip, ty, 0.55f), new Vector3(0.06f, 0.06f, 0.1f), new Vector3(0.1f, 1f, 0.2f));
        mb.Transform = glow.Transform = _apFrame;
    }
}
