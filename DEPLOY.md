# Çevrimiçi mod kurulumu

Bu adımlar tamamlanmadan uygulama **yerel dosya modunda** çalışmaya devam eder (hiçbir şey bozulmaz).

## Önemli düzeltme: iki ayrı private repo

`app/` ve `admin/` TEK bir repo değil, **iki ayrı private GitHub reposu**:
- `app/` → `xtechsoft/svoj-frontend` (dal: `master`, dil dosyaları: `src/i18n/locales/`)
- `admin/` → `xtechsoft/svoj-admin-panel` (dal: `master`, dil dosyaları: `src/core/i18n/locales/`)

Aşağıdaki adımlarda ikisi de ayrı ayrı geçiyor.

## Güvenlik modeli — hangi token nerede, ne yapabilir

| Token | Nerede durur | Ne yapabilir | Sızarsa en kötü senaryo |
|---|---|---|---|
| `GITHUB_TOKEN` (Worker secret) | Cloudflare Worker | Yalnız **public** `svoj-translations` reposuna yazar | Public repoya PR/push — insan onayı olmadan hiçbir yere gitmez |
| `PUBLIC_REPO_PUSH_TOKEN` | Her private repo'nun kendi secret'ı | Yalnız **public** repoya yazar | Aynı — public repoya gürültü, private koda erişim yok |

**Önemli:** public repodan private repolara geri yazan yönde (çeviri onaylandıktan sonra) **artık hiçbir elle oluşturulmuş/saklanan token yok**. Bu adım her private repo'nun İÇİNDE, zamanlanmış (cron) bir workflow olarak çalışır ve GitHub'ın her çalıştırmada otomatik ürettiği, yalnız o çalıştırma süresince geçerli `GITHUB_TOKEN`'ı kullanır. Yani public bir repoda private repolara yazma yetkisi olan bir secret **hiç durmuyor** — önceki tasarımdaki en hassas nokta tamamen kaldırıldı.

Kalan gerçek güvenlik sınırı hâlâ aynı: **branch protection + senin PR onayın** (her iki yönde de — hem personelin gönderdiği çeviri hem private repoya geri gelen senkron, PR olarak açılıyor, otomatik merge olmuyor).

`APP_KEYS` (Worker) artık TEK paylaşılan anahtar değil, **kişi başına ayrı anahtar** — biri sızarsa/biri ayrılırsa yalnız o kişininki iptal edilir, diğerleri etkilenmez. Ayrıca PR'daki "Gönderen" bilgisi buna dayanır, istemci taklit edemez.

## 1) Public repo oluştur
GitHub'da `xtechsoft` altında yeni, **public** bir repo aç (örn. `svoj-translations`). Boş `main` dalı yeterli.

## 2) Worker'ı deploy et
```powershell
cd worker
npm install
npx wrangler login
npx wrangler secret put GITHUB_TOKEN
```
(İstediğinde: sadece `xtechsoft/svoj-translations` reposuna, `Contents: write` + `Pull requests: write` izinli, **süre sonu (expiration) verilmiş** — ör. 90 gün — bir fine-grained GitHub PAT yapıştır.)
```powershell
npx wrangler secret put APP_KEYS
```
(İstediğinde, HER personel için ayrı anahtar içeren bir JSON yapıştır:
```json
{"k_ayse_8f3a2c": "Ayşe Yılmaz", "k_mehmet_2b91f0": "Mehmet Demir"}
```
Rastgele anahtar üretmek için PowerShell'de: `[guid]::NewGuid().ToString("N")`.)

`wrangler.toml` içindeki `GITHUB_OWNER`/`GITHUB_REPO`/`BASE_BRANCH` gerçek değerlerle uyuşuyor mu kontrol et, sonra:
```powershell
npx wrangler deploy
```
Çıktıdaki URL'i not al (örn. `https://i18n-translator-relay.<hesap>.workers.dev`).

**Personel değiştiğinde / bir anahtar sızdığında:** `APP_KEYS` JSON'undan ilgili satırı sil, `wrangler secret put APP_KEYS` ile tekrar gir, `wrangler deploy` — diğer personelin anahtarı etkilenmez.

## 3) Her personele kendi config.json'unu hazırla
`publish/config.json` (dağıttığın `.exe` ile aynı klasörde) — **her personele farklı `ApiKey` değeriyle** gönder:
```json
{
    "GitHubOwner": "xtechsoft",
    "GitHubRepo": "svoj-translations",
    "GitHubBranch": "main",
    "WorkerUrl": "https://i18n-translator-relay.<hesap>.workers.dev",
    "ApiKey": "k_ayse_8f3a2c"
}
```
Yeniden derlemeye gerek yok — her personele yalnızca kendi `config.json`'unu gönder.

## 4) Dört GitHub Action'ı yerleştir

**`xtechsoft/svoj-frontend` reposuna** (`app/` projesi):
- `github-actions/for-svoj-frontend-repo/.github/workflows/sync-locales-to-public.yml`
- `github-actions/for-svoj-frontend-repo/.github/workflows/sync-translation-from-public.yml`
- Secret: yalnız `PUBLIC_REPO_PUSH_TOKEN` (public repoya `Contents: write` izinli fine-grained PAT). İkinci workflow hiçbir secret istemez.

**`xtechsoft/svoj-admin-panel` reposuna** (`admin/` projesi):
- `github-actions/for-svoj-admin-panel-repo/.github/workflows/sync-locales-to-public.yml`
- `github-actions/for-svoj-admin-panel-repo/.github/workflows/sync-translation-from-public.yml`
- Secret: aynı şekilde `PUBLIC_REPO_PUSH_TOKEN` (yukarıdakiyle aynı token değerini kullanabilirsin, ya da ayrı oluşturursun).

Her dört dosyadaki `env:` bloğunu (repo adı, dal adları) gerçek değerlerle kontrol et. `sync-translation-from-public.yml`'deki cron sıklığını (`*/15 * * * *`) istersen değiştir.

## 5) Test et
1. `svoj-frontend` veya `svoj-admin-panel`'de bir dil dosyasını değiştirip `master`'a push et → birkaç dakika içinde public repoda görünmeli.
2. Uygulamayı aç, "Çevrimiçi" modda bir proje+dil seçip "Çek ve Aç" de, küçük bir değişiklik yapıp "Gönder"e bas → public repoda bir PR açılmalı, "Gönderen" olarak senin `ApiKey`'ine karşılık gelen isim görünmeli.
3. O PR'ı merge et → en geç 15 dakika içinde (cron sıklığına göre) ilgili private repoda otomatik bir PR açılmalı. Hemen görmek istersen o reponun **Actions** sekmesinden `workflow_dispatch` ile elle tetikleyebilirsin.

Bir adım çalışmazsa, ilgili reponun **Actions** sekmesindeki log en hızlı teşhis yeridir.

## İsteğe bağlı ileri sertleştirme
- PAT yerine **GitHub App** kullanmak (hem Worker'ın hem `PUBLIC_REPO_PUSH_TOKEN`'ın yerine): daha kısa ömürlü token'lar, repo bazında kurulup iptal edilebilir, kişisel hesaba bağlı değil. Kurulumu daha uzun ama istersen bu yönde de genişletebiliriz.
- `APP_KEYS`'i Cloudflare KV'de tutmak: personel değişince `wrangler deploy` yapmadan, tek bir `wrangler kv key put` komutuyla güncellenebilir.
