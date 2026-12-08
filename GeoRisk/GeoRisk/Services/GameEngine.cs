using GeoRisk.Models;

namespace GeoRisk.Services;

public class GameEngine
{
    private readonly Random _rng = new();

    public static int SoldiersForPopulation(long pop) => pop switch
    {
        <= 5_000_000 => 1,
        <= 10_000_000 => 2,
        <= 25_000_000 => 3,
        <= 50_000_000 => 4,
        <= 75_000_000 => 5,
        <= 100_000_000 => 6,
        <= 125_000_000 => 7,
        <= 150_000_000 => 8,
        _ => 9
    };

    public string Current(GameState s) => s.TurnOrder[s.TurnIndex];

    public List<Country> Owned(GameState s, string player) =>
        s.Countries.Where(c => c.Owner == player).ToList();

    public GameState NewGame(string humanCountry)
    {
        var me = CountryData.All.First(c => c.Name == humanCountry);
        var chosen = new List<CountryInfo> { me };
        chosen.AddRange(CountryData.All.Where(c => c.Name != humanCountry)
                                       .OrderBy(_ => _rng.Next()).Take(9));
        var s = new GameState();
        foreach (var c in chosen)
        {
            int soldiers = SoldiersForPopulation(c.Population);
            s.Countries.Add(new Country
            {
                Name = c.Name,
                Population = c.Population,
                StartSoldiers = soldiers,
                Soldiers = soldiers,
                Owner = c.Name
            });
            s.Players.Add(new Player { Name = c.Name, IsHuman = c.Name == humanCountry });
        }
        s.TurnOrder = s.Players.Select(p => p.Name).OrderBy(_ => _rng.Next()).ToList();
        s.Log.Add($"Game started. You are {humanCountry}. {Current(s)} goes first.");
        BeginTurn(s);
        return s;
    }

    private void BeginTurn(GameState s)
    {
        s.HasAttacked = false;
        s.AttackInProgress = false;
        s.PendingConquest = false;
        s.AttackFrom = null;
        s.AttackTo = null;
        var me = Current(s);
        s.ReinforcementsLeft = s.Round > 1 ? 2 * Owned(s, me).Count : 0;
        s.Log.Add($"--- Round {s.Round}: {me}'s turn" +
                  (s.ReinforcementsLeft > 0 ? $" (+{s.ReinforcementsLeft} reinforcements)" : "") + " ---");
    }

    public string? Reinforce(GameState s, string countryName, int n)
    {
        var c = s.Countries.FirstOrDefault(x => x.Name == countryName);
        if (c == null || c.Owner != Current(s)) return "Pick one of your own countries.";
        if (n < 1 || n > s.ReinforcementsLeft) return $"Enter a number from 1 to {s.ReinforcementsLeft}.";
        c.Soldiers += n;
        s.ReinforcementsLeft -= n;
        s.Log.Add($"{Current(s)} places {n} soldier(s) in {c.Name}.");
        return null;
    }

    public string? Transfer(GameState s, string fromName, string toName, int n)
    {
        if (s.AttackInProgress || s.PendingConquest) return "You can't transfer during an attack.";
        var from = s.Countries.FirstOrDefault(x => x.Name == fromName);
        var to = s.Countries.FirstOrDefault(x => x.Name == toName);
        var me = Current(s);
        if (from == null || to == null || from == to) return "Pick two different countries.";
        if (from.Owner != me || to.Owner != me) return "You can only transfer between your own countries.";
        if (n < 1 || from.Soldiers - n < 1) return "A country must keep at least 1 soldier.";
        from.Soldiers -= n;
        to.Soldiers += n;
        s.Log.Add($"{me} moves {n} soldier(s) from {from.Name} to {to.Name}.");
        return null;
    }

