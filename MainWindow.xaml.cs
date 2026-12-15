using System.ComponentModel;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using I18nTranslator.Models;
using I18nTranslator.Services;
using Microsoft.Win32;

namespace I18nTranslator;

public partial class MainWindow : Window
{
    private const string NewLanguageSentinel = "__new__";

    private readonly AppConfig _config;
    private readonly GitHubPublicRepoService _repoService;
    private readonly SubmitService _submitService;
    private readonly UpdateService _updateService;
    private UpdateInfo? _pendingUpdate;

    private JsonNode? _englishRoot;
    private JsonNode? _targetRoot;
    private string? _englishPath;
    private string? _targetPath;

    // Çevrimiçi modda hangi proje/dilin yüklü olduğunu tutar (Gönder ve Yerel Kaydet için gerekli).
    private string? _onlineProject;
    private string? _onlineLanguage;

    private readonly List<TranslationRow> _allRows = new();
    private ListCollectionView? _view;

    public MainWindow()
    {
        _config = AppConfig.Load();
        _repoService = new GitHubPublicRepoService(_config);
        _submitService = new SubmitService(_config);
        _updateService = new UpdateService(_config);

        InitializeComponent();

        if (!_config.OnlineModeConfigured)
        {
            RadioOnline.IsEnabled = false;
            RadioLocal.IsChecked = true;
            TxtOnlineStatus.Text = "Çevrimiçi mod henüz yapılandırılmadı (config.json boş) — yerel dosya modunu kullan.";

            // "Dosya hiç bulunamadı" (muhtemelen .exe config.json'undan ayrı taşındı) ile
            // "dosya var ama henüz doldurulmadı" (deploy öncesi normal durum) farklı — yalnız
            // İLKİ, personelin fark etmeden Yerel modda kalmasına yol açan, acil müdahale
            // gerektiren durum olduğu için göze çarpan bir şerit gösteriyoruz.
            if (!_config.ConfigFileFound)
                ConfigMissingBanner.Visibility = Visibility.Visible;
        }
        else
        {
            _ = LoadLanguageListAsync();
        }

        _ = CheckForUpdateAsync();
    }

    // ===================== Otomatik güncelleme =====================

    private async Task CheckForUpdateAsync()
    {
        var currentVersion = GetType().Assembly.GetName().Version ?? new Version(1, 0, 0);
        var update = await _updateService.CheckForUpdateAsync(currentVersion);
        if (update is null) return;

        _pendingUpdate = update;
        TxtUpdateInfo.Text = $"Yeni sürüm mevcut: v{update.Version}";
        UpdateBanner.Visibility = Visibility.Visible;
    }

