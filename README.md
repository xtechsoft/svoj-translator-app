# Çeviri Aracı (i18n Translator)

X Tech Montenegro'nun svoj.me / jep.al projeleri için yerelleştirme (i18n) JSON
dosyalarını, JSON bilgisi gerektirmeden düzenlemeye yarayan masaüstü aracı.

- `./` — WPF (.NET 9) masaüstü uygulaması
- `worker/` — çeviri gönderimlerini public repoda PR'a çeviren Cloudflare Worker
- `github-actions/` — `svoj-frontend` ve `svoj-admin-panel` repolarına konan senkron workflow'ları
- `DEPLOY.md` — tüm sistemin (Worker + repo + Action'lar + güncelleme) kurulum adımları

Sürüm yayınlamak için: `git tag vX.Y.Z && git push --tags` — bir GitHub Action
otomatik olarak derler ve bir Release açar; uygulama kendi güncellemesini bu
Release'lerden kontrol eder.
