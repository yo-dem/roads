using System.Numerics;

namespace Roads.World;

/// <summary>
/// Pilota automatico per l'atterraggio (finché si tiene premuto spazio): sceglie la pista più comoda tra le tre
/// dell'aeroporto e il verso giusto, porta l'aereo al punto d'ingresso sull'asse prolungato (se non ci è già), lo
/// allinea e lo fa scendere lungo un sentiero di discesa di circa 5° fino alla soglia; a un metro e mezzo dal suolo
/// richiama dolcemente, toglie motore e, toccata terra, tiene la mezzeria mentre i freni (lo stesso spazio) lo fermano.
/// Non tocca la fisica: dà gli stessi comandi del pilota (rollio, beccheggio, leva della potenza).
/// </summary>
public sealed class LandingAutopilot
{
    private const float Slope = 0.09f;           // sentiero di discesa (≈ 5°)
    private const float TouchdownIn = 14f;       // il punto di contatto, oltre la soglia
    private const float FixDistance = 260f;      // punto d'ingresso sull'asse, prima del punto di contatto
    private const float FlareHeight = 1.6f;      // da qui la richiamata
    private const float SafeOverGround = 5f;     // fuori dall'aeroporto, mai meno di così sopra il terreno davanti

    public enum Stage { ToFix, Final, Flare, Rollout }

    public Stage Phase { get; private set; }
    /// <summary>Il numero dipinto sulla testata da cui si atterra (la prua in decine di gradi, es. "25").</summary>
    public readonly string Runway;

    private readonly Airport _airport;
    private readonly Vector2 _touch, _dir;       // punto di contatto (mondo, sul piano) e verso di atterraggio
    private readonly float _runwayY, _halfWidth;
    private bool _missed;                         // si è appena riattaccato (per il pannello)

    private LandingAutopilot(Airport airport, Vector2 touch, Vector2 dir, float runwayY, float halfWidth)
    {
        _airport = airport;
        float deg = (MathF.Atan2(dir.X, -dir.Y) * 180f / MathF.PI + 360f) % 360f; // come i numeri dipinti (vedi Zone.AirportDetails)
        int num = (int)MathF.Round(deg / 10f) % 36;
        Runway = (num == 0 ? 36 : num).ToString("00");
        _touch = touch;
        _dir = dir;
        _runwayY = runwayY;
        _halfWidth = halfWidth;
    }

