using System.Windows;
using ClaudeCodeUI.Services;
using ClaudeCodeUI.Views;

namespace ClaudeCodeUI;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var settingsService = new SettingsService();
        var settings = settingsService.Load();

        LocalizationService.Apply(settings.Language);

        if (settings.IsAuthenticated)
        {
            var mainWindow = new MainWindow(settings);
            mainWindow.Show();
        }
        else
        {
            var loginWindow = new LoginWindow();
            loginWindow.Show();
        }
    }
}
