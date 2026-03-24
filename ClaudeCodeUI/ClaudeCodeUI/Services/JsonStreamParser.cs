using System.Text.Json;

namespace ClaudeCodeUI.Services;

// 파싱된 이벤트 타입
public abstract record ClaudeEvent;
public record AssistantTextEvent(string Text, string Thinking, bool IsFinal) : ClaudeEvent;
public record ToolUseEvent(string ToolName, string FilePath)   : ClaudeEvent;
public record ResultEvent(bool IsError, string Result)         : ClaudeEvent;
public record SessionInitEvent(string SessionId)               : ClaudeEvent;
public record SystemEvent(string Subtype, string Raw)          : ClaudeEvent;
public record UnknownEvent(string Raw)                         : ClaudeEvent;

public static class JsonStreamParser
{
    public static IReadOnlyList<ClaudeEvent> Parse(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || !line.TrimStart().StartsWith("{"))
            return [new UnknownEvent(line)];

        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;

            if (!root.TryGetProperty("type", out var typeProp))
                return [new UnknownEvent(line)];

            return typeProp.GetString() switch
            {
                "assistant" => ParseAssistant(root),
                "result"    => [ParseResult(root)],
                "system"    => [ParseSystem(root, line)],
                _           => [new UnknownEvent(line)]
            };
        }
        catch
        {
            return [new UnknownEvent(line)];
        }
    }

    private static IReadOnlyList<ClaudeEvent> ParseAssistant(JsonElement root)
    {
        if (!root.TryGetProperty("message", out var msg))
            return [new UnknownEvent("")];

        var (text, thinking, toolUses) = ExtractContent(msg);
        var isFinal = msg.TryGetProperty("stop_reason", out var sr)
                      && sr.ValueKind != JsonValueKind.Null;

        var events = new List<ClaudeEvent>();
        if (!string.IsNullOrEmpty(text) || !string.IsNullOrEmpty(thinking) || isFinal)
            events.Add(new AssistantTextEvent(text, thinking, isFinal));
        events.AddRange(toolUses);
        return events;
    }

    private static (string Text, string Thinking, List<ToolUseEvent> ToolUses) ExtractContent(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content))
            return ("", "", []);

        var textSb     = new System.Text.StringBuilder();
        var thinkingSb = new System.Text.StringBuilder();
        var toolUses   = new List<ToolUseEvent>();

        foreach (var item in content.EnumerateArray())
        {
            if (!item.TryGetProperty("type", out var t)) continue;
            var type = t.GetString();

            if (type == "text" && item.TryGetProperty("text", out var textProp))
                textSb.Append(textProp.GetString());
            else if (type == "thinking" && item.TryGetProperty("thinking", out var thinkProp))
                thinkingSb.Append(thinkProp.GetString());
            else if (type == "tool_use")
                ExtractToolUse(item, toolUses);
        }

        return (textSb.ToString(), thinkingSb.ToString(), toolUses);
    }

    private static void ExtractToolUse(JsonElement item, List<ToolUseEvent> toolUses)
    {
        var toolName = item.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        if (!item.TryGetProperty("input", out var input)) return;

        // file_path 또는 path 키에서 파일 경로 추출
        string? filePath = null;
        if (input.TryGetProperty("file_path", out var fp)) filePath = fp.GetString();
        else if (input.TryGetProperty("path", out var p))  filePath = p.GetString();

        if (!string.IsNullOrEmpty(filePath))
            toolUses.Add(new ToolUseEvent(toolName, filePath));
    }

    private static ClaudeEvent ParseResult(JsonElement root)
    {
        var isError = root.TryGetProperty("is_error", out var ie) && ie.GetBoolean();
        var result  = root.TryGetProperty("result", out var r) ? r.GetString() ?? "" : "";
        return new ResultEvent(isError, result);
    }

    private static ClaudeEvent ParseSystem(JsonElement root, string raw)
    {
        var subtype   = root.TryGetProperty("subtype", out var st) ? st.GetString() ?? "" : "";
        var sessionId = root.TryGetProperty("session_id", out var sid) ? sid.GetString() ?? "" : "";

        if (subtype == "init" && !string.IsNullOrEmpty(sessionId))
            return new SessionInitEvent(sessionId);

        return new SystemEvent(subtype, raw);
    }
}
