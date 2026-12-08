using GeoRisk.Models;

namespace GeoRisk.Services;

public class LiveFeedService : BackgroundService
{
    private readonly GameStore _store;
    private readonly GameEngine _engine = new();
    private readonly Random _rng = new();

    public LiveFeedService(GameStore store) => _store = store;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        GameState? g = null;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (g == null)
                {
                    var start = CountryData.All[_rng.Next(CountryData.All.Count)].Name;
                    g = _engine.NewGame(start);
                    g.OwnerName = "Live";
                    g.IsFeed = true;
                    _store.Save(g);
                    _store.Notify(g.Id);
                }

                if (g.Winner != null || g.Round > 150)
                {
                    await Task.Delay(TimeSpan.FromSeconds(20), ct);
                    _store.Remove(g.Id);
                    g = null;
                    continue;
                }

                _engine.NpcStep(g);
                var atk = _engine.LastAttack;
                int wait = 1200;
                if (atk != null && atk.Rolls.Count > 0 && g.AttackTo != null)
                {
                    g.LastBattle = atk;
                    var text = CommentaryService.Fallback(_engine.Current(g), g.AttackTo,
                        atk.Conquered, atk.Failed, g.Winner != null, atk.AttackerLosses, atk.DefenderLosses);
                    g.Commentary = text;
                    g.Log.Add($"[Commentary] {text}");
                    wait = 2200;
                }
                if (g.Log.Count > 200) g.Log.RemoveRange(0, g.Log.Count - 200);

                _store.Notify(g.Id);
                await Task.Delay(wait, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Live feed error: {ex.Message}");
                g = null;
                try { await Task.Delay(5000, ct); } catch (OperationCanceledException) { break; }
            }
        }
    }
}