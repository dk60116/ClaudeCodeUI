using System.IO;
using System.Text.Json;
using ClaudeCodeUI.Models;

namespace ClaudeCodeUI.Services;

public class SessionsService
{
    private static readonly string SavePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ClaudeCodeUI", "sessions.json");

    private static readonly JsonSerializerOptions _opts = new() { WriteIndented = true };

    // ── 직렬화용 내부 클래스 (setter 방식 — System.Text.Json 호환) ──

    private class SessionDto
    {
        public string   Id               { get; set; } = "";
        public string?  ClaudeSessionId  { get; set; }
        public string   Title            { get; set; } = "새 대화";
        public DateTime CreatedAt        { get; set; }
        public string   WorkingDirectory { get; set; } = "";
        public List<MessageDto> Messages { get; set; } = new();
    }

    private class MessageDto
    {
        public string   Role      { get; set; } = "";
        public string   Content   { get; set; } = "";
        public string   Thinking  { get; set; } = "";
        public DateTime Timestamp { get; set; }
    }

    // ── 저장 ──────────────────────────────────

    public void Save(IEnumerable<ChatSession> sessions)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath)!);

            var dtos = sessions.Select(s => new SessionDto
            {
                Id               = s.Id,
                ClaudeSessionId  = s.ClaudeSessionId,
                Title            = s.Title,
                CreatedAt        = s.CreatedAt,
                WorkingDirectory = s.WorkingDirectory,
                Messages         = s.Messages
                    .Where(m => !m.IsStreaming)
                    .Select(m => new MessageDto
                    {
                        Role      = m.Role,
                        Content   = m.Content,
                        Thinking  = m.ThinkingContent,
                        Timestamp = m.Timestamp
                    }).ToList()
            }).ToList();

            File.WriteAllText(SavePath, JsonSerializer.Serialize(dtos, _opts));
        }
        catch { }
    }

    // ── 불러오기 ──────────────────────────────

    public List<ChatSession> Load()
    {
        try
        {
            if (!File.Exists(SavePath)) return new();

            var dtos = JsonSerializer.Deserialize<List<SessionDto>>(
                File.ReadAllText(SavePath), _opts);
            if (dtos == null) return new();

            return dtos.Select(d =>
            {
                var session = new ChatSession
                {
                    Id               = d.Id,
                    ClaudeSessionId  = d.ClaudeSessionId,
                    Title            = d.Title,
                    CreatedAt        = d.CreatedAt,
                    WorkingDirectory = d.WorkingDirectory
                };
                foreach (var m in d.Messages)
                    session.Messages.Add(new ChatMessage
                    {
                        Role            = m.Role,
                        Content         = m.Content,
                        ThinkingContent = m.Thinking,
                        Timestamp       = m.Timestamp
                    });
                return session;
            }).ToList();
        }
        catch
        {
            return new();
        }
    }
}
