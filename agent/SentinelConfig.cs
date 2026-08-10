namespace SourceDump.Sentinel;

public sealed class SentinelConfig
{
    public string PanelBindMode { get; set; } = "LocalOnly";
    public int PanelPort { get; set; } = 8090;
    public int LearningMinutes { get; set; } = 10;
    public int BanMinutes { get; set; } = 5;
    public int ConnectionsPerSecond { get; set; } = 220;
    public int DistinctPortsPerWindow { get; set; } = 24;
    public bool AutoBlock { get; set; } = true;
    public bool ProtectRemoteSession { get; set; } = true;
    public bool EnableConnectionSpikeProtection { get; set; } = true;
    public bool EnablePortScanProtection { get; set; } = true;
    public bool EnableAlerts { get; set; } = true;
    public bool AlertSound { get; set; }
    public string AlertMinimumLevel { get; set; } = "MEDIA";
    public int HistoryRetentionDays { get; set; } = 7;
    public List<string> AllowList { get; set; } = [];
}
