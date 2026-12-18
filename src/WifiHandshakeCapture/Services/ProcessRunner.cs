using System.Diagnostics;
using System.Text;

namespace WifiHandshakeCapture.Services;

public static class ProcessRunner
{
    public static async Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(
        string fileName,
        string arguments,
        TimeSpan? timeout = null,
        IEnumerable<(string Name, string Value)>? env = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.Environment["WSL_UTF8"] = "1";
        if (env != null)
        {
            foreach (var (name, value) in env)
                psi.Environment[name] = value;
        }

        using var proc = new Process { StartInfo = psi };
        try
        {
            proc.Start();
            proc.StandardInput.Close();
        }
        catch (Exception ex)
        {
            return (-1, "", ex.Message);
        }

        var outTask = proc.StandardOutput.ReadToEndAsync();
        var errTask = proc.StandardError.ReadToEndAsync();
        var waitTask = proc.WaitForExitAsync();
        var effectiveTimeout = timeout ?? TimeSpan.FromSeconds(60);
        var finished = await Task.WhenAny(waitTask, Task.Delay(effectiveTimeout));
        if (finished != waitTask)
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            return (-2, SafeResult(outTask), "命令超时: " + fileName + " " + arguments);
        }
        await waitTask;
        return (proc.ExitCode, (await outTask).Replace("\0", "").Trim(), (await errTask).Replace("\0", "").Trim());
    }

    private static string SafeResult(Task<string> task)
    {
        try
        {
            return task.IsCompletedSuccessfully ? task.Result.Replace("\0", "").Trim() : "";
        }
        catch
        {
            return "";
        }
    }
}
