using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace I18nTranslator.Services;

public sealed class SubmitResult
{
    public bool Ok { get; init; }
    public string? PullRequestUrl { get; init; }
    public string? Error { get; init; }
}

/// <summary>Bitmiş çeviriyi röle (Cloudflare Worker) servisine gönderir — Worker bir PR açar.</summary>
public sealed class SubmitService
{
    private readonly HttpClient _http;
    private readonly AppConfig _config;

    public SubmitService(AppConfig config, HttpClient? http = null)
    {
        _config = config;
        _http = http ?? new HttpClient();
    }

    /// <summary>
    /// "Gönderen" bilgisi artık istemciden değil, Worker tarafında kullanılan anahtara
    /// karşılık gelen isimden geliyor (bkz. AppConfig.ApiKey) — bu yüzden burada ayrıca
    /// bir isim göndermiyoruz.
    /// </summary>
    public async Task<SubmitResult> SubmitAsync(string project, string language, string content)
    {
        try
        {
            var payload = JsonSerializer.Serialize(new { project, language, content });
            using var request = new HttpRequestMessage(HttpMethod.Post, _config.WorkerUrl.TrimEnd('/') + "/submit")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("X-App-Key", _config.ApiKey);

            using var response = await _http.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var ok = root.TryGetProperty("ok", out var okProp) && okProp.ValueKind == JsonValueKind.True;
            var prUrl = root.TryGetProperty("pullRequestUrl", out var prProp) ? prProp.GetString() : null;
            var error = root.TryGetProperty("error", out var errProp) ? errProp.GetString() : null;

            return new SubmitResult { Ok = ok, PullRequestUrl = prUrl, Error = error };
        }
        catch (Exception ex)
        {
            return new SubmitResult { Ok = false, Error = ex.Message };
        }
    }
}
