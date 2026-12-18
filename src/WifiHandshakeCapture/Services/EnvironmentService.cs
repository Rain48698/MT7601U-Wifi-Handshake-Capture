using System.IO;
using System.Net.Http;
using System.Security.Principal;
using System.Text.Json;

namespace WifiHandshakeCapture.Services;

public sealed class EnvironmentService
{
    public bool IsAdmin()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public string? FindUsbipd()
    {
        var candidates = new[]
        {
            @"C:\Program Files\usbipd-win\usbipd.exe",
            @"C:\Program Files (x86)\usbipd-win\usbipd.exe",
        };
        foreach (var p in candidates)
            if (File.Exists(p)) return p;

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var p = Path.Combine(dir.Trim(), "usbipd.exe");
                if (File.Exists(p)) return p;
            }
            catch { }
        }
        return null;
    }

    public string? FindWinget()
    {
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WindowsApps", "winget.exe");
        if (File.Exists(local)) return local;
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var p = Path.Combine(dir.Trim(), "winget.exe");
                if (File.Exists(p)) return p;
            }
            catch { }
        }
        return null;
    }

    public async Task<EnvironmentStatus> CheckAsync()
    {
        var st = new EnvironmentStatus
        {
            IsAdmin = IsAdmin(),
            AssetsPresent = AppPaths.AssetsPresent,
            AssetsDetail = AppPaths.AssetsPresent
                ? $"内核 {FormatSize(new FileInfo(AppPaths.KernelAsset).Length)}，rootfs {FormatSize(new FileInfo(AppPaths.RootfsAsset).Length)}"
                : "缺少 assets\\bzImage 或 assets\\rootfs.tar.gz",
        };

        var v = await ProcessRunner.RunAsync("wsl.exe", "--version", TimeSpan.FromSeconds(15));
        if (v.ExitCode == 0 && v.StdOut.Length > 0)
        {
            st.WslAvailable = true;
            st.WslDetail = v.StdOut.Split('\n')[0].Trim();
        }
        else
        {
            var s = await ProcessRunner.RunAsync("wsl.exe", "--status", TimeSpan.FromSeconds(15));
            st.WslAvailable = s.ExitCode == 0;
            st.WslDetail = st.WslAvailable
                ? (s.StdOut.Split('\n').FirstOrDefault()?.Trim() ?? "WSL 可用")
                : (string.IsNullOrWhiteSpace(v.StdErr) ? s.StdOut + " " + s.StdErr : v.StdErr).Trim();
            if (st.WslDetail.Length > 200) st.WslDetail = st.WslDetail[..200];
        }

        var usbipd = FindUsbipd();
        st.UsbipdPath = usbipd;
        if (usbipd != null)
        {
            var u = await ProcessRunner.RunAsync(usbipd, "--version", TimeSpan.FromSeconds(10));
            st.UsbipdDetail = (u.StdOut + " " + u.StdErr).Trim();
            st.UsbipdAvailable = true;
        }

        if (st.WslAvailable)
        {
            var version = await GetDistroVersionAsync();
            st.DistroImported = !string.IsNullOrEmpty(version);
            st.DistroDetail = st.DistroImported ? "版本 " + version : "尚未导入专用发行版";
        }
        st.KernelSwitched = File.Exists(AppPaths.WslConfigMarker);
        return st;
    }

    public async Task<(bool Ok, bool RebootRequired, string Output)> InstallWslAsync(Action<string> log)
    {
        log("开始在线安装/启用 WSL（需要联网，可能需要重启）...");
        var r = await ProcessRunner.RunAsync("wsl.exe", "--install --no-distribution", TimeSpan.FromSeconds(600));
        string output = (r.StdOut + "\n" + r.StdErr).Trim();
        if (!string.IsNullOrEmpty(output)) log("wsl --install: " + Trim(output, 500));
        if (r.ExitCode == 0)
        {
            var chk = await ProcessRunner.RunAsync("wsl.exe", "--version", TimeSpan.FromSeconds(15));
            if (chk.ExitCode == 0) return (true, false, output);
        }
        if (r.ExitCode is 3010 or 1641)
            return (true, true, output);

        // Older Windows 10: enable the two optional features explicitly.
        log("尝试通过 DISM 启用 WSL 与虚拟机平台功能...");
        var d1 = await ProcessRunner.RunAsync("dism.exe",
            "/online /enable-feature /featurename:Microsoft-Windows-Subsystem-Linux /all /norestart",
            TimeSpan.FromSeconds(300));
        log($"DISM WSL 退出码 {d1.ExitCode}");
        var d2 = await ProcessRunner.RunAsync("dism.exe",
            "/online /enable-feature /featurename:VirtualMachinePlatform /all /norestart",
            TimeSpan.FromSeconds(300));
        log($"DISM VirtualMachinePlatform 退出码 {d2.ExitCode}");
        bool reboot = d1.ExitCode is 0 or 3010 || d2.ExitCode is 0 or 3010;
        if (reboot)
            return (false, true, (d1.StdOut + "\n" + d2.StdOut).Trim());
        return (false, false, output + "\n" + d1.StdErr + "\n" + d2.StdErr);
    }

    public async Task<(bool Ok, string Output)> InstallUsbipdAsync(Action<string> log)
    {
        log("开始在线安装 usbipd-win ...");
        var winget = FindWinget();
        if (winget != null)
        {
            var r = await ProcessRunner.RunAsync(winget,
                "install --id dorssel.usbipd-win -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity",
                TimeSpan.FromSeconds(600));
            string output = (r.StdOut + "\n" + r.StdErr).Trim();
            log("winget: " + Trim(output, 500));
            if (FindUsbipd() != null) return (true, output);
            if (r.ExitCode != 0)
                log($"winget 安装未成功（退出码 {r.ExitCode}），尝试从 GitHub 下载 MSI...");
        }
        else
        {
            log("未找到 winget，尝试从 GitHub 下载 usbipd-win 安装包...");
        }

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("WifiHandshakeCapture/1.0");
            string url;
            try
            {
                string api = await http.GetStringAsync("https://api.github.com/repos/dorssel/usbipd-win/releases/latest");
                using var doc = JsonDocument.Parse(api);
                url = "";
                foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
                {
                    string name = asset.GetProperty("name").GetString() ?? "";
                    if (name.EndsWith("_x64.msi", StringComparison.OrdinalIgnoreCase))
                    {
                        url = asset.GetProperty("browser_download_url").GetString() ?? "";
                        break;
                    }
                }
                if (url.Length == 0) throw new InvalidOperationException("未找到 x64 MSI 资源");
            }
            catch (Exception ex)
            {
                log("GitHub API 查询失败，改用固定地址: " + ex.Message);
                url = "https://github.com/dorssel/usbipd-win/releases/download/v5.3.0/usbipd-win_5.3.0_x64.msi";
            }
            string msi = Path.Combine(Path.GetTempPath(), "usbipd-win_x64.msi");
            log("下载: " + url);
            var bytes = await http.GetByteArrayAsync(url);
            await File.WriteAllBytesAsync(msi, bytes);
            var r = await ProcessRunner.RunAsync("msiexec.exe", $"/i \"{msi}\" /qn /norestart", TimeSpan.FromSeconds(300));
            log($"msiexec 退出码 {r.ExitCode}");
            return (FindUsbipd() != null, (r.StdOut + "\n" + r.StdErr).Trim());
        }
        catch (Exception ex)
        {
            return (false, "自动下载/安装失败: " + ex.Message + "。请手动安装 usbipd-win（winget install dorssel.usbipd-win）后重试。");
        }
    }

    public async Task EnsureDistroAsync(Action<string> log)
    {
        if (!AppPaths.AssetsPresent)
            throw new InvalidOperationException("assets 资源不完整，请确认 EXE 同目录下有 assets\\bzImage 和 assets\\rootfs.tar.gz");

        string? version = await GetDistroVersionAsync();
        if (!string.IsNullOrEmpty(version))
        {
            if (version == AppPaths.AppVersion)
            {
                log($"专用 WSL 发行版已存在（版本 {version}）");
                return;
            }
            log($"专用 WSL 发行版版本不一致（{version} != {AppPaths.AppVersion}），重新导入...");
            await ProcessRunner.RunAsync("wsl.exe", $"--unregister {AppPaths.DistroName}", TimeSpan.FromSeconds(60));
        }
        else
        {
            var registered = await GetRegisteredDistrosAsync();
            if (registered.Contains(AppPaths.DistroName))
            {
                log("专用 WSL 发行版存在但无法读取版本，重新导入...");
                await ProcessRunner.RunAsync("wsl.exe", $"--unregister {AppPaths.DistroName}", TimeSpan.FromSeconds(60));
            }
        }

        if (Directory.Exists(AppPaths.DistroDir))
        {
            try { Directory.Delete(AppPaths.DistroDir, true); } catch { }
        }
        Directory.CreateDirectory(AppPaths.DistroDir);

        log("正在导入专用 WSL 发行版（首次约需十几秒）...");
        var r = await ProcessRunner.RunAsync("wsl.exe",
            $"--import {AppPaths.DistroName} \"{AppPaths.DistroDir}\" \"{AppPaths.RootfsAsset}\" --version 2",
            TimeSpan.FromSeconds(240));
        if (r.ExitCode != 0)
            throw new InvalidOperationException($"导入 WSL 发行版失败: {(r.StdOut + " " + r.StdErr).Trim()}");

        string? check = await GetDistroVersionAsync();
        if (check != AppPaths.AppVersion)
            throw new InvalidOperationException($"发行版导入后校验失败（读到版本: {check ?? "无"}）");
        log($"专用 WSL 发行版导入完成（版本 {check}）");
    }

    public async Task<List<string>> GetRegisteredDistrosAsync()
    {
        var r = await ProcessRunner.RunAsync("wsl.exe", "-l -q", TimeSpan.FromSeconds(20));
        var list = new List<string>();
        if (r.ExitCode != 0) return list;
        foreach (var raw in r.StdOut.Split('\n'))
        {
            var name = raw.Replace("\0", "").Trim();
            if (name.Length > 0) list.Add(name);
        }
        return list;
    }

    public async Task<string?> GetDistroVersionAsync()
    {
        var r = await ProcessRunner.RunAsync("wsl.exe",
            $"-d {AppPaths.DistroName} -u root -- cat {AppPaths.DistroMarker}", TimeSpan.FromSeconds(40));
        return r.ExitCode == 0 ? r.StdOut.Trim() : null;
    }

    public async Task<List<UsbDeviceInfo>> ListUsbDevicesAsync()
    {
        var result = new List<UsbDeviceInfo>();
        var usbipd = FindUsbipd();
        if (usbipd == null) return result;
        var r = await ProcessRunner.RunAsync(usbipd, "list", TimeSpan.FromSeconds(20));
        foreach (var raw in r.StdOut.Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.Length == 0) continue;
            var m = System.Text.RegularExpressions.Regex.Match(line,
                @"^\s*([0-9]+-[0-9]+(?:\.[0-9]+)?)\s+([0-9a-fA-F]{4}:[0-9a-fA-F]{4})\s+(.+)$");
            if (!m.Success) continue;
            string bus = m.Groups[1].Value;
            string vidpid = m.Groups[2].Value.ToLowerInvariant();
            string rest = m.Groups[3].Value.Trim();
            string state = "";
            string desc = rest;
            var sm = System.Text.RegularExpressions.Regex.Match(rest,
                @"^(.*?)\s{2,}(Attached|Not shared|Shared \(forced\)|Shared)$");
            if (sm.Success)
            {
                desc = sm.Groups[1].Value.Trim();
                state = sm.Groups[2].Value.Trim();
            }
            result.Add(new UsbDeviceInfo { BusId = bus, VidPid = vidpid, Description = desc, State = state });
        }
        return result;
    }

    private static string FormatSize(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / 1024.0 / 1024.0:0.0} MB"
        : $"{bytes / 1024.0:0.0} KB";

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max] + "...";
}