    public AttackResult Attack(GameState s, string fromName, string toName)
    {
        var res = new AttackResult();
        var me = Current(s);
        var from = s.Countries.FirstOrDefault(c => c.Name == fromName);
        var to = s.Countries.FirstOrDefault(c => c.Name == toName);

        if (s.Winner != null) { res.Error = "The game is over."; return res; }
        if (s.PendingConquest) { res.Error = "Move soldiers into the conquered country first."; return res; }
        if (s.HasAttacked) { res.Error = "You've already attacked this turn."; return res; }
        if (s.ReinforcementsLeft > 0) { res.Error = "Place all your reinforcements first."; return res; }
        if (from == null || to == null) { res.Error = "Choose an attacker and a target."; return res; }
        if (from.Owner != me) { res.Error = "Attack from one of your own countries."; return res; }
        if (to.Owner == me) { res.Error = "You can't attack your own country."; return res; }
        if (s.AttackInProgress && (s.AttackFrom != fromName || s.AttackTo != toName))
        { res.Error = "Finish or stop the current attack first."; return res; }
        if (from.Soldiers < 2) { res.Error = "You need at least 2 soldiers to attack."; return res; }

        if (!s.AttackInProgress)
        {
            s.AttackInProgress = true;
            s.AttackFrom = fromName;
            s.AttackTo = toName;
            s.Log.Add($"{me} attacks {to.Name} from {from.Name}!");
        }

        int dice = Math.Min(from.Soldiers - 1, to.Soldiers);
        for (int i = 0; i < dice; i++)
        {
            int a = _rng.Next(1, 7), d = _rng.Next(1, 7);
            res.Rolls.Add((a, d));
            if (a > d) res.DefenderLosses++;
            else if (d > a) res.AttackerLosses++;
        }
        from.Soldiers -= res.AttackerLosses;
        to.Soldiers -= res.DefenderLosses;

        s.Log.Add($"Dice: {string.Join(", ", res.Rolls.Select(r => $"{r.Attacker} vs {r.Defender}"))}. " +
                  $"{from.Name} loses {res.AttackerLosses}, {to.Name} loses {res.DefenderLosses}. " +
                  $"({from.Name} {from.Soldiers}, {to.Name} {to.Soldiers})");

        if (to.Soldiers <= 0)
        {
            var previousOwner = to.Owner;
            to.Owner = me;
            res.Conquered = true;
            res.Bonus = Math.Max(2, to.StartSoldiers / 2);
            from.Soldiers += res.Bonus;
            s.HasAttacked = true;
            s.AttackInProgress = false;
            s.PendingConquest = true;
            s.Log.Add($"{me} conquers {to.Name} and gains {res.Bonus} soldiers in {from.Name}!");

            if (!s.Countries.Any(c => c.Owner == previousOwner))
            {
                s.Players.First(p => p.Name == previousOwner).Eliminated = true;
                s.Log.Add($"{previousOwner} has been eliminated!");
            }
            if (s.Countries.All(c => c.Owner == me))
            {
                s.Winner = me;
                to.Soldiers = 1;
                from.Soldiers -= 1;
                s.PendingConquest = false;
                s.Log.Add($"{me} has conquered the world and wins!");
            }
        }
        else if (from.Soldiers <= 1)
        {
            res.Failed = true;
            s.AttackInProgress = false;
            s.HasAttacked = true;
            s.Log.Add($"{me}'s attack on {to.Name} failed. {from.Name} is down to 1 soldier.");
        }
        return res;
    }

    public string? CompleteConquest(GameState s, int n)
    {
        if (!s.PendingConquest) return "Nothing to move.";
        var from = s.Countries.First(c => c.Name == s.AttackFrom);
        var to = s.Countries.First(c => c.Name == s.AttackTo);
        if (n < 1 || n > from.Soldiers - 1) return $"Enter a number from 1 to {from.Soldiers - 1}.";
        from.Soldiers -= n;
        to.Soldiers = n;
        s.PendingConquest = false;
        s.Log.Add($"{Current(s)} moves {n} soldier(s) into {to.Name}.");
        return null;
    }

    public void StopAttack(GameState s)
    {
        if (s.AttackInProgress)
            s.Log.Add($"{Current(s)} stops the attack.");
        EndTurn(s);
    }

    public void EndTurn(GameState s)
    {
        if (s.Winner != null || s.PendingConquest) return;
        do
        {
            s.TurnIndex++;
            if (s.TurnIndex >= s.TurnOrder.Count) { s.TurnIndex = 0; s.Round++; }
        }
        while (s.Players.First(p => p.Name == s.TurnOrder[s.TurnIndex]).Eliminated);
        BeginTurn(s);
    }
  
