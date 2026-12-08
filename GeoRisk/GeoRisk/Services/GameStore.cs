using System.Collections.Concurrent;
using GeoRisk.Models;
using MongoDB.Driver;

namespace GeoRisk.Services;

public class GameStore
{
    private readonly ConcurrentDictionary<string, GameState> _games = new();
    private readonly IMongoCollection<GameState> _col;
    public event Action<string>? Changed;

    public GameStore(IMongoDatabase db)
    {
        _col = db.GetCollection<GameState>("games");
        try
        {
            foreach (var g in _col.Find(x => !x.IsFeed).ToList())
            {
                g.NpcRunning = false;
                g.AttackInProgress = false;
                g.Rolling = false;
                _games[g.Id] = g;
            }
        }
        catch (Exception e) { Console.WriteLine("Games load failed: " + e.Message); }
    }

    private void Persist(GameState g)
    {
        if (g.IsFeed) return; 
        _ = Task.Run(() =>
        {
            try { _col.ReplaceOne(x => x.Id == g.Id, g, new ReplaceOptions { IsUpsert = true }); }
            catch (Exception e) { Console.WriteLine("Game save failed: " + e.Message); }
        });
    }

    public void Save(GameState g) { _games[g.Id] = g; Persist(g); }
    public GameState? Get(string id) => _games.TryGetValue(id, out var g) ? g : null;
    public void Notify(string id)
    {
        if (_games.TryGetValue(id, out var g)) { g.Updated = DateTime.UtcNow; Persist(g); }
        Changed?.Invoke(id);
    }
    public IEnumerable<GameState> All() => _games.Values;
    public void Remove(string id)
    {
        _games.TryRemove(id, out _);
        _ = Task.Run(() => { try { _col.DeleteOne(x => x.Id == id); } catch { } });
    }
}