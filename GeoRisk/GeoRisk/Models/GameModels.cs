namespace GeoRisk.Models;

public record CountryInfo(string Name, long Population);

public class Country
{
    public string Name { get; set; } = "";
    public long Population { get; set; }
    public int StartSoldiers { get; set; }
    public int Soldiers { get; set; }
    public string Owner { get; set; } = "";
}

public class Player
{
    public string Name { get; set; } = "";
    public bool IsHuman { get; set; }
    public bool Eliminated { get; set; }
}

public class AttackResult
{
    public List<(int Attacker, int Defender)> Rolls { get; set; } = new();
    public int AttackerLosses { get; set; }
    public int DefenderLosses { get; set; }
    public bool Conquered { get; set; }
    public bool Failed { get; set; }
    public int Bonus { get; set; }
    public string AttackerName { get; set; } = "";
    public string DefenderName { get; set; } = "";
    public string? Error { get; set; }
}
public class GameState
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public List<Country> Countries { get; set; } = new();
    public List<Player> Players { get; set; } = new();
    public List<string> TurnOrder { get; set; } = new();
    public int TurnIndex { get; set; }
    public int Round { get; set; } = 1;
    public int ReinforcementsLeft { get; set; }
    public bool HasAttacked { get; set; }
    public bool AttackInProgress { get; set; }
    public bool PendingConquest { get; set; }
    public string? AttackFrom { get; set; }
    public string? AttackTo { get; set; }
    public string? Winner { get; set; }
    public List<string> Log { get; set; } = new();
    public string OwnerName { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.UtcNow;
    public bool NpcRunning { get; set; }
    public AttackResult? LastBattle { get; set; }
    public string Commentary { get; set; } = "";
    public bool Rolling { get; set; }
    public int RollCount { get; set; }
    public int[] RollFaces { get; set; } = Array.Empty<int>();
    public DateTime Updated { get; set; } = DateTime.UtcNow;
    public bool IsFeed { get; set; }
}