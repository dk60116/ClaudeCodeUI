using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ClaudeCodeUI.Services;

public enum AuthStatus
{
    Unknown,
    NotInstalled,
    NotAuthenticated,
    Authenticated
}

public class ClaudeAuthService : IDisposable
{
    private Process? _process;
    private readonly string _claudePath;

    private static readonly Regex UrlPattern = new(
        @"https://[^\s""'<>]+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public event Action? OnAuthSuccess;       // 인증 성공
    public event Action<string>? OnError;     // 에러

    public ClaudeAuthService(string claudePath = "claude")
    {
        _claudePath = claudePath;
    }

    // ──────────────────────────────────────────────
    // 설치 확인
    // ──────────────────────────────────────────────

    public static bool IsClaudeInstalled(string claudePath)
    {
        try
        {
            if (Path.IsPathRooted(claudePath))
                return File.Exists(claudePath);

            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "where",
                    Arguments = claudePath,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            proc.Start();
            proc.WaitForExit(3000);
            return proc.ExitCode == 0;
        }
        catch { return false; }
    }

    // ──────────────────────────────────────────────
    // 인증 상태 확인 (빠른 체크)
    // ──────────────────────────────────────────────

    public async Task<AuthStatus> CheckAuthStatusAsync()
    {
        if (!IsClaudeInstalled(_claudePath))
            return AuthStatus.NotInstalled;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var tcs = new TaskCompletionSource<AuthStatus>();

            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = _claudePath,
                    // 짧은 프롬프트로 실행 - 인증 여부를 빠르게 확인
                    Arguments = "-p \"hello\" --output-format stream-json --max-turns 1",
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                },
                EnableRaisingEvents = true
            };

            proc.OutputDataReceived += (s, e) =>
            {
                if (e.Data == null) return;
                // JSON이 오면 인증됨
                if (e.Data.TrimStart().StartsWith("{"))
                    tcs.TrySetResult(AuthStatus.Authenticated);
                // URL이 오면 미인증
                if (UrlPattern.IsMatch(e.Data))
                    tcs.TrySetResult(AuthStatus.NotAuthenticated);
            };

            proc.ErrorDataReceived += (s, e) =>
            {
                if (e.Data == null) return;
                if (UrlPattern.IsMatch(e.Data))
                    tcs.TrySetResult(AuthStatus.NotAuthenticated);
                if (e.Data.Contains("login", StringComparison.OrdinalIgnoreCase) ||
                    e.Data.Contains("auth", StringComparison.OrdinalIgnoreCase))
                    tcs.TrySetResult(AuthStatus.NotAuthenticated);
            };

            proc.Exited += (s, e) => tcs.TrySetResult(AuthStatus.Unknown);

            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            cts.Token.Register(() =>
            {
                tcs.TrySetResult(AuthStatus.Unknown);
                try { proc.Kill(); } catch { }
            });

            var result = await tcs.Task;
            try { proc.Kill(); } catch { }
            return result;
        }
        catch { return AuthStatus.Unknown; }
    }

    // ──────────────────────────────────────────────
    // 로그인 프로세스 - 실제 콘솔 창에서 실행
    // ──────────────────────────────────────────────

    /// <summary>
    /// cmd 창을 열어 claude 로그인을 실행합니다.
    /// TTY가 필요한 auth 플로우를 올바르게 처리합니다.
    /// 창이 닫히면 OnAuthSuccess 또는 OnError 이벤트를 발생시킵니다.
    /// </summary>
    public void StartLoginProcess()
    {
        KillProcess();

        try
        {
            // cmd 창에서 실행: claude가 TTY에서 정상 동작하도록
            // 창이 닫히면 프로세스가 종료되고 Exited 이벤트 발생
            _process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c \"{_claudePath}\" auth login",
                    UseShellExecute = true,   // 실제 콘솔 창 사용
                    CreateNoWindow = false,
                },
                EnableRaisingEvents = true
            };

            _process.Exited += OnLoginProcessExited;
            _process.Start();
        }
        catch (Exception ex)
        {
            OnError?.Invoke($"로그인 프로세스 시작 실패: {ex.Message}");
        }
    }

    private async void OnLoginProcessExited(object? sender, EventArgs e)
    {
        var exitCode = _process?.ExitCode ?? -1;

        if (exitCode == 0)
        {
            // 종료 코드 0 = 성공
            OnAuthSuccess?.Invoke();
        }
        else
        {
            // 종료 코드가 0이 아니어도 실제로 로그인됐을 수 있으므로 재확인
            await Task.Delay(500);
            var status = await CheckAuthStatusAsync();
            if (status == AuthStatus.Authenticated)
                OnAuthSuccess?.Invoke();
            else
                OnError?.Invoke($"로그인이 완료되지 않았습니다. (종료 코드: {exitCode})");
        }
    }

    public void KillProcess()
    {
        try { _process?.Kill(); } catch { }
        try { _process?.Dispose(); } catch { }
        _process = null;
    }

    public void Dispose() => KillProcess();
}
