using System.Numerics;
using Roads.Rendering;

namespace Roads.World;

/// <summary>
/// Arredi a misura del personaggio (alto 0,78: un'unità sono circa due metri): sedie, panchine, sgabelli e tavoli.
/// Ogni seduta registra i suoi posti (vedi <see cref="Seats"/>): non c'è niente a forma di sedia su cui non ci si possa
/// sedere. I modelli guardano verso +Z locale (chi si siede guarda +Z) e stanno nella posa di <c>mb.Transform</c>.
/// </summary>
public sealed partial class Zone
{
    private static readonly Vector3 SeatMetal = new(0.36f, 0.38f, 0.42f);

    /// <summary>
    /// Registra un posto a sedere: <paramref name="local"/> è dove sta il sedere e <paramref name="facing"/> dove
    /// guarda chi siede, nel sistema di <c>mb.Transform</c> (che porta al pezzo di territorio).
    /// </summary>
    private void RegisterSeat(MeshBuilder mb, Vector3 local, Vector3 facing)
    {
        var p = Vector3.Transform(local, mb.Transform) + Origin;
        var f = Vector3.TransformNormal(facing, mb.Transform);
        Seats.Add((p, MathF.Atan2(f.X, f.Z)));
    }

    /// <summary>Una sedia: seduta imbottita, schienale, quattro gambe (con <paramref name="arms"/> i braccioli).</summary>
    private void ChairModel(MeshBuilder mb, Vector3 at, Vector3 color, bool arms = false, Vector3? legs = null)
    {
        Matrix4x4 old = mb.Transform;
        mb.Transform = Matrix4x4.CreateTranslation(at) * old;
        const float S = SeatHeight, W = 0.25f, D = 0.23f;
        var leg = legs ?? SeatMetal;
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                mb.AddBox(new Vector3(sx * (W * 0.5f - 0.02f), S * 0.5f, sz * (D * 0.5f - 0.02f)), new Vector3(0.025f, S, 0.025f), leg);
        mb.AddBox(new Vector3(0, S - 0.012f, 0), new Vector3(W, 0.025f, D), leg);                    // telaio
        mb.AddBox(new Vector3(0, S + 0.012f, 0.005f), new Vector3(W - 0.02f, 0.03f, D - 0.02f), color); // cuscino
        mb.AddBox(new Vector3(0, S + 0.13f, -D * 0.5f + 0.015f), new Vector3(W - 0.02f, 0.2f, 0.03f), color * 0.92f); // schienale
        foreach (float sx in new[] { -1f, 1f })
            mb.AddBox(new Vector3(sx * (W * 0.5f - 0.02f), S + 0.12f, -D * 0.5f + 0.015f), new Vector3(0.022f, 0.24f, 0.022f), leg);
        if (arms)
            foreach (float sx in new[] { -1f, 1f })
                mb.AddBox(new Vector3(sx * (W * 0.5f), S + 0.09f, 0f), new Vector3(0.025f, 0.02f, D - 0.02f), leg);
        RegisterSeat(mb, new Vector3(0f, S + 0.02f, -0.01f), Vector3.UnitZ);
        mb.Transform = old;
    }

    /// <summary>
    /// Una panchina lunga <paramref name="length"/>: assi di legno sulla seduta e sullo schienale, fianchi in ghisa; un posto
    /// ogni 0,4 unità.
    /// </summary>
    private void BenchModel(MeshBuilder mb, Vector3 at, float length, Vector3? wood = null, bool back = true)
    {
        Matrix4x4 old = mb.Transform;
        mb.Transform = Matrix4x4.CreateTranslation(at) * old;
        const float S = SeatHeight, D = 0.24f;
        var w = wood ?? DoorWood;
        var iron = new Vector3(0.16f, 0.17f, 0.18f);
        foreach (float x in length > 1.3f ? new[] { -length * 0.5f + 0.06f, 0f, length * 0.5f - 0.06f } : new[] { -length * 0.5f + 0.06f, length * 0.5f - 0.06f })
        {
            mb.AddBox(new Vector3(x, S * 0.5f, D * 0.35f), new Vector3(0.03f, S, 0.03f), iron);          // gamba davanti
            mb.AddBox(new Vector3(x, S * 0.5f, -D * 0.35f), new Vector3(0.03f, S, 0.03f), iron);         // gamba dietro
            mb.AddBox(new Vector3(x, S - 0.02f, 0f), new Vector3(0.03f, 0.03f, D), iron);                  // traversa
            if (back) mb.AddBox(new Vector3(x, S + 0.12f, -D * 0.5f), new Vector3(0.03f, 0.26f, 0.03f), iron);
            mb.AddBox(new Vector3(x, S * 0.5f, 0f), new Vector3(0.022f, 0.022f, D * 0.7f), iron);        // crociera
        }
        for (int k = 0; k < 3; k++) // assi della seduta, con la fessura
            mb.AddBox(new Vector3(0, S + 0.012f, -D * 0.5f + 0.04f + k * 0.08f), new Vector3(length, 0.022f, 0.065f), w * (0.95f + 0.05f * k));
        if (back)
            for (int k = 0; k < 2; k++)
                mb.AddBox(new Vector3(0, S + 0.1f + k * 0.1f, -D * 0.5f - 0.005f), new Vector3(length, 0.065f, 0.02f), w * 0.92f);
        int n = Math.Max(1, (int)(length / 0.4f));
        for (int i = 0; i < n; i++)
            RegisterSeat(mb, new Vector3(-length * 0.5f + (i + 0.5f) * length / n, S + 0.02f, -0.01f), Vector3.UnitZ);
        mb.Transform = old;
    }

