using System.Diagnostics;
using System.Windows;

namespace I18nTranslator;

public partial class SaveResultWindow : Window
{
    private readonly string _filePath;

    public SaveResultWindow(string filePath, int translatedCount, int totalCount, string? backupFileName)
    {
        InitializeComponent();
        _filePath = filePath;

        TxtFilePath.Text = filePath;
        TxtSummary.Text = $"Çevrilmiş: {translatedCount}/{totalCount}";
        TxtBackupInfo.Text = backupFileName is not null
            ? $"Orijinal dosyanın yedeği aynı klasörde: {backupFileName}"
            : string.Empty;
    }

    private void BtnOk_Click(object sender, RoutedEventArgs e) => Close();

    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // "/select," dosyayı Gezgin'de acip o dosyayi secili getirir - personel dogrudan
            // sag tik > gonder / e-postaya ekle yapabilsin diye.
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_filePath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Klasör açılamadı:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
