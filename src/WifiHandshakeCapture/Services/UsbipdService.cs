using System.IO;

namespace WifiHandshakeCapture.Services;

public sealed class UsbipdService
{
    private readonly EnvironmentService _env;
    public bool AttachedByUs { get; private set; }
    public string? AttachedBusId { get; private set; }

    public UsbipdService(EnvironmentService env) => _env = env;

    public async Task AttachAsync(UsbDeviceInfo dev, Action<string> log)
    {
        var exe = _env.FindUsbipd() ?? throw new InvalidOperationException("未安装 usbipd-win");
        if (!dev.IsMt7601u && !dev.Description.Contains("Wireless", StringComparison.OrdinalIgnoreCase))
            log($"注意：设备 {dev.VidPid} 可能不是 MT7601U，将继续尝试");

        // Make sure our WSL VM is running with the already-applied custom kernel first.
        var start = await ProcessRunner.RunAsync("wsl.exe",
            $"-d {AppPaths.DistroName} -u root -- /bin/true", TimeSpan.FromSeconds(30));
        if (start.ExitCode != 0)
            throw new InvalidOperationException("启动专用 WSL 发行版失败: " + (start.StdOut + " " + start.StdErr).Trim());

        if (dev.State.Contains("Attached", StringComparison.OrdinalIgnoreCase))
        {
            log($"设备 {dev.BusId} 当前为 Attached，先 detach 再重新连接...");
            await ProcessRunner.RunAsync(exe, $"detach --busid {dev.BusId}", TimeSpan.FromSeconds(20));
            await Task.Delay(300);
        }

        if (!dev.State.Contains("Shared", StringComparison.OrdinalIgnoreCase))
        {
            log($"绑定设备 {dev.BusId} 供 USBIP 共享（bind --force）...");
            var b = await ProcessRunner.RunAsync(exe, $"bind --busid {dev.BusId} --force", TimeSpan.FromSeconds(30));
            string bo = (b.StdOut + " " + b.StdErr).Trim();
            if (bo.Length > 0) log("usbipd bind: " + bo);
            if (b.ExitCode != 0 && !bo.Contains("already", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("usbipd bind 失败: " + bo);
        }
        else
        {
            log($"设备 {dev.BusId} 已处于共享状态，跳过 bind");
        }

        log($"正在把 USB 网卡 {dev.BusId} ({dev.VidPid}) attach 到 WSL 发行版 {AppPaths.DistroName}...");
        var a = await ProcessRunner.RunAsync(exe,
            $"attach --wsl {AppPaths.DistroName} --busid {dev.BusId}", TimeSpan.FromSeconds(60));
        string ao = (a.StdOut + " " + a.StdErr).Trim();
        if (ao.Length > 0) log("usbipd attach: " + ao);
        if (a.ExitCode != 0)
            throw new InvalidOperationException("usbipd attach 失败: " + ao);
        AttachedByUs = true;
        AttachedBusId = dev.BusId;
        await Task.Delay(800);
    }

    public async Task DetachAsync(Action<string> log)
    {
        var exe = _env.FindUsbipd();
        if (exe == null || string.IsNullOrEmpty(AttachedBusId)) return;
        var d = await ProcessRunner.RunAsync(exe, $"detach --busid {AttachedBusId}", TimeSpan.FromSeconds(20));
        string o = (d.StdOut + " " + d.StdErr).Trim();
        if (o.Length > 0) log("usbipd detach: " + o);
        AttachedByUs = false;
        AttachedBusId = null;
        await Task.CompletedTask;
    }
}
