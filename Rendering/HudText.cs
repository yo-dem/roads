using System.Numerics;

namespace Roads.Rendering;

/// <summary>
/// Testo a tratti per l'interfaccia (il garage, i cartelli): lettere maiuscole, cifre, un po' di punteggiatura e le
/// vocali accentate, disegnate come spezzate in un quadrato 0..1 (y verso il basso), nello stile della bussola.
/// Le minuscole si scrivono maiuscole.
/// </summary>
public partial class HudGeometry
{
    private static Vector2[] P(params float[] xy)
    {
        var pts = new Vector2[xy.Length / 2];
        for (int i = 0; i < pts.Length; i++) pts[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
        return pts;
    }

    private static readonly Vector2[] GlyphRing = P(0.15f, 0, 0.85f, 0, 1, 0.15f, 1, 0.85f, 0.85f, 1, 0.15f, 1, 0, 0.85f, 0, 0.15f, 0.15f, 0);
    private static Vector2[] Dot(float x, float y) => P(x - 0.06f, y - 0.06f, x + 0.06f, y - 0.06f, x + 0.06f, y + 0.06f, x - 0.06f, y + 0.06f, x - 0.06f, y - 0.06f);

    // Ogni carattere è una serie di spezzate in un quadrato 0..1 (y verso il basso)
    private static readonly Dictionary<char, Vector2[][]> Glyphs = new()
    {
        ['A'] = [P(0, 1, 0.5f, 0, 1, 1), P(0.2f, 0.6f, 0.8f, 0.6f)],
        ['B'] = [P(0, 1, 0, 0, 0.75f, 0, 0.95f, 0.15f, 0.95f, 0.35f, 0.75f, 0.5f, 0, 0.5f), P(0.75f, 0.5f, 1, 0.65f, 1, 0.85f, 0.8f, 1, 0, 1)],
        ['C'] = [P(1, 0.12f, 0.85f, 0, 0.15f, 0, 0, 0.15f, 0, 0.85f, 0.15f, 1, 0.85f, 1, 1, 0.88f)],
        ['D'] = [P(0, 0, 0, 1, 0.65f, 1, 1, 0.75f, 1, 0.25f, 0.65f, 0, 0, 0)],
        ['E'] = [P(1, 0, 0, 0, 0, 1, 1, 1), P(0, 0.5f, 0.8f, 0.5f)],
        ['F'] = [P(1, 0, 0, 0, 0, 1), P(0, 0.5f, 0.8f, 0.5f)],
        ['G'] = [P(1, 0.15f, 0.85f, 0, 0.15f, 0, 0, 0.15f, 0, 0.85f, 0.15f, 1, 0.85f, 1, 1, 0.85f, 1, 0.55f, 0.55f, 0.55f)],
        ['H'] = [P(0, 0, 0, 1), P(1, 0, 1, 1), P(0, 0.5f, 1, 0.5f)],
        ['I'] = [P(0.5f, 0, 0.5f, 1), P(0.2f, 0, 0.8f, 0), P(0.2f, 1, 0.8f, 1)],
        ['J'] = [P(1, 0, 1, 0.85f, 0.85f, 1, 0.15f, 1, 0, 0.85f, 0, 0.7f)],
        ['K'] = [P(0, 0, 0, 1), P(1, 0, 0, 0.6f), P(0.3f, 0.4f, 1, 1)],
        ['L'] = [P(0, 0, 0, 1, 1, 1)],
        ['M'] = [P(0, 1, 0, 0, 0.5f, 0.55f, 1, 0, 1, 1)],
        ['N'] = [P(0, 1, 0, 0, 1, 1, 1, 0)],
        ['O'] = [GlyphRing],
        ['P'] = [P(0, 1, 0, 0, 0.8f, 0, 1, 0.15f, 1, 0.4f, 0.8f, 0.55f, 0, 0.55f)],
        ['Q'] = [GlyphRing, P(0.6f, 0.7f, 1.05f, 1.1f)],
        ['R'] = [P(0, 1, 0, 0, 0.8f, 0, 1, 0.15f, 1, 0.4f, 0.8f, 0.55f, 0, 0.55f), P(0.45f, 0.55f, 1, 1)],
        ['S'] = [P(1, 0.12f, 0.85f, 0, 0.15f, 0, 0, 0.15f, 0, 0.35f, 0.15f, 0.5f, 0.85f, 0.5f, 1, 0.65f, 1, 0.85f, 0.85f, 1, 0.15f, 1, 0, 0.88f)],
        ['T'] = [P(0, 0, 1, 0), P(0.5f, 0, 0.5f, 1)],
        ['U'] = [P(0, 0, 0, 0.85f, 0.15f, 1, 0.85f, 1, 1, 0.85f, 1, 0)],
        ['V'] = [P(0, 0, 0.5f, 1, 1, 0)],
        ['W'] = [P(0, 0, 0.22f, 1, 0.5f, 0.4f, 0.78f, 1, 1, 0)],
        ['X'] = [P(0, 0, 1, 1), P(1, 0, 0, 1)],
        ['Y'] = [P(0, 0, 0.5f, 0.5f, 1, 0), P(0.5f, 0.5f, 0.5f, 1)],
        ['Z'] = [P(0, 0, 1, 0, 0, 1, 1, 1)],
        ['0'] = [GlyphRing, P(0.85f, 0.15f, 0.15f, 0.85f)],
        ['1'] = [P(0.2f, 0.2f, 0.55f, 0, 0.55f, 1), P(0.2f, 1, 0.9f, 1)],
        ['2'] = [P(0, 0.2f, 0.2f, 0, 0.8f, 0, 1, 0.2f, 1, 0.4f, 0, 1, 1, 1)],
        ['3'] = [P(0, 0, 1, 0, 0.45f, 0.45f, 0.8f, 0.45f, 1, 0.62f, 1, 0.85f, 0.85f, 1, 0, 1)],
        ['4'] = [P(0.75f, 1, 0.75f, 0, 0, 0.7f, 1, 0.7f)],
        ['5'] = [P(1, 0, 0, 0, 0, 0.45f, 0.8f, 0.45f, 1, 0.6f, 1, 0.85f, 0.85f, 1, 0, 1)],
        ['6'] = [P(0.9f, 0, 0.3f, 0, 0, 0.35f, 0, 0.85f, 0.15f, 1, 0.85f, 1, 1, 0.85f, 1, 0.6f, 0.85f, 0.45f, 0, 0.45f)],
        ['7'] = [P(0, 0, 1, 0, 0.35f, 1)],
        ['8'] = [P(0.15f, 0, 0.85f, 0, 0.85f, 0.45f, 0.15f, 0.45f, 0.15f, 0), P(0, 0.45f, 1, 0.45f, 1, 1, 0, 1, 0, 0.45f)],
        ['9'] = [P(1, 0.55f, 0.15f, 0.55f, 0, 0.4f, 0, 0.15f, 0.15f, 0, 0.85f, 0, 1, 0.15f, 1, 0.65f, 0.7f, 1, 0.1f, 1)],
        ['.'] = [Dot(0.5f, 0.94f)],
        [','] = [P(0.55f, 0.88f, 0.4f, 1.15f)],
        [':'] = [Dot(0.5f, 0.3f), Dot(0.5f, 0.94f)],
        ['-'] = [P(0.15f, 0.5f, 0.85f, 0.5f)],
        ['+'] = [P(0.5f, 0.2f, 0.5f, 0.8f), P(0.2f, 0.5f, 0.8f, 0.5f)],
        ['/'] = [P(0.9f, 0, 0.1f, 1)],
        ['%'] = [P(0.9f, 0, 0.1f, 1), Dot(0.15f, 0.15f), Dot(0.85f, 0.85f)],
        ['!'] = [P(0.5f, 0, 0.5f, 0.7f), Dot(0.5f, 0.94f)],
        ['?'] = [P(0, 0.2f, 0.2f, 0, 0.8f, 0, 1, 0.2f, 1, 0.35f, 0.5f, 0.6f, 0.5f, 0.72f), Dot(0.5f, 0.94f)],
        ['('] = [P(0.7f, 0, 0.4f, 0.25f, 0.4f, 0.75f, 0.7f, 1)],
        [')'] = [P(0.3f, 0, 0.6f, 0.25f, 0.6f, 0.75f, 0.3f, 1)],
        ['\''] = [P(0.5f, 0, 0.42f, 0.28f)],
        ['<'] = [P(0.8f, 0.1f, 0.2f, 0.5f, 0.8f, 0.9f)],
        ['>'] = [P(0.2f, 0.1f, 0.8f, 0.5f, 0.2f, 0.9f)],
    };

    /// <summary>Le vocali accentate: la lettera di base e l'accento (grave o acuto) sopra.</summary>
    private static readonly Dictionary<char, (char Base, bool Acute)> Accented = new()
    {
        ['À'] = ('A', false), ['È'] = ('E', false), ['É'] = ('E', true), ['Ì'] = ('I', false),
        ['Ò'] = ('O', false), ['Ù'] = ('U', false),
    };

    /// <summary>
    /// I tratti di un carattere (spezzate in un quadrato 0..1, y verso il basso), per scriverlo anche nel mondo 3D
    /// (cartelli, segni sull'asfalto). Le accentate danno la lettera di base; null se il carattere non c'è.
    /// </summary>
    public static Vector2[][]? Strokes(char c)
    {
        c = char.ToUpperInvariant(c);
        if (Accented.TryGetValue(c, out var acc)) c = acc.Base;
        return Glyphs.TryGetValue(c, out var s) ? s : null;
    }

    /// <summary>Lettera centrata in <paramref name="center"/>, alta <paramref name="size"/> pixel.</summary>
    public void Letter(char c, Vector2 center, float size, float stroke, Vector4 color)
    {
        c = char.ToUpperInvariant(c);
        float w = size * 0.72f;
        Vector2 origin = center - new Vector2(w, size) * 0.5f;
        if (Accented.TryGetValue(c, out var acc))
        {
            Letter(acc.Base, center, size, stroke, color);
            Vector2 a = origin + new Vector2(acc.Acute ? 0.68f : 0.32f, -0.32f) * new Vector2(w, size);
            Vector2 b = origin + new Vector2(acc.Acute ? 0.42f : 0.58f, -0.12f) * new Vector2(w, size);
            Line(a, b, stroke, color);
            return;
        }
        if (!Glyphs.TryGetValue(c, out var strokes)) return;
        foreach (var poly in strokes)
            for (int i = 0; i + 1 < poly.Length; i++)
            {
                Vector2 a = origin + poly[i] * new Vector2(w, size), b = origin + poly[i + 1] * new Vector2(w, size);
                // Allungo di mezzo tratto agli estremi: gli angoli restano pieni
                Vector2 d = Vector2.Normalize(b - a) * (stroke * 0.5f);
                Line(a - d, b + d, stroke, color);
            }
    }

    /// <summary>Larghezza in pixel di <paramref name="text"/> scritto alto <paramref name="size"/>.</summary>
    public static float TextWidth(string text, float size) =>
        text.Length == 0 ? 0f : text.Sum(ch => ch == ' ' ? size * 0.55f : size * 0.98f) - size * 0.26f;

    /// <summary>
    /// Scrive <paramref name="text"/> con l'angolo in alto a sinistra in <paramref name="topLeft"/>, alto
    /// <paramref name="size"/> pixel (tratto in proporzione se <paramref name="stroke"/> non è dato).
    /// </summary>
    public void Text(string text, Vector2 topLeft, float size, Vector4 color, float stroke = 0f)
    {
        if (stroke <= 0f) stroke = MathF.Max(1.2f, size * 0.13f);
        float x = topLeft.X;
        foreach (char ch in text)
        {
            if (ch == ' ') { x += size * 0.55f; continue; }
            Letter(ch, new Vector2(x + size * 0.36f, topLeft.Y + size * 0.5f), size, stroke, color);
            x += size * 0.98f;
        }
    }
}
