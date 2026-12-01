using System.Numerics;
using Roads.Rendering;

namespace Roads.World;

/// <summary>
/// I mezzi e gli oggetti dell'aeroporto, modellati come gli aerei (<see cref="PlaneModel"/>): solidi arrotondati per
/// sezioni, coi dettagli (vetri, fasce, griglie, serrande) dipinti sulle facce dello stesso solido o in rilievo di
/// almeno un paio di centimetri, mai appoggiati a filo. Sistema del modello: +Z il muso, Y da terra, a scala del
/// personaggio (alto 0,78: un'unità ≈ 2,1 m).
/// </summary>
public static class VehicleModels
{
    public static readonly Vector3 Glass = new(0.30f, 0.42f, 0.52f);
    public static readonly Vector3 Rubber = new(0.07f, 0.07f, 0.08f);
    public static readonly Vector3 Chrome = new(0.78f, 0.80f, 0.84f);
    public static readonly Vector3 Steel = new(0.55f, 0.57f, 0.60f);
    public static readonly Vector3 Dark = new(0.16f, 0.16f, 0.18f);
    public static readonly Vector3 Amber = new(1f, 0.62f, 0.12f);
    public static readonly Vector3 HeadLamp = new(1f, 0.95f, 0.8f);

    /// <summary>
    /// Scatola con gli spigoli arrotondati (superellisse) da <paramref name="z0"/> a <paramref name="z1"/>, larga e alta
    /// 2·hw e 2·hh attorno a (x, y); smussata davanti e dietro. <paramref name="paint"/> colora ogni faccia.
    /// </summary>
    public static void RBox(MeshBuilder mb, float x, float y, float z0, float z1, float hw, float hh, Func<Vector3, float, Vector3> paint,
                            float bevel = 0.04f, float square = 6f, int sides = 16)
    {
        PlaneModel.Loft(mb,
        [
            new(z0, y, hw - bevel, hh - bevel, square, x), new(z0 + bevel, y, hw, hh, square, x),
            new(z1 - bevel, y, hw, hh, square, x), new(z1, y, hw - bevel, hh - bevel, square, x),
        ], sides, paint);
    }

    public static void RBox(MeshBuilder mb, float x, float y, float z0, float z1, float hw, float hh, Vector3 color, float bevel = 0.04f, float square = 6f)
        => RBox(mb, x, y, z0, z1, hw, hh, (_, _) => color, bevel, square);

    /// <summary>Ruota con la gomma, il cerchio, i bulloni e (se dato) il parafango sopra. Asse lungo X.</summary>
    public static void Wheel(MeshBuilder mb, Vector3 at, float r, float w, Vector3? fender = null)
    {
        PlaneModel.Wheel(mb, at, r, w);
        if (fender is not { } f) return;
        float side = MathF.Sign(at.X == 0f ? 1f : at.X);
        // Parafango ad arco: quattro spicchi sopra la ruota
        for (int k = 0; k < 4; k++)
        {
            float a0 = MathF.PI * (0.05f + k * 0.225f), a1 = MathF.PI * (0.05f + (k + 1) * 0.225f);
            Vector3 p0 = at + new Vector3(0f, MathF.Sin(a0), MathF.Cos(a0)) * (r + 0.05f), p1 = at + new Vector3(0f, MathF.Sin(a1), MathF.Cos(a1)) * (r + 0.05f);
            Vector3 o = new(side * (w * 0.5f + 0.03f), 0f, 0f), i = new(-side * (w * 0.5f + 0.01f), 0f, 0f);
            Vector3 up = (p0 + p1) * 0.5f - at;
            Quad(mb, p0 + o, p1 + o, p1 + i, p0 + i, up, f);
        }
    }

    private static void Axle(MeshBuilder mb, float span, float y, float z, float floor)
    {
        mb.AddBox(new Vector3(0f, y, z), new Vector3(span, 0.055f, 0.055f), Dark);
        mb.AddBox(new Vector3(0f, (y + floor) * 0.5f, z), new Vector3(0.26f, floor - y + 0.035f, 0.10f), Dark);
    }

