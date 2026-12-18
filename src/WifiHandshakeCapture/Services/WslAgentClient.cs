using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace WifiHandshakeCapture.Services;

public sealed class AgentCommandException : Exception
{
    public AgentCommandException(string message) : base(message) { }
}

public sealed class WslAgentClient : IDisposable
{
    private Process? _proc;
    private StreamWriter? _stdin;
    private Task? _readTask;
    private Task? _errTask;
    private readonly object _writeLock = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _pending = new();
    private TaskCompletionSource<JsonElement>? _readyTcs;
    private int _nextId;
    private readonly StringBuilder _stderrTail = new();

    public event Action<JsonElement>? EventReceived;
    public event Action<string>? LogReceived;
    public event Action? ProcessExited;
    public bool IsRunning => _proc != null && !_proc.HasExited;

    public async Task StartAsync()
    {
        if (IsRunning) return;
        var psi = new ProcessStartInfo
        {
            FileName = "wsl.exe",
            Arguments = $"-d {AppPaths.DistroName} -u root -- python3 -u -B {AppPaths.AgentPath}",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.Environment["WSL_UTF8"] = "1";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUNBUFFERED"] = "1";

        _stderrTail.Clear();
        _readyTcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        _proc.Start();
        _stdin = new StreamWriter(_proc.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true };
        _readTask = Task.Run(ReadLoopAsync);
        _errTask = Task.Run(ReadErrLoopAsync);

        var finished = await Task.WhenAny(_readyTcs.Task, Task.Delay(TimeSpan.FromSeconds(25)));
        if (finished != _readyTcs.Task)
        {
            string tail = _stderrTail.ToString();
            Stop();
            throw new TimeoutException("WSL 抓包助手启动超时。" + (tail.Length > 0 ? " stderr: " + tail : ""));
        }
        await _readyTcs.Task;
    }

    public async Task<JsonElement> CommandAsync(string cmd, Dictionary<string, object?>? args = null,
        TimeSpan? timeout = null)
    {
        if (!IsRunning) throw new InvalidOperationException("WSL 抓包助手未运行");
        int id = Interlocked.Increment(ref _nextId);
        var payload = new Dictionary<string, object?> { ["id"] = id, ["cmd"] = cmd };
        if (args != null)
            foreach (var kv in args) payload[kv.Key] = kv.Value;
        string json = JsonSerializer.Serialize(payload);
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;
        try
        {
            lock (_writeLock)
            {
                if (_stdin == null) throw new InvalidOperationException("agent stdin 已关闭");
                _stdin.WriteLine(json);
            }
            var delay = Task.Delay(timeout ?? TimeSpan.FromSeconds(30));
            var done = await Task.WhenAny(tcs.Task, delay);
            if (done != tcs.Task)
                throw new TimeoutException($"命令 {cmd} 执行超时");
            var reply = await tcs.Task;
            bool ok = reply.TryGetProperty("ok", out var okProp) && okProp.ValueKind == JsonValueKind.True;
            if (!ok)
            {
                string err = reply.TryGetProperty("error", out var ep) ? ep.GetString() ?? "未知错误" : "未知错误";
                throw new AgentCommandException(err);
            }
            return reply;
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    private async Task ReadLoopAsync()
    {
        try
        {
            while (_proc != null)
            {
                string? line = await _proc.StandardOutput.ReadLineAsync();
                if (line == null) break;
                line = line.Trim();
                if (line.Length == 0) continue;
                if (line[0] != '{')
                {
                    LogReceived?.Invoke("[agent stdout] " + line);
                    continue;
                }
                JsonElement root;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    root = doc.RootElement.Clone();
                }
                catch (Exception ex)
                {
                    LogReceived?.Invoke("[agent JSON 解析失败] " + ex.Message + " | " + line);
                    continue;
                }
                string ev = root.TryGetProperty("event", out var evp) ? evp.GetString() ?? "" : "";
                if (ev == "reply" && root.TryGetProperty("id", out var idp) && idp.TryGetInt32(out int id))
                {
                    if (_pending.TryRemove(id, out var tcs)) tcs.TrySetResult(root);
                    continue;
                }
                if (ev == "ready")
                {
                    _readyTcs?.TrySetResult(root);
                    continue;
                }
                EventReceived?.Invoke(root);
            }
        }
        catch (Exception ex)
        {
            LogReceived?.Invoke("[agent 读取异常] " + ex.Message);
        }
        finally
        {
            foreach (var kv in _pending)
                kv.Value.TrySetException(new InvalidOperationException("WSL 抓包助手已退出"));
            _pending.Clear();
            _readyTcs?.TrySetException(new InvalidOperationException("WSL 抓包助手启动失败/已退出"));
            ProcessExited?.Invoke();
        }
    }

    private async Task ReadErrLoopAsync()
    {
        try
        {
            while (_proc != null)
            {
                string? line = await _proc.StandardError.ReadLineAsync();
                if (line == null) break;
                line = line.Trim();
                if (line.Length == 0) continue;
                lock (_stderrTail)
                {
                    _stderrTail.AppendLine(line);
                    if (_stderrTail.Length > 4000) _stderrTail.Remove(0, _stderrTail.Length - 4000);
                }
                LogReceived?.Invoke("[wsl] " + line);
            }
        }
        catch { }
    }

    public void Stop()
    {
        try
        {
            if (IsRunning && _stdin != null)
            {
                lock (_writeLock)
                    _stdin.WriteLine("{\"id\":0,\"cmd\":\"quit\"}");
            }
        }
        catch { }
        try
        {
            if (_proc != null && !_proc.HasExited)
            {
                if (!_proc.WaitForExit(1500))
                    _proc.Kill(entireProcessTree: true);
            }
        }
        catch { }
        try { _stdin?.Dispose(); } catch { }
        try { _proc?.Dispose(); } catch { }
        _stdin = null;
        _proc = null;
    }

    public void Dispose() => Stop();
}
