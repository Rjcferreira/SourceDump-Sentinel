using System.Collections.Concurrent;
using System.Text.Json;

namespace SourceDump.Sentinel;

public sealed record SecurityEvent(DateTimeOffset At, string Level, string Title, string Source, string Value, string Ago = "agora");
public sealed record BlockedHost(string Address, string Reason, DateTimeOffset BlockedAt, DateTimeOffset ExpiresAt, string RuleName);
public sealed record TrafficSample(DateTimeOffset At, double ReceivedMbps, double SentMbps, double BlockedMbps, int Connections,
    double ReceivedPps = 0, double SentPps = 0, string MetricMode = "mbps");
public sealed record ManualBlockRequest(string Address, string? Reason, int? Minutes);
public sealed class SourceWindow
{
    public DateTimeOffset Started { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset PortWindowStarted { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeen { get; set; } = DateTimeOffset.UtcNow;
    public int Connections { get; set; }
    public HashSet<int> LocalPorts { get; } = [];
}

public sealed class SentinelState
{
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LearningStartedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool ProtectionActive { get; set; }
    public bool IsAdministrator { get; set; }
    public bool FirewallReady { get; set; }
    public string FirewallBackend { get; set; } = "A detetar";
    public string FirewallDetail { get; set; } = "Inicialização pendente";
    public long NativeFiltersApplied { get; set; }
    public DateTimeOffset LastSensorAt { get; set; } = DateTimeOffset.MinValue;
    public ObservedInterface[] Interfaces { get; set; } = [];
    public ObservedService[] Services { get; set; } = [];
    public string HostName { get; set; } = Environment.MachineName;
    public string Os { get; set; } = Environment.OSVersion.VersionString;
    public string InterfaceName { get; set; } = "A detetar";
    public string LocalAddress { get; set; } = "A detetar";
    public double ReceivedMbps { get; set; }
    public double SentMbps { get; set; }
    public double BlockedMbps { get; set; }
    public double ReceivedPps { get; set; }
    public double SentPps { get; set; }
    public string MetricMode { get; set; } = "mbps";
    public int ActiveConnections { get; set; }
    public int ExposedServices { get; set; }
    public long LastReceivedBytes { get; set; }
    public long LastSentBytes { get; set; }
    public long LastReceivedPackets { get; set; }
    public long LastSentPackets { get; set; }
    public DateTimeOffset LastSampleAt { get; set; } = DateTimeOffset.UtcNow;
    public ConcurrentDictionary<string, SourceWindow> Sources { get; } = new();
    public ConcurrentDictionary<string, BlockedHost> Blocked { get; } = new();
    public ConcurrentQueue<SecurityEvent> Events { get; } = new();
    public ConcurrentQueue<TrafficSample> Telemetry { get; } = new();
    public HashSet<string> SafeAddresses { get; } = new(StringComparer.OrdinalIgnoreCase);
    public object Sync { get; } = new();
    public void AddEvent(SecurityEvent item)
    {
        Events.Enqueue(item);
        while (Events.Count > 250 && Events.TryDequeue(out _)) { }
        try
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SourceDumpSentinel", "logs");
            Directory.CreateDirectory(root);
            lock (Sync) File.AppendAllText(Path.Combine(root, "security-events.jsonl"), JsonSerializer.Serialize(item) + Environment.NewLine);
        }
        catch { }
    }
    public void AddSample(TrafficSample item)
    {
        Telemetry.Enqueue(item);
        while (Telemetry.Count > 900 && Telemetry.TryDequeue(out _)) { }
    }
}
