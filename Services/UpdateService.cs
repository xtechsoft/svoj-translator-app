using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace I18nTranslator.Services;

public sealed class UpdateInfo
{
    public required string Version { get; init; }
    public required string DownloadUrl { get; init; }
}

/// <summary>
/// Uygulamanın kendi güncellemelerini GitHub Releases üzerinden kontrol eder ve uygular.
/// Repo yok/Release yok/ağ sorunu gibi durumlarda SESSİZCE vazgeçer — güncelleme kontrolü
/// hiçbir zaman uygulamanın normal çalışmasını engellememeli.
/// </summary>
public sealed class UpdateService
{
    private readonly HttpClient _http;
    private readonly AppConfig _config;

    public UpdateService(AppConfig config, HttpClient? http = null)
    {
        _config = config;
        _http = http ?? new HttpClient();
        if (_http.DefaultRequestHeaders.UserAgent.Count == 0)
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("I18nTranslator");
    }

    public async Task<UpdateInfo?> CheckForUpdateAsync(Version currentVersion)
    {
        try
        {
            var url = $"https://api.github.com/repos/{_config.UpdateRepoOwner}/{_config.UpdateRepoName}/releases/latest";
            using var response = await _http.GetAsync(url);
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var tag = doc.RootElement.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
            if (string.IsNullOrEmpty(tag)) return null;

            var versionText = tag.TrimStart('v', 'V');
            if (!Version.TryParse(versionText, out var latestVersion)) return null;
            if (latestVersion.CompareTo(currentVersion) <= 0) return null;

            if (!doc.RootElement.TryGetProperty("assets", out var assets)) return null;
            string? downloadUrl = null;
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                if (name is not null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = asset.GetProperty("browser_download_url").GetString();
                    break;
                }
            }
            if (downloadUrl is null) return null;

            return new UpdateInfo { Version = latestVersion.ToString(), DownloadUrl = downloadUrl };
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Yeni exe'yi indirir, mevcut çalışan exe'nin YANINA ".update" olarak yazar, ayrı/kısa
    /// ömürlü bir PowerShell betiği başlatır (bu süreç kapanana kadar bekler, dosyayı
    /// değiştirir, uygulamayı yeniden açar) ve kendisini kapatır. Windows, çalışan bir .exe'nin
    /// üzerine doğrudan yazılmasına izin vermediği için bu dolaylı yol gerekiyor.
    /// </summary>
    public async Task DownloadAndApplyAsync(string downloadUrl)
    {
        var currentExePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Mevcut .exe yolu bulunamadı.");
        var updatePath = currentExePath + ".update";

        var bytes = await _http.GetByteArrayAsync(downloadUrl);
        await File.WriteAllBytesAsync(updatePath, bytes);

        var pid = Environment.ProcessId;
        var script = $$"""
            $ErrorActionPreference = 'SilentlyContinue'
            while (Get-Process -Id {{pid}} -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 300 }
            Start-Sleep -Milliseconds 300
            Move-Item -Force -LiteralPath '{{updatePath}}' -Destination '{{currentExePath}}'
            Start-Process -FilePath '{{currentExePath}}'
            """;
        var scriptPath = Path.Combine(Path.GetTempPath(), $"i18n-update-{Guid.NewGuid():N}.ps1");
        await File.WriteAllTextAsync(scriptPath, script);

        Process.Start(new ProcessStartInfo("powershell.exe",
            $"-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{scriptPath}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        });

        Environment.Exit(0);
    }
}
