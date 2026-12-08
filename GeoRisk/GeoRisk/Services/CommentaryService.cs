using System.Text;
using System.Text.Json.Nodes;

namespace GeoRisk.Services;

public class CommentaryService
{
    private readonly HttpClient _http;
    private readonly string? _key;
    private readonly string _model;
    private static readonly object _lock = new();
    private static DateTime _lastCall = DateTime.MinValue;
    private static readonly Random _rng = new();

    public CommentaryService(HttpClient http, IConfiguration config)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(6);
        _key = config["Gemini:ApiKey"];
        _model = config["Gemini:Model"] ?? "gemini-3.5-flash-lite";
    }


    public async Task<string?> GenerateAsync(string facts, bool important)
    {
        if (string.IsNullOrWhiteSpace(_key)) return null;


        lock (_lock)
        {
            var gap = TimeSpan.FromSeconds(important ? 1.5 : 5);
            if (DateTime.UtcNow - _lastCall < gap) return null;
            _lastCall = DateTime.UtcNow;
        }

        try
        {
            var prompt =
                "You are an energetic sports-style war commentator for a Risk-like board game. " +
                "Commentate this battle round in ONE or TWO short sentences (max 35 words). " +
                "Be vivid and mention the country names. Use only the facts given. " +
                "No markdown, no emojis.\n\nFacts: " + facts;

            var body = new JsonObject
            {
                ["contents"] = new JsonArray(new JsonObject
                {
                    ["parts"] = new JsonArray(new JsonObject { ["text"] = prompt })
                }),
                ["generationConfig"] = new JsonObject
                {
                    ["temperature"] = 0.9,
                    ["maxOutputTokens"] = 150
                }
            };

            var req = new HttpRequestMessage(HttpMethod.Post,
                $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent");
            req.Headers.Add("x-goog-api-key", _key);
            req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

            using var resp = await _http.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                Console.WriteLine($"Commentary API returned {(int)resp.StatusCode} for model {_model}");
                return null;
            }

            var json = JsonNode.Parse(await resp.Content.ReadAsStringAsync());
            var text = json?["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.GetValue<string>();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Commentary error: {ex.Message}");
            return null;
        }
    }

  
    public async Task<string> TestAsync()
    {
        if (string.IsNullOrWhiteSpace(_key))
            return "No API key loaded (Gemini:ApiKey is empty). Check secrets.json.";
        try
        {
            var body = "{\"contents\":[{\"parts\":[{\"text\":\"Say hello in 5 words.\"}]}]}";
            var req = new HttpRequestMessage(HttpMethod.Post,
                $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent");
            req.Headers.Add("x-goog-api-key", _key);
            req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var resp = await _http.SendAsync(req);
            return $"Model: {_model}\nStatus: {(int)resp.StatusCode}\n\n{await resp.Content.ReadAsStringAsync()}";
        }
        catch (Exception ex)
        {
            return $"Exception: {ex.Message}";
        }
    }


    public static string Fallback(string attacker, string target, bool conquered, bool failed, bool world, int aLoss, int dLoss)
    {
        string Pick(params string[] o) => o[_rng.Next(o.Length)];
        if (world) return Pick($"{attacker} has conquered the world! A historic victory!",
                               $"It is over! {attacker} rules every nation on the board!");
        if (conquered) return Pick($"{target} falls! {attacker} plants its flag on new territory.",
                                   $"{target} is overrun, and {attacker} grows stronger!");
        if (failed) return Pick($"{attacker}'s assault on {target} collapses, and the army is spent.",
                                $"{target} holds the line! {attacker} must retreat.");
        if (aLoss == 0 && dLoss == 0) return Pick($"A stalemate! Neither {attacker} nor {target} gives an inch.",
                                                  "Dice clash and nobody bleeds. The tension grows!");
        if (dLoss > aLoss) return Pick($"{attacker} hits hard! {target} loses {dLoss} while {attacker} loses {aLoss}.",
                                       $"{attacker} gains the upper hand over {target}!");
        if (aLoss > dLoss) return Pick($"{target} fights back! {attacker} loses {aLoss} soldier(s).",
                                       $"A costly round for {attacker}. {target} stands firm!");
        return $"Both sides trade blows: {attacker} loses {aLoss}, {target} loses {dLoss}.";
    }
}