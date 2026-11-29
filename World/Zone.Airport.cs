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
            float y = i == 2 ? CrossL : RunwayL; // la pista di traverso sta sopra le altre dove si incrociano
            Flat(mb, c, a, len, w, y, RunwayAsphalt, 0.08f);
            Vector2 u = new(MathF.Cos(a), MathF.Sin(a)), v = new(-u.Y, u.X);
            foreach (float side in new[] { -1f, 1f })
                Flat(mb, c + v * side * (w * 0.5f - 0.3f), a, len - 1f, 0.22f, y + PaintL, MarkWhite); // bordi
            for (float s = -len * 0.5f + 17f; s < len * 0.5f - 17f; s += 6f)                         // mezzeria (dopo i numeri)
                Flat(mb, c + u * (s + 1.5f), a, 3f, 0.28f, y + PaintL, MarkWhite);
            foreach (float end in new[] { -1f, 1f })                                                // soglie
                for (int b = 0; b < 6; b++)
                {
                    float across = (b - 2.5f) * w / 7f;
                    Flat(mb, c + u * end * (len * 0.5f - 4f) + v * across, a, 5f, 0.45f, y + PaintL, MarkWhite);
                }
        }
        var taxiC = new Vector2((Airport.TaxiFrom + Airport.TaxiTo) * 0.5f, Airport.TaxiZ);
        Flat(mb, taxiC, 0f, Airport.TaxiTo - Airport.TaxiFrom + Airport.TaxiHalf * 2f, Airport.TaxiHalf * 2f, TaxiL, TaxiAsphalt);
        Flat(mb, taxiC, 0f, Airport.TaxiTo - Airport.TaxiFrom, 0.18f, TaxiL + PaintL, MarkYellow);
        float linkLen = Airport.Runways[0].Center.Y - Airport.Runways[0].Width * 0.5f - Airport.TaxiZ;
        foreach (float x in Airport.TaxiLinks)
        {
            var lc = new Vector2(x, Airport.TaxiZ + linkLen * 0.5f);
            Flat(mb, lc, MathF.PI / 2f, linkLen + 0.5f, Airport.TaxiHalf * 2f, TaxiL, TaxiAsphalt);
            Flat(mb, lc, MathF.PI / 2f, linkLen, 0.18f, TaxiL + PaintL, MarkYellow);
        }
        Flat(mb, (Airport.Apron.Min + Airport.Apron.Max) * 0.5f, 0f, Airport.Apron.Max.X - Airport.Apron.Min.X, Airport.Apron.Max.Y - Airport.Apron.Min.Y, ApronL, ApronConcrete, 0.1f);
        Rect(mb, Airport.Parking, ParkL, TaxiAsphalt);
        for (float x = Airport.Parking.Min.X + 3f; x < Airport.Parking.Max.X - 1f; x += 3f) // stalli
            foreach (float z in new[] { Airport.Parking.Min.Y + 2.6f, Airport.Parking.Max.Y - 2.6f })
                Flat(mb, new Vector2(x, z), MathF.PI / 2f, 4.8f, 0.14f, ParkL + PaintL, MarkWhite);
        foreach (var lane in Airport.Lanes) Rect(mb, lane, LaneL, TaxiAsphalt);
        // Le linee gialle che portano ogni aereo parcheggiato fuori alla via di rullaggio
        foreach (var p in ap.Planes)
            if (p.At.Y > Airport.Apron.Min.Y + 2f)
                Flat(mb, new Vector2(p.At.X, (p.At.Y + Airport.TaxiZ) * 0.5f), MathF.PI / 2f, Airport.TaxiZ - p.At.Y, 0.16f, TaxiL + PaintL, MarkYellow);

        // --- Costruzioni
        for (int i = 0; i < Airport.Hangars.Length; i++) Hangar(mb, glow, Airport.Hangars[i].Center, Airport.Hangars[i].Half, i);
        AirTerminal(mb, glow);
        FireStation(mb, glow, new Vector2(58f, -48f));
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

    // Quote dei livelli a terra (sopra il terreno spianato): ben distanziate, così due superfici non si contendono mai
    // lo stesso piano (sfarfallio). Le strisce dipinte stanno un livello sopra la superficie su cui sono.
    private const float GrassL = 0.008f, ParkL = 0.02f, ApronL = 0.032f, LaneL = 0.044f, TaxiL = 0.056f,
                        RunwayL = 0.068f, CrossL = 0.092f, PaintL = 0.012f;

    /// <summary>
    /// Una superficie piatta (rettangolo di centro <paramref name="c"/>, direzione <paramref name="angle"/> da +X,
    /// lunga e larga), alla quota <paramref name="y"/>: a lastre di 4 unità (ognuna nel pezzo in cui cade), una sola
    /// faccia verso l'alto, coi bordi che combaciano esattamente con quelli delle lastre accanto (niente sovrapposizioni).
    /// </summary>
    private void Flat(MeshBuilder mb, Vector2 c, float angle, float len, float wid, float y, Vector3 color, float jitter = 0f)
    {
        Vector2 u = new(MathF.Cos(angle), MathF.Sin(angle)), v = new(-u.Y, u.X);
        int nu = Math.Max(1, (int)MathF.Ceiling(len / 4f)), nv = Math.Max(1, (int)MathF.Ceiling(wid / 4f));
        float cu = len / nu, cv = wid / nv;
        Vector3 P(int i, int j)
        {
            Vector2 p = c + u * (-len * 0.5f + i * cu) + v * (-wid * 0.5f + j * cv);
            return new Vector3(p.X, y, p.Y);
        }
        mb.Transform = _apFrame;
        for (int i = 0; i < nu; i++)
            for (int j = 0; j < nv; j++)
            {
                Vector2 at = c + u * (-len * 0.5f + (i + 0.5f) * cu) + v * (-wid * 0.5f + (j + 0.5f) * cv);
                if (!Mine(at)) continue;
                // (con jitter ogni lastra ha la sua sfumatura: asfalto e cemento non sono mai tutti uguali)
                float tint = jitter > 0f ? 1f + (Noise.Hash01((int)MathF.Round(at.X * 4f), (int)MathF.Round(at.Y * 4f), 57) - 0.5f) * jitter : 1f;
                UpTriangle(mb, P(i, j), P(i + 1, j), P(i + 1, j + 1), color * tint);
                UpTriangle(mb, P(i, j), P(i + 1, j + 1), P(i, j + 1), color * tint);
            }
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

    private static readonly Vector3[] HangarAccents =
    [
        new(0.66f, 0.20f, 0.16f), new(0.16f, 0.36f, 0.58f), new(0.18f, 0.44f, 0.32f), new(0.78f, 0.52f, 0.12f),
    ];
    private static readonly Vector3 HangarCream = new(0.90f, 0.88f, 0.82f);
    private static readonly Vector3 Galvanized = new(0.74f, 0.77f, 0.80f);

    /// <summary>
    /// Hangar ad arco: muri in lamiera grecata a due colori (zoccolo del colore dell'hangar, sopra crema, con le
    /// costole), tetto zincato con le centine e i lucernari, la lunetta del colore dell'hangar col numero bianco
    /// grande, porte scorrevoli aperte a riquadri con gli oblò. Dentro: pavimento in resina con la cornice gialla e la
    /// linea di guida, lampade appese, finestre alte (di notte accese), attrezzatura (HangarInterior).
    /// </summary>
    private void Hangar(MeshBuilder mb, MeshBuilder glow, Vector2 c, Vector2 h, int index)
    {
        const float T = 0.25f, H = Airport.HangarHeight;
        var accent = HangarAccents[index % HangarAccents.Length];
        // Ostacoli: i muri (fondo e fianchi); dentro si entra. Alti quanto il tetto: la camera non li attraversa
        AirBox(c + new Vector2(0f, -h.Y + T * 0.5f), new Vector2(h.X, T * 0.5f), 0f, H);
        foreach (float sx in new[] { -1f, 1f })
            AirBox(c + new Vector2(sx * (h.X - T * 0.5f), 0f), new Vector2(T * 0.5f, h.Y), 0f, H);
        // Pavimento in resina, cornice gialla e linea di guida verso l'apertura
        Flat(mb, c, 0f, h.X * 2f - 0.5f, h.Y * 2f - 0.5f, ApronL + PaintL * 0.5f, new Vector3(0.50f, 0.56f, 0.53f), 0.05f);
        foreach (float s in new[] { -1f, 1f })
        {
            Flat(mb, c + new Vector2(s * (h.X - 0.9f), 0f), MathF.PI / 2f, h.Y * 2f - 1.4f, 0.14f, ApronL + PaintL, MarkYellow);
            Flat(mb, c + new Vector2(0f, s * (h.Y - 0.9f)), 0f, h.X * 2f - 1.8f, 0.14f, ApronL + PaintL, MarkYellow);
        }
        Flat(mb, c + new Vector2(0f, 2f), MathF.PI / 2f, h.Y * 2f - 4f, 0.16f, ApronL + PaintL, MarkWhite);
        if (!Mine(c)) return;
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(c.X, 0f, c.Y) * _apFrame;
        mb.BeginObject();
        glow.BeginObject();
        float wall = H * 0.55f, band = 1.2f;

        // Muri: zoccolo colorato, sopra crema; costole verticali all'esterno (fianchi e fondo)
        void WallPanel(Vector3 center, Vector3 size)
        {
            mb.AddBox(center with { Y = band * 0.5f }, size with { Y = band }, accent);
            mb.AddBox(center with { Y = band + (wall - band) * 0.5f }, size with { Y = wall - band }, HangarCream);
            mb.AddBox(center with { Y = wall - 0.06f }, (size with { Y = 0.12f }) + new Vector3(0.04f, 0f, 0.04f), accent * 0.85f); // gronda
        }
        WallPanel(new Vector3(0, 0, -h.Y + T * 0.5f), new Vector3(h.X * 2f, 0, T));
        foreach (float sx in new[] { -1f, 1f })
            WallPanel(new Vector3(sx * (h.X - T * 0.5f), 0, 0), new Vector3(T, 0, h.Y * 2f));
        for (float z = -h.Y + 0.6f; z < h.Y - 0.3f; z += 0.6f)
            foreach (float sx in new[] { -1f, 1f })
                mb.AddBox(new Vector3(sx * (h.X + 0.02f), wall * 0.5f, z), new Vector3(0.04f, wall - 0.3f, 0.1f), HangarCream * 0.9f);
        for (float x = -h.X + 0.6f; x < h.X - 0.3f; x += 0.6f)
            mb.AddBox(new Vector3(x, wall * 0.5f, -h.Y - 0.02f), new Vector3(0.1f, wall - 0.3f, 0.04f), HangarCream * 0.9f);
        // Finestre alte sui fianchi: accese di notte
        for (float z = -h.Y + 1.5f; z < h.Y - 1f; z += 2.2f)
            foreach (float sx in new[] { -1f, 1f })
            {
                glow.AddBox(new Vector3(sx * (h.X - T * 0.5f), wall - 0.6f, z), new Vector3(T + 0.1f, 0.5f, 1.3f), new Vector3(0.70f, 0.80f, 0.88f));
                mb.AddBox(new Vector3(sx * (h.X - T * 0.5f), wall - 0.6f, z), new Vector3(T + 0.14f, 0.06f, 1.4f), Dark);
            }

        // Tetto ad arco: spicchi zincati, due lucernari, centine scure
        const int Seg = 10;
        Vector3 P(float a, float z, float lift = 0f) => new((h.X + lift) * MathF.Cos(a), wall + (H - wall + lift) * MathF.Sin(a), z);
        for (int k = 0; k < Seg; k++)
        {
            float a0 = MathF.PI * k / Seg, a1 = MathF.PI * (k + 1) / Seg;
            bool skylight = k == 3 || k == 6;
            var col = Galvanized * (0.86f + 0.12f * MathF.Sin(a0 + 0.3f));
            if (skylight) glow.AddQuad(P(a0, h.Y), P(a1, h.Y), P(a1, -h.Y), P(a0, -h.Y), new Vector3(0.78f, 0.86f, 0.92f));
            else mb.AddQuad(P(a0, h.Y), P(a1, h.Y), P(a1, -h.Y), P(a0, -h.Y), col);
            for (float z = -h.Y; z <= h.Y + 0.01f; z += h.Y * 2f / 8f)
            {
                Vector3 r0 = P(a0, z, 0.06f), r1 = P(a1, z, 0.06f);
                Vector3 mid = (r0 + r1) * 0.5f, d = r1 - r0;
                var keep = mb.Transform;
                mb.Transform = Matrix4x4.CreateRotationZ(MathF.Atan2(d.Y, d.X)) * Matrix4x4.CreateTranslation(mid) * keep;
                mb.AddBox(Vector3.Zero, new Vector3(d.Length() + 0.02f, 0.08f, 0.12f), Galvanized * 0.62f);
                mb.Transform = keep;
            }
            // Le facce ad arco: il fondo crema, la lunetta davanti del colore dell'hangar
            Vector3 mBack = new(0f, wall, -h.Y), mFront = new(0f, wall, h.Y);
            mb.AddTriangle(mBack, P(a0, -h.Y), P(a1, -h.Y), HangarCream * 0.95f);
            mb.AddTriangle(mFront, P(a0, h.Y), P(a1, h.Y), accent);
        }
        // Il numero dell'hangar, grande e bianco, sulla lunetta; la fascia gialla e nera sopra l'apertura
        string num = (index + 1).ToString();
        float tw = HudGeometry.TextWidth(num, 1.5f);
        Text3D(mb, num, new Vector3(-tw * 0.5f, H - 0.55f, h.Y + 0.03f), 1.5f, MarkWhite);
        for (int k = 0; k < 12; k++)
            mb.AddBox(new Vector3(-h.X + (k + 0.5f) * h.X * 2f / 12f, wall + 0.12f, h.Y + 0.06f), new Vector3(h.X * 2f / 12f, 0.22f, 0.08f),
                      k % 2 == 0 ? MarkYellow : Dark);
        // Porte scorrevoli aperte, accostate ai fianchi: a riquadri, con gli oblò
        foreach (float sx in new[] { -1f, 1f })
        {
            float dx = sx * (h.X - 1.15f), dz = h.Y + 0.18f;
            mb.AddBox(new Vector3(dx, wall * 0.5f, dz), new Vector3(2.1f, wall, 0.1f), accent * 0.9f);
            for (float y = 0.6f; y < wall; y += 0.75f)
                mb.AddBox(new Vector3(dx, y, dz + 0.06f), new Vector3(2.1f, 0.05f, 0.03f), accent * 0.7f);
            mb.AddBox(new Vector3(dx, wall * 0.5f, dz + 0.06f), new Vector3(0.05f, wall, 0.03f), accent * 0.7f);
            foreach (float ox in new[] { -0.5f, 0.5f })
                mb.AddBox(new Vector3(dx + ox, wall * 0.72f, dz + 0.075f), new Vector3(0.35f, 0.3f, 0.02f), Glass);
            mb.AddBox(new Vector3(dx, 0.04f, dz), new Vector3(2.2f, 0.06f, 0.2f), Dark); // binario
        }
        // Lampade appese: cavo, piatto smaltato, luce
        foreach (float z in new[] { -h.Y * 0.5f, 0f, h.Y * 0.5f })
        {
            mb.AddBox(new Vector3(0, H - 0.6f, z), new Vector3(0.03f, 1.2f, 0.03f), Dark);
            mb.AddPrism(new Vector3(0, H - 1.45f, z), 0.45f, 0.08f, 0.25f, 12, new Vector3(0.20f, 0.30f, 0.26f));
            glow.AddPrism(new Vector3(0, H - 1.5f, z), 0.25f, 0.25f, 0.05f, 10, new Vector3(1f, 0.96f, 0.85f));
        }
        HangarInterior(mb, h, (int)(c.X * 10f));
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
                AirBox(p, new Vector2((t1 - t) * 0.5f, 0.06f), ang, 1.7f);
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
        AirBox(spot.At - fwd * 0.4f, new Vector2(len * 0.5f, spot.Twin ? 0.55f : 0.45f), spot.Angle, spot.Twin ? 2.4f : 2f);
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
