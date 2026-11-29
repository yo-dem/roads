using System.Numerics;

namespace Roads.World;

/// <summary>
/// Un'officina del meccanico: un capannone affacciato su una via asfaltata di un paese o della città, con la
/// saracinesca alzata e l'insegna con la chiave inglese. Ci si ferma in auto davanti all'ingresso e si preme E.
/// </summary>
public sealed class GarageSite
{
    public required string Name { get; set; }
    /// <summary>Centro della pianta (mondo, sul piano).</summary>
    public Vector2 Center;
    /// <summary>Rotazione: il lato +Z del capannone (quello con l'ingresso) guarda la strada.</summary>
    public float Yaw;
    /// <summary>Direzione dal capannone verso la strada (orizzontale, normalizzata).</summary>
    public Vector2 Facing;
    /// <summary>Punto davanti all'ingresso, sul bordo della carreggiata: lì ci si ferma per entrare.</summary>
    public Vector2 Door;
    /// <summary>Quota del pavimento dell'officina (la scrive il pezzo di territorio quando la costruisce).</summary>
    public float BaseY = float.NaN;

    public const float Width = 7.2f;   // lungo la strada
    public const float Depth = 7.0f;   // in profondità (dentro ci sta la pedana con l'auto, e la si guarda da lontano)
    public const float Height = 3.3f;
    public const float DoorWidth = 3.8f, DoorHeight = 2.5f;
    /// <summary>Distanza dall'ingresso entro cui il titolo suggerisce di entrare.</summary>
    public const float EnterReach = 4.5f;
    /// <summary>La pedana girevole: dove sta (locale, +Z verso l'ingresso) e quanto è grande.</summary>
    public const float TurntableZ = 0.15f, TurntableRadius = 1.75f;

    /// <summary>Il punto (mondo) in coordinate del capannone: X di lato, Y verso l'ingresso (oltre D/2 si è fuori).</summary>
    public Vector2 Local(Vector2 p)
    {
        Vector2 d = p - Center;
        float c = MathF.Cos(Yaw), s = MathF.Sin(Yaw);
        return new Vector2(d.X * c - d.Y * s, d.X * s + d.Y * c);
    }

    /// <summary>Il punto è sul pavimento del capannone o sul piazzale davanti?</summary>
    public bool OnFloor(Vector2 p)
    {
        Vector2 l = Local(p);
        return MathF.Abs(l.X) <= Width * 0.5f && l.Y >= -Depth * 0.5f && l.Y <= Depth * 0.5f + 1.6f;
    }

    /// <summary>Un'auto col centro qui è ben dentro il capannone (si apre la schermata del meccanico)?</summary>
    public bool Inside(Vector2 p)
    {
        Vector2 l = Local(p);
        return MathF.Abs(l.X) < Width * 0.5f - 0.6f && l.Y > -Depth * 0.5f + 0.5f && l.Y < Depth * 0.5f - 1.3f;
    }
}

/// <summary>
/// Le officine dell'isola: una per paese e due in città, scelte una volta alla creazione del mondo (dopo strade e
/// ferrovia) lungo le vie asfaltate, dove c'è posto (niente strade, fiume, ferrovia o punti di riferimento sotto).
/// </summary>
public static class Garages
{
    public static List<GarageSite> Sites { get; private set; } = new();

    public static void Place(RoadNetwork net, GameMap map)
    {
        Sites = new();
        foreach (var town in net.Settlements)
        {
            int count = town.City ? 2 : 1;
            for (int n = 0; n < count; n++)
            {
                // Dove cercarla: in paese vicino al centro; in città su due lati opposti, a metà strada dal centro
                float a = Noise.Hash01((int)town.Pos.X, (int)town.Pos.Y, 31 + n) * MathF.Tau + n * MathF.PI;
                float reach = town.City ? town.Radius * 0.45f : town.Radius * 0.25f;
                Vector2 want = town.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * reach;
                if (Best(net, map, want, town.City ? 90f : 55f) is { } site)
                {
                    Sites.Add(new GarageSite
                    {
                        Name = $"Officina di {town.Name}",
                        Center = site.Center, Yaw = site.Yaw, Facing = site.Facing, Door = site.Door,
                    });
                }
                else Console.WriteLine($"Officina: nessun posto libero a {town.Name}");
            }
            NameParts(town);
        }
        foreach (var g in Sites) Console.WriteLine($"  {g.Name} a {g.Center.X:F0}, {g.Center.Y:F0}");
    }

