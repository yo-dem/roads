using System.Numerics;
using Roads.Rendering;

namespace Roads.World;

/// <summary>
/// Gli aerei a elica, modellati per sezioni: la fusoliera è un solido "loft" (anelli di sezione arrotondata che si
/// raccordano dal muso alla coda), le ali e i piani di coda sono profili alari rastremati, le gondole dei motori sono
/// loft anche loro. Livrea, fascia, finestrini, parabrezza e cappottatura sono colori delle facce dello stesso solido:
/// niente pezzi appoggiati sopra, quindi niente sfarfallio. Sistema del modello: +Z il muso, Y da terra, +X la sinistra
/// di chi siede dentro (la destra guardando l'aereo da davanti). Una unità ≈ due metri (un personaggio è alto 0,78).
/// </summary>
public static class PlaneModel
{
    public readonly record struct Livery(Vector3 Body, Vector3 Stripe, Vector3 Accent);

    private static readonly Vector3 GlassDark = new(0.16f, 0.22f, 0.30f);
    private static readonly Vector3 Metal = new(0.62f, 0.64f, 0.68f);
    private static readonly Vector3 Rubber = new(0.07f, 0.07f, 0.08f);
    private static readonly Vector3 PropBlack = new(0.10f, 0.10f, 0.11f);
    private static readonly Vector3 TipYellow = new(0.96f, 0.80f, 0.16f);

    // ------------------------------------------------------------------ primitive

