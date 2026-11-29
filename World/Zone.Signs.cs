using System.Numerics;
using Roads.Rendering;

namespace Roads.World;

/// <summary>
/// I cartelli stradali del pezzo (li decide <see cref="Signposts"/>): un palo all'angolo dell'incrocio con le frecce
/// una sopra l'altra, ognuna orientata verso la strada da prendere, a punta. Colori come i cartelli turistici: marrone il
/// centro, blu le stazioni, verde l'aeroporto; scritte bianche su entrambe le facce (si leggono da tutte e due le parti).
/// </summary>
public sealed partial class Zone
{
    private static Vector3 SignColor(SignKind k) => k switch
    {
        SignKind.Centre => new(0.50f, 0.30f, 0.16f),
        SignKind.Station => new(0.14f, 0.32f, 0.70f),
        _ => new(0.10f, 0.48f, 0.26f),
    };

    private const float SignLetter = Signpost.Letter; // altezza delle lettere (un cartello vero: lettere di 20-25 cm)

    private void BuildSignposts(MeshBuilder mb, List<(float X, float Z, float R)> placed)
    {
        foreach (var post in Signposts.All)
        {
            var p = new Vector3(post.Pos.X - Origin.X, 0f, post.Pos.Y - Origin.Z);
            if (!InZone(p, 0.5f)) continue;
            p.Y = HeightLocal(p.X, p.Z) + PathRaise;
            float top = 1.5f + post.Blades.Count * 0.24f;
            Matrix4x4 old = mb.Transform;
            mb.Transform = Matrix4x4.CreateTranslation(p) * old;
            // (non è un oggetto che sbiadisce: i cartelli si vedono sempre, servono a orientarsi)
            mb.AddPrism(Vector3.Zero, 0.035f, 0.03f, top + 0.08f, 8, Pole);
            mb.AddPrism(new Vector3(0, top + 0.08f, 0), 0.045f, 0.01f, 0.05f, 8, Pole); // tappo
            for (int i = 0; i < post.Blades.Count; i++)
            {
                var (text, dir, kind) = post.Blades[i];
                float y = top - 0.06f - i * 0.24f;
                // La freccia lungo +X locale, ruotata verso la strada da prendere
                float yaw = MathF.Atan2(-dir.Y, dir.X);
                mb.Transform = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(p) * old;
                SignBlade(mb, y, text, SignColor(kind));
            }
            mb.Transform = Matrix4x4.CreateTranslation(p) * old;
            mb.Transform = old;
            AddCollider(p.X, p.Z, 0.12f);
            placed.Add((p.X, p.Z, 0.5f));
        }
    }

    /// <summary>Una freccia: tavola rettangolare con la punta verso +X, la cornice chiara e il testo sulle due facce.</summary>
    private static void SignBlade(MeshBuilder mb, float y, string text, Vector3 color)
    {
        const float H = 0.19f, T = 0.025f, Tip = Signpost.Tip;
        float len = HudGeometry.TextWidth(text, SignLetter) + Signpost.Pad; // (le stesse misure con cui Signposts calcola l'ingombro)
        float x0 = Signpost.Inset, x1 = x0 + len; // dal palo in fuori
        Matrix4x4 old = mb.Transform;
        mb.AddBox(new Vector3((x0 + x1) * 0.5f, y, 0f), new Vector3(len, H, T), color);
        // La punta: un prisma triangolare
        Vector3 a = new(x1, y + H * 0.5f, 0f), b = new(x1 + Tip, y, 0f), c = new(x1, y - H * 0.5f, 0f);
        foreach (float s in new[] { -1f, 1f })
        {
            var off = new Vector3(0f, 0f, s * T * 0.5f);
            if (s > 0f) mb.AddTriangle(a + off, b + off, c + off, color);
            else mb.AddTriangle(c + off, b + off, a + off, color);
        }
        mb.AddQuad(a + new Vector3(0, 0, T * 0.5f), a - new Vector3(0, 0, T * 0.5f), b - new Vector3(0, 0, T * 0.5f), b + new Vector3(0, 0, T * 0.5f), color);
        mb.AddQuad(b + new Vector3(0, 0, T * 0.5f), b - new Vector3(0, 0, T * 0.5f), c - new Vector3(0, 0, T * 0.5f), c + new Vector3(0, 0, T * 0.5f), color);
        // Il testo, bianco, su entrambe le facce (sul retro specchiato, così si legge anche da dietro)
        var white = new Vector3(0.96f, 0.96f, 0.94f);
        float start = x0 + 0.11f;
        foreach (float face in new[] { 1f, -1f })
        {
            mb.Transform = (face > 0f ? Matrix4x4.Identity
                                      : Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(x0 + x1, 0f, 0f)) * old;
            Text3D(mb, text, new Vector3(start, y + SignLetter * 0.5f, T * 0.5f + 0.004f), SignLetter, white);
        }
        mb.Transform = old;
    }

    /// <summary>
    /// Scrive <paramref name="text"/> nel piano XY (lettura lungo +X, alto <paramref name="size"/>), con l'angolo in alto
    /// a sinistra in <paramref name="topLeft"/>: ogni tratto delle lettere è una sottile barretta.
    /// </summary>
    public static void Text3D(MeshBuilder mb, string text, Vector3 topLeft, float size, Vector3 color)
    {
        float w = size * 0.72f, stroke = MathF.Max(0.012f, size * 0.13f), x = topLeft.X;
        Matrix4x4 old = mb.Transform;
        foreach (char ch in text)
        {
            if (ch == ' ') { x += size * 0.55f; continue; }
            if (HudGeometry.Strokes(ch) is { } strokes)
                foreach (var poly in strokes)
                    for (int i = 0; i + 1 < poly.Length; i++)
                    {
                        Vector2 pa = new(x + poly[i].X * w, topLeft.Y - poly[i].Y * size);
                        Vector2 pb = new(x + poly[i + 1].X * w, topLeft.Y - poly[i + 1].Y * size);
                        Vector2 d = pb - pa;
                        float l = d.Length();
                        if (l < 1e-4f) continue;
                        Vector2 m = (pa + pb) * 0.5f;
                        mb.Transform = Matrix4x4.CreateRotationZ(MathF.Atan2(d.Y, d.X)) * Matrix4x4.CreateTranslation(m.X, m.Y, topLeft.Z) * old;
                        mb.AddBox(Vector3.Zero, new Vector3(l + stroke, stroke, 0.006f), color);
                    }
            x += size * 0.98f;
        }
        mb.Transform = old;
    }
}
