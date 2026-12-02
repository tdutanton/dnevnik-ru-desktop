using System.Windows;
using System.Windows.Input;
using DnevnikDesktop.Core;
using DnevnikDesktop.ViewModels;

namespace DnevnikDesktop;

public partial class MainWindow : Window
{
    private MainViewModel ViewModel => (MainViewModel)DataContext;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += Window_Loaded;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.InitializeAsync();
        }
        catch (Exception exception)
        {
            ViewModel.ErrorMessage = exception is DnevnikException dnevnikException
                ? dnevnikException.Message
                : "Не удалось инициализировать приложение.";
        }

        if (ViewModel.IsLoginVisible && string.IsNullOrWhiteSpace(ViewModel.Login))
            LoginBox.Focus();
    }

    private async void Login_Click(object sender, RoutedEventArgs e) => await TryLoginAsync();

    private async Task TryLoginAsync(string? captchaText = null, string? captchaId = null)
    {
        if (ViewModel.IsBusy)
            return;

        if (string.IsNullOrWhiteSpace(LoginBox.Text))
        {
            ViewModel.ErrorMessage = "Введите логин.";
            LoginBox.Focus();
            return;
        }

        if (string.IsNullOrEmpty(PasswordBox.Password))
        {
            ViewModel.ErrorMessage = "Введите пароль.";
            PasswordBox.Focus();
            return;
        }

        try
        {
            await ViewModel.LoginAsync(PasswordBox.Password, captchaText, captchaId);
            if (ViewModel.IsAuthenticated)
                PasswordBox.Clear();
        }
        catch (CaptchaRequiredException exception)
        {
            var dialog = new CaptchaWindow(exception.Message, exception.ImageBytes) { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                await TryLoginAsync(dialog.CaptchaText, exception.CaptchaId);
            }
            else
            {
                ViewModel.ErrorMessage = exception.Message;
            }
        }
    }

    private async void PasswordBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        e.Handled = true;
        await TryLoginAsync();
    }

    private void BrowserLogin_Click(object sender, RoutedEventArgs e) => ViewModel.OpenBrowserAuth();

    private void ToggleTokenPanel_Click(object sender, RoutedEventArgs e) =>
        ViewModel.IsTokenPanelVisible = !ViewModel.IsTokenPanelVisible;

    private async void ImportToken_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.ImportTokenAsync(TokenBox.Text);
        if (ViewModel.IsAuthenticated)
            TokenBox.Clear();
    }

    private async void Child_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!ViewModel.IsAuthenticated || ViewModel.IsBusy || e.AddedItems.Count == 0)
            return;

        await ViewModel.SelectChildAsync(e.AddedItems[0] as ChildOption);
    }

    private async void Group_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!ViewModel.IsAuthenticated || ViewModel.IsBusy || e.AddedItems.Count == 0)
            return;

        await ViewModel.SelectGroupAsync(e.AddedItems[0] as GroupOption);
    }

    private async void Period_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!ViewModel.IsAuthenticated || ViewModel.IsBusy || e.AddedItems.Count == 0)
            return;

        await ViewModel.SelectPeriodAsync(e.AddedItems[0] as PeriodOption);
    }

    private async void Navigation_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!ViewModel.IsAuthenticated || ViewModel.IsBusy || e.AddedItems.Count == 0)
            return;

        await ViewModel.NavigateAsync(e.AddedItems[0] as NavItem);
    }

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e) => ViewModel.Dispose();
}
