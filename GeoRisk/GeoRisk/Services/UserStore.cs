using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace GeoRisk.Services;

public class UserDoc
{
    [BsonId] public string Email { get; set; } = "";
    public string PassHash { get; set; } = "";
}

public class UserStore
{
    private readonly ConcurrentDictionary<string, string> _users = new(StringComparer.OrdinalIgnoreCase);
    private readonly IMongoCollection<UserDoc> _col;
    private readonly object _lock = new();

    public UserStore(IMongoDatabase db)
    {
        _col = db.GetCollection<UserDoc>("users");

        // load everyone from Mongo
        foreach (var u in _col.Find(_ => true).ToList())
            _users[u.Email] = u.PassHash;

        // one-time import of the old users.json, only if Mongo is empty
        var oldFile = Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "users.json");
        if (_users.IsEmpty && File.Exists(oldFile))
        {
            try
            {
                var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(oldFile));
                if (saved != null)
                {
                    foreach (var kv in saved) _users[kv.Key] = kv.Value;
                    Save();
                }
            }
            catch { }
        }
    }

    private void Save()
    {
        lock (_lock)
        {
            foreach (var kv in _users)
                _col.ReplaceOne(x => x.Email == kv.Key,
                    new UserDoc { Email = kv.Key, PassHash = kv.Value },
                    new ReplaceOptions { IsUpsert = true });
        }
    }


    public string? Register(string name, string password)
    {
        if (name.Length < 3) return "Email must be at least 3 characters.";
        var weak = PasswordError(password);
        if (weak != null) return weak;
        if (!_users.TryAdd(name, Hash(password))) return "That email is already registered.";
        Save();
        return null;
    }

    public static string? PasswordError(string password)
    {
        if (password.Length < 8) return "Password must be at least 8 characters.";
        if (!password.Any(char.IsUpper)) return "Password needs at least one uppercase letter.";
        if (!password.Any(char.IsLower)) return "Password needs at least one lowercase letter.";
        if (!password.Any(char.IsDigit)) return "Password needs at least one number.";
        if (password.All(char.IsLetterOrDigit)) return "Password needs at least one symbol, like ! @ # $ %.";
        return null;
    }

    private static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return Convert.ToBase64String(salt) + ":" + Convert.ToBase64String(hash);
    }

    private static bool Verify(string password, string stored)
    {
        var parts = stored.Split(':');
        var salt = Convert.FromBase64String(parts[0]);
        var expected = Convert.FromBase64String(parts[1]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
    private const string External = "external";

    public void EnsureExternal(string email)
    {
        if (_users.TryAdd(email, External)) Save();
    }

    public bool Validate(string name, string password) =>
        _users.TryGetValue(name, out var stored) && stored != External && Verify(password, stored);

    private readonly ConcurrentDictionary<string, (string CodeHash, DateTime Expires, int Tries)> _codes = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _lastReset = new(StringComparer.OrdinalIgnoreCase);

    private static string CodeHash(string email, string code) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(email.ToLowerInvariant() + ":" + code)));

    public bool Exists(string email) => _users.ContainsKey(email);

    private readonly ConcurrentDictionary<string, (string PassHash, string CodeHash, DateTime Expires, int Tries)> _pending = new(StringComparer.OrdinalIgnoreCase);

    public bool HasPending(string email) => _pending.ContainsKey(email);

    public string? StartSignup(string email, string password, out string code)
    {
        code = "";
        if (email.Length < 3 || !email.Contains('@')) return "Enter a valid email address.";
        var weak = PasswordError(password);
        if (weak != null) return weak;
        if (_users.ContainsKey(email)) return "That email is already registered.";
        if (!CanRequestReset(email)) return "Please wait a minute before trying again.";

        code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        _pending[email] = (Hash(password), CodeHash(email, code), DateTime.UtcNow.AddMinutes(10), 0);
        return null;
    }

    public string? ResendSignupCode(string email, out string code)
    {
        code = "";
        if (!_pending.TryGetValue(email, out var p)) return "Your sign-up expired. Please create the account again.";
        if (!CanRequestReset(email)) return "Please wait a minute before asking for another code.";

        code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        _pending[email] = (p.PassHash, CodeHash(email, code), DateTime.UtcNow.AddMinutes(10), 0);
        return null;
    }

    public string? ConfirmSignup(string email, string code)
    {
        const string bad = "That code is wrong or has expired. Check it or ask for a new one.";
        code = (code ?? "").Trim();

        if (!_pending.TryGetValue(email, out var p) || p.Expires < DateTime.UtcNow)
        {
            _pending.TryRemove(email, out _);
            return bad;
        }
        if (p.Tries >= 5)
        {
            _pending.TryRemove(email, out _);
            return "Too many wrong tries. Create the account again.";
        }
        if (!CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(p.CodeHash),
                System.Text.Encoding.UTF8.GetBytes(CodeHash(email, code))))
        {
            _pending[email] = (p.PassHash, p.CodeHash, p.Expires, p.Tries + 1);
            return bad;
        }

        _pending.TryRemove(email, out _);
        if (!_users.TryAdd(email, p.PassHash)) return "That email is already registered.";
        Save();
        return null;
    }

    public bool IsExternal(string email) => _users.TryGetValue(email, out var s) && s == External;

    // Stops one email address from being flooded with codes
    public bool CanRequestReset(string email)
    {
        var now = DateTime.UtcNow;
        if (_lastReset.TryGetValue(email, out var t) && now - t < TimeSpan.FromSeconds(60)) return false;
        _lastReset[email] = now;
        return true;
    }

    public string CreateResetCode(string email)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        _codes[email] = (CodeHash(email, code), DateTime.UtcNow.AddMinutes(10), 0);
        return code;
    }

    public string? ResetPassword(string email, string code, string password)
    {
        const string bad = "That code is wrong or has expired. Check it or ask for a new one.";
        code = (code ?? "").Trim();

        if (!_codes.TryGetValue(email, out var c) || c.Expires < DateTime.UtcNow)
        {
            _codes.TryRemove(email, out _);
            return bad;
        }
        if (c.Tries >= 5)
        {
            _codes.TryRemove(email, out _);
            return "Too many wrong tries. Ask for a new code.";
        }
        if (!CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(c.CodeHash),
                System.Text.Encoding.UTF8.GetBytes(CodeHash(email, code))))
        {
            _codes[email] = (c.CodeHash, c.Expires, c.Tries + 1);
            return bad;
        }

        var weak = PasswordError(password);
        if (weak != null) return weak;

        _codes.TryRemove(email, out _);
        _users[email] = Hash(password);
        Save();
        return null;
    }
}
