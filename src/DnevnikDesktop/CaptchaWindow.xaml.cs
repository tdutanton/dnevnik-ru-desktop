using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace DnevnikDesktop;

public partial class CaptchaWindow : Window
{
    public CaptchaWindow(string message, byte[]? imageBytes)
    {
        InitializeComponent();
        MessageText.Text = message;
        Loaded += (_, _) => CaptchaBox.Focus();

        if (imageBytes is not { Length: > 0 })
        {
            CaptchaImage.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            using var stream = new MemoryStream(imageBytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            CaptchaImage.Source = image;
        }
        catch (Exception)
        {
            CaptchaImage.Visibility = Visibility.Collapsed;
        }
    }

    public string CaptchaText { get; private set; } = "";

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(CaptchaBox.Text))
        {
            ErrorText.Visibility = Visibility.Visible;
            CaptchaBox.Focus();
            return;
        }

        CaptchaText = CaptchaBox.Text.Trim();
        DialogResult = true;
    }

    private void CaptchaBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        e.Handled = true;
        Ok_Click(sender, e);
    }
}
