namespace WifiHandshakeCapture.Services;

public sealed class ApInfo
{
    public string Ssid { get; set; } = "";
    public string Bssid { get; set; } = "";
    public int Channel { get; set; }
    public int? Rssi { get; set; }

    public string SsidDisplay => string.IsNullOrEmpty(Ssid) ? "<隐藏>" : Ssid;
    public string ChannelDisplay => Channel.ToString();
    public string RssiDisplay => Rssi.HasValue ? $"{Rssi.Value} dBm" : "--";
    public string Summary => $"{SsidDisplay}  ({Bssid})  信道 {Channel}  {RssiDisplay}";
}

public sealed class ClientInfo
{
    public string Mac { get; set; } = "";
    public int Frames { get; set; }
    public double Age { get; set; }

    public string MacDisplay => Mac;
    public string FramesDisplay => Frames.ToString();
    public string AgeDisplay => Age < 2 ? "刚刚" : $"{Age:0.0}s 前";
}

public sealed class UsbDeviceInfo
{
    public string BusId { get; set; } = "";
    public string VidPid { get; set; } = "";
    public string Description { get; set; } = "";
    public string State { get; set; } = "";

    public bool IsMt7601u => IsMt7601uId(VidPid) ||
        Description.Contains("MT7601", StringComparison.OrdinalIgnoreCase) ||
        Description.Contains("802.11n USB Wireless", StringComparison.OrdinalIgnoreCase);

    public string Display => $"{BusId}  {VidPid}  {Description}  [{State}]";

    public static bool IsMt7601uId(string vidPid)
    {
        var v = vidPid.ToLowerInvariant();
        return v is "148f:7601" or "148f:760b" or "148f:760c" or "0e8d:7601" or "0e8d:760b";
    }
}

public sealed class EnvironmentStatus
{
    public bool IsAdmin { get; set; }
    public bool WslAvailable { get; set; }
    public string WslDetail { get; set; } = "";
    public string? UsbipdPath { get; set; }
    public bool UsbipdAvailable { get; set; }
    public string UsbipdDetail { get; set; } = "";
    public bool AssetsPresent { get; set; }
    public string AssetsDetail { get; set; } = "";
    public bool DistroImported { get; set; }
    public string DistroDetail { get; set; } = "";
    public bool KernelSwitched { get; set; }
}
