using System.IO;

namespace WifiHandshakeCapture.Services;

public static class AppPaths
{
    public const string AppVersion = "1.0.0";
    public const string DistroName = "WifiHandshakeTool";
    public const string DistroMarker = "/opt/wifitool/VERSION";
    public const string AgentPath = "/opt/wifitool/agent.py";

    public static string ExeDir => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
    public static string AssetsDir => Path.Combine(ExeDir, "assets");
    public static string KernelAsset => Path.Combine(AssetsDir, "bzImage");
    public static string RootfsAsset => Path.Combine(AssetsDir, "rootfs.tar.gz");

    public static string ProgramDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "WifiHandshakeTool");

    public static string RuntimeKernel => Path.Combine(ProgramDataDir, "kernel", "bzImage");
    public static string DistroDir => Path.Combine(ProgramDataDir, "distro");
    public static string BackupDir => Path.Combine(ProgramDataDir, "backup");
    public static string LogDir => Path.Combine(ProgramDataDir, "logs");
    public static string LogFile => Path.Combine(LogDir, "app.log");
    public static string WslConfigBackup => Path.Combine(BackupDir, "wslconfig.backup");
    public static string WslConfigMarker => Path.Combine(BackupDir, "kernel_switched.flag");
    public static string WslConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".wslconfig");

    public static bool AssetsPresent => File.Exists(KernelAsset) && File.Exists(RootfsAsset);
}
