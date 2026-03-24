using System.ComponentModel;

namespace ClaudeCodeUI.Models;

public class ChatMessage : INotifyPropertyChanged
{
    private string _content = "";
    private string _thinkingContent = "";
    private string _editContent = "";
    private bool _isStreaming;
    private bool _isThinkingExpanded = true;
    private bool _isEditing;

    public string Role { get; set; } = "user";   // "user" | "assistant" | "system"
    public DateTime Timestamp { get; set; } = DateTime.Now;

    public string Content
    {
        get => _content;
        set { _content = value; OnPropertyChanged(nameof(Content)); }
    }

    public string ThinkingContent
    {
        get => _thinkingContent;
        set
        {
            _thinkingContent = value;
            OnPropertyChanged(nameof(ThinkingContent));
            OnPropertyChanged(nameof(HasThinking));
        }
    }

    public bool HasThinking => !string.IsNullOrEmpty(_thinkingContent);

    public bool IsStreaming
    {
        get => _isStreaming;
        set { _isStreaming = value; OnPropertyChanged(nameof(IsStreaming)); }
    }

    public bool IsThinkingExpanded
    {
        get => _isThinkingExpanded;
        set { _isThinkingExpanded = value; OnPropertyChanged(nameof(IsThinkingExpanded)); }
    }

    private string _thinkingElapsed = "";

    public string ThinkingElapsed
    {
        get => _thinkingElapsed;
        set { _thinkingElapsed = value; OnPropertyChanged(nameof(ThinkingElapsed)); }
    }

    public bool IsEditing
    {
        get => _isEditing;
        set { _isEditing = value; OnPropertyChanged(nameof(IsEditing)); OnPropertyChanged(nameof(IsNotEditing)); }
    }

    public bool IsNotEditing => !_isEditing;

    public string EditContent
    {
        get => _editContent;
        set { _editContent = value; OnPropertyChanged(nameof(EditContent)); }
    }

    public bool IsUser => Role == "user";
    public bool IsAssistant => Role == "assistant";
    public bool IsSystem => Role == "system";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