    private async void BtnUpdateNow_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is null) return;

        BtnUpdateNow.IsEnabled = false;
        TxtUpdateInfo.Text = $"v{_pendingUpdate.Version} indiriliyor…";
        try
        {
            // Basarili olursa bu cagri uygulamayi kapatir (Environment.Exit) ve asla geri donmez.
            await _updateService.DownloadAndApplyAsync(_pendingUpdate.DownloadUrl);
        }
        catch (Exception ex)
        {
            BtnUpdateNow.IsEnabled = true;
            TxtUpdateInfo.Text = $"Yeni sürüm mevcut: v{_pendingUpdate.Version}";
            MessageBox.Show(this, $"Güncelleme uygulanamadı:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ===================== Mod seçimi (Çevrimiçi / Yerel) =====================

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (OnlinePanel is null || LocalPanel is null) return; // InitializeComponent sırasında erken tetiklenebilir
        var online = RadioOnline.IsChecked == true;
        OnlinePanel.Visibility = online ? Visibility.Visible : Visibility.Collapsed;
        LocalPanel.Visibility = online ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void CmbProject_SelectionChanged(object sender, SelectionChangedEventArgs e) => await LoadLanguageListAsync();

    private async Task LoadLanguageListAsync()
    {
        if (CmbLanguage is null || CmbProject?.SelectedItem is not ComboBoxItem projectItem) return;
        var project = (string)projectItem.Tag;

        TxtOnlineStatus.Text = "Dil listesi alınıyor…";
        BtnFetch.IsEnabled = false;
        try
        {
            var languages = await _repoService.ListLanguagesAsync(project);
            CmbLanguage.Items.Clear();
            foreach (var lang in languages)
                CmbLanguage.Items.Add(new ComboBoxItem { Content = lang, Tag = lang });
            CmbLanguage.Items.Add(new ComboBoxItem { Content = "+ Yeni dil ekle…", Tag = NewLanguageSentinel });
            CmbLanguage.SelectedIndex = languages.Count > 0 ? 0 : CmbLanguage.Items.Count - 1;
            TxtOnlineStatus.Text = $"{languages.Count} dil bulundu.";
        }
        catch (Exception ex)
        {
            TxtOnlineStatus.Text = $"Dil listesi alınamadı: {ex.Message}";
        }
        finally
        {
            BtnFetch.IsEnabled = true;
        }
    }

    private async void BtnFetch_Click(object sender, RoutedEventArgs e)
    {
        if (CmbProject.SelectedItem is not ComboBoxItem projectItem) return;
        var project = (string)projectItem.Tag;
        var projectDisplay = (string)projectItem.Content;

        string? language;
        if (CmbLanguage.SelectedItem is ComboBoxItem langItem && (string)langItem.Tag == NewLanguageSentinel)
        {
            var input = TextInputWindow.Prompt(this, "Yeni dil ekle",
                "Yeni dilin kodunu gir (örn. 'mk' Makedonca için, 2-3 küçük harf):");
            if (string.IsNullOrWhiteSpace(input)) return;
            language = input.Trim().ToLowerInvariant();
        }
        else if (CmbLanguage.SelectedItem is ComboBoxItem existingLangItem)
        {
            language = (string)existingLangItem.Tag;
        }
        else
        {
            return;
        }

        BtnFetch.IsEnabled = false;
        TxtOnlineStatus.Text = "İndiriliyor…";
        try
        {
            var englishJson = await _repoService.FetchRawFileAsync(project, "en");
            if (englishJson is null)
            {
                TxtOnlineStatus.Text = $"'{projectDisplay}' için İngilizce referans dosyası (en.json) public repoda bulunamadı.";
                return;
            }

            var targetJson = await _repoService.FetchRawFileAsync(project, language);

            var newEnglishRoot = I18nJsonService.LoadRootFromString(englishJson);
            var newTargetRoot = targetJson is not null ? I18nJsonService.LoadRootFromString(targetJson) : new JsonObject();

            if (targetJson is not null && !ConfirmFilesLookCompatible(newEnglishRoot, newTargetRoot))
                return;

            _englishRoot = newEnglishRoot;
            _targetRoot = newTargetRoot;
            _englishPath = null;
            _targetPath = null;
            _onlineProject = project;
            _onlineLanguage = language;

            TxtEnglishPath.Text = $"(çevrimiçi) {project}/locales/en.json";
            TxtTargetPath.Text = targetJson is not null
                ? $"(çevrimiçi) {project}/locales/{language}.json"
                : $"(çevrimiçi) {project}/locales/{language}.json — yeni dosya, henüz yok";

            RebuildRows();
            BtnSubmit.IsEnabled = true;
            TxtOnlineStatus.Text = targetJson is not null
                ? $"Yüklendi: {projectDisplay} / {language}"
                : $"Yeni dil olarak başlatıldı: {projectDisplay} / {language}";
        }
        catch (Exception ex)
        {
            TxtOnlineStatus.Text = $"İndirilemedi: {ex.Message}";
        }
        finally
        {
            BtnFetch.IsEnabled = true;
        }
    }

    private async void BtnSubmit_Click(object sender, RoutedEventArgs e)
    {
        if (_englishRoot is null || _onlineProject is null || _onlineLanguage is null) return;

        BtnSubmit.IsEnabled = false;
        var previousStatus = TxtOnlineStatus.Text;
        TxtOnlineStatus.Text = "Gönderiliyor…";
        try
        {
            var json = I18nJsonService.BuildOutputJson(_englishRoot, _targetRoot, _allRows);
            var result = await _submitService.SubmitAsync(_onlineProject, _onlineLanguage, json);
            new SubmitResultWindow(result.Ok, result.PullRequestUrl, result.Error, _onlineProject, _onlineLanguage) { Owner = this }.ShowDialog();
            TxtOnlineStatus.Text = previousStatus;
        }
        finally
        {
            BtnSubmit.IsEnabled = true;
        }
    }

    // ===================== Yerel dosya modu (gelişmiş / yedek yöntem) =====================

    private void BtnPickEnglish_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "İngilizce referans JSON dosyasını seç",
            Filter = "JSON dosyaları (*.json)|*.json|Tüm dosyalar (*.*)|*.*",
            InitialDirectory = _englishPath is not null ? Path.GetDirectoryName(_englishPath) : null,
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            var newEnglishRoot = I18nJsonService.LoadRoot(dlg.FileName);
            if (_targetRoot is not null && !ConfirmFilesLookCompatible(newEnglishRoot, _targetRoot))
                return;

            _englishRoot = newEnglishRoot;
            _englishPath = dlg.FileName;
            _onlineProject = null;
            _onlineLanguage = null;
            TxtEnglishPath.Text = dlg.FileName;
            RebuildRows();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"İngilizce dosya okunamadı:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnPickTarget_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Çevrilecek (hedef dil) JSON dosyasını seç",
            Filter = "JSON dosyaları (*.json)|*.json|Tüm dosyalar (*.*)|*.*",
            CheckFileExists = false,
            InitialDirectory = _targetPath is not null ? Path.GetDirectoryName(_targetPath) : null,
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            JsonNode newTargetRoot;
            if (File.Exists(dlg.FileName))
            {
                newTargetRoot = I18nJsonService.LoadRoot(dlg.FileName);
            }
            else
            {
                var create = MessageBox.Show(this,
                    $"'{dlg.FileName}' bulunamadı. Boş bir dosya olarak oluşturulsun mu?\n(İngilizce metinler kılavuz olarak gösterilecek, hiçbiri henüz çevrilmemiş sayılacak.)",
                    "Dosya yok", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (create != MessageBoxResult.Yes) return;
                newTargetRoot = new JsonObject();
            }

            if (_englishRoot is not null && !ConfirmFilesLookCompatible(_englishRoot, newTargetRoot))
                return;

            _targetRoot = newTargetRoot;
            _targetPath = dlg.FileName;
            _onlineProject = null;
            _onlineLanguage = null;
            TxtTargetPath.Text = dlg.FileName;
            RebuildRows();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Hedef dosya okunamadı:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// app ve admin projelerinin dil dosyaları aynı isimlere sahip (en.json, tr.json, …), bu yüzden
    /// yanlışlıkla biri referans diğeri hedef olarak karışık seçilebilir. Üst düzey anahtarların
    /// örtüşme oranı çok düşükse (iki dosya muhtemelen farklı projelere ait) kullanıcıyı uyarır.
    /// </summary>
    private bool ConfirmFilesLookCompatible(JsonNode english, JsonNode target)
    {
        if (english is not JsonObject englishObj || englishObj.Count == 0) return true;
        if (target is not JsonObject targetObj || targetObj.Count == 0) return true; // yeni/boş dosya, kıyaslanamaz

        var englishKeys = englishObj.Select(kv => kv.Key).ToHashSet();
        var targetKeys = targetObj.Select(kv => kv.Key).ToHashSet(StringComparer.Ordinal);
        var overlap = englishKeys.Count(k => targetKeys.Contains(k));
        var ratio = (double)overlap / englishKeys.Count;

        if (ratio >= 0.5) return true;

        var result = MessageBox.Show(this,
            $"Seçtiğin iki dosya birbiriyle uyuşmuyor gibi görünüyor (üst düzey anahtarların yalnızca %{ratio * 100:0}'ü örtüşüyor).\n\n" +
            "Bu genellikle İngilizce referans dosyası ile çevrilecek dosyanın farklı projelere ait olduğu anlamına gelir " +
            "(örn. biri admin paneline, diğeri siteye) — her iki projede de dosya adları aynı olduğu için (en.json, tr.json…) karışması kolay.\n\n" +
            "Yine de bu dosyalarla devam etmek istiyor musun?",
            "Dosyalar uyuşmuyor olabilir", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        return result == MessageBoxResult.Yes;
    }

    private void RebuildRows()
    {
        foreach (var row in _allRows)
            row.PropertyChanged -= Row_PropertyChanged;
        _allRows.Clear();

        if (_englishRoot is null)
        {
            ListRows.ItemsSource = null;
            BtnSave.IsEnabled = false;
            BtnSubmit.IsEnabled = false;
            TxtEmptyHint.Visibility = Visibility.Visible;
            return;
        }

        _allRows.AddRange(I18nJsonService.BuildRows(_englishRoot, _targetRoot));
        foreach (var row in _allRows)
            row.PropertyChanged += Row_PropertyChanged;

        _view = new ListCollectionView(_allRows);
        ApplyFilter();
        ListRows.ItemsSource = _view;

        BtnSave.IsEnabled = _targetRoot is not null;
        BtnSubmit.IsEnabled = _onlineProject is not null;
        TxtEmptyHint.Visibility = Visibility.Collapsed;
        UpdateProgressText();
    }

    private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TranslationRow.Status)) return;
        UpdateProgressText();
        _view?.Refresh();
    }

    private void UpdateProgressText()
    {
        if (_allRows.Count == 0)
        {
            TxtProgress.Text = "Başlamak için önce iki dosyayı da seçin.";
            return;
        }

        var translated = _allRows.Count(r => !r.IsHidden && r.Status == RowStatus.Translated);
        var same = _allRows.Count(r => !r.IsHidden && r.Status == RowStatus.SameAsEnglish);
        var missing = _allRows.Count(r => !r.IsHidden && r.Status == RowStatus.Missing);
        var total = _allRows.Count(r => !r.IsHidden);
        var pct = total == 0 ? 0 : translated * 100 / total;

        TxtProgress.Text = $"Çevrilmiş: {translated}/{total} (%{pct})   ·   Muhtemelen çevrilmemiş: {same}   ·   Eksik: {missing}";
        ProgressFill.Width = 340.0 * pct / 100.0;
    }

    // Filtre "chip"leri bir radio-button grubu gibi davranır: tıklanan işaretli kalır, diğerleri kapanır.
    private void FilterChip_Click(object sender, RoutedEventArgs e)
    {
        foreach (var chip in new[] { ChipAll, ChipMissing, ChipSame, ChipTranslated })
            chip.IsChecked = ReferenceEquals(chip, sender);
        ApplyFilter();
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        if (_view is null) return;

        RowStatus? statusFilter = true switch
        {
            _ when ChipMissing.IsChecked == true => RowStatus.Missing,
            _ when ChipSame.IsChecked == true => RowStatus.SameAsEnglish,
            _ when ChipTranslated.IsChecked == true => RowStatus.Translated,
            _ => null,
        };
        var search = TxtSearch.Text?.Trim() ?? string.Empty;

        _view.Filter = obj =>
        {
            if (obj is not TranslationRow row) return false;

            // Dosya adı/asset referansı gibi çeviri GEREKTİRMEYEN satırlar (ör. "...file")
            // hiçbir filtrede/aramada gösterilmez — personele sürekli "çevrilmemiş" gibi
            // görünüp gürültü yaratıyorlardı, oysa hep İngilizce'yle aynı kalmaları gerekiyor.
            if (row.IsHidden) return false;

            if (statusFilter is not null && row.Status != statusFilter) return false;

            if (search.Length == 0) return true;
            return row.KeyPath.Contains(search, StringComparison.OrdinalIgnoreCase)
                || row.EnglishValue.Contains(search, StringComparison.OrdinalIgnoreCase)
                || row.TargetValue.Contains(search, StringComparison.OrdinalIgnoreCase);
        };
        // Filter delegate'i her değiştiğinde ICollectionView otomatik yeniden süzmüyor —
        // elle Refresh çağırmak gerekiyor, aksi halde liste eski haliyle kalır.
        _view.Refresh();
    }

    private void BtnAbout_Click(object sender, RoutedEventArgs e)
    {
        new AboutWindow { Owner = this }.ShowDialog();
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_englishRoot is null) return;

        // Çevrimiçi modda henüz yerel bir dosya yolu yok — kullanıcıya nereye kaydedeceğini sor.
        if (_targetPath is null)
        {
            var defaultName = _onlineLanguage is not null ? $"{_onlineLanguage}.json" : "ceviri.json";
            var saveDlg = new SaveFileDialog
            {
                Title = "Yerel kopyayı nereye kaydetmek istersin?",
                Filter = "JSON dosyaları (*.json)|*.json",
                FileName = defaultName,
            };
            if (saveDlg.ShowDialog(this) != true) return;
            _targetPath = saveDlg.FileName;
        }

        try
        {
            var backupPath = _targetPath + ".bak";
            if (File.Exists(_targetPath) && !File.Exists(backupPath))
                File.Copy(_targetPath, backupPath);

            var json = I18nJsonService.BuildOutputJson(_englishRoot, _targetRoot, _allRows);
            File.WriteAllText(_targetPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var translated = _allRows.Count(r => r.Status == RowStatus.Translated);
            var backupFileName = File.Exists(backupPath) ? Path.GetFileName(backupPath) : null;
            new SaveResultWindow(_targetPath, translated, _allRows.Count, backupFileName) { Owner = this }.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Kaydedilemedi:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
