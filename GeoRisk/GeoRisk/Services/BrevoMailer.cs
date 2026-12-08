using System.Net.Http.Json;

namespace GeoRisk.Services;

public class BrevoMailer
{
    private readonly HttpClient _http;
    private readonly string? _key, _senderEmail, _senderName;

    public BrevoMailer(HttpClient http, IConfiguration config)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(10);
        _key = config["Brevo:ApiKey"];
        _senderEmail = config["Brevo:SenderEmail"];
        _senderName = config["Brevo:SenderName"] ?? "GeoRisk";
    }

    public async Task<bool> SendAsync(string to, string subject, string html)
    {
        if (string.IsNullOrWhiteSpace(_key) || string.IsNullOrWhiteSpace(_senderEmail))
        {
            Console.WriteLine("Brevo is not configured (ApiKey or SenderEmail is empty).");
            return false;
        }
        try
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email");
            req.Headers.Add("api-key", _key);
            req.Content = JsonContent.Create(new
            {
                sender = new { name = _senderName, email = _senderEmail },
                to = new[] { new { email = to } },
                subject,
                htmlContent = html
            });

            using var resp = await _http.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                Console.WriteLine($"Brevo returned {(int)resp.StatusCode}: {await resp.Content.ReadAsStringAsync()}");
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Brevo error: {ex.Message}");
            return false;
        }
    }
}