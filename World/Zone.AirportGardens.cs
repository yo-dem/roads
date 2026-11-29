using System.Numerics;
using Roads.Rendering;

namespace Roads.World;

/// <summary>
/// Il verde e l'arredo esterno dell'aeroporto: il marciapiede lastricato tra parcheggio e terminal con le strisce
/// pedonali e i dissuasori, i lampioni del parcheggio (illuminano di notte), siepi lungo il parcheggio, il giardino
/// dietro gli hangar (vialetti, prato, aiuole, panchine, un tavolo da picnic, alberi), gruppi d'alberi negli angoli
/// lontani dalle piste, cespugli lungo la recinzione, cestini e cartelli.
/// </summary>
public sealed partial class Zone
{
    private static readonly Vector3 Hedge = new(0.20f, 0.42f, 0.18f);

    /// <summary>Un albero più grande e vario: latifoglia tonda o conifera, del bioma che c'è lì attorno.</summary>
    private void AirTree(MeshBuilder mb, Vector2 at, Random rng)
    {
        AirBox(at, new Vector2(0.3f, 0.3f), 0f);
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateTranslation(at.X, 0f, at.Y) * _apFrame;
        mb.BeginObject();
        float s = 0.9f + rng.NextSingle() * 0.6f;
        if (rng.NextSingle() < 0.4f)
        {
            mb.AddPrism(Vector3.Zero, 0.12f * s, 0.1f * s, 0.8f * s, 6, new Vector3(0.38f, 0.26f, 0.16f));
            var needle = new Vector3(0.12f, 0.36f, 0.20f) * (0.85f + rng.NextSingle() * 0.3f);
            for (int k = 0; k < 3; k++)
                mb.AddPrism(new Vector3(0, (0.6f + k * 0.9f) * s, 0), (1.3f - k * 0.35f) * s, 0.05f, 1.6f * s, 8, needle * (1f + k * 0.06f));
        }
        else
        {
            mb.AddPrism(Vector3.Zero, 0.14f * s, 0.1f * s, 1.6f * s, 6, new Vector3(0.40f, 0.28f, 0.18f));
            var leaf = new Vector3(0.24f, 0.52f, 0.20f) * (0.85f + rng.NextSingle() * 0.3f);
            mb.AddIcosphere(new Vector3(0, 2.3f * s, 0), new Vector3(1.2f, 1.05f, 1.2f) * s, 1, leaf, rng, 0.1f);
            mb.AddIcosphere(new Vector3(0.5f * s, 1.9f * s, 0.3f * s), new Vector3(0.75f, 0.65f, 0.75f) * s, 1, leaf * 1.08f, rng, 0.1f);
        }
        mb.EndObject();
        mb.Transform = _apFrame;
    }

    private void Bush(MeshBuilder mb, Vector2 at, float size, Random rng)
    {
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateTranslation(at.X, 0f, at.Y) * _apFrame;
        var leaf = Hedge * (0.9f + rng.NextSingle() * 0.3f);
        mb.AddIcosphere(new Vector3(0, 0.35f * size, 0), new Vector3(0.6f, 0.45f, 0.6f) * size, 1, leaf, rng, 0.08f);
        if (rng.NextSingle() < 0.4f) // fiorito
            for (int k = 0; k < 5; k++)
                mb.AddBox(new Vector3((rng.NextSingle() - 0.5f) * 0.8f * size, 0.6f * size, (rng.NextSingle() - 0.5f) * 0.8f * size),
                          new Vector3(0.1f, 0.1f, 0.1f), new Vector3(0.95f, 0.45f + rng.NextSingle() * 0.4f, 0.55f));
        mb.Transform = _apFrame;
    }

    private void Bench(MeshBuilder mb, Vector2 at, float turn)
    {
        AirBox(at, new Vector2(0.8f, 0.25f), turn);
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateRotationY(-turn) * Matrix4x4.CreateTranslation(at.X, 0f, at.Y) * _apFrame;
        mb.AddBox(new Vector3(0, 0.42f, 0), new Vector3(1.6f, 0.06f, 0.45f), DoorWood);
        mb.AddBox(new Vector3(0, 0.68f, -0.2f), new Vector3(1.6f, 0.4f, 0.05f), DoorWood);
        foreach (float x in new[] { -0.7f, 0.7f }) mb.AddBox(new Vector3(x, 0.21f, 0), new Vector3(0.06f, 0.42f, 0.42f), Dark);
        mb.Transform = _apFrame;
    }

    private void Bin(MeshBuilder mb, Vector2 at)
    {
        if (!Mine(at)) return;
        mb.Transform = Matrix4x4.CreateTranslation(at.X, 0f, at.Y) * _apFrame;
        mb.AddPrism(Vector3.Zero, 0.03f, 0.03f, 0.9f, 6, Pole);
        mb.AddPrism(new Vector3(0, 0.35f, 0.2f), 0.18f, 0.2f, 0.5f, 8, new Vector3(0.20f, 0.42f, 0.28f));
        mb.Transform = _apFrame;
    }