    /// <summary>Uno sgabello alto (seduta tonda a <paramref name="height"/>, poggiapiedi): chi siede guarda +Z.</summary>
    private void StoolModel(MeshBuilder mb, Vector3 at, float height, Vector3 cushion)
    {
        Matrix4x4 old = mb.Transform;
        mb.Transform = Matrix4x4.CreateTranslation(at) * old;
        mb.AddPrism(Vector3.Zero, 0.1f, 0.1f, 0.02f, 10, SeatMetal);                // base
        mb.AddPrism(new Vector3(0, 0.02f, 0), 0.02f, 0.02f, height - 0.04f, 8, SeatMetal);
        mb.AddPrism(new Vector3(0, height * 0.4f, 0), 0.08f, 0.08f, 0.015f, 10, SeatMetal); // poggiapiedi
        mb.AddPrism(new Vector3(0, height - 0.03f, 0), 0.1f, 0.1f, 0.05f, 12, cushion);
        RegisterSeat(mb, new Vector3(0f, height + 0.02f, 0f), Vector3.UnitZ);
        mb.Transform = old;
    }

    /// <summary>Un tavolino tondo (gamba centrale e piede a croce), alto quanto un tavolo per il personaggio.</summary>
    private static void RoundTable(MeshBuilder mb, Vector3 at, float radius, Vector3 top)
    {
        const float H = 0.40f;
        mb.AddBox(at + new Vector3(0, 0.01f, 0), new Vector3(radius * 1.3f, 0.02f, 0.04f), SeatMetal);
        mb.AddBox(at + new Vector3(0, 0.01f, 0), new Vector3(0.04f, 0.02f, radius * 1.3f), SeatMetal);
        mb.AddPrism(at, 0.025f, 0.025f, H - 0.02f, 8, SeatMetal);
        mb.AddPrism(at + new Vector3(0, H - 0.02f, 0), radius, radius, 0.025f, 14, top);
    }

    /// <summary>Un tavolo da picnic: piano e due panche attaccate (quattro posti, due per lato, rivolti al tavolo).</summary>
    private void PicnicTable(MeshBuilder mb, Vector3 at)
    {
        Matrix4x4 old = mb.Transform;
        mb.Transform = Matrix4x4.CreateTranslation(at) * old;
        const float L = 1.0f, H = 0.36f;
        var w = DoorWood;
        for (int k = 0; k < 4; k++) mb.AddBox(new Vector3(0, H, -0.165f + k * 0.11f), new Vector3(L, 0.025f, 0.1f), w * (0.95f + 0.03f * k));
        foreach (float sz in new[] { -1f, 1f })
        {
            for (int k = 0; k < 2; k++) mb.AddBox(new Vector3(0, SeatHeight, sz * (0.38f + (k - 0.5f) * 0.09f)), new Vector3(L, 0.022f, 0.08f), w);
            foreach (float x in new[] { -L * 0.4f, L * 0.4f })
            {
                // Gambe a X: dal piano a terra, di sbieco verso le panche
                var keep = mb.Transform;
                mb.Transform = Matrix4x4.CreateRotationX(sz * 0.6f) * Matrix4x4.CreateTranslation(x, H * 0.5f, sz * 0.18f) * keep;
                mb.AddBox(Vector3.Zero, new Vector3(0.04f, H * 1.15f, 0.05f), w * 0.8f);
                mb.Transform = keep;
                mb.AddBox(new Vector3(x, SeatHeight - 0.03f, sz * 0.25f), new Vector3(0.04f, 0.04f, 0.55f), w * 0.8f);
            }
            foreach (float x in new[] { -0.25f, 0.25f })
                RegisterSeat(mb, new Vector3(x, SeatHeight + 0.02f, sz * 0.4f), new Vector3(0f, 0f, -sz));
        }
        mb.Transform = old;
    }
}