    private static void Quad(MeshBuilder mb, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector3 color)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) (b, d) = (d, b);
        mb.AddQuad(a, b, c, d, color);
    }

    /// <summary>Cabina di camion: sezioni dal retro al parabrezza inclinato, vetri laterali e parabrezza dipinti, griglia.</summary>
    private static void TruckCab(MeshBuilder mb, MeshBuilder glow, float zBack, float zFront, float hw, float floorY, float roofY, Vector3 body, Vector3 band)
    {
        float midY = (floorY + roofY) * 0.5f, hh = (roofY - floorY) * 0.5f;
        PlaneModel.Loft(mb,
        [
            new(zBack, midY, hw - 0.04f, hh - 0.04f, 6f), new(zBack + 0.04f, midY, hw, hh, 6f),
            new(zFront - 0.32f, midY, hw, hh, 6f), new(zFront - 0.06f, midY - 0.05f, hw, hh * 0.86f, 6f),
            new(zFront, midY - 0.12f, hw - 0.04f, hh * 0.66f, 6f),
        ], 16, (c, a) =>
        {
            float up = MathF.Sin(a), side = MathF.Abs(MathF.Cos(a));
            if (c.Z == zFront) return body;                                                            // frontale
            if (c.Z > zFront - 0.3f && up > 0.15f) return Glass;                                        // parabrezza
            if (c.Z > zBack + 0.25f && c.Z < zFront - 0.38f && up > 0.2f && up < 0.75f && side > 0.6f) return Glass; // finestrini
            if (up > -0.45f && up < -0.25f && side > 0.6f) return band;
            return body;
        });
        // Griglia e paraurti, fari (accesi di notte), specchietti
        RBox(mb, 0f, floorY + 0.12f, zFront - 0.04f, zFront + 0.06f, hw * 0.98f, 0.08f, Dark, 0.02f);
        RBox(mb, 0f, floorY + 0.32f, zFront - 0.12f, zFront + 0.02f, hw * 0.5f, 0.1f, Dark, 0.02f);
        foreach (float s in new[] { -1f, 1f })
        {
            glow.AddBox(new Vector3(s * hw * 0.72f, floorY + 0.3f, zFront - 0.02f), new Vector3(0.16f, 0.08f, 0.06f), HeadLamp);
            PlaneModel.Strut(mb, new Vector3(s * hw, roofY - 0.25f, zFront - 0.4f), new Vector3(s * (hw + 0.16f), roofY - 0.2f, zFront - 0.32f), 0.025f, Dark);
            RBox(mb, s * (hw + 0.17f), roofY - 0.32f, zFront - 0.36f, zFront - 0.28f, 0.02f, 0.1f, Dark, 0.01f);
        }
    }

    // ------------------------------------------------------------------ autocisterna

    /// <summary>Autocisterna del carburante: cabina gialla, cisterna ellittica bianca a sezioni con la fascia rossa, scaletta, passerella, tre assi.</summary>
    public static void FuelTanker(MeshBuilder mb, MeshBuilder glow)
    {
        var yellow = new Vector3(0.95f, 0.78f, 0.14f);
        var red = new Vector3(0.80f, 0.14f, 0.12f);
        var white = new Vector3(0.94f, 0.94f, 0.92f);
        RBox(mb, 0f, 0.42f, -2.05f, 1.6f, 0.38f, 0.07f, Dark, 0.02f);                                   // telaio
        TruckCab(mb, glow, 1.05f, 2.15f, 0.56f, 0.42f, 1.42f, yellow, Dark);
        // Cisterna: sezioni ellittiche, fondi bombati
        PlaneModel.Loft(mb,
        [
            new(-2.1f, 1.05f, 0.3f, 0.24f, 2f), new(-2.02f, 1.05f, 0.52f, 0.42f, 2.2f), new(-1.9f, 1.05f, 0.56f, 0.46f, 2.3f),
            new(0.82f, 1.05f, 0.56f, 0.46f, 2.3f), new(0.94f, 1.05f, 0.52f, 0.42f, 2.2f), new(1.0f, 1.05f, 0.3f, 0.24f, 2f),
        ], 18, (c, a) =>
        {
            float up = MathF.Sin(a);
            if (up > -0.25f && up < 0.05f && MathF.Abs(MathF.Cos(a)) > 0.7f) return red;
            if (MathF.Abs(c.Z + 0.55f) < 0.05f || MathF.Abs(c.Z - 0.2f) < 0.05f) return white * 0.86f; // cerchiature
            return white;
        });
        foreach (float z in new[] { -1.55f, -0.55f, 0.45f })                                              // passi d'uomo
            PlaneModel.Loft(mb, [new(z - 0.12f, 1.5f, 0.12f, 0.06f, 2f), new(z + 0.12f, 1.5f, 0.12f, 0.06f, 2f)], 10, (_, _) => Steel);
        RBox(mb, 0f, 1.55f, -1.8f, 0.7f, 0.12f, 0.015f, Steel, 0.01f);                                   // passerella
        for (int k = 0; k < 4; k++)                                                                     // scaletta
            RBox(mb, -0.6f, 0.62f + k * 0.22f, -2.14f, -2.08f, 0.14f, 0.015f, Steel, 0.005f);
        foreach (float s in new[] { -1f, 1f }) PlaneModel.Strut(mb, new Vector3(s * 0.14f - 0.6f, 0.55f, -2.12f), new Vector3(s * 0.14f - 0.6f, 1.5f, -2.12f), 0.025f, Steel);
        // Mobiletto delle pompe con la manichetta arrotolata
        RBox(mb, 0.6f, 0.68f, -1.2f, -0.4f, 0.1f, 0.2f, (c, a) => MathF.Cos(a) > 0.7f ? Steel : red, 0.02f);
        // Fanali posteriori e paraurti
        RBox(mb, 0f, 0.32f, -2.18f, -2.08f, 0.5f, 0.05f, Dark, 0.015f);
        foreach (float s in new[] { -1f, 1f }) glow.AddBox(new Vector3(s * 0.42f, 0.44f, -2.13f), new Vector3(0.1f, 0.06f, 0.04f), new Vector3(1f, 0.15f, 0.1f));
        // Ruote: anteriore sotto la cabina, due assi dietro
        foreach (float z in new[] { 1.6f, -0.95f, -1.55f })
        {
            Axle(mb, 1.0f, 0.25f, z, 0.36f);
            foreach (float s in new[] { -1f, 1f })
                Wheel(mb, new Vector3(s * 0.5f, 0.25f, z), 0.25f, 0.14f, z > 0f ? yellow : Dark);
        }
        glow.AddBox(new Vector3(0f, 1.46f, 1.4f), new Vector3(0.28f, 0.06f, 0.1f), Amber);              // lampeggiante
    }

    // ------------------------------------------------------------------ autopompa

    /// <summary>Autopompa dei vigili del fuoco: cabina doppia, cassone a serrande, scala sul tetto, barra luci blu, tre assi.</summary>
    public static void FireEngine(MeshBuilder mb, MeshBuilder glow)
    {
        var red = new Vector3(0.80f, 0.10f, 0.08f);
        var white = new Vector3(0.94f, 0.94f, 0.92f);
        RBox(mb, 0f, 0.42f, -2.2f, 1.9f, 0.38f, 0.07f, Dark, 0.02f);
        TruckCab(mb, glow, 0.95f, 2.25f, 0.58f, 0.42f, 1.5f, red, white);
        // Cassone: serrande dipinte a doghe sui fianchi (fasce chiare e scure alternate), bordo bianco
        RBox(mb, 0f, 1.0f, -2.25f, 0.9f, 0.58f, 0.52f, (c, a) =>
        {
            float up = MathF.Sin(a), side = MathF.Abs(MathF.Cos(a));
            if (side > 0.8f && up > -0.75f && up < 0.75f)
            {
                float u = (c.Z + 2.25f) / 1.05f;
                if (u - MathF.Floor(u) < 0.06f) return red * 0.7f;           // montanti tra le serrande
                return ((int)MathF.Floor((c.Y - 0.5f) / 0.08f)) % 2 == 0 ? Steel : Chrome;
            }
            if (up > 0.85f) return Steel * 0.9f;
            return red;
        }, 0.04f, 7f, 20);
        // Scala sul tetto: due longheroni e i pioli
        foreach (float s in new[] { -0.2f, 0.2f })
            PlaneModel.Strut(mb, new Vector3(s, 1.6f, -2.3f), new Vector3(s, 1.6f, 1.2f), 0.04f, Chrome);
        for (float z = -2.2f; z < 1.2f; z += 0.22f) PlaneModel.Strut(mb, new Vector3(-0.2f, 1.6f, z), new Vector3(0.2f, 1.6f, z), 0.025f, Chrome);
        foreach (float z in new[] { -1.8f, 0.6f }) RBox(mb, 0f, 1.56f, z - 0.05f, z + 0.05f, 0.24f, 0.04f, Dark, 0.01f);
        // Barra luci blu sulla cabina, avvolgitore della manichetta dietro
        RBox(mb, 0f, 1.58f, 1.6f, 1.82f, 0.45f, 0.05f, Dark, 0.02f);
        foreach (float x in new[] { -0.3f, -0.1f, 0.1f, 0.3f }) glow.AddBox(new Vector3(x, 1.64f, 1.71f), new Vector3(0.14f, 0.06f, 0.16f), new Vector3(0.25f, 0.45f, 1f));
        PlaneModel.Loft(mb, [new(-2.32f, 0.85f, 0.22f, 0.22f, 2f, 0f), new(-2.26f, 0.85f, 0.22f, 0.22f, 2f, 0f)], 14, (_, _) => Dark);
        foreach (float s in new[] { -1f, 1f }) glow.AddBox(new Vector3(s * 0.48f, 0.5f, -2.27f), new Vector3(0.1f, 0.08f, 0.04f), new Vector3(1f, 0.15f, 0.1f));
        foreach (float z in new[] { 1.75f, -1.1f, -1.7f })
        {
            Axle(mb, 1.0f, 0.25f, z, 0.36f);
            foreach (float s in new[] { -1f, 1f })
                Wheel(mb, new Vector3(s * 0.5f, 0.25f, z), 0.25f, 0.14f, z > 0f ? red : null);
        }
    }

    // ------------------------------------------------------------------ trattorino e carrelli bagagli

    /// <summary>Trattorino dei bagagli: muso arrotondato, sedile, volante, tettuccio su quattro montanti, gancio.</summary>
    /// <param name="steerable">Senza le ruote davanti: le disegna a parte chi lo guida, girate con lo sterzo
    /// (in (±<see cref="TugWheelX"/>, <see cref="TugWheelR"/>, <see cref="TugFrontZ"/>)).</param>
    public static void BaggageTug(MeshBuilder mb, MeshBuilder glow, bool steerable = false)
    {
        var yellow = new Vector3(0.95f, 0.75f, 0.12f);
        RBox(mb, 0f, 0.28f, -0.5f, 0.55f, 0.34f, 0.14f, yellow, 0.05f, 4f);                     // scocca
        RBox(mb, 0f, 0.44f, 0.15f, 0.58f, 0.3f, 0.06f, (c, a) => MathF.Sin(a) > 0.6f ? yellow * 0.9f : Dark, 0.04f, 4f); // cofano
        RBox(mb, 0f, 0.44f, -0.42f, -0.2f, 0.18f, 0.03f, Dark, 0.02f);                           // sedile
        RBox(mb, 0f, 0.56f, -0.46f, -0.42f, 0.18f, 0.12f, Dark, 0.02f);                          // schienale
        PlaneModel.Strut(mb, new Vector3(0f, 0.42f, 0.05f), new Vector3(0f, 0.56f, -0.08f), 0.02f, Dark);
        PlaneModel.Loft(mb, [new(-0.1f, 0.57f, 0.08f, 0.012f, 2f), new(-0.08f, 0.57f, 0.08f, 0.012f, 2f)], 12, (_, _) => Dark); // volante
        foreach (float s in new[] { -1f, 1f })
            foreach (float z in new[] { -0.45f, 0.12f })
                PlaneModel.Strut(mb, new Vector3(s * 0.3f, 0.4f, z), new Vector3(s * 0.3f, 0.92f, z), 0.025f, Dark);
        RBox(mb, 0f, 0.94f, -0.52f, 0.2f, 0.34f, 0.025f, yellow, 0.02f);                         // tettuccio
        glow.AddBox(new Vector3(0f, 0.98f, -0.15f), new Vector3(0.1f, 0.05f, 0.1f), Amber);
        foreach (float s in new[] { -1f, 1f }) glow.AddBox(new Vector3(s * 0.22f, 0.34f, 0.56f), new Vector3(0.08f, 0.05f, 0.03f), HeadLamp);
        foreach (float z in new[] { TugFrontZ, -0.32f })
        {
            Axle(mb, 0.66f, TugWheelR, z, 0.16f);
            if (steerable && z > 0f) continue;
            foreach (float s in new[] { -1f, 1f })
                Wheel(mb, new Vector3(s * TugWheelX, TugWheelR, z), TugWheelR, TugWheelW);
        }
        PlaneModel.Strut(mb, new Vector3(0f, 0.18f, -0.5f), new Vector3(0f, 0.16f, -0.76f), 0.03f, Dark);   // gancio
    }

    public const float TugWheelX = 0.33f, TugWheelR = 0.14f, TugWheelW = 0.1f, TugFrontZ = 0.32f;

    /// <summary>Carrello bagagli: pianale, sponde a telaio, timone, quattro ruote e valigie (col manico) a caso.</summary>
    public static void BaggageCart(MeshBuilder mb, Random rng)
    {
        RBox(mb, 0f, 0.22f, -0.45f, 0.45f, 0.3f, 0.025f, Steel, 0.015f);
        foreach (float s in new[] { -1f, 1f })
        {
            foreach (float z in new[] { -0.43f, 0f, 0.43f })
                PlaneModel.Strut(mb, new Vector3(s * 0.29f, 0.24f, z), new Vector3(s * 0.29f, 0.55f, z), 0.02f, Steel);
            PlaneModel.Strut(mb, new Vector3(s * 0.29f, 0.55f, -0.44f), new Vector3(s * 0.29f, 0.55f, 0.44f), 0.02f, Steel);
            PlaneModel.Strut(mb, new Vector3(s * 0.29f, 0.4f, -0.44f), new Vector3(s * 0.29f, 0.4f, 0.44f), 0.015f, Steel);
        }
        PlaneModel.Strut(mb, new Vector3(0f, 0.18f, 0.45f), new Vector3(0f, 0.14f, 0.85f), 0.025f, Dark);   // timone
        PlaneModel.Strut(mb, new Vector3(0f, 0.17f, -0.44f), new Vector3(0f, 0.15f, -0.55f), 0.03f, Dark);  // gancio dietro
        mb.AddPrism(new Vector3(0f, 0.12f, 0.85f), 0.03f, 0.03f, 0.06f, 8, Steel);                          // occhione del timone
        foreach (float z in new[] { -0.32f, 0.32f })
        {
            Axle(mb, 0.50f, 0.09f, z, 0.20f);
            foreach (float s in new[] { -1f, 1f })
                Wheel(mb, new Vector3(s * 0.25f, 0.09f, z), 0.09f, 0.06f);
        }
        float y = 0.25f;
        for (int b = 0; b < 5; b++)
        {
            var col = new Vector3(0.25f + rng.NextSingle() * 0.65f, 0.2f + rng.NextSingle() * 0.5f, 0.2f + rng.NextSingle() * 0.6f);
            float bz = -0.32f + (b % 3) * 0.3f, by = y + (b / 3) * 0.2f, hh = 0.07f + rng.NextSingle() * 0.03f;
            RBox(mb, (rng.NextSingle() - 0.5f) * 0.2f, by + hh, bz - 0.12f, bz + 0.12f, 0.17f, hh, col, 0.025f, 5f);
            PlaneModel.Strut(mb, new Vector3(-0.05f, by + hh * 2f + 0.01f, bz), new Vector3(0.05f, by + hh * 2f + 0.01f, bz), 0.015f, Dark);
        }
    }

    // ------------------------------------------------------------------ scala d'imbarco

    /// <summary>Scala d'imbarco su ruote: telaio, gradini coi corrimano tondi, piattaforma in cima con la ringhiera, timone.</summary>
    public static void BoardingStairs(MeshBuilder mb)
    {
        var white = new Vector3(0.94f, 0.94f, 0.92f);
        RBox(mb, 0f, 0.2f, -0.65f, 0.65f, 0.32f, 0.06f, white, 0.03f);
        foreach (float z in new[] { -0.5f, 0.5f }) Axle(mb, 0.56f, 0.1f, z, 0.16f);
        const int Steps = 6;
        for (int k = 0; k < Steps; k++)
        {
            float z = -0.55f + k * 0.17f, y = 0.32f + k * 0.13f;
            RBox(mb, 0f, y, z - 0.07f, z + 0.07f, 0.26f, 0.015f, Steel, 0.01f);
        }
        RBox(mb, 0f, 0.32f + Steps * 0.13f, 0.5f, 0.78f, 0.28f, 0.02f, Steel, 0.01f);             // piattaforma
        foreach (float s in new[] { -1f, 1f })
        {
            PlaneModel.Strut(mb, new Vector3(s * 0.28f, 0.25f, -0.6f), new Vector3(s * 0.28f, 1.12f, 0.55f), 0.04f, white);   // longherone
            PlaneModel.Strut(mb, new Vector3(s * 0.3f, 0.65f, -0.58f), new Vector3(s * 0.3f, 1.52f, 0.52f), 0.025f, VehicleModels.Amber * 0.9f); // corrimano
            foreach (float z in new[] { -0.55f, 0.0f, 0.5f })
                PlaneModel.Strut(mb, new Vector3(s * 0.3f, 0.3f + (z + 0.55f) * 0.78f, z), new Vector3(s * 0.3f, 0.7f + (z + 0.55f) * 0.78f, z), 0.02f, Steel);
            PlaneModel.Strut(mb, new Vector3(s * 0.3f, 1.12f, 0.55f), new Vector3(s * 0.3f, 1.5f, 0.78f), 0.02f, Steel);
            PlaneModel.Strut(mb, new Vector3(s * 0.3f, 1.5f, 0.52f), new Vector3(s * 0.3f, 1.5f, 0.78f), 0.025f, VehicleModels.Amber * 0.9f);
            foreach (float z in new[] { -0.5f, 0.5f }) Wheel(mb, new Vector3(s * 0.28f, 0.1f, z), 0.1f, 0.07f);
        }
        PlaneModel.Strut(mb, new Vector3(0f, 0.15f, -0.65f), new Vector3(0f, 0.12f, -1.0f), 0.03f, Dark);
    }

    // ------------------------------------------------------------------ gruppo di avviamento

    /// <summary>Gruppo di avviamento: carrello giallo arrotondato con le griglie di ventilazione, quadro comandi, cavo, ruote.</summary>
    public static void GroundPowerUnit(MeshBuilder mb, MeshBuilder glow)
    {
        var yellow = new Vector3(0.95f, 0.78f, 0.14f);
        RBox(mb, 0f, 0.38f, -0.4f, 0.4f, 0.26f, 0.2f, (c, a) =>
        {
            float up = MathF.Sin(a);
            if (MathF.Abs(MathF.Cos(a)) > 0.85f && up > -0.4f && up < 0.5f && ((int)MathF.Floor((c.Z + 0.4f) / 0.05f)) % 2 == 0) return Dark; // griglie
            return yellow;
        }, 0.05f, 5f, 18);
        RBox(mb, 0f, 0.44f, 0.4f, 0.44f, 0.16f, 0.1f, Dark, 0.01f);                               // quadro
        glow.AddBox(new Vector3(-0.08f, 0.5f, 0.445f), new Vector3(0.04f, 0.04f, 0.01f), new Vector3(0.3f, 1f, 0.4f));
        glow.AddBox(new Vector3(0.0f, 0.5f, 0.445f), new Vector3(0.04f, 0.04f, 0.01f), Amber);
        foreach (float z in new[] { -0.3f, 0.3f })
        {
            Axle(mb, 0.52f, 0.1f, z, 0.20f);
            foreach (float s in new[] { -1f, 1f })
                Wheel(mb, new Vector3(s * 0.26f, 0.1f, z), 0.1f, 0.06f);
        }
        PlaneModel.Strut(mb, new Vector3(0f, 0.2f, -0.4f), new Vector3(0f, 0.12f, -0.75f), 0.03f, Dark);   // timone
        // Il cavo che scende e corre a terra, avvolto a esse
        var pts = new[] { new Vector3(0.26f, 0.5f, 0.1f), new Vector3(0.4f, 0.2f, 0.2f), new Vector3(0.6f, 0.03f, 0.4f), new Vector3(0.9f, 0.03f, 0.3f), new Vector3(1.1f, 0.03f, 0.6f), new Vector3(1.4f, 0.03f, 0.8f) };
        for (int i = 0; i + 1 < pts.Length; i++) PlaneModel.Strut(mb, pts[i], pts[i + 1], 0.03f, Dark);
    }

    // ------------------------------------------------------------------ piante

    /// <summary>
    /// Pianta in vaso: vaso a tronco di cono con l'orlo, la terra, e un cespo di foglie lunghe che si aprono a ventaglio
    /// (sfere allungate inclinate in fuori a più giri), di due verdi.
    /// </summary>
    public static void PottedPlant(MeshBuilder mb, float size, Random rng, Vector3 pot)
    {
        Matrix4x4 old = mb.Transform;
        mb.Transform = Matrix4x4.CreateRotationX(-MathF.PI / 2f) * old; // Z del loft → Y
        float r = 0.22f * size, h = 0.38f * size;
        PlaneModel.Loft(mb,
        [
            new(0.0f, 0f, r * 0.72f, r * 0.72f, 2f), new(h * 0.85f, 0f, r * 0.95f, r * 0.95f, 2f),
            new(h * 0.86f, 0f, r * 1.08f, r * 1.08f, 2f), new(h, 0f, r * 1.08f, r * 1.08f, 2f), new(h + 0.001f, 0f, r * 0.96f, r * 0.96f, 2f),
        ], 14, (c, _) => c.Z > h * 0.84f ? pot * 0.88f : pot);
        mb.Transform = old;
        mb.AddPrism(new Vector3(0, h - 0.04f * size, 0), r * 0.95f, r * 0.95f, 0.02f, 14, new Vector3(0.30f, 0.22f, 0.15f)); // terra
        var green = new Vector3(0.18f, 0.48f, 0.22f);
        for (int ring = 0; ring < 3; ring++)
        {
            int n = 6 - ring;
            for (int k = 0; k < n; k++)
            {
                float a = k * MathF.Tau / n + ring * 0.5f + rng.NextSingle() * 0.3f;
                float tilt = 0.9f - ring * 0.3f, len = (0.42f - ring * 0.06f) * size;
                var col = (ring + k) % 2 == 0 ? green : green * 1.25f;
                mb.Transform = Matrix4x4.CreateTranslation(0f, len * 0.5f, 0f) * Matrix4x4.CreateRotationZ(tilt) * Matrix4x4.CreateRotationY(a)
                               * Matrix4x4.CreateTranslation(0f, h, 0f) * old;
                mb.AddIcosphere(Vector3.Zero, new Vector3(0.05f * size, len * 0.5f, 0.11f * size), 1, col);
            }
        }
        mb.Transform = old;
    }

    // ------------------------------------------------------------------ torre di controllo

    /// <summary>
    /// Torre di controllo: fusto tondo che si rastrema con le fasce, il ballatoio con la ringhiera, la cabina a vetri
    /// inclinati in fuori coi montanti, il tetto, l'antenna e il radome; le luci (vetri e faro) accese di notte.
    /// </summary>
    public static void ControlTower(MeshBuilder mb, MeshBuilder glow, Vector3 band)
    {
        var concrete = new Vector3(0.88f, 0.87f, 0.83f);
        const float Shaft = 8f;
        Matrix4x4 old = mb.Transform, oldGlow = glow.Transform;
        var up = Matrix4x4.CreateRotationX(-MathF.PI / 2f);
        mb.Transform = up * old;
        // Fusto (Z del loft = quota): base larga, rastremato, con le fasce colorate e le finestrelle
        // (sezioni ogni 0,4: le finestrelle e le fasce sono facce piccole, non bande lunghe tutto il fusto)
        var shaftRings = new List<PlaneModel.Ring> { new(0f, 0f, 1.7f, 1.7f, 2f) };
        for (float z = 0.4f; z < Shaft - 0.01f; z += 0.4f)
        {
            float r = z < 0.5f ? 1.6f : 1.6f - 0.4f * (z / Shaft);
            shaftRings.Add(new(z, 0f, r, r, 2f));
        }
        shaftRings.Add(new(Shaft, 0f, 1.5f, 1.5f, 2f));
        PlaneModel.Loft(mb, shaftRings.ToArray(), 20, (c, a) =>
        {
            if (c.Z < 0.4f || MathF.Abs(c.Z - Shaft * 0.5f) < 0.2f) return band;
            // Finestrelle: una colonna sul davanti e una sul retro, una ogni 1,2 in altezza
            float ca = MathF.Cos(a);
            if (MathF.Abs(MathF.Sin(a)) > 0.97f && c.Z > 1f && c.Z < Shaft - 1f && ((int)MathF.Floor(c.Z / 0.4f)) % 3 == 1) return VehicleModels.Glass;
            if (MathF.Abs(ca) > 0.97f && c.Z > 1f && c.Z < 1.8f && ca > 0f) return VehicleModels.Dark; // la porta alla base
            return concrete;
        });
        // Ballatoio e cabina: vetri inclinati in fuori, tetto a cono basso
        PlaneModel.Loft(mb, [new(Shaft, 0f, 2.5f, 2.5f, 2f), new(Shaft + 0.25f, 0f, 2.5f, 2.5f, 2f)], 24, (_, _) => band);
        mb.Transform = glow.Transform = up * old;
        PlaneModel.Loft(glow, [new(Shaft + 0.25f, 0f, 2.0f, 2.0f, 2f), new(Shaft + 1.6f, 0f, 2.35f, 2.35f, 2f)], 12, (_, _) => new Vector3(0.55f, 0.72f, 0.82f));
        PlaneModel.Loft(mb, [new(Shaft + 1.6f, 0f, 2.5f, 2.5f, 2f), new(Shaft + 1.85f, 0f, 2.5f, 2.5f, 2f), new(Shaft + 2.3f, 0f, 1.2f, 1.2f, 2f), new(Shaft + 2.31f, 0f, 0.01f, 0.01f, 2f)],
                        24, (c, _) => c.Z < Shaft + 1.86f ? band : new Vector3(0.75f, 0.76f, 0.78f));
        mb.Transform = old;
        glow.Transform = oldGlow;
        for (int k = 0; k < 12; k++)                                                    // montanti della cabina
        {
            float a = (k + 0.5f) * MathF.Tau / 12f;
            PlaneModel.Strut(mb, new Vector3(MathF.Cos(a) * 2.03f, Shaft + 0.25f, MathF.Sin(a) * 2.03f),
                             new Vector3(MathF.Cos(a) * 2.38f, Shaft + 1.6f, MathF.Sin(a) * 2.38f), 0.07f, VehicleModels.Dark);
        }
        for (int k = 0; k < 24; k++)                                                    // ringhiera del ballatoio
        {
            float a0 = k * MathF.Tau / 24f, a1 = (k + 1) * MathF.Tau / 24f;
            Vector3 p0 = new(MathF.Cos(a0) * 2.45f, Shaft + 0.25f, MathF.Sin(a0) * 2.45f), p1 = new(MathF.Cos(a1) * 2.45f, Shaft + 0.25f, MathF.Sin(a1) * 2.45f);
            PlaneModel.Strut(mb, p0, p0 + new Vector3(0, 0.45f, 0), 0.025f, VehicleModels.Steel);
            PlaneModel.Strut(mb, p0 + new Vector3(0, 0.45f, 0), p1 + new Vector3(0, 0.45f, 0), 0.03f, VehicleModels.Steel);
        }
        PlaneModel.Strut(mb, new Vector3(0, Shaft + 2.3f, 0), new Vector3(0, Shaft + 4f, 0), 0.06f, VehicleModels.Steel);       // antenna
        PlaneModel.Strut(mb, new Vector3(-0.5f, Shaft + 3.3f, 0), new Vector3(0.5f, Shaft + 3.3f, 0), 0.04f, VehicleModels.Steel);
        mb.AddIcosphere(new Vector3(1f, Shaft + 2.35f, 0.6f), new Vector3(0.35f, 0.35f, 0.35f), 1, new Vector3(0.94f, 0.94f, 0.92f)); // radome
        glow.AddIcosphere(new Vector3(0, Shaft + 4.1f, 0), new Vector3(0.12f, 0.12f, 0.12f), 0, new Vector3(1f, 0.15f, 0.1f));         // faro
    }
}
