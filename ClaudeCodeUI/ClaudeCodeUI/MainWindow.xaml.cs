using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ClaudeCodeUI.Models;
using ClaudeCodeUI.Services;
using ClaudeCodeUI.ViewModels;

namespace ClaudeCodeUI;

public partial class MainWindow : Window
{
    private readonly AppSettings     _settings;
    private readonly SettingsService _settingsService;
    private readonly SessionsService _sessionsService;
    private readonly MainViewModel   _vm;

    private static readonly (string Id, string Label)[] Models =
    [
        ("",                          "기본값"),
        ("claude-opus-4-5",           "Opus 4.5"),
        ("claude-sonnet-4-5",         "Sonnet 4.5"),
        ("claude-haiku-4-5-20251001", "Haiku 4.5"),
    ];
    private ClaudeProcessService?    _claude;
    private ChatMessage?             _streamingMessage;

    public MainWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings        = settings;
        _settingsService = new SettingsService();
        _sessionsService = new SessionsService();
        _vm              = new MainViewModel();
        DataContext      = _vm;

        if (_settings.WindowLeft > 0) Left   = _settings.WindowLeft;
        if (_settings.WindowTop  > 0) Top    = _settings.WindowTop;
        Width  = _settings.WindowWidth;
        Height = _settings.WindowHeight;

        ClaudePathLabel.Text    = $"claude: {_settings.ClaudePath}";
        SessionList.ItemsSource = _vm.Sessions;

        if (!string.IsNullOrEmpty(_settings.DefaultWorkingDirectory))
            SetWorkingDirectory(_settings.DefaultWorkingDirectory);

        LoadSessions();

        // 저장된 모델 복원
        Loaded += (_, _) =>
        {
            var idx = Array.FindIndex(Models, m => m.Id == _settings.SelectedModel);
            ModelCombo.SelectedIndex = idx >= 0 ? idx : 0;
        };

