using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace I18nTranslator;

public partial class SubmitResultWindow : Window
{
    private readonly string? _prUrl;

    public SubmitResultWindow(bool ok, string? prUrl, string? error, string project, string language)
    {
        InitializeComponent();
        _prUrl = prUrl;

        if (ok && prUrl is not null)
        {
            HeaderBorder.Background = (Brush)FindResource("TranslatedBgBrush");
            TxtIcon.Text = "✓";
            TxtIcon.Foreground = (Brush)FindResource("TranslatedBrush");
            TxtTitle.Text = "Gönderildi";
            TxtSubtitle.Text = $"{project}/{language}.json için bir Pull Request açıldı.";
            TxtDetail.Text = "Gönderdiğin çeviri incelenmek üzere public repoda bekliyor. Onaylanıp merge edildiğinde otomatik olarak ana projeye de taşınacak.";
            BtnOpenPr.Visibility = Visibility.Visible;
        }
        else
        {
            HeaderBorder.Background = (Brush)FindResource("MissingBgBrush");
            TxtIcon.Text = "✕";
            TxtIcon.Foreground = (Brush)FindResource("MissingBrush");
            TxtTitle.Text = "Gönderilemedi";
            TxtSubtitle.Text = $"{project}/{language}.json gönderilirken bir sorun oluştu.";
            TxtDetail.Text = error ?? "Bilinmeyen hata.";
            BtnOpenPr.Visibility = Visibility.Collapsed;
        }
    }

    private void BtnOk_Click(object sender, RoutedEventArgs e) => Close();

    private void BtnOpenPr_Click(object sender, RoutedEventArgs e)
    {
        if (_prUrl is null) return;
        try
        {
            Process.Start(new ProcessStartInfo(_prUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Tarayıcı açılamadı:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
