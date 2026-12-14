using System.Windows;
using System.Windows.Input;

namespace I18nTranslator;

public partial class TextInputWindow : Window
{
    public string ResultText { get; private set; } = string.Empty;

    public TextInputWindow(string title, string label, string initialValue = "")
    {
        InitializeComponent();
        Title = title;
        TxtLabel.Text = label;
        TxtInput.Text = initialValue;
        Loaded += (_, _) => { TxtInput.Focus(); TxtInput.SelectAll(); };
    }

    /// <summary>Modal olarak gösterir; kullanıcı "Tamam" derse girilen metni, "Vazgeç" derse null döner.</summary>
    public static string? Prompt(Window owner, string title, string label, string initialValue = "")
    {
        var win = new TextInputWindow(title, label, initialValue) { Owner = owner };
        return win.ShowDialog() == true ? win.ResultText : null;
    }

    private void BtnOk_Click(object sender, RoutedEventArgs e)
    {
        ResultText = TxtInput.Text.Trim();
        DialogResult = true;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void TxtInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) BtnOk_Click(sender, e);
        else if (e.Key == Key.Escape) BtnCancel_Click(sender, e);
    }
}
