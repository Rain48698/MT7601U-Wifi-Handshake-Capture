using System.IO;
using System.Text;

namespace WifiHandshakeCapture.Services;

public sealed class WslKernelManager
{
    public bool IsSwitched => File.Exists(AppPaths.WslConfigMarker);

    public async Task ApplyAsync(Action<string> log)
    {
        Directory.CreateDirectory(AppPaths.ProgramDataDir);
        Directory.CreateDirectory(Path.GetDirectoryName(AppPaths.RuntimeKernel)!);
        if (!File.Exists(AppPaths.KernelAsset))
            throw new FileNotFoundException("缺少定制内核资源: " + AppPaths.KernelAsset);

        File.Copy(AppPaths.KernelAsset, AppPaths.RuntimeKernel, true);

        if (!File.Exists(AppPaths.WslConfigMarker))
        {
            Directory.CreateDirectory(AppPaths.BackupDir);
            if (File.Exists(AppPaths.WslConfigBackup)) File.Delete(AppPaths.WslConfigBackup);
            bool existed = File.Exists(AppPaths.WslConfigPath);
            if (existed)
                File.Copy(AppPaths.WslConfigPath, AppPaths.WslConfigBackup, true);
            File.WriteAllText(AppPaths.WslConfigMarker, existed ? "existed" : "absent", new UTF8Encoding(false));
        }

        string original = File.Exists(AppPaths.WslConfigPath) ? File.ReadAllText(AppPaths.WslConfigPath) : "";
        string updated = SetKernel(original, AppPaths.RuntimeKernel);
        File.WriteAllText(AppPaths.WslConfigPath, updated, new UTF8Encoding(false));
        log("已把定制 WSL2 内核写入 .wslconfig（原配置已备份）");

        var r = await ProcessRunner.RunAsync("wsl.exe", "--shutdown", TimeSpan.FromSeconds(45));
        log("wsl --shutdown 完成，定制内核将在下次启动 WSL 时生效" + (r.ExitCode == 0 ? "" : $"（退出码 {r.ExitCode}）"));
    }

    public async Task RestoreAsync(Action<string> log)
    {
        if (!File.Exists(AppPaths.WslConfigMarker))
        {
            log("没有需要恢复的 WSL 内核配置");
            return;
        }
        string kind = File.ReadAllText(AppPaths.WslConfigMarker).Trim();
        if (kind == "existed" && File.Exists(AppPaths.WslConfigBackup))
        {
            File.Copy(AppPaths.WslConfigBackup, AppPaths.WslConfigPath, true);
            log("已恢复原来的 .wslconfig");
        }
        else if (kind == "absent")
        {
            if (File.Exists(AppPaths.WslConfigPath)) File.Delete(AppPaths.WslConfigPath);
            log("已删除临时写入的 .wslconfig");
        }
        File.Delete(AppPaths.WslConfigMarker);
        if (File.Exists(AppPaths.WslConfigBackup)) File.Delete(AppPaths.WslConfigBackup);
        await ProcessRunner.RunAsync("wsl.exe", "--shutdown", TimeSpan.FromSeconds(45));
        log("已执行 wsl --shutdown，WSL 恢复使用系统默认内核");
    }

    private static string SetKernel(string text, string kernelPath)
    {
        string escaped = kernelPath.Replace("\\", "\\\\");
        string normalized = text.Replace("\r\n", "\n").Replace("\r", "\n");
        var lines = normalized.Split('\n').ToList();
        if (lines.Count > 0 && lines[^1] == "") lines.RemoveAt(lines.Count - 1);
        if (lines.Count > 0 && lines[0].Length > 0 && lines[0][0] == '\uFEFF')
            lines[0] = lines[0][1..];

        int start = -1;
        int end = lines.Count;
        for (int i = 0; i < lines.Count; i++)
        {
            string t = lines[i].Trim();
            if (t.StartsWith("[") && t.EndsWith("]"))
            {
                if (start >= 0) { end = i; break; }
                if (string.Equals(t, "[wsl2]", StringComparison.OrdinalIgnoreCase)) start = i;
            }
        }

        if (start < 0)
        {
            lines.Add("[wsl2]");
            lines.Add("kernel=" + escaped);
        }
        else
        {
            for (int i = start + 1; i < end;)
            {
                if (lines[i].TrimStart().StartsWith("kernel=", StringComparison.OrdinalIgnoreCase))
                {
                    lines.RemoveAt(i);
                    end--;
                }
                else i++;
            }
            lines.Insert(start + 1, "kernel=" + escaped);
        }
        return string.Join("\r\n", lines) + "\r\n";
    }
}
