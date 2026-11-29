using System.Numerics;
using Roads.World;

namespace Roads;

/// <summary>
/// Dal meccanico. In auto, fermi davanti all'ingresso di un'officina, E fa entrare: l'auto resta ferma lì e (dalla
/// tappa 2) la schermata diventa il gestionale del garage; E di nuovo fa uscire.
/// </summary>
public sealed partial class Game
{
    private GarageSite? _garage; // l'officina in cui si è entrati (null fuori)

    private void EnterGarage(GarageSite garage)
    {
        _garage = garage;
        _player.Handbrake = false;
        Console.WriteLine($"Dal meccanico: {garage.Name}");
    }

    private void LeaveGarage()
    {
        if (_garage == null) return;
        Console.WriteLine($"Usciti da {_garage.Name}");
        _garage = null;
    }

    /// <summary>Nel titolo: dentro l'officina, o fermi davanti al suo ingresso.</summary>
    private string GarageHint()
    {
        if (_garage != null) return $"  |  {_garage.Name}: E per uscire";
        if (_onFoot || MathF.Abs(_player.Speed) > 0.6f) return "";
        return Garages.AtDoor(new Vector2(_player.Position.X, _player.Position.Z)) is { } g ? $"  |  {g.Name}: E per entrare" : "";
    }
}
