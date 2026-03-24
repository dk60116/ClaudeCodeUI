using System.Collections.ObjectModel;
using System.ComponentModel;

namespace ClaudeCodeUI.Models;

public class ChatSession : INotifyPropertyChanged
{
    private string _title = "새 대화";
    private bool _isActive;
    private SessionStatus _status = SessionStatus.Idle;
    private string _workingDirectory = "";
    private bool _isRenaming;
    private string _renameText = "";

    public bool IsRenaming
    {
        get => _isRenaming;
        set { _isRenaming = value; OnPropertyChanged(nameof(IsRenaming)); OnPropertyChanged(nameof(IsNotRenaming)); }
    }

    public bool IsNotRenaming => !_isRenaming;

    public string RenameText
    {
        get => _renameText;
        set { _renameText = value; OnPropertyChanged(nameof(RenameText)); }
    }

    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string? ClaudeSessionId { get; set; }   // --resume 에 사용
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public ObservableCollection<ChatMessage> Messages { get; set; } = new();

    public string Title
    {
        get => _title;
        set { _title = value; OnPropertyChanged(nameof(Title)); }
    }

    public bool IsActive
    {
        get => _isActive;
        set { _isActive = value; OnPropertyChanged(nameof(IsActive)); }
    }

    public SessionStatus Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(StatusColor)); }
    }

    public string WorkingDirectory
    {
        get => _workingDirectory;
        set { _workingDirectory = value; OnPropertyChanged(nameof(WorkingDirectory)); }
    }

    public string StatusColor => Status switch
    {
        SessionStatus.Running  => "#F0A500",
        SessionStatus.Done     => "#3FB950",
        SessionStatus.Error    => "#FF4444",
        _                      => "#555555"
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public enum SessionStatus { Idle, Running, Done, Error }