    /// <summary>Quad con la normale rivolta verso <paramref name="outward"/> (qualunque sia l'ordine dei vertici).</summary>
    private static void Quad(MeshBuilder mb, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector3 color)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) (b, d) = (d, b);
        mb.AddQuad(a, b, c, d, color);
    }

    private static void Tri(MeshBuilder mb, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Vector3 color)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) (b, c) = (c, b);
        mb.AddTriangle(a, b, c, color);
    }

    /// <summary>Una sezione: posizione lungo Z, centro in altezza, mezza larghezza, mezza altezza, "squadratura" (2 = ellisse).</summary>
    public readonly record struct Ring(float Z, float Y, float W, float H, float Square = 2.4f, float X = 0f);

    /// <summary>Punto dell'anello all'angolo <paramref name="a"/> (0 = a destra, π/2 = in alto): superellisse.</summary>
    private static Vector3 RingPoint(Ring r, float a)
    {
        float c = MathF.Cos(a), s = MathF.Sin(a), e = 2f / r.Square;
        return new Vector3(r.X + r.W * MathF.Sign(c) * MathF.Pow(MathF.Abs(c), e), r.Y + r.H * MathF.Sign(s) * MathF.Pow(MathF.Abs(s), e), r.Z);
    }

    /// <summary>
    /// Solido per sezioni: raccorda gli anelli consecutivi con <paramref name="sides"/> facce ciascuno e chiude le
    /// estremità. <paramref name="paint"/> dà il colore di ogni faccia dal suo centro (e dal suo angolo attorno all'asse).
    /// </summary>
    public static void Loft(MeshBuilder mb, Ring[] rings, int sides, Func<Vector3, float, Vector3> paint)
    {
        for (int i = 0; i + 1 < rings.Length; i++)
        {
            Ring r0 = rings[i], r1 = rings[i + 1];
            Vector3 axis = new((r0.X + r1.X) * 0.5f, (r0.Y + r1.Y) * 0.5f, (r0.Z + r1.Z) * 0.5f);
            for (int k = 0; k < sides; k++)
            {
                float a0 = k * MathF.Tau / sides, a1 = (k + 1) * MathF.Tau / sides;
                Vector3 p00 = RingPoint(r0, a0), p01 = RingPoint(r0, a1), p10 = RingPoint(r1, a0), p11 = RingPoint(r1, a1);
                Vector3 center = (p00 + p01 + p10 + p11) * 0.25f;
                Vector3 outward = center - axis with { Z = center.Z };
                Quad(mb, p00, p10, p11, p01, outward, paint(center, (a0 + a1) * 0.5f));
            }
        }
        foreach (var (r, sign) in new[] { (rings[0], -1f), (rings[^1], 1f) })
        {
            if (r.W < 0.01f && r.H < 0.01f) continue;
            Vector3 c = new(r.X, r.Y, r.Z);
            for (int k = 0; k < sides; k++)
            {
                float a0 = k * MathF.Tau / sides, a1 = (k + 1) * MathF.Tau / sides;
                Tri(mb, c, RingPoint(r, a0), RingPoint(r, a1), new Vector3(0, 0, sign), paint(c, (a0 + a1) * 0.5f));
            }
        }
    }

    /// <summary>
    /// Un'ala (o un piano di coda): profilo alare con <paramref name="root"/> e <paramref name="tip"/> (corda e spessore),
    /// dalla radice in <paramref name="rootAt"/> all'estremità in <paramref name="tipAt"/>, col bordo d'attacco verso +Z.
    /// <paramref name="vertical"/> = deriva (lo spessore va lungo X).
    /// </summary>
    public static void Wing(MeshBuilder mb, Vector3 rootAt, Vector3 tipAt, float rootChord, float tipChord, float thick, Vector3 color,
                            Vector3 tipColor, bool vertical = false)
    {
        // Profilo (corda 1, spessore 1): bordo d'attacco tondo, dorso più gonfio del ventre, bordo d'uscita sottile
        Vector2[] prof = [new(0.5f, 0f), new(0.42f, 0.42f), new(0.22f, 0.5f), new(-0.1f, 0.36f), new(-0.5f, 0.02f),
                          new(-0.1f, -0.14f), new(0.22f, -0.2f), new(0.42f, -0.16f)];
        Vector3 P(Vector3 at, float chord, Vector2 q) => vertical
            ? at + new Vector3(q.Y * thick, 0f, q.X * chord)
            : at + new Vector3(0f, q.Y * thick, q.X * chord);
        Vector3 span = Vector3.Normalize(tipAt - rootAt);
        int n = prof.Length;
        const int Sections = 4;
        for (int s = 0; s < Sections; s++)
        {
            float t0 = s / (float)Sections, t1 = (s + 1) / (float)Sections;
            Vector3 a0 = Vector3.Lerp(rootAt, tipAt, t0), a1 = Vector3.Lerp(rootAt, tipAt, t1);
            float c0 = MathF.Max(0.02f, rootChord + (tipChord - rootChord) * t0), c1 = MathF.Max(0.02f, rootChord + (tipChord - rootChord) * t1);
            bool tipBand = s == Sections - 1;
            for (int k = 0; k < n; k++)
            {
                Vector2 q0 = prof[k], q1 = prof[(k + 1) % n];
                Vector3 mid = (P(a0, c0, (q0 + q1) * 0.5f) + P(a1, c1, (q0 + q1) * 0.5f)) * 0.5f;
                Vector3 outward = mid - Vector3.Lerp(a0, a1, 0.5f);
                outward -= span * Vector3.Dot(outward, span);
                Quad(mb, P(a0, c0, q0), P(a1, c1, q0), P(a1, c1, q1), P(a0, c0, q1), outward, tipBand ? tipColor : color);
            }
        }
        // Estremità chiuse
        foreach (var (at, chord, sign, col) in new[] { (rootAt, rootChord, -1f, color), (tipAt, tipChord, 1f, tipColor) })
        {
            Vector3 c = at;
            for (int k = 0; k < n; k++)
                Tri(mb, c, P(at, chord, prof[k]), P(at, chord, prof[(k + 1) % n]), span * sign, col);
        }
    }

    /// <summary>Un'elica: ogiva, mozzo e <paramref name="blades"/> pale svergolate con la punta gialla. Asse lungo +Z.</summary>
    public static void Propeller(MeshBuilder mb, Vector3 at, float radius, int blades, float phase, Vector3 spinner)
    {
        Loft(mb, [new Ring(at.Z - 0.02f, at.Y, radius * 0.22f, radius * 0.22f, 2f, at.X), new Ring(at.Z + 0.14f, at.Y, radius * 0.18f, radius * 0.18f, 2f, at.X),
                  new Ring(at.Z + 0.26f, at.Y, radius * 0.08f, radius * 0.08f, 2f, at.X), new Ring(at.Z + 0.31f, at.Y, 0.001f, 0.001f, 2f, at.X)], 10, (_, _) => spinner);
        Matrix4x4 old = mb.Transform;
        for (int b = 0; b < blades; b++)
        {
            float a = phase + b * MathF.Tau / blades;
            mb.Transform = Matrix4x4.CreateRotationZ(a) * Matrix4x4.CreateTranslation(at + new Vector3(0, 0, 0.08f)) * old;
            for (int s = 0; s < 3; s++)
            {
                float r0 = radius * (0.18f + s * 0.27f), r1 = radius * (0.18f + (s + 1) * 0.27f);
                float w0 = 0.075f - s * 0.012f, twist = 0.55f - s * 0.18f;
                mb.Transform = Matrix4x4.CreateRotationY(twist) * Matrix4x4.CreateTranslation(0f, (r0 + r1) * 0.5f, 0f)
                               * Matrix4x4.CreateRotationZ(a) * Matrix4x4.CreateTranslation(at + new Vector3(0, 0, 0.08f)) * old;
                mb.AddBox(Vector3.Zero, new Vector3(w0, r1 - r0 + 0.01f, 0.018f), s == 2 ? TipYellow : PropBlack);
            }
        }
        mb.Transform = old;
    }

    /// <summary>Una ruota di carrello: gomma, cerchio e mozzo. Asse lungo X.</summary>
    public static void Wheel(MeshBuilder mb, Vector3 at, float radius, float width)
    {
        Matrix4x4 old = mb.Transform;
        mb.Transform = Matrix4x4.CreateRotationZ(MathF.PI / 2f) * Matrix4x4.CreateTranslation(at) * old;
        mb.AddPrism(new Vector3(0, -width * 0.5f, 0), radius, radius, width, 14, Rubber);
        mb.AddPrism(new Vector3(0, -width * 0.5f - 0.005f, 0), radius * 0.55f, radius * 0.55f, width + 0.01f, 10, Metal);
        mb.AddPrism(new Vector3(0, -width * 0.5f - 0.012f, 0), radius * 0.2f, radius * 0.2f, width + 0.024f, 6, Metal * 0.7f);
        mb.Transform = old;
    }

    /// <summary>Un'asta da un punto a un altro (gamba del carrello, montante dell'ala), sezione quadrata.</summary>
    public static void Strut(MeshBuilder mb, Vector3 a, Vector3 b, float thick, Vector3 color)
    {
        Vector3 d = b - a;
        float len = d.Length();
        if (len < 1e-4f) return;
        Matrix4x4 old = mb.Transform;
        Vector3 y = d / len, x = MathF.Abs(y.Y) < 0.95f ? Vector3.Normalize(Vector3.Cross(Vector3.UnitY, y)) : Vector3.UnitX;
        Vector3 z = Vector3.Cross(x, y);
        var m = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, (a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f, (a.Z + b.Z) * 0.5f, 1);
        mb.Transform = m * old;
        mb.AddBox(Vector3.Zero, new Vector3(thick, len, thick * 0.7f), color);
        mb.Transform = old;
    }

    // ------------------------------------------------------------------ monomotore ad ala alta

    /// <summary>
    /// Monomotore da turismo ad ala alta (tipo addestratore): cofano con le prese d'aria, abitacolo a vetri tutt'attorno,
    /// cono di coda che si assottiglia, ala alta coi montanti, deriva a freccia, carrello triciclo con le carenature.
    /// Lungo 4,2, apertura 5,4.
    /// </summary>
    /// <param name="part">
    /// Per il relitto: dà il pezzo (un costruttore a parte) a cui appartiene la sezione col centro dato; senza, tutto
    /// finisce in <paramref name="mb"/> (l'aereo intero).
    /// </param>
    internal static void HighWing(MeshBuilder mb, MeshBuilder glow, Livery l, Action<Vector3, float, int, Vector3> propeller,
                                  Func<Vector3, MeshBuilder>? part = null)
    {
        MeshBuilder P(Vector3 center) => part?.Invoke(center) ?? mb;
        const float Y0 = 0.62f; // asse della fusoliera
        Ring[] rings =
        [
            new(2.02f, Y0, 0.16f, 0.16f, 2.2f),      // davanti al cofano (sotto l'ogiva)
            new(1.92f, Y0, 0.27f, 0.25f, 2.4f),      // presa d'aria
            new(1.6f, Y0 + 0.02f, 0.33f, 0.30f, 2.6f), // cofano
            new(1.2f, Y0 + 0.06f, 0.37f, 0.36f, 2.8f), // parafiamma
            new(0.95f, Y0 + 0.12f, 0.39f, 0.43f, 3.0f), // base del parabrezza
            new(0.45f, Y0 + 0.15f, 0.40f, 0.47f, 3.0f), // abitacolo
            new(-0.25f, Y0 + 0.13f, 0.38f, 0.45f, 3.0f),
            new(-0.75f, Y0 + 0.14f, 0.30f, 0.36f, 2.8f), // fine dei finestrini
            new(-1.45f, Y0 + 0.2f, 0.18f, 0.22f, 2.5f),  // cono di coda
            new(-2.05f, Y0 + 0.28f, 0.08f, 0.11f, 2.3f),
            new(-2.2f, Y0 + 0.3f, 0.04f, 0.06f, 2.2f),
        ];
        Vector3 HighPaint(Vector3 c, float a)
        {
            float up = MathF.Sin(a), side = MathF.Abs(MathF.Cos(a));
            // Parabrezza (davanti, in alto), finestrini laterali (con un montante a metà), lunotto
            if (c.Z > 0.95f && c.Z < 1.45f && up > 0.35f && c.Z < 0.95f + (up - 0.2f) * 1.1f) return GlassDark;
            if (c.Z > -0.7f && c.Z < 0.92f && up > 0.05f && up < 0.75f && side > 0.6f && MathF.Abs(c.Z - 0.12f) > 0.06f) return GlassDark;
            if (c.Z > -0.75f && c.Z < -0.35f && up > 0.7f) return GlassDark;
            // Prese d'aria del cofano, fascia sui fianchi, la pancia
            if (c.Z > 1.85f && up > -0.2f && up < 0.5f && side > 0.3f) return Rubber;
            if (up > -0.42f && up < -0.1f && side > 0.45f) return l.Stripe;
            if (up > -0.56f && up < -0.42f && side > 0.45f && c.Z < 1.2f) return l.Accent;
            return up < -0.9f ? l.Body * 0.9f : l.Body;
        }
        // Nel relitto la fusoliera si spezza dietro l'abitacolo
        if (part == null) Loft(mb, rings, 14, HighPaint);
        else
        {
            Loft(P(new Vector3(0f, Y0 + 0.1f, 0.9f)), rings[..7], 14, HighPaint);
            Loft(P(new Vector3(0f, Y0 + 0.2f, -1.3f)), rings[6..], 14, HighPaint);
        }
        // Ala alta, in due semiali leggermente a diedro; estremità colorate
        float wingY = Y0 + 0.62f;
        foreach (float s in new[] { 1f, -1f })
        {
            var half = P(new Vector3(s * 1.5f, wingY, 0.42f));
            Wing(half, new Vector3(s * 0.3f, wingY, 0.42f), new Vector3(s * 2.75f, wingY + 0.09f, 0.4f), 0.82f, 0.62f, 0.11f, l.Body, l.Accent);
            // Montante dalla pancia all'ala
            Strut(half, new Vector3(s * 0.34f, Y0 - 0.2f, 0.42f), new Vector3(s * 1.55f, wingY - 0.02f, 0.45f), 0.05f, l.Body * 0.92f);
            // Luci di navigazione (rossa a sinistra, verde a destra)
            glow.AddBox(new Vector3(s * 2.8f, wingY + 0.09f, 0.62f), new Vector3(0.05f, 0.04f, 0.08f), s > 0f ? new Vector3(1f, 0.1f, 0.1f) : new Vector3(0.1f, 1f, 0.2f));
        }
        // Piani di coda e deriva a freccia
        foreach (float s in new[] { 1f, -1f })
            Wing(P(new Vector3(s * 0.5f, Y0 + 0.3f, -1.93f)), new Vector3(s * 0.06f, Y0 + 0.3f, -1.88f), new Vector3(s * 1.0f, Y0 + 0.3f, -1.98f), 0.52f, 0.32f, 0.06f, l.Body, l.Accent);
        Wing(P(new Vector3(0f, Y0 + 0.75f, -2.05f)), new Vector3(0f, Y0 + 0.36f, -1.85f), new Vector3(0f, Y0 + 1.15f, -2.28f), 0.66f, 0.34f, 0.07f, l.Stripe, l.Accent, vertical: true);
        glow.AddBox(new Vector3(0f, Y0 + 1.17f, -2.3f), new Vector3(0.04f, 0.05f, 0.05f), new Vector3(1f, 1f, 1f)); // luce di coda
        // Elica bipala, ogiva del colore della fascia
        propeller(new Vector3(0f, Y0, 2.0f), 0.72f, 2, l.Stripe);
        // Carrello triciclo: gambe a balestra con le carenature, ruotino anteriore
        foreach (float s in new[] { 1f, -1f })
        {
            var leg = P(new Vector3(s * 0.6f, 0.3f, 0.25f));
            Strut(leg, new Vector3(s * 0.3f, Y0 - 0.22f, 0.28f), new Vector3(s * 0.82f, 0.24f, 0.25f), 0.045f, Metal);
            Wheel(P(new Vector3(s * 0.86f, 0.17f, 0.25f)), new Vector3(s * 0.86f, 0.17f, 0.25f), 0.17f, 0.09f);
            Loft(leg, [new Ring(0.5f, 0.2f, 0.001f, 0.001f, 2f, s * 0.86f), new Ring(0.36f, 0.2f, 0.07f, 0.16f, 2.2f, s * 0.86f),
                      new Ring(0.12f, 0.21f, 0.07f, 0.15f, 2.2f, s * 0.86f), new Ring(-0.02f, 0.24f, 0.001f, 0.06f, 2f, s * 0.86f)], 8, (_, _) => l.Body);
        }
        Strut(P(new Vector3(0f, 0.4f, 1.58f)), new Vector3(0f, Y0 - 0.2f, 1.55f), new Vector3(0f, 0.15f, 1.6f), 0.04f, Metal);
        Wheel(P(new Vector3(0f, 0.13f, 1.6f)), new Vector3(0f, 0.13f, 1.6f), 0.13f, 0.07f);
        // Gradino e maniglia della porta
        foreach (float s in new[] { 1f, -1f })
            P(new Vector3(0f, Y0 + 0.1f, 0.9f)).AddBox(new Vector3(s * 0.43f, 0.32f, 0.25f), new Vector3(0.12f, 0.02f, 0.1f), Metal);
    }

    // ------------------------------------------------------------------ bimotore ad ala bassa

    /// <summary>
    /// Bimotore da trasporto leggero ad ala bassa (tipo navetta regionale): muso lungo, cabina con la fila di oblò,
    /// coda a T rovesciata, due gondole motore sull'ala con le eliche tripala, carrello alto. Lungo 6, apertura 7,4.
    /// </summary>
    internal static void LowWingTwin(MeshBuilder mb, MeshBuilder glow, Livery l, Action<Vector3, float, int, Vector3> propeller,
                                     Func<Vector3, MeshBuilder>? part = null)
    {
        MeshBuilder P(Vector3 center) => part?.Invoke(center) ?? mb;
        const float Y0 = 0.98f;
        Ring[] rings =
        [
            new(3.0f, Y0 - 0.12f, 0.06f, 0.05f, 2f),
            new(2.85f, Y0 - 0.1f, 0.2f, 0.18f, 2.2f),
            new(2.5f, Y0 - 0.05f, 0.34f, 0.32f, 2.5f),   // muso
            new(2.05f, Y0, 0.43f, 0.44f, 2.8f),          // base del parabrezza
            new(1.6f, Y0 + 0.04f, 0.47f, 0.52f, 3.0f),   // cabina di pilotaggio
            new(0.6f, Y0 + 0.04f, 0.48f, 0.53f, 3.2f),
            new(-0.8f, Y0 + 0.04f, 0.48f, 0.53f, 3.2f),
            new(-1.6f, Y0 + 0.1f, 0.40f, 0.45f, 3.0f),
            new(-2.4f, Y0 + 0.22f, 0.24f, 0.28f, 2.6f),  // cono di coda
            new(-2.95f, Y0 + 0.34f, 0.1f, 0.12f, 2.3f),
            new(-3.05f, Y0 + 0.36f, 0.04f, 0.05f, 2.2f),
        ];
        Vector3 TwinPaint(Vector3 c, float a)
        {
            float up = MathF.Sin(a), side = MathF.Abs(MathF.Cos(a));
            if (c.Z > 1.6f && c.Z < 2.45f && up > 0.3f && c.Z < 1.6f + (up + 0.1f) * 0.9f) return GlassDark;        // parabrezza
            // Oblò: una fila sui fianchi, uno per tratto (i montanti sono i tratti in mezzo)
            if (c.Z > -1.4f && c.Z < 1.3f && up > 0.12f && up < 0.42f && side > 0.85f && ((int)MathF.Floor((c.Z + 1.4f) / 0.3f)) % 2 == 0) return GlassDark;
            if (up > -0.1f && up < 0.05f && side > 0.6f) return l.Stripe;                                         // fascia
            if (up > -0.25f && up < -0.1f && side > 0.6f) return l.Accent;
            if (c.Z < -0.6f && c.Z > -1.4f && up > -0.05f && up < 0.5f && MathF.Cos(a) > 0.8f && MathF.Abs(c.Z + 1.0f) < 0.22f) return l.Body * 0.82f; // porta
            return up < -0.85f ? l.Body * 0.88f : l.Body;
        }
        // Nel relitto la fusoliera si spezza a metà cabina
        if (part == null) Loft(mb, rings, 16, TwinPaint);
        else
        {
            Loft(P(new Vector3(0f, Y0, 1.6f)), rings[..6], 16, TwinPaint);
            Loft(P(new Vector3(0f, Y0 + 0.1f, -1.4f)), rings[5..], 16, TwinPaint);
        }
        // Ala bassa con diedro e le due gondole
        float wingY = Y0 - 0.36f;
        foreach (float s in new[] { 1f, -1f })
        {
            Wing(P(new Vector3(s * 2.1f, wingY + 0.1f, 0.45f)), new Vector3(s * 0.35f, wingY, 0.5f), new Vector3(s * 3.7f, wingY + 0.24f, 0.35f), 1.05f, 0.55f, 0.15f, l.Body, l.Accent);
            glow.AddBox(new Vector3(s * 3.76f, wingY + 0.24f, 0.55f), new Vector3(0.05f, 0.04f, 0.08f), s > 0f ? new Vector3(1f, 0.1f, 0.1f) : new Vector3(0.1f, 1f, 0.2f));
            float nx = s * 1.55f, ny = wingY + 0.12f;
            var nacelle = P(new Vector3(nx, ny, 0.6f));
            Loft(nacelle, [new Ring(1.75f, ny, 0.12f, 0.12f, 2f, nx), new Ring(1.62f, ny, 0.22f, 0.21f, 2.3f, nx), new Ring(1.2f, ny + 0.02f, 0.25f, 0.27f, 2.6f, nx),
                      new Ring(0.3f, ny + 0.02f, 0.25f, 0.27f, 2.6f, nx), new Ring(-0.35f, ny + 0.04f, 0.14f, 0.15f, 2.4f, nx), new Ring(-0.6f, ny + 0.05f, 0.04f, 0.05f, 2.2f, nx)],
                 12, (c, a) =>
                 {
                     float up = MathF.Sin(a);
                     if (c.Z > 1.55f) return Rubber;                                   // presa d'aria
                     if (c.Z > 0.95f && c.Z < 1.15f && up > -0.3f) return l.Body * 0.8f; // giunto della cappottatura
                     if (up > -0.2f && up < 0.15f && MathF.Abs(MathF.Cos(a)) > 0.7f) return l.Stripe;
                     return l.Body;
                 });
            propeller(new Vector3(nx, ny, 1.72f), 0.82f, 3, l.Body);
            // Scarichi
            nacelle.AddBox(new Vector3(nx + s * 0.2f, ny - 0.05f, 0.95f), new Vector3(0.06f, 0.06f, 0.25f), Rubber);
            // Carrello principale sotto la gondola: gamba, forcella, due ruote
            var leg = P(new Vector3(nx, 0.45f, 0.62f));
            Strut(leg, new Vector3(nx, ny - 0.22f, 0.65f), new Vector3(nx, 0.26f, 0.6f), 0.07f, Metal);
            Strut(leg, new Vector3(nx, ny - 0.18f, 0.95f), new Vector3(nx, 0.45f, 0.62f), 0.035f, Metal);
            foreach (float w in new[] { -0.07f, 0.07f })
                Wheel(P(new Vector3(nx + w, 0.21f, 0.6f)), new Vector3(nx + w, 0.21f, 0.6f), 0.21f, 0.08f);
        }
        // Coda: deriva alta e piani orizzontali
        Wing(P(new Vector3(0f, Y0 + 0.95f, -2.7f)), new Vector3(0f, Y0 + 0.4f, -2.45f), new Vector3(0f, Y0 + 1.5f, -2.95f), 1.0f, 0.5f, 0.09f, l.Stripe, l.Accent, vertical: true);
        foreach (float s in new[] { 1f, -1f })
            Wing(P(new Vector3(s * 0.7f, Y0 + 0.4f, -2.63f)), new Vector3(s * 0.08f, Y0 + 0.36f, -2.55f), new Vector3(s * 1.4f, Y0 + 0.42f, -2.72f), 0.68f, 0.38f, 0.07f, l.Body, l.Accent);
        glow.AddBox(new Vector3(0f, Y0 + 1.52f, -2.97f), new Vector3(0.04f, 0.05f, 0.05f), new Vector3(1f, 1f, 1f));
        glow.AddBox(new Vector3(0f, Y0 + 0.55f, -1.0f), new Vector3(0.06f, 0.04f, 0.08f), new Vector3(1f, 0.15f, 0.1f)); // anticollisione
        // Ruotino anteriore
        Strut(P(new Vector3(0f, 0.45f, 2.28f)), new Vector3(0f, Y0 - 0.3f, 2.25f), new Vector3(0f, 0.17f, 2.3f), 0.05f, Metal);
        Wheel(P(new Vector3(0f, 0.15f, 2.3f)), new Vector3(0f, 0.15f, 2.3f), 0.15f, 0.08f);
    }
}