    /// <summary>
    /// Se il centro abitato ha più officine, ognuna prende il nome della parte in cui sta: la direzione dominante dal
    /// centro (nord = -Z). Se due finiscono dalla stessa parte (in qualunque mappa può capitare) si distinguono con
    /// l'altra direzione ("Est Nord", "Est Sud"); se nemmeno così bastano, col numero.
    /// </summary>
    private static void NameParts(Settlement town)
    {
        var mine = Sites.Where(g => g.Name == $"Officina di {town.Name}").ToList();
        if (mine.Count < 2) return;
        static string Main(Vector2 o) => MathF.Abs(o.X) > MathF.Abs(o.Y) ? (o.X > 0f ? "Est" : "Ovest") : (o.Y > 0f ? "Sud" : "Nord");
        static string Minor(Vector2 o) => MathF.Abs(o.X) > MathF.Abs(o.Y) ? (o.Y > 0f ? "Sud" : "Nord") : (o.X > 0f ? "Est" : "Ovest");
        var names = mine.Select(g => Main(g.Center - town.Pos)).ToList();
        var clash = names.Select(n => names.Count(m => m == n) > 1).ToList(); // (decisi prima di cambiare i nomi)
        for (int i = 0; i < mine.Count; i++)
            if (clash[i]) names[i] += " " + Minor(mine[i].Center - town.Pos);
        var same = names.ToList(); // (numeri decisi sui nomi di prima)
        for (int i = 0; i < mine.Count; i++)
            if (same.Count(n => n == same[i]) > 1) names[i] += $" {same.Take(i + 1).Count(n => n == same[i])}";
        for (int i = 0; i < mine.Count; i++) mine[i].Name = $"Officina di {town.Name} {names[i]}";
    }

    /// <summary>Il posto libero lungo una via asfaltata più vicino a <paramref name="want"/>, entro <paramref name="range"/>.</summary>
    private static (Vector2 Center, float Yaw, Vector2 Facing, Vector2 Door)? Best(RoadNetwork net, GameMap map, Vector2 want, float range)
    {
        (Vector2, float, Vector2, Vector2)? best = null;
        float bestD = float.MaxValue;
        foreach (var e in net.Edges)
        {
            if (!e.Paved || e.Layout == RoadLayout.Avenue) continue;
            for (float s = 6f; s < e.Length - 6f; s += 3f)
            {
                Vector2 p = e.At(s);
                float d = Vector2.Distance(p, want);
                if (d > range || d >= bestD) continue;
                Vector2 t = e.Tangent(s);
                foreach (float side in new[] { 1f, -1f })
                {
                    Vector2 perp = new Vector2(-t.Y, t.X) * side;
                    float setback = e.HalfWidth + Terrain.WalkWidth + 1.4f; // un piazzale davanti all'ingresso
                    Vector2 center = p + perp * (setback + GarageSite.Depth * 0.5f);
                    float yaw = MathF.Atan2(-perp.X, -perp.Y); // il lato +Z guarda la strada
                    if (!Free(net, map, center, yaw)) continue;
                    if (Sites.Any(g => Vector2.Distance(g.Center, center) < 40f)) continue;
                    best = (center, yaw, -perp, p + perp * (e.HalfWidth * 0.5f));
                    bestD = d;
                    break;
                }
            }
        }
        return best;
    }

    /// <summary>La pianta del capannone (allargata di un metro) sta su terra libera?</summary>
    private static bool Free(RoadNetwork net, GameMap map, Vector2 center, float yaw)
    {
        var foot = Footprint.Box(center, new Vector2(GarageSite.Width * 0.5f + 1f, GarageSite.Depth * 0.5f + 1f), yaw);
        var pts = new List<Vector2> { center };
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
                pts.Add(Footprint.ToWorld(center, yaw, new Vector2(i * foot.Half.X / 2f, j * foot.Half.Y / 2f)));
        foreach (var p in pts)
        {
            if (net.Distance(p.X, p.Y) < Zone.PathHalf + Terrain.WalkWidth + 0.2f) return false;
            if (Terrain.RiverDistance(p.X, p.Y) < Zone.RiverHalf + 2f) return false;
            if (Railway.Current.Keepout(p.X, p.Y, 2f)) return false;
            if (Terrain.Height(p.X, p.Y) < Zone.WaterY + 0.2f) return false;
            foreach (var n in net.Nodes)
                if (n.IsHub && Vector2.Distance(n.Pos, p) < n.HubRadius + 1.5f) return false;
        }
        foreach (var l in map.Landmarks)
            if (Vector2.Distance(center, l.Pos) < l.Radius + foot.Reach + 2f) return false;
        return true;
    }

    /// <summary>Quota del pavimento dell'officina (o del piazzale) nel punto, se ci si è sopra.</summary>
    public static float? FloorAt(Vector3 p)
    {
        var p2 = new Vector2(p.X, p.Z);
        foreach (var g in Sites)
            if (!float.IsNaN(g.BaseY) && g.OnFloor(p2)) return g.BaseY;
        return null;
    }

    /// <summary>L'officina dentro cui si è (col centro dell'auto ben dentro il capannone), se c'è.</summary>
    public static GarageSite? InsideOf(Vector2 p)
    {
        foreach (var g in Sites)
            if (g.Inside(p)) return g;
        return null;
    }

    /// <summary>L'officina davanti al cui ingresso si è (entro <see cref="GarageSite.EnterReach"/>), se c'è.</summary>
    public static GarageSite? AtDoor(Vector2 p)
    {
        foreach (var g in Sites)
            if (Vector2.Distance(g.Door, p) < GarageSite.EnterReach) return g;
        return null;
    }
}