        _thinkingFlushTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(150)
        };
        _thinkingFlushTimer.Tick += (_, _) =>
        {
            if (_pendingThinking != null && _streamingMessage != null)
            {
                _streamingMessage.ThinkingContent = _pendingThinking;
                _pendingThinking = null;
            }
        };

        _elapsedTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _elapsedTimer.Tick += (_, _) =>
        {
            if (_streamingMessage == null) return;
            var elapsed = DateTime.Now - _streamingStartTime;
            _streamingMessage.ThinkingElapsed =
                elapsed.TotalMinutes >= 1
                    ? $"{(int)elapsed.TotalMinutes}분 {elapsed.Seconds:D2}초"
                    : $"{(int)elapsed.TotalSeconds}초";
        };

        Closing += MainWindow_Closing;
        Loaded  += (_, _) => DebugLog($"[APP] 시작됨 — claude: {_settings.ClaudePath}");
    }

    // ══════════════════════════════════════════
    // Claude 서비스 초기화 (세션 단위)
    // ══════════════════════════════════════════

    private void InitClaudeService()
    {
        _claude?.Dispose();
        _claude = new ClaudeProcessService(_settings.ClaudePath, _vm.WorkingDirectory)
        {
            Model = _settings.SelectedModel
        };

        _claude.OnRawOutput += line =>
            Dispatcher.InvokeAsync(() => DebugLog(line));

        _claude.OnSessionInit += init =>
            Dispatcher.InvokeAsync(() =>
            {
                DebugLog($"[INIT] session_id={init.SessionId}");
                if (_vm.ActiveSession != null)
                    _vm.ActiveSession.ClaudeSessionId = init.SessionId;
                AddSystemMessage(Services.LocalizationService.Get("Str_SessionStarted"));
            });

        _claude.OnAssistantChunk += ev =>
            Dispatcher.InvokeAsync(() => UpdateStreamingMessage(ev.Text, ev.Thinking));

        _claude.OnToolUse += tool =>
            Dispatcher.InvokeAsync(() => AddModifiedFile(tool));

        _claude.OnResult += result =>
            Dispatcher.InvokeAsync(() =>
            {
                DebugLog($"[RESULT] is_error={result.IsError}");
                FinalizeStreamingMessage();
                SetInputEnabled(true);
                SetStatus(Services.LocalizationService.Get("Str_Ready"), "#3FB950");
                if (result.IsError)
                    AddSystemMessage($"[오류] {result.Result}");
                _sessionsService.Save(_vm.Sessions);
            });

        _claude.OnError += err =>
            Dispatcher.InvokeAsync(() =>
            {
                DebugLog($"[ERROR] {err}");
                FinalizeStreamingMessage();
                AddSystemMessage($"[오류] {err}");
                SetInputEnabled(true);
                SetStatus("오류", "#FF4444");
            });
    }

    // ══════════════════════════════════════════
    // 세션 저장/불러오기
    // ══════════════════════════════════════════

    private void LoadSessions()
    {
        var sessions = _sessionsService.Load();
        foreach (var s in sessions)
            _vm.Sessions.Add(s);
        DebugLog($"[SESSION] {sessions.Count}개 대화 불러옴");
    }

    // ══════════════════════════════════════════
    // 세션 관리
    // ══════════════════════════════════════════

    private void NewSession_Click(object sender, RoutedEventArgs e)
    {
        var session = _vm.NewSession();
        _vm.ModifiedFiles.Clear();
        InitClaudeService();           // 새 세션 = 새 ClaudeProcessService (세션 ID 초기화)
        RefreshSessionUI(session);
    }

    private void SessionItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ChatSession session)
        {
            _vm.ModifiedFiles.Clear();
            _vm.ActiveSession = session;

            // 세션별 작업 폴더 복원
            var dir = string.IsNullOrEmpty(session.WorkingDirectory)
                      ? _settings.DefaultWorkingDirectory
                      : session.WorkingDirectory;
            if (!string.IsNullOrEmpty(dir))
                SetWorkingDirectory(dir);

            // 세션별 Claude 세션 ID 복원 (--resume 용)
            InitClaudeService();
            if (!string.IsNullOrEmpty(session.ClaudeSessionId))
                _claude!.SetSessionId(session.ClaudeSessionId);

            RefreshSessionUI(session);
        }
    }

    private void RefreshSessionUI(ChatSession session)
    {
        MessageList.ItemsSource = session.Messages;
        EmptyState.Visibility   = Visibility.Collapsed;
        ChatArea.Visibility     = Visibility.Visible;
        SetInputEnabled(true);
        InputBox.Focus();
        ScrollToBottom();
    }

    // ══════════════════════════════════════════
    // 메시지 전송
    // ══════════════════════════════════════════

    private void InputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            TrySendMessage();
        }
    }

    private void InputBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SendButton.IsEnabled = !string.IsNullOrWhiteSpace(InputBox.Text)
                               && _vm.ActiveSession != null
                               && !_vm.IsBusy;
    }

    private void SendButton_Click(object sender, RoutedEventArgs e) => TrySendMessage();

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        _claude?.Stop();
        _thinkingFlushTimer.Stop();
        FinalizeStreamingMessage();
        SetInputEnabled(true);
        SetStatus(Services.LocalizationService.Get("Str_Stopped"), "#8B949E");
        DebugLog("[STOP] 사용자가 응답을 중단했습니다.");
    }

    private async void TrySendMessage()
    {
        var text = InputBox.Text.Trim();
        if (string.IsNullOrEmpty(text) || _vm.ActiveSession == null || _vm.IsBusy) return;

        if (_claude == null) InitClaudeService();

        // 세션 제목 자동 설정 (첫 메시지)
        if (_vm.ActiveSession.Messages.Count == 0)
            _vm.ActiveSession.Title = text.Length > 28 ? text[..28] + "…" : text;

        InputBox.Text = "";
        await SendMessageCore(text);
    }

    private async Task SendMessageCore(string text)
    {
        if (_vm.ActiveSession == null) return;

        try
        {
            if (_claude == null) InitClaudeService();

            _vm.ActiveSession.Messages.Add(new ChatMessage
            {
                Role      = "user",
                Content   = text,
                Timestamp = DateTime.Now
            });

            SetInputEnabled(false);
            _vm.ActiveSession.Status = SessionStatus.Running;
            SetStatus(Services.LocalizationService.Get("Str_Responding"), "#F0A500");

            _streamingStartTime = DateTime.Now;
            _streamingMessage = new ChatMessage
            {
                Role        = "assistant",
                Content     = "",
                IsStreaming = true,
                Timestamp   = DateTime.Now
            };
            _vm.ActiveSession.Messages.Add(_streamingMessage);
            _elapsedTimer.Start();
            ScrollToBottom();

            DebugLog($"[SEND] {text.Replace("\n", "↵")}");
            await _claude!.SendMessageAsync(text);
        }
        catch (Exception ex)
        {
            DebugLog($"[SendMessageCore 예외] {ex}");
            FinalizeStreamingMessage();
            AddSystemMessage($"[오류] {ex.Message}");
            SetInputEnabled(true);
            SetStatus("오류", "#FF4444");
        }
    }

    // ══════════════════════════════════════════
    // 응답 처리
    // ══════════════════════════════════════════

    private void UpdateStreamingMessage(string text, string thinking)
    {
        if (_streamingMessage == null || _vm.ActiveSession == null) return;

        if (!string.IsNullOrEmpty(text))
            _streamingMessage.Content = text;

        // Thinking은 타이머로 쓰로틀 (150ms마다 한 번만 UI 업데이트)
        if (!string.IsNullOrEmpty(thinking))
        {
            _pendingThinking = thinking;
            if (!_thinkingFlushTimer.IsEnabled)
                _thinkingFlushTimer.Start();
        }

        _vm.ActiveSession.Status = SessionStatus.Running;
        ScrollToBottom();
    }

    private void FinalizeStreamingMessage()
    {
        _thinkingFlushTimer.Stop();
        _elapsedTimer.Stop();

        if (_streamingMessage != null)
        {
            // 마지막으로 pending된 thinking 즉시 반영
            if (_pendingThinking != null)
            {
                _streamingMessage.ThinkingContent = _pendingThinking;
                _pendingThinking = null;
            }
            _streamingMessage.IsStreaming = false;
            _streamingMessage = null;
        }
        if (_vm.ActiveSession != null)
            _vm.ActiveSession.Status = SessionStatus.Done;
    }

    // ══════════════════════════════════════════
    // 시스템 메시지 / 상태
    // ══════════════════════════════════════════

    private void AddSystemMessage(string text)
    {
        _vm.ActiveSession?.Messages.Add(new ChatMessage
        {
            Role      = "system",
            Content   = text,
            Timestamp = DateTime.Now
        });
        ScrollToBottom();
    }

    private void SetInputEnabled(bool enabled)
    {
        _vm.IsBusy           = !enabled;
        InputBox.IsEnabled   = enabled;
        SendButton.IsEnabled = enabled && !string.IsNullOrWhiteSpace(InputBox.Text);
    }

    // ══════════════════════════════════════════
    // 폴더 선택
    // ══════════════════════════════════════════

    private void FolderButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title            = "작업 폴더 선택",
            InitialDirectory = string.IsNullOrEmpty(_vm.WorkingDirectory)
                               ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                               : _vm.WorkingDirectory
        };
        if (dialog.ShowDialog() == true)
            SetWorkingDirectory(dialog.FolderName);
    }

    private void SetWorkingDirectory(string path)
    {
        _vm.WorkingDirectory             = path;
        _settings.DefaultWorkingDirectory = path;   // 앱 재시작 시 복원용
        WorkingDirLabel.Text             = ShortenPath(path);
        DebugLog($"[DIR] {path}");

        // 현재 세션에 폴더 저장
        if (_vm.ActiveSession != null)
            _vm.ActiveSession.WorkingDirectory = path;

        // 이미 생성된 서비스에도 즉시 반영
        if (_claude != null)
            _claude.WorkingDirectory = path;
    }

    private static string ShortenPath(string path)
    {
        if (path.Length <= 40) return path;
        var parts = path.Split(System.IO.Path.DirectorySeparatorChar);
        return parts.Length > 2 ? $"…/{parts[^2]}/{parts[^1]}" : path[^40..];
    }

    // ══════════════════════════════════════════
    // 설정
    // ══════════════════════════════════════════

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new Views.SettingsWindow(_settings) { Owner = this };
        win.ShowDialog();
        if (!win.Saved) return;

        _settingsService.Save(_settings);

        // 언어 즉시 적용
        Services.LocalizationService.Apply(_settings.Language);

        // Claude 서비스에 즉시 반영
        if (_claude != null)
            _claude.WorkingDirectory = _vm.WorkingDirectory;

        ClaudePathLabel.Text = $"claude: {_settings.ClaudePath}";
        DebugLog($"[SETTINGS] 저장됨 — model={_settings.SelectedModel}, lang={_settings.Language}, fontSize={_settings.FontSize}");
    }

    private void ModelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_settings == null || sender is not ComboBox combo) return;
        var idx = combo.SelectedIndex;
        if (idx < 0 || idx >= Models.Length) return;

        _settings.SelectedModel = Models[idx].Id;
        if (_claude != null)
            _claude.Model = _settings.SelectedModel;

        DebugLog($"[MODEL] {(string.IsNullOrEmpty(_settings.SelectedModel) ? "기본값" : _settings.SelectedModel)}");
    }

    // ══════════════════════════════════════════
    // 유틸리티
    // ══════════════════════════════════════════

    // ══════════════════════════════════════════
    // 디버그 콘솔
    // ══════════════════════════════════════════

    private readonly System.Text.StringBuilder _debugBuffer = new();
    private const int MaxDebugLines = 500;
    private int _debugLineCount = 0;
    private bool _debugRenderPending = false;
    private bool _scrollPending = false;
    private string? _pendingThinking = null;
    private readonly System.Windows.Threading.DispatcherTimer _thinkingFlushTimer;
    private readonly System.Windows.Threading.DispatcherTimer _elapsedTimer;
    private DateTime _streamingStartTime;

    private void DebugLog(string message)
    {
        if (string.IsNullOrEmpty(message)) return;

        var ts   = DateTime.Now.ToString("HH:mm:ss.fff");
        var line = $"[{ts}] {message}";

        _debugBuffer.AppendLine(line);
        _debugLineCount++;

        // 최대 라인 초과 시 앞부분 제거
        if (_debugLineCount > MaxDebugLines)
        {
            var text = _debugBuffer.ToString();
            var idx  = text.IndexOf('\n', text.Length / 3);
            _debugBuffer.Clear();
            if (idx >= 0) _debugBuffer.Append(text[(idx + 1)..]);
            _debugLineCount = MaxDebugLines / 2;
        }

        // UI 렌더링은 한 번에 하나만 예약 (매 줄마다 업데이트 방지)
        if (!_debugRenderPending)
        {
            _debugRenderPending = true;
            Dispatcher.InvokeAsync(() =>
            {
                DebugText.Text = _debugBuffer.ToString();
                DebugScroller.ScrollToEnd();
                _debugRenderPending = false;
            }, System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    private void ClearDebug_Click(object sender, RoutedEventArgs e)
    {
        _debugBuffer.Clear();
        _debugLineCount    = 0;
        _debugRenderPending = false;
        DebugText.Text     = "";
    }

    // ══════════════════════════════════════════
    // 메시지 수정
    // ══════════════════════════════════════════

    private void CopyMessage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ChatMessage msg)
            Clipboard.SetText(msg.Content);
    }

    private void EditMessage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ChatMessage msg && msg.IsUser)
        {
            msg.EditContent = msg.Content;
            msg.IsEditing   = true;
        }
    }

    private void CancelEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ChatMessage msg)
            msg.IsEditing = false;
    }

    private void EditBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            if (sender is FrameworkElement fe && fe.DataContext is ChatMessage msg)
                _ = ExecuteEdit(msg);
        }
        else if (e.Key == Key.Escape)
        {
            if (sender is FrameworkElement fe && fe.DataContext is ChatMessage msg)
                msg.IsEditing = false;
        }
    }

    private void ConfirmEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ChatMessage msg)
            _ = ExecuteEdit(msg);
    }

    private async Task ExecuteEdit(ChatMessage msg)
    {
        if (_vm.ActiveSession == null || _vm.IsBusy) return;

        var newText = msg.EditContent.Trim();
        if (string.IsNullOrEmpty(newText)) return;

        msg.IsEditing = false;

        var messages = _vm.ActiveSession.Messages;
        var idx = messages.IndexOf(msg);
        if (idx < 0) return;

        // 해당 메시지 포함 이후 모두 삭제
        while (messages.Count > idx)
            messages.RemoveAt(idx);

        // Claude 세션 ID 초기화 → 새 세션으로 재시작 (이전 컨텍스트 포함 불가)
        _vm.ActiveSession.ClaudeSessionId = null;
        InitClaudeService();

        await SendMessageCore(newText);
    }

    private void AddModifiedFile(ToolUseEvent tool)
    {
        var fullPath  = tool.FilePath.Replace('\\', '/');
        var fileName  = System.IO.Path.GetFileNameWithoutExtension(fullPath);
        var extension = System.IO.Path.GetExtension(fullPath);  // ".cs" 등

        // 동일 경로 중복 제거 — 가장 최근 Operation으로 갱신
        var existing = _vm.ModifiedFiles.FirstOrDefault(f => f.FullPath == fullPath);
        if (existing != null)
            _vm.ModifiedFiles.Remove(existing);

        _vm.ModifiedFiles.Insert(0, new Models.ModifiedFile
        {
            FullPath  = fullPath,
            FileName  = fileName,
            Extension = string.IsNullOrEmpty(extension) ? "(no ext)" : extension,
            Operation = tool.ToolName,
        });
    }

    private void ThinkingHeader_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is ChatMessage msg)
            msg.IsThinkingExpanded = !msg.IsThinkingExpanded;
    }

    // ══════════════════════════════════════════
    // 세션 메뉴 (이름 변경 / 삭제)
    // ══════════════════════════════════════════

    private void SessionMenuButton_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;   // MouseLeftButtonDown 버블링 차단 → SessionItem_Click 방지
    }

    private void RenameBox_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;   // 이름변경 중 클릭이 세션 전환으로 이어지지 않도록 차단
    }

    private void SessionMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.ContextMenu != null)
        {
            btn.ContextMenu.PlacementTarget = btn;
            btn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            btn.ContextMenu.IsOpen = true;
        }
    }

    private void RenameSession_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is ChatSession session)
        {
            session.RenameText  = session.Title;
            session.IsRenaming  = true;
            // 렌더링 후 포커스
            Dispatcher.InvokeAsync(() =>
            {
                var item = SessionList.ItemContainerGenerator.ContainerFromItem(session);
                if (item == null) return;
                var box = FindVisualChild<TextBox>(item, "RenameBox");
                if (box != null) { box.Focus(); box.SelectAll(); }
            }, System.Windows.Threading.DispatcherPriority.Render);
        }
    }

    private void DeleteSession_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is ChatSession session)
        {
            var dlg = new Views.ConfirmDialog(
                Services.LocalizationService.Get("Str_DeleteChatTitle"),
                string.Format(Services.LocalizationService.Get("Str_DeleteChatMsg"), session.Title),
                Services.LocalizationService.Get("Str_Delete"))
                { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;

            var wasActive = session.IsActive;
            _vm.Sessions.Remove(session);
            _sessionsService.Save(_vm.Sessions);

            if (wasActive)
            {
                if (_vm.Sessions.Count > 0)
                {
                    var next = _vm.Sessions[^1];
                    _vm.ActiveSession = next;
                    RefreshSessionUI(next);
                    InitClaudeService();
                    if (!string.IsNullOrEmpty(next.ClaudeSessionId))
                        _claude!.SetSessionId(next.ClaudeSessionId);
                }
                else
                {
                    _vm.ActiveSession = null;
                    MessageList.ItemsSource = null;
                    ChatArea.Visibility   = Visibility.Collapsed;
                    EmptyState.Visibility = Visibility.Visible;
                }
            }
        }
    }

    private void RenameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is TextBox box && box.DataContext is ChatSession session)
        {
            if (e.Key == Key.Enter)  { e.Handled = true; ConfirmRename(session); }
            else if (e.Key == Key.Escape) { session.IsRenaming = false; }
        }
    }

    private void RenameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box && box.DataContext is ChatSession session && session.IsRenaming)
            ConfirmRename(session);
    }

    private void ConfirmRename(ChatSession session)
    {
        var name = session.RenameText.Trim();
        if (!string.IsNullOrEmpty(name))
            session.Title = name;
        session.IsRenaming = false;
        _sessionsService.Save(_vm.Sessions);
    }

    private static T? FindVisualChild<T>(DependencyObject parent, string? name = null) where T : FrameworkElement
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T fe && (name == null || fe.Name == name)) return fe;
            var result = FindVisualChild<T>(child, name);
            if (result != null) return result;
        }
        return null;
    }

    private void ScrollToBottom()
    {
        if (_scrollPending) return;
        _scrollPending = true;
        Dispatcher.InvokeAsync(() =>
        {
            MessageScroller.ScrollToEnd();
            _scrollPending = false;
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private void SetStatus(string message, string hexColor = "#8B949E")
    {
        StatusText.Text = message;
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hexColor);
            StatusDot.Fill = new SolidColorBrush(color);
        }
        catch { }
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _claude?.Dispose();
        _settings.WindowLeft   = Left;
        _settings.WindowTop    = Top;
        _settings.WindowWidth  = Width;
        _settings.WindowHeight = Height;
        _settingsService.Save(_settings);
        _sessionsService.Save(_vm.Sessions);
    }
}
