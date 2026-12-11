using System.Windows;

namespace Practice;

/// <summary>Точка входа WPF-приложения.</summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        MainWindow = new StoreWindow();
        MainWindow.Show();
    }
}
