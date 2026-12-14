using System.IO;
using System.Text.Json;

namespace I18nTranslator.Services;

/// <summary>
/// Uygulama ile birlikte dağıtılan "config.json" dosyasından okunan ayarlar.
/// Worker deploy edildikten / public repo oluşturulduktan sonra sadece bu dosya
/// güncellenir — uygulamayı yeniden derlemeye gerek kalmaz.
/// </summary>
public sealed class AppConfig
{
    public string GitHubOwner { get; init; } = "xtechsoft";
    public string GitHubRepo { get; init; } = "svoj-translations";
    public string GitHubBranch { get; init; } = "main";
    public string WorkerUrl { get; init; } = "";

    /// <summary>
    /// Bu personele özel anahtar (TEK paylaşılan anahtar değil — her kurulumda farklı
    /// olmalı). Worker tarafında bu anahtara karşılık gelen isim, PR'da "Gönderen"
    /// olarak görünür; başka bir personelin anahtarını kullanmak gerekmez/işe yaramaz.
    /// </summary>
    public string ApiKey { get; init; } = "";

    /// <summary>
    /// Uygulamanın kendi güncellemelerini kontrol ettiği public repo — çeviri reposuyla
    /// karıştırma, bu AYRI bir repo (uygulama kodu + Release'ler burada).
    /// </summary>
    public string UpdateRepoOwner { get; init; } = "xtechsoft";
    public string UpdateRepoName { get; init; } = "svoj-translator-app";

    /// <summary>Çevrimiçi mod için gerekli asgari bilgiler dolu mu.</summary>
    public bool OnlineModeConfigured =>
        !string.IsNullOrWhiteSpace(WorkerUrl)
        && !string.IsNullOrWhiteSpace(GitHubRepo)
        && !string.IsNullOrWhiteSpace(ApiKey);

    public static AppConfig Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "config.json");
        if (!File.Exists(path)) return new AppConfig();

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AppConfig>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            }) ?? new AppConfig();
        }
        catch
        {
            // Bozuk/okunamayan config.json uygulamayı çökertmesin — sadece çevrimiçi mod
            // kapalı gibi davranılır, kullanıcı yerel dosya moduna geçebilir.
            return new AppConfig();
        }
    }
}