    /// <summary>Un lampione da parcheggio, doppio: illumina di notte (come quelli in strada).</summary>
    private void ParkingLamp(MeshBuilder mb, MeshBuilder glow, Vector2 at)
    {
        AirBox(at, new Vector2(0.12f, 0.12f), 0f);
        if (!Mine(at)) return;
        const float H = 4.6f;
        mb.Transform = glow.Transform = Matrix4x4.CreateTranslation(at.X, 0f, at.Y) * _apFrame;
        mb.AddPrism(Vector3.Zero, 0.09f, 0.06f, H, 8, Pole);
        foreach (float s in new[] { -1f, 1f })
        {
            mb.AddBox(new Vector3(s * 0.45f, H, 0), new Vector3(0.9f, 0.06f, 0.08f), Pole);
            mb.AddBox(new Vector3(s * 0.85f, H - 0.05f, 0), new Vector3(0.4f, 0.1f, 0.25f), Pole);
            glow.AddBox(new Vector3(s * 0.85f, H - 0.12f, 0), new Vector3(0.34f, 0.03f, 0.2f), LitWindow);
        }
        var w = _ap!.World(at);
        LampLights.Add(new Vector3(w.X, _ap.BaseY + H - 0.3f, w.Y));
        mb.Transform = glow.Transform = _apFrame;
    }

