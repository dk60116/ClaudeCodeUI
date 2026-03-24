using System.Windows;
using System.Windows.Controls;
using ClaudeCodeUI.Models;

namespace ClaudeCodeUI.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    public bool Saved { get; private set; }

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        LoadValues();
        SelectNav("User");
    }

    // ── 값 로드 ──────────────────────────────

    private void LoadValues()
    {
        // User
        ClaudePathBox.Text = _settings.ClaudePath;
        WorkDirBox.Text    = _settings.DefaultWorkingDirectory;
        AuthStatusText.Text = Services.LocalizationService.Get(
            _settings.IsAuthenticated ? "Str_Authenticated" : "Str_NotAuthenticated");
        if (!_settings.IsAuthenticated) AuthStatusText.Foreground = System.Windows.Media.Brushes.Gray;

        // Language
        FontSizeSlider.Value = _settings.FontSize;
        FontSizeLabel.Text   = _settings.FontSize.ToString();

        SelectComboByTag(LanguageCombo,   _settings.Language);
        SelectComboByTag(FontFamilyCombo, _settings.FontFamily);
    }

    private static void SelectComboByTag(ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
            if (item.Tag?.ToString() == tag) { combo.SelectedItem = item; return; }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    // ── 네비게이션 ──────────────────────────

    private void SelectNav(string panel)
    {
        PanelUser.Visibility     = panel == "User"     ? Visibility.Visible : Visibility.Collapsed;
        PanelLanguage.Visibility = panel == "Language" ? Visibility.Visible : Visibility.Collapsed;

        SetNavActive(NavUser,     panel == "User");
        SetNavActive(NavLanguage, panel == "Language");
    }

    private static void SetNavActive(Button btn, bool active)
    {
        btn.Foreground = active
            ? System.Windows.Media.Brushes.White
            : new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#8B949E"));

        btn.Background = active
            ? new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1C2D3E"))
            : System.Windows.Media.Brushes.Transparent;
    }

    private void NavUser_Click(object sender, RoutedEventArgs e)     => SelectNav("User");
    private void NavLanguage_Click(object sender, RoutedEventArgs e) => SelectNav("Language");

    // ── 찾아보기 ─────────────────────────────

    private void BrowseClaudePath_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title  = "Claude 실행 파일 선택",
            Filter = "실행 파일 (*.exe)|*.exe|모든 파일 (*.*)|*.*"
        };
        if (dlg.ShowDialog() == true)
            ClaudePathBox.Text = dlg.FileName;
    }

    private void BrowseWorkDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "기본 작업 폴더 선택"
        };
        if (dlg.ShowDialog() == true)
            WorkDirBox.Text = dlg.FolderName;
    }

    // ── 슬라이더 ─────────────────────────────

    private void FontSizeSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (FontSizeLabel != null)
            FontSizeLabel.Text = ((int)e.NewValue).ToString();
    }

    // ── 로그아웃 ─────────────────────────────

    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ConfirmDialog(
            Services.LocalizationService.Get("Str_LogoutConfirmTitle"),
            Services.LocalizationService.Get("Str_LogoutConfirmMsg"),
            Services.LocalizationService.Get("Str_Logout"))
            { Owner = this };
        dlg.ShowDialog();
        if (!dlg.Confirmed) return;

        _settings.IsAuthenticated = false;
        AuthStatusText.Text       = Services.LocalizationService.Get("Str_NotAuthenticated");
        AuthStatusText.Foreground = System.Windows.Media.Brushes.Gray;
        LogoutButton.IsEnabled    = false;
    }

    // ── 저장 / 취소 ──────────────────────────

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        _settings.ClaudePath             = ClaudePathBox.Text.Trim();
        _settings.DefaultWorkingDirectory = WorkDirBox.Text.Trim();
        _settings.FontSize               = (int)FontSizeSlider.Value;

        if (LanguageCombo.SelectedItem is ComboBoxItem lang)
            _settings.Language = lang.Tag?.ToString() ?? "ko";

        if (FontFamilyCombo.SelectedItem is ComboBoxItem font)
            _settings.FontFamily = font.Tag?.ToString() ?? "Consolas";

        Saved = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
    private void Close_Click(object sender, RoutedEventArgs e)  => Close();

    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
    }

    private void TitleBar_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
            DragMove();
    }
}