    /// <summary>
    /// Si inserisce: tra le tre piste nei due versi sceglie quella col punto d'ingresso più vicino e meno da girare
    /// (se l'aereo è già sull'asse e nel verso giusto, quella).
    /// </summary>
    public static LandingAutopilot Engage(Aircraft a, Airport ap)
    {
        Vector2 pos = new(a.Position.X, a.Position.Z);
        Vector2 heading = new(MathF.Sin(a.Yaw), MathF.Cos(a.Yaw));
        LandingAutopilot? best = null;
        float bestScore = float.MaxValue;
        for (int i = 0; i < Airport.Runways.Length; i++)
        {
            var (c, angle, len, width) = Airport.Runways[i];
            Vector2 along = new(MathF.Cos(angle), MathF.Sin(angle));
            foreach (float side in new[] { 1f, -1f })
            {
                Vector2 startLocal = c - along * side * len * 0.5f, endLocal = c + along * side * len * 0.5f;
                Vector2 start = ap.World(startLocal), dir = Vector2.Normalize(ap.World(endLocal) - start);
                Vector2 touchLocal = startLocal + along * side * TouchdownIn;
                Vector2 touch = start + dir * TouchdownIn;
                Vector2 fix = touch - dir * FixDistance;
                Vector2 rel = pos - touch;
                float s = Vector2.Dot(rel, dir), cross = (rel - dir * s).Length();
                float turn = MathF.Acos(Math.Clamp(Vector2.Dot(heading, dir), -1f, 1f));
                bool onFinal = s < -50f && cross < -s * 0.35f && turn < 0.6f;
                float score = onFinal ? cross : Vector2.Distance(pos, fix) + turn * 40f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = new LandingAutopilot(ap, touch, dir, ap.BaseY + Zone.AirportSurface(touchLocal), width * 0.5f)
                    {
                        Phase = onFinal ? Stage.Final : Stage.ToFix,
                    };
                }
            }
        }
        Console.WriteLine($"Pilota automatico: atterraggio sulla pista {best!.Runway}");
        return best;
    }

    /// <summary>I comandi di questo istante: rollio (+1 a destra; a terra sterza), beccheggio (+1 muso su), leva della potenza.</summary>
    public (float Roll, float Pitch, float Throttle) Steer(Aircraft a, WorldMap world)
    {
        Vector2 pos = new(a.Position.X, a.Position.Z);
        Vector2 rel = pos - _touch;
        float s = Vector2.Dot(rel, _dir);                   // lungo l'asse: negativo prima del punto di contatto
        float cross = (rel - _dir * s).Length();
        float height = a.Position.Y - _runwayY;

        if (!a.Airborne)
        {
            Phase = Stage.Rollout;
            // Sulla mezzeria, motore al minimo: frena chi tiene spazio
            return (Math.Clamp(-HeadingError(a, _touch + _dir * (s + 12f)) * 3f, -1f, 1f), 0f, -1f);
        }

        // Rotta: verso il punto d'ingresso, poi lungo l'asse
        Vector2 fix = _touch - _dir * FixDistance;
        // Si entra in finale presto, a un raggio di virata dall'asse: così ci si allinea senza scavalcarlo
        float toward = Vector2.Dot(new Vector2(MathF.Sin(a.Yaw), MathF.Cos(a.Yaw)), _dir);
        // La zona di aggancio attorno al punto d'ingresso è più larga di una virata completa (si gira in circa 120): non ci
        // si può girare attorno senza entrarci. Da lì la rotta segue l'asse, a costo di una virata a U, e c'è spazio per allinearsi
        if (Phase == Stage.ToFix && (s < -90f && cross < 55f && toward > 0.5f
                                     || Vector2.Distance(pos, fix) < 125f && s < -(FixDistance - 70f)))
            Phase = Stage.Final;
        if (Phase == Stage.Final && s > -45f && height < FlareHeight) Phase = Stage.Flare;
        // Riattaccata, si torna al punto d'ingresso e si riprova: lunghi sulla pista e ancora alti, oppure in corto
        // finale non ancora allineati (si toccherebbe fuori dalla pista)
        if (Phase != Stage.ToFix && (s > 40f && height > 2.5f
                                     || Phase == Stage.Final && s > -50f && (cross > _halfWidth * 0.8f || toward < 0.94f)))
        {
            Phase = Stage.ToFix;
            _missed = true;
            Console.WriteLine("Pilota automatico: riattaccata");
        }
        if (Phase == Stage.Final) _missed = false;
        // Sull'asse si punta a un punto più avanti (lontano da lontano, vicino in corto finale): ci si converge morbidi
        Vector2 aim = Phase == Stage.ToFix ? fix : _touch + _dir * (s + Math.Clamp(-s * 0.45f, 30f, 75f));
        float headingErr = HeadingError(a, aim);
        float maxBank = Phase == Stage.Flare ? 0.12f : height < 6f && Phase == Stage.Final ? 0.25f : 0.6f;
        float bank = Math.Clamp(-headingErr * 1.4f, -maxBank, maxBank);       // errore negativo: si gira a destra
        float roll = Math.Clamp(Noise.WrapAngle(bank - a.Roll) * 2.5f, -1f, 1f);

        // Quota voluta: sul sentiero di discesa (prima dell'ingresso, la quota del punto d'ingresso)
        float pathY = _runwayY + (Phase == Stage.ToFix ? FixDistance : MathF.Max(-s, 0f)) * Slope;
        if (Phase != Stage.Flare) pathY = MathF.Max(pathY, ObstaclesAhead(a, world, Phase == Stage.Final ? Math.Clamp(-s, 0f, 90f) : 90f) + SafeOverGround);
        float glide = Phase == Stage.ToFix ? 0f : -Slope;
        float gamma = Phase == Stage.Flare
            ? -0.045f
            : Math.Clamp(glide + (pathY - a.Position.Y) * 0.1f, -0.2f, 0.16f);
        // Capovolti o molto inclinati si raddrizzano prima le ali, senza tirare
        float pitch = MathF.Abs(a.Roll) > 1.1f ? 0f : Math.Clamp((gamma - a.Pitch) * 4f, -1f, 1f);

        // Velocità: un po' più veloci in avvicinamento, più piano in finale, motore al minimo nella richiamata
        float speed = Phase switch
        {
            Stage.ToFix => 19f,
            Stage.Final => Noise.Lerp(14.5f, 17f, Math.Clamp(-s / 120f, 0f, 1f)),
            _ => 0f,
        };
        float throttle = speed <= 0f ? 0f
            : Math.Clamp(speed * speed / (Aircraft.MaxSpeed * Aircraft.MaxSpeed) + 9.8f * gamma / 15f + 0.15f * (speed - a.Speed), 0f, 1f);
        return (roll, pitch, Math.Clamp((throttle - a.Throttle) * 5f, -1f, 1f));
    }

    /// <summary>Di quanto girare per puntare <paramref name="aim"/> (negativo: a destra, come lo yaw che cala).</summary>
    private static float HeadingError(Aircraft a, Vector2 aim)
    {
        Vector2 to = aim - new Vector2(a.Position.X, a.Position.Z);
        return Noise.WrapAngle(MathF.Atan2(to.X, to.Y) - a.Yaw);
    }

    // Ostacoli davanti: si ricalcolano ogni tanto (sono parecchie prove)
    private float _obstacleTop = float.MinValue;
    private int _scanIn;

    /// <summary>
    /// Il punto più alto da scavalcare lungo la rotta nei prossimi 90 (terreno, case, tetti, alberi, la torre), su una
    /// fascia larga quanto le ali.
    /// </summary>
    private float ObstaclesAhead(Aircraft a, WorldMap world, float reach)
    {
        if (--_scanIn > 0) return _obstacleTop;
        _scanIn = 6;
        Vector3 dir = new(MathF.Sin(a.Yaw), 0f, MathF.Cos(a.Yaw)), side = new(dir.Z, 0f, -dir.X);
        float top = float.MinValue;
        for (float d = 0f; d <= reach; d += 5f)
            for (float w = -3f; w <= 3f; w += 3f)
            {
                Vector3 p = a.Position + dir * d + side * w;
                float ground = MathF.Max(world.GroundHeight(p), Zone.WaterY);
                if (!_airport.Inside(new Vector2(p.X, p.Z), 2f)) top = MathF.Max(top, ground); // (l'aeroporto è piano)
                for (float h = 1f; h <= 34f; h += 1.5f)
                    if (world.AircraftHit(p with { Y = ground + h }) != null) top = MathF.Max(top, ground + h);
            }
        return _obstacleTop = top;
    }

    /// <summary>La fase, per il pannello di volo (sotto la scritta PILOTA AUTOMATICO).</summary>
    public string Status => Phase switch
    {
        Stage.ToFix => _missed ? "RIATTACCATA, SI RIPROVA" : $"VERSO LA PISTA {Runway}",
        Stage.Final => $"IN FINALE PISTA {Runway}",
        Stage.Flare => "RICHIAMATA",
        _ => "FRENATA",
    };
}
