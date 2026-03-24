using System.Windows;
using System.Windows.Media;
using ClaudeCodeUI.Models;
using ClaudeCodeUI.Services;

namespace ClaudeCodeUI.Views;

public partial class LoginWindow : Window
{
    private ClaudeAuthService? _authService;
    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;
    private bool _authSucceeded = false;

    public LoginWindow()
    {
        InitializeComponent();
        _settingsService = new SettingsService();
        _settings = _settingsService.Load();

        Loaded += LoginWindow_Loaded;
        Closing += LoginWindow_Closing;
    }

    private async void LoginWindow_Loaded(object sender, RoutedEventArgs e)
    {
        SetStatus("인증 상태 확인 중...", "#FFA500");
        LoginButton.IsEnabled = false;

        _authService = new ClaudeAuthService(_settings.ClaudePath);
        var status = await _authService.CheckAuthStatusAsync();

        switch (status)
        {
            case AuthStatus.Authenticated:
                SetStatus("이미 로그인되어 있습니다", "#00CC66");
                OnAuthSuccess();
                break;

            case AuthStatus.NotInstalled:
                SetStatus("claude를 찾을 수 없습니다. Claude Code를 설치하세요.", "#FF4444");
                GuideText.Text = "claude 실행 파일을 찾을 수 없습니다.\nhttps://claude.ai/download 에서 Claude Code를 설치하세요.";
                break;

            default:
                SetStatus("로그인이 필요합니다", "#FFA500");
                LoginButton.IsEnabled = true;
                break;
        }
    }

    private void LoginButton_Click(object sender, RoutedEventArgs e)
    {
        LoginButton.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;
        SetStatus("터미널 창에서 로그인 진행 중...", "#FFA500");

        _authService?.Dispose();
        _authService = new ClaudeAuthService(_settings.ClaudePath);

        _authService.OnAuthSuccess += () =>
            Dispatcher.InvokeAsync(() => OnAuthSuccess());

        _authService.OnError += err =>
            Dispatcher.InvokeAsync(() =>
            {
                ProgressPanel.Visibility = Visibility.Collapsed;
                SetStatus($"오류: {err}", "#FF4444");
                GuideText.Text = err;
                LoginButton.IsEnabled = true;
            });

        _authService.StartLoginProcess();
    }

    private void OnAuthSuccess()
    {
        if (_authSucceeded) return;
        _authSucceeded = true;

        ProgressPanel.Visibility = Visibility.Collapsed;
        SetStatus("로그인 성공!", "#00CC66");
        StatusDot.Fill = new SolidColorBrush(Color.FromRgb(0, 204, 102));
        LoginButton.IsEnabled = false;
        ContinueButton.Visibility = Visibility.Visible;

        Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(1000);
            OpenMainWindow();
        });
    }

    private void ContinueButton_Click(object sender, RoutedEventArgs e) => OpenMainWindow();

    private void OpenMainWindow()
    {
        _settings.IsAuthenticated = true;
        _settingsService.Save(_settings);
        var mainWindow = new MainWindow(_settings);
        mainWindow.Show();
        Close();
    }

    private void SetStatus(string message, string hexColor)
    {
        StatusText.Text = message;
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hexColor);
            StatusDot.Fill = new SolidColorBrush(color);
            StatusText.Foreground = new SolidColorBrush(color);
        }
        catch { }
    }

    private void LoginWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _authService?.Dispose();
    }
}
