using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace I18nTranslator.Services;

/// <summary>
/// Public çeviri reposundan (kimlik doğrulama gerektirmez) dil listesi ve dosya içeriği okur.
/// </summary>
public sealed class GitHubPublicRepoService
{
    private readonly HttpClient _http;
    private readonly AppConfig _config;

    public GitHubPublicRepoService(AppConfig config, HttpClient? http = null)
    {
        _config = config;
        _http = http ?? new HttpClient();
        if (_http.DefaultRequestHeaders.UserAgent.Count == 0)
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("I18nTranslator");
    }

    /// <summary>
    /// "{proje}/locales" klasöründeki .json dosyalarının adlarını (uzantısız) döndürür.
    /// Klasör yoksa (henüz hiç dil eklenmemiş) boş liste döner.
    /// </summary>
    public async Task<List<string>> ListLanguagesAsync(string project)
    {
        var url = $"https://api.github.com/repos/{_config.GitHubOwner}/{_config.GitHubRepo}/contents/{project}/locales?ref={_config.GitHubBranch}";
        using var response = await _http.GetAsync(url);
        if (response.StatusCode == HttpStatusCode.NotFound) return new List<string>();
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);

        var result = new List<string>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var name = item.GetProperty("name").GetString();
            if (name is not null && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                result.Add(name[..^5]);
        }
        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    /// <summary>"{proje}/locales/{dil}.json" dosyasının ham içeriğini getirir; yoksa null döner.</summary>
    public async Task<string?> FetchRawFileAsync(string project, string language)
    {
        var url = $"https://raw.githubusercontent.com/{_config.GitHubOwner}/{_config.GitHubRepo}/{_config.GitHubBranch}/{project}/locales/{language}.json";
        using var response = await _http.GetAsync(url);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }
}
