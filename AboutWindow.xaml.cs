using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace I18nTranslator;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        var version = GetType().Assembly.GetName().Version;
        TxtVersion.Text = version is null ? "Sürüm bilinmiyor" : $"Sürüm {version.Major}.{version.Minor}.{version.Build}";
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