    private const int NpcMargin = 3;

    private void Why(GameState s, string me, string reason) =>
        s.Log.Add($"[NPC reasoning] {me}: {reason}");

    public AttackResult? LastAttack { get; private set; }

    public void NpcStep(GameState s)
    {
        LastAttack = null;
        if (s.Winner != null) return;
        var me = Current(s);
        var mine = Owned(s, me);
        var baseC = mine.OrderByDescending(c => c.Soldiers).First();

    
        if (s.PendingConquest)
        {
            var src = s.Countries.First(c => c.Name == s.AttackFrom);
            var dst = s.Countries.First(c => c.Name == s.AttackTo);
            int n = Math.Clamp((src.Soldiers - 1) / 4, 1, src.Soldiers - 1);
            Why(s, me, $"moves {n} soldier(s) into {dst.Name} to garrison it, while keeping most of the army in {src.Name} for the next attack.");
            CompleteConquest(s, n);
            return;
        }


        if (s.ReinforcementsLeft > 0)
        {
            int n = s.ReinforcementsLeft;
            Why(s, me, $"places all {n} reinforcement(s) in {baseC.Name}, its strongest country. Concentrating soldiers gives more attack dice.");
            Reinforce(s, baseC.Name, n);
            return;
        }

        
        if (s.AttackInProgress)
        {
            var src = s.Countries.First(c => c.Name == s.AttackFrom);
            var dst = s.Countries.First(c => c.Name == s.AttackTo);
            if (src.Soldiers <= dst.Soldiers)
            {
                Why(s, me, $"stops the attack: {src.Name} ({src.Soldiers}) no longer outnumbers {dst.Name} ({dst.Soldiers}), so continuing would waste soldiers.");
                StopAttack(s);
                return;
            }
            var r = Attack(s, src.Name, dst.Name);
            LastAttack = r;
            if (r.Error != null) EndTurn(s);
            return;
        }

     
        if (s.HasAttacked)
        {
            Why(s, me, "its attack for this turn is finished, so it ends its turn.");
            EndTurn(s);
            return;
        }

       
        var donor = mine.FirstOrDefault(c => c != baseC && c.Soldiers > 1);
        if (donor != null)
        {
            int n = donor.Soldiers - 1;
            Why(s, me, $"moves {n} soldier(s) from {donor.Name} to {baseC.Name} to build one strong attacking force.");
            Transfer(s, donor.Name, baseC.Name, n);
            return;
        }

        
        double Score(Country c)
        {
            int ownerCountries = s.Countries.Count(x => x.Owner == c.Owner);
            return (baseC.Soldiers - c.Soldiers)             
                 + Math.Max(2, c.StartSoldiers / 2) * 0.5     
                 + (ownerCountries == 1 ? 2 : 0);            
        }

        var target = s.Countries
            .Where(c => c.Owner != me && baseC.Soldiers >= c.Soldiers + NpcMargin)
            .OrderByDescending(Score)
            .FirstOrDefault();

        if (target == null)
        {
            Why(s, me, $"skips attacking: no enemy is weak enough compared with {baseC.Name} ({baseC.Soldiers} soldiers). It will build up and wait.");
            EndTurn(s);
            return;
        }

        int rivalCount = s.Countries.Count(x => x.Owner == target.Owner);
        Why(s, me, $"attacks {target.Name} ({target.Soldiers}) from {baseC.Name} ({baseC.Soldiers}): " +
                   $"good odds, conquest bonus of {Math.Max(2, target.StartSoldiers / 2)}" +
                   (rivalCount == 1 ? ", and it would eliminate that player." : "."));
        var res = Attack(s, baseC.Name, target.Name);
        LastAttack = res;
        if (res.Error != null) EndTurn(s);
    }


    public void PlayNpcTurn(GameState s)
    {
        var me = Current(s);
        int guard = 0;
        while (s.Winner == null && Current(s) == me && guard++ < 500)
            NpcStep(s);
    }
}
