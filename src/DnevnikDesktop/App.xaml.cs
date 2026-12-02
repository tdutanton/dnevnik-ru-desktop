using System.Windows;
using System.Windows.Threading;
using DnevnikDesktop.ViewModels;

namespace DnevnikDesktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var viewModel = new MainViewModel();
        var window = new MainWindow
        {
            DataContext = viewModel
        };

        MainWindow = window;
        window.Show();
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Не показываем стек и не пишем токены/пароли в журнал.
        MessageBox.Show(
            "Произошла непредвиденная ошибка. Попробуйте повторить действие или перезапустить приложение.",
            "Дневник.ру Desktop",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        e.Handled = true;
    }
}
