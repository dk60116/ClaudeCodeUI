using System.Collections.ObjectModel;
using System.ComponentModel;
using ClaudeCodeUI.Models;

namespace ClaudeCodeUI.ViewModels;

public class MainViewModel : INotifyPropertyChanged
{
    private ChatSession? _activeSession;
    private string _workingDirectory = "";
    private string _inputText = "";
    private bool _isBusy;
    private string _statusText = "준비";

    public ObservableCollection<ChatSession>  Sessions      { get; } = new();
    public ObservableCollection<ModifiedFile> ModifiedFiles { get; } = new();

    public ChatSession? ActiveSession
    {
        get => _activeSession;
        set
        {
            if (_activeSession != null) _activeSession.IsActive = false;
            _activeSession = value;
            if (_activeSession != null) _activeSession.IsActive = true;
            OnPropertyChanged(nameof(ActiveSession));
            OnPropertyChanged(nameof(ActiveMessages));
            OnPropertyChanged(nameof(IsSessionOpen));
        }
    }

    public ObservableCollection<ChatMessage>? ActiveMessages => ActiveSession?.Messages;

    public bool IsSessionOpen => ActiveSession != null;

    public string WorkingDirectory
    {
        get => _workingDirectory;
        set { _workingDirectory = value; OnPropertyChanged(nameof(WorkingDirectory)); OnPropertyChanged(nameof(WorkingDirectoryLabel)); }
    }

    public string WorkingDirectoryLabel =>
        string.IsNullOrEmpty(_workingDirectory) ? "폴더 선택 안 됨" : _workingDirectory;

    public string InputText
    {
        get => _inputText;
        set { _inputText = value; OnPropertyChanged(nameof(InputText)); }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set { _isBusy = value; OnPropertyChanged(nameof(IsBusy)); OnPropertyChanged(nameof(CanSend)); }
    }

    public bool CanSend => !IsBusy && !string.IsNullOrWhiteSpace(InputText) && IsSessionOpen;

    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
    }

    // 새 세션 생성
    public ChatSession NewSession()
    {
        var session = new ChatSession();
        Sessions.Insert(0, session);
        ActiveSession = session;
        return session;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