    private void Gardens(MeshBuilder mb, MeshBuilder glow, Random rng)
    {
        var (tc, th) = Airport.Terminal;
        var (pmin, pmax) = Airport.Parking;

        // --- Il marciapiede lastricato tra parcheggio e terminal, con le strisce pedonali e i dissuasori
        float sz0 = pmax.Y, sz1 = tc.Y - th.Y;
        Flat(mb, new Vector2((pmin.X + 34f) * 0.5f, (sz0 + sz1) * 0.5f), 0f, 34f - pmin.X, sz1 - sz0, LaneL, Terrain.Paving, 0.08f);
        for (int k = 0; k < 6; k++)
            Flat(mb, new Vector2(tc.X - 1.25f + k * 0.5f, sz0 + 0.9f), MathF.PI / 2f, 1.8f, 0.3f, LaneL + PaintL, MarkWhite);
        for (float x = pmin.X + 1f; x < 34f; x += 2f)
            if (MathF.Abs(x - tc.X) > 2f)
            {
                var b = new Vector2(x, sz0 + 0.25f);
                AirBox(b, new Vector2(0.1f, 0.1f), 0f);
                if (!Mine(b)) continue;
                mb.Transform = Matrix4x4.CreateTranslation(b.X, 0f, b.Y) * _apFrame;
                mb.AddPrism(Vector3.Zero, 0.09f, 0.08f, 0.7f, 8, new Vector3(0.30f, 0.32f, 0.35f));
                mb.AddPrism(new Vector3(0, 0.55f, 0), 0.095f, 0.095f, 0.08f, 8, MarkWhite);
            }
        Bin(mb, new Vector2(tc.X - 3.3f, sz1 - 0.6f));
        Bin(mb, new Vector2(tc.X + 3.3f, sz1 - 0.6f));

        // --- Lampioni nel parcheggio e siepi lungo i suoi bordi
        for (float x = pmin.X + 6f; x < pmax.X - 2f; x += 12f)
            ParkingLamp(mb, glow, new Vector2(x, (pmin.Y + pmax.Y) * 0.5f + 0.9f));
        foreach (float x in new[] { pmin.X - 0.8f, pmax.X + 0.8f })
        {
            var hc = new Vector2(x, (pmin.Y + pmax.Y) * 0.5f);
            AirBox(hc, new Vector2(0.4f, (pmax.Y - pmin.Y) * 0.5f), 0f);
            if (!Mine(hc)) continue;
            mb.Transform = Matrix4x4.CreateTranslation(hc.X, 0f, hc.Y) * _apFrame;
            for (float z = -(pmax.Y - pmin.Y) * 0.5f + 0.5f; z < (pmax.Y - pmin.Y) * 0.5f; z += 0.9f)
                mb.AddIcosphere(new Vector3(0, 0.45f, z), new Vector3(0.5f, 0.5f, 0.55f), 1, Hedge * (0.9f + rng.NextSingle() * 0.2f), rng, 0.05f);
        }

        // --- Il giardino dietro gli hangar: prato curato, vialetto a croce, aiuole, panchine, picnic, alberi
        var g0 = new Vector2(-28f, -63f);
        var g1 = new Vector2(-8f, -47f);
        var gc = (g0 + g1) * 0.5f;
        Flat(mb, gc, 0f, g1.X - g0.X, 0.9f, GrassL + 0.006f, Terrain.Paving * 0.95f);         // vialetto
        Flat(mb, gc, MathF.PI / 2f, g1.Y - g0.Y, 0.9f, GrassL + 0.006f, Terrain.Paving * 0.95f);
        // Aiuola rotonda al centro coi fiori
        if (Mine(gc))
        {
            mb.Transform = Matrix4x4.CreateTranslation(gc.X, 0f, gc.Y) * _apFrame;
            mb.AddPrism(Vector3.Zero, 2f, 2f, 0.25f, 16, new Vector3(0.70f, 0.66f, 0.60f));
            mb.AddPrism(new Vector3(0, 0.25f, 0), 1.8f, 1.8f, 0.04f, 16, new Vector3(0.36f, 0.26f, 0.18f));
            for (int k = 0; k < 30; k++)
            {
                float a = rng.NextSingle() * MathF.Tau, r = rng.NextSingle() * 1.6f;
                mb.AddBox(new Vector3(MathF.Cos(a) * r, 0.36f, MathF.Sin(a) * r), new Vector3(0.14f, 0.18f, 0.14f),
                          k % 3 == 0 ? new Vector3(0.95f, 0.3f, 0.35f) : k % 3 == 1 ? new Vector3(0.98f, 0.85f, 0.2f) : new Vector3(0.65f, 0.4f, 0.9f));
            }
            AirBox(gc, new Vector2(2f, 2f), 0f);
        }
        Bench(mb, gc + new Vector2(-3.4f, 1.4f), 0f);
        Bench(mb, gc + new Vector2(3.4f, -1.4f), MathF.PI);
        Bench(mb, gc + new Vector2(1.4f, 3.4f), MathF.PI / 2f);
        Bin(mb, gc + new Vector2(-1.4f, -3f));
        var picnic = gc + new Vector2(-6f, -5f);
        AirBox(picnic, new Vector2(1.2f, 1.1f), 0f);
        if (Mine(picnic))
        {
            mb.Transform = Matrix4x4.CreateTranslation(picnic.X, 0f, picnic.Y) * _apFrame;
            mb.AddBox(new Vector3(0, 0.75f, 0), new Vector3(2f, 0.08f, 0.9f), DoorWood);
            foreach (float sz in new[] { -0.8f, 0.8f }) mb.AddBox(new Vector3(0, 0.45f, sz), new Vector3(2f, 0.06f, 0.35f), DoorWood);
            foreach (float sx in new[] { -0.8f, 0.8f }) mb.AddBox(new Vector3(sx, 0.38f, 0), new Vector3(0.08f, 0.76f, 2f), DoorWood * 0.8f);
        }
        foreach (var t in new[] { new Vector2(-26f, -60f), new Vector2(-26f, -50f), new Vector2(-10f, -61f), new Vector2(-10.5f, -49.5f),
                                  new Vector2(-21f, -61.5f), new Vector2(-15f, -48.5f) })
            AirTree(mb, t, rng);
        for (int k = 0; k < 10; k++)
            Bush(mb, new Vector2(g0.X + 1f + rng.NextSingle() * (g1.X - g0.X - 2f), (k % 2 == 0 ? g0.Y + 0.8f : g1.Y - 0.8f)), 0.8f + rng.NextSingle() * 0.5f, rng);

        // --- Gruppi d'alberi negli angoli e cespugli lungo la recinzione (lontano da piste, piazzale ed edifici)
        foreach (var (center, n) in new[] { (new Vector2(Airport.MaxX - 8f, Airport.MinZ + 10f), 6), (new Vector2(Airport.MinX + 6f, Airport.MaxZ - 8f), 5),
                                            (new Vector2(Airport.MaxX - 7f, Airport.MaxZ - 6f), 4), (new Vector2(46f, -56f), 3) })
            for (int k = 0; k < n; k++)
            {
                float a = k * 2.4f + rng.NextSingle(), r = 1.5f + rng.NextSingle() * 4f;
                var p = center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
                if (Airport.OnRunway(p, 6f)) continue;
                AirTree(mb, p, rng);
            }
        for (float x = Airport.MinX + 4f; x < Airport.MaxX - 4f; x += 5f + rng.NextSingle() * 4f)
            if (!Airport.OnRunway(new Vector2(x, Airport.MaxZ - 1.5f), 4f))
                Bush(mb, new Vector2(x, Airport.MaxZ - 1.5f), 0.7f + rng.NextSingle() * 0.6f, rng);
        for (float z = -20f; z < Airport.MaxZ - 4f; z += 6f + rng.NextSingle() * 3f)
            foreach (float x in new[] { Airport.MinX + 1.5f, Airport.MaxX - 1.5f })
                if (!Airport.OnRunway(new Vector2(x, z), 4f))
                    Bush(mb, new Vector2(x, z), 0.7f + rng.NextSingle() * 0.5f, rng);
        mb.Transform = glow.Transform = _apFrame;
    }
}
