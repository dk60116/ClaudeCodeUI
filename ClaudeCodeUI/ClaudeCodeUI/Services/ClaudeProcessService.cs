using System.Diagnostics;
using System.Text;

namespace ClaudeCodeUI.Services;

public class ClaudeProcessService : IDisposable
{
    private readonly string _claudePath;
    private Process?        _process;
    private string?         _sessionId;
    private bool            _resultReceived;

    /// <summary>전송 직전에 반영되므로 언제든 변경 가능</summary>
    public string WorkingDirectory { get; set; }

    public string? SessionId => _sessionId;

    /// <summary>저장된 세션을 복원할 때 외부에서 세션 ID 주입</summary>
    public void SetSessionId(string? id) => _sessionId = id;

    // ── 이벤트 ───────────────────────────────
    public event Action<AssistantTextEvent>? OnAssistantChunk;
    public event Action<ToolUseEvent>?     OnToolUse;
    public event Action<ResultEvent>?      OnResult;
    public event Action<SessionInitEvent>? OnSessionInit;
    public event Action<string>?           OnRawOutput;   // raw 출력 + 내부 상태 로그
    public event Action<string>?           OnError;

    public ClaudeProcessService(string claudePath, string workingDirectory = "")
    {
        _claudePath       = claudePath;
        WorkingDirectory  = workingDirectory;
    }

    // ── 메시지 전송 ──────────────────────────
    public async Task SendMessageAsync(string message)
    {
        Stop();
        _resultReceived = false;

        var args = BuildArguments();
        Log($"[PROC] 시작: {_claudePath} {args}");
        Log($"[PROC] 작업폴더: {(WorkingDirectory == "" ? "(기본 - 홈폴더)" : WorkingDirectory)}");

        try
        {
            _process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName               = _claudePath,
                    Arguments              = args,
                    WorkingDirectory       = string.IsNullOrEmpty(WorkingDirectory)
                                             ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                                             : WorkingDirectory,
                    RedirectStandardInput  = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError  = true,
                    UseShellExecute        = false,
                    CreateNoWindow         = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding  = Encoding.UTF8,
                },
                EnableRaisingEvents = true
            };

            _process.OutputDataReceived += OnStdout;
            _process.ErrorDataReceived  += OnStderr;

            _process.Start();
            Log("[PROC] 프로세스 시작됨");

            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();

            // stdin에 메시지 쓰고 EOF
            await _process.StandardInput.WriteLineAsync(message);
            _process.StandardInput.Close();
            Log("[PROC] 메시지 전송 + stdin 닫음");

            await _process.WaitForExitAsync();

            var exitCode = _process.ExitCode;
            Log($"[PROC] 종료 exit_code={exitCode}");

            // 프로세스가 종료됐는데 OnResult가 안 왔다면 직접 발생
            if (!_resultReceived)
            {
                if (exitCode == 0)
                {
                    Log("[PROC] result 없이 정상 종료 → 강제 완료 처리");
                    OnResult?.Invoke(new ResultEvent(false, ""));
                }
                else
                {
                    var msg = $"프로세스가 exit_code={exitCode}로 종료됨";
                    Log($"[PROC] {msg}");
                    OnError?.Invoke(msg);
                    // 오류가 나도 UI를 반드시 해제
                    OnResult?.Invoke(new ResultEvent(true, msg));
                }
            }
        }
        catch (Exception ex)
        {
            Log($"[PROC] 예외: {ex.GetType().Name}: {ex.Message}");
            OnError?.Invoke($"실행 실패: {ex.Message}");
            OnResult?.Invoke(new ResultEvent(true, ex.Message));
        }
    }

    public string Model { get; set; } = "";

    private string BuildArguments()
    {
        var sb = new StringBuilder("--dangerously-skip-permissions --output-format stream-json --verbose");
        if (!string.IsNullOrEmpty(Model))
            sb.Append($" --model {Model}");
        if (!string.IsNullOrEmpty(_sessionId))
            sb.Append($" --resume {_sessionId}");
        return sb.ToString();
    }

    // ── stdout 처리 ──────────────────────────
    private void OnStdout(object sender, DataReceivedEventArgs e)
    {
        if (e.Data == null) return;

        Log(e.Data);   // raw 출력 전달

        foreach (var parsed in JsonStreamParser.Parse(e.Data))
        {
            switch (parsed)
            {
                case SessionInitEvent init:
                    _sessionId = init.SessionId;
                    OnSessionInit?.Invoke(init);
                    break;

                case AssistantTextEvent chunk when !string.IsNullOrEmpty(chunk.Text) || !string.IsNullOrEmpty(chunk.Thinking):
                    OnAssistantChunk?.Invoke(chunk);
                    break;

                case ToolUseEvent tool:
                    OnToolUse?.Invoke(tool);
                    break;

                case ResultEvent res:
                    _resultReceived = true;
                    OnResult?.Invoke(res);
                    break;
            }
        }
    }

    // ── stderr 처리 ──────────────────────────
    private void OnStderr(object sender, DataReceivedEventArgs e)
    {
        if (e.Data == null) return;
        Log($"[stderr] {e.Data}");
        if (e.Data.Contains("error", StringComparison.OrdinalIgnoreCase))
            OnError?.Invoke(e.Data);
    }

    private void Log(string msg) => OnRawOutput?.Invoke(msg);

    public void Stop()
    {
        try { _process?.Kill(); }    catch { }
        try { _process?.Dispose(); } catch { }
        _process = null;
    }

    public void Dispose() => Stop();
}
